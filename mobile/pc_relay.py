"""Relay encrypted System Share streams between two registered Windows devices.
Only the private pipes of the Alvis window configure a session. No external TCP listener.
"""
import base64
import datetime as dt
import hashlib
import hmac
import json
import os
from pathlib import Path
import queue
import secrets
import socket
import subprocess
import sys
import threading
import time
from urllib.parse import quote

if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parent))

from cryptography.hazmat.primitives.asymmetric.x25519 import X25519PrivateKey, X25519PublicKey
from cryptography.hazmat.primitives.hashes import SHA256
from cryptography.hazmat.primitives.kdf.hkdf import HKDF

from internet import enc, join, linked, publish
from opus_account import OpusAccount, pc_marker, pc_folder


def marker(public):
    return "P" + enc(hashlib.sha256(public).digest()[:12])


def identity(account, create=True):
    with account.keys.turn():
        session = account.session()
        if not session:
            raise PermissionError()
        binding = [session["project"], session["user"]["id"], session["device"]]
        record = account.keys.read("pc-identity") or {}
        if record.get("identity") != binding:
            if not create:
                raise PermissionError()
            record = dict(identity=binding, key=enc(X25519PrivateKey.generate().private_bytes_raw()))
            account.keys.save("pc-identity", record)
        key = X25519PrivateKey.from_private_bytes(base64.urlsafe_b64decode(record["key"]))
    return key, marker(key.public_key().public_bytes_raw())


def devices(account, rows, prefix, mobile=None, directory=None):
    session = account.session()
    if not session or session["device"] not in rows:
        raise PermissionError()
    here, owner = session["device"], session["user"]["id"]
    now = dt.datetime.now(dt.timezone.utc)
    # Preserve Android's ephemeral key and the legacy suffix when a mobile channel exists.
    if not mobile:
        account.mine("/rest/v1/devices?id=eq." + quote(here) + "&user_id=eq." + quote(owner),
                     dict(system=prefix, seen_at=now.isoformat()), "PATCH")
    result = []
    for row in [*rows.values(), *(directory or {}).get("peers", [])]:
        if row["id"] == here or (row["user_id"] != owner and not row.get("scope")) or not pc_marker(row):
            continue
        rights = account.pc_rights(session, row)
        try:
            online = abs((now - dt.datetime.fromisoformat(row["seen_at"].replace("Z", "+00:00"))).total_seconds()) < 75
        except (KeyError, ValueError, TypeError, AttributeError):
            online = False
        result.append(dict(id=row["id"], name=row["name"], peer=pc_marker(row), online=online,
                           seen=row.get("seen_at", ""), scope=row.get("scope", ""), team=row.get("team", ""),
                           email=row.get("email", ""), agent=rights.get("agent", ""), hosted=rights.get("hosted", False), agentAccess=rights.get("agentAccess","read"),
                           screen=rights.get("screen", False), automatic=rights.get("automatic", False),
                           monitors=rights.get("monitors", False),
                           **{k: rights.get("screen") is True and rights.get(k) is True for k in ("mouse", "keyboard", "audio", "clipboard")},
                           folder=rights.get("folder", ""), transfer=rights.get("transfer", "")))
    return result


def message(ws, topic, payload):
    publish(ws, topic, "broadcast", {"type": "broadcast", "event": "pc", "payload": payload})


def receive(ws, topic):
    try:
        packet = json.loads(ws.recv(timeout=.5))
    except TimeoutError:
        return {}
    if packet.get("event") in ("phx_close", "phx_error"):
        raise ConnectionError()
    if packet.get("event") != "broadcast" or packet.get("topic") != topic:
        return {}
    obj = packet["payload"].get("payload")
    return obj if isinstance(obj, dict) else {}


class Session:
    def __init__(self, account, config):
        self.account = account
        self.host, self.mode = config["host"], config["mode"]
        if type(self.host) is not bool or self.mode not in ("screen", "folder", "transfer", "agent"):
            raise ValueError()
        self.other, self.peer = config["device"], config["peer"]
        self.automatic = config.get("automatic", False)
        self.monitors = config.get("monitors", False)
        self.drop_root = config.get("drop_root", "")
        self.features = {k for k in ("mouse", "keyboard", "audio", "clipboard") if config.get(k) is True}
        self.folder = pc_folder(config["folder"]) if self.mode == "folder" or (self.mode == "transfer" and self.host) else ""
        self.key, self.local = identity(account, False)
        session = account.session()
        self.owner, self.here = session["user"]["id"], session["device"]
        if self.here == self.other or not self.peer:
            raise PermissionError()
        ids = (self.here, self.other) if self.host else (self.other, self.here)
        self.scope = config.get("scope", "")
        context = json.dumps(["alvis-share-v1", self.scope or self.owner, *ids, self.mode]).encode()
        self.topic = "realtime:alvis-" + hashlib.sha256(context).hexdigest()
        self.verify()

    def verify(self, remote=True):
        if remote:
            rows = linked(self.account, self.owner, self.here)
            self.row = rows.get(self.other, {})
            if self.scope:
                directory = self.account.pc_directory(self.account.session())
                self.row = next((r for r in directory["peers"] if r["id"] == self.other and r["scope"] == self.scope), {})
            if pc_marker(rows[self.here]) != self.local or pc_marker(self.row) != self.peer:
                raise PermissionError()
        kept = self.account.session()
        if not kept or kept["device"] != self.here or kept["user"]["id"] != self.owner:
            raise PermissionError()
        if self.host:
            rights = self.account.pc_rights(kept, self.row)
            if self.mode == "agent":
                if not rights.get("agent") or getattr(self, "project_token", rights["agent"]) != rights["agent"]:
                    raise PermissionError()
                self.project_token = rights["agent"]
                self.allow_hosted = not self.scope and self.row.get("user_id")==self.owner and rights.get("hosted") is True
                self.agent_access=rights.get("agentAccess","read") if self.allow_hosted else "read"
                if getattr(self,"using_hosted",False) and (not self.allow_hosted or not permitted(self.agent_access,getattr(self,"requested","read"))):
                    raise PermissionError()
            elif self.mode == "screen":
                if self.drop_root and (rights.get("transfer") != self.drop_root
                                       or pc_folder(self.drop_root) != self.drop_root):
                    raise PermissionError()
                if (rights.get("screen") is not True or self.automatic and not rights.get("automatic")
                        or self.monitors and rights.get("monitors") is not True
                        or any(rights.get(k) is not True for k in self.features)):
                    raise PermissionError()
            elif rights.get(self.mode) != self.folder or pc_folder(self.folder) != self.folder:
                raise PermissionError()

    def shared(self, public, challenge):
        raw = base64.urlsafe_b64decode(public)
        if marker(raw) != self.peer:
            raise PermissionError()
        shared = self.key.exchange(X25519PublicKey.from_public_bytes(raw))
        return HKDF(algorithm=SHA256(), length=64, salt=challenge.encode(), info=self.topic.encode()).derive(shared)

    def pair(self, ws):
        # Fresh challenges on both sides. The public keys must match the two account rows.
        own = enc(self.key.public_key().public_bytes_raw())
        nonce = secrets.token_hex(24)
        start = time.monotonic()
        next_hello = next_ping = 0
        secret = None
        while self.host or time.monotonic() - start < 26:
            now = time.monotonic()
            if now >= next_ping:
                self.verify()
                publish(ws, "phoenix", "heartbeat", {}, "2")
                next_ping = now + 22
            if not self.host and now >= next_hello:
                message(ws, self.topic, dict(kind="hello", public=own, nonce=nonce))
                next_hello = now + 2
            packet = receive(ws, self.topic)
            kind = packet.get("kind")
            if self.host and kind == "hello":
                theirs = packet.get("nonce")
                if not isinstance(theirs, str) or len(theirs) != 48:
                    continue
                nonce = secrets.token_hex(24)
                challenge = theirs + nonce
                secret = self.shared(packet["public"], challenge)
                message(ws, self.topic, dict(kind="challenge", public=own, nonce=nonce, reply=theirs,
                                             proof=hmac.digest(secret[:32], b"host", "sha256").hex()))
            elif not self.host and kind == "challenge" and packet.get("reply") == nonce:
                secret = self.shared(packet["public"], nonce + packet["nonce"])
                if not hmac.compare_digest(packet["proof"], hmac.digest(secret[:32], b"host", "sha256").hex()):
                    raise PermissionError()
                message(ws, self.topic, dict(kind="proof", proof=hmac.digest(secret[:32], b"view", "sha256").hex()))
            elif self.host and kind == "proof" and secret:
                if hmac.compare_digest(packet["proof"], hmac.digest(secret[:32], b"view", "sha256").hex()):
                    self.verify()
                    return secret
            elif not self.host and kind == "online" and secret:
                if hmac.compare_digest(packet["proof"], hmac.digest(secret[:32], b"online", "sha256").hex()):
                    self.verify()
                    return secret
        raise TimeoutError()


class Tunnel:
    """Multiplex System Share's watch and transfer sockets, or one display socket.
    All bytes are Noise records. Authenticate the stream order and control messages too.
    """
    def __init__(self, session, ws, secret, address):
        self.session, self.ws, self.auth, self.address = session, ws, secret[:32], address
        self.outgoing = 0
        self.incoming = 0
        self.lock = threading.Lock()
        self.sockets = {}
        self.ended = set()
        self.closed = threading.Event()
        self.last = time.monotonic()

    def send(self, kind, stream=0, data=b""):
        with self.lock:
            self.outgoing += 1
            body = json.dumps([self.session.host, self.outgoing, kind, stream, enc(data)], separators=(",", ":"))
            message(self.ws, self.session.topic, dict(body=body, mac=hmac.digest(self.auth, body.encode(), "sha256").hex()))

    def pipe(self, number, conn):
        if len(self.sockets) >= 8 or number in self.sockets:
            raise ConnectionError()
        self.sockets[number] = conn
        conn.settimeout(12)

        def forward():
            try:
                while not self.closed.is_set():
                    try:
                        block = conn.recv(90000)
                    except socket.timeout:
                        continue
                    if not block:
                        break
                    self.send("data", number, block)
                    time.sleep(.025)
            except OSError:
                pass
            except Exception:
                self.closed.set()
            finally:
                if not self.closed.is_set():
                    try:
                        self.send("end", number)
                        self.finish(number)
                    except Exception:
                        self.closed.set()
        threading.Thread(target=forward, daemon=True).start()

    def finish(self, number):
        # A sync round can finish sending before the last file has arrived.
        # Keep the other direction open until both ends have sent their FIN.
        with self.lock:
            if number in self.ended:
                self.ended.remove(number)
                self.sockets.pop(number).close()
            else:
                self.ended.add(number)

    def accept(self, listener):
        number = 0
        try:
            while not self.closed.is_set():
                conn, _ = listener.accept()
                number += 1
                self.send("open", number)
                self.pipe(number, conn)
        except Exception:
            self.closed.set()

    def handle(self, packet):
        body = packet.get("body")
        if not isinstance(body, str) or not hmac.compare_digest(packet.get("mac", ""), hmac.digest(self.auth, body.encode(), "sha256").hex()):
            return
        sender, seq, kind, number, data = json.loads(body)
        if sender == self.session.host:
            return
        if seq != self.incoming + 1:
            raise ConnectionError()
        self.incoming = seq
        self.last = time.monotonic()
        if kind == "open" and self.session.host:
            self.pipe(number, socket.create_connection(self.address, timeout=5))
        elif kind == "data":
            self.sockets[number].sendall(base64.urlsafe_b64decode(data))
        elif kind == "end":
            try:
                self.sockets[number].shutdown(socket.SHUT_WR)
            except OSError:
                pass
            self.finish(number)
        elif kind == "stop":
            raise ConnectionError()

    def run(self, listener):
        if listener:
            threading.Thread(target=self.accept, args=(listener,), daemon=True).start()
        else:
            message(self.ws, self.session.topic, dict(kind="online", proof=hmac.digest(self.auth, b"online", "sha256").hex()))
        next_check = next_ping = next_local = 0
        try:
            while not self.closed.is_set():
                now = time.monotonic()
                if now - self.last > 20:
                    raise ConnectionError()
                if now >= next_local:
                    self.session.verify(now >= next_check)
                    if now >= next_check:
                        next_check = now + 8
                    next_local = now + 1
                if now >= next_ping:
                    publish(self.ws, "phoenix", "heartbeat", {}, "2")
                    self.send("ping")
                    next_ping = now + 5
                self.handle(receive(self.ws, self.session.topic))
        finally:
            self.closed.set()
            for conn in list(self.sockets.values()):
                conn.close()
            if listener:
                listener.close()


def project_token(project):
    scope = [project[k] for k in ("workspace_id", "id", "path")]
    return hashlib.sha256(json.dumps(scope).encode()).hexdigest()


def permitted(limit, requested):
    levels=("read","ask","auto","full")
    return limit in levels and requested in levels and levels.index(requested)<=levels.index(limit)


class RemoteTask:
    """Only the host chooses the project, provider, chat and turn. Never export the catalog."""
    def __init__(self, workspace, token):
        from bridge import Companion
        data = workspace.action({"action": "projects"})
        project = next((p for p in data["projects"] if p["available"] and not p["personal"]
                        and project_token(p) == token), None)
        if not project:
            raise PermissionError()
        self.api = Companion(workspace, project["id"], (), [project["workspace_id"], project["path"]], automatic=True)
        self.chat, self.request_id = secrets.token_hex(16), secrets.token_hex(16)
        self.running = False

    def directory(self, client):
        with self.api.transaction() as db:
            return [dict(key=r[0],name=r[1],pet=json.loads(r[2]),provider=r[3]) for r in db.execute("""
                SELECT h.retry,p.name,i.pet,p.provider FROM hosted_agents h JOIN profiles p ON h.profile=p.id
                JOIN agent_imports i ON i.profile=p.id JOIN chats c ON c.id=h.chat
                WHERE h.project=? AND h.client=? AND p.project_id=h.project AND c.agent_id=p.id
                AND c.archived=0 AND p.id NOT IN (SELECT id FROM trash)
                AND c.id NOT IN (SELECT id FROM trash)""",(self.api.project,client))]

    def bind(self, client, spec):
        # The caller supplies a retry key, never a project, profile or conversation id.
        import uuid
        from agent_workspace import field
        key = uuid.UUID(spec["key"]).hex
        if spec.get("provider","codex") not in ("claude","codex"):
            raise PermissionError()
        ws = self.api.ws
        with self.api.transaction() as db:
            project = self.api.project
            checked = ws.project(db, project, True)
            if checked["workspace_id"] != self.api.scope[0] or ws.folder(db,project,project,True)["path"] != self.api.scope[1]:
                raise PermissionError()
            db.execute("""CREATE TABLE IF NOT EXISTS hosted_agents(
                client TEXT, project TEXT, retry TEXT, profile TEXT, chat TEXT,
                PRIMARY KEY(client,project,retry))""")
            binding = (client,project,key)
            row = db.execute("SELECT profile,chat FROM hosted_agents WHERE client=? AND project=? AND retry=?",binding).fetchone()
            if not row:
                if spec.get("op")!="create":
                    raise PermissionError()
                profile = ws.add_agent(db,project,field(spec,"name",80),dict(
                    provider=spec.get("provider","codex"),instructions=spec.get("instructions","")))
                db.execute("UPDATE profiles SET default_mode='read-only' WHERE id=?",(profile,))
                history=spec.get("history","")
                pet=spec.get("pet",{})
                if not isinstance(history,str) or not isinstance(pet,dict) or len(json.dumps(pet))>500:
                    raise ValueError()
                db.execute("INSERT INTO agent_imports(profile,history,pet) VALUES(?,?,?)",
                           (profile,history,json.dumps(pet)))
                for m in spec.get("memories",[]):
                    if m["inclusion"] not in ("essential","searchable") or not isinstance(m["text"],str):
                        raise ValueError()
                    db.execute("""INSERT INTO agent_memories(id,agent_id,text,inclusion,origin,updated,user_controlled)
                        VALUES(?,?,?,?,'manual',datetime('now'),1)""",(uuid.uuid4().hex,profile,m["text"],m["inclusion"]))
                ws.refresh_agent_context(db,profile)
                self.chat = uuid.uuid4().hex
                ws.dispatch(db,"new-chat",dict(project=project,folder=project,agent=profile,request=self.chat),True)
                db.execute("INSERT INTO hosted_agents VALUES(?,?,?,?,?)",(*binding,profile,self.chat))
            else:
                profile,self.chat=row
            agent=db.execute("""SELECT p.id,p.name,p.provider FROM profiles p JOIN chats c ON c.agent_id=p.id
                WHERE p.id=? AND p.project_id=? AND c.id=? AND c.folder_id=? AND c.project_id=p.project_id
                AND p.provider IN ('codex','claude') AND p.execution_only=0 AND c.archived=0
                AND p.id NOT IN (SELECT id FROM trash) AND c.id NOT IN (SELECT id FROM trash)
                AND NOT EXISTS(SELECT 1 FROM turns WHERE chat_id=c.id AND private=1)""",
                (profile,project,self.chat,project)).fetchone()
            if not agent:
                raise PermissionError()
            self.provider=spec.get("provider",agent["provider"])
            self.bound = profile
            return agent["name"]

    def history(self):
        page=self.api.request(dict(action="chat",chat=self.chat))
        history=[]
        remaining=12000
        for t in reversed(page["turns"]):
            if not t["mobile"]:
                continue
            text=(t["prompt"]+"\n\n"+(t.get("result") or t["state"]))[:remaining]
            history.append(text)
            remaining-=len(text)
            if not remaining:
                break
        return "\n\n".join(reversed(history))

    def start(self, prompt, *, access="read", ceiling="read", confirmed=False):
        if not isinstance(prompt, str) or not prompt.strip() or len(prompt) > 8000:
            raise ValueError()
        if not permitted(ceiling,access) or access=="full" and confirmed is not True:
            raise PermissionError()
        provider=getattr(self,"provider","codex")
        agent=next((a for a in self.api.request({"action":"catalog"})["agents"]
                    if a["id"]==self.bound),None) if hasattr(self,"bound") else next(
                    (a for a in self.api.request({"action":"catalog"})["agents"] if a["provider"]=="codex"),None)
        if access!="read":
            if not agent or not hasattr(self,"bound"):
                raise PermissionError()
            ws=self.api.ws
            self.api.permissions.add("write")
            with self.api.transaction() as db:
                ws.configure_runner(db)
                chat=db.execute("""SELECT * FROM chats WHERE id=? AND project_id=? AND agent_id=?
                    AND folder_id=? AND archived=0 AND id NOT IN (SELECT id FROM trash)""",
                    (self.chat,self.api.project,self.bound,self.api.project)).fetchone()
                if not chat or ws.folder(db,self.api.project,self.api.project,True)["path"]!=self.api.scope[1]:
                    raise PermissionError()
                ws._start_turn(db,chat,dict(request=self.request_id,prompt=prompt,mode="write",
                    profile=self.bound if agent["provider"]==provider else provider),True,hosted_review=access)
                self.job=db.execute("SELECT task_id FROM turns WHERE id=?",(self.request_id,)).fetchone()[0]
            self.running=True
            return
        if not agent:
            raise PermissionError()
        self.running = True
        self.api.request(dict(action="task", agent=agent["id"], chat=self.chat, request=self.request_id,
                              prompt=prompt, provider=provider, edit=False))

    def approval(self):
        from agent_interactions import cards
        if not hasattr(self,"job"):
            return None
        for card in cards(self.api.ws.jobs.task_folder(self.job)):
            if card["state"]=="pending" and card.get("kind")=="approval":
                question,=card["questions"]
                return card["id"],question["question"],question["options"][0]

    def poll(self):
        result = self.api.request(dict(action="chat", chat=self.chat))
        turn = next(t for t in result["turns"] if t["id"] == self.request_id and t["mode"] == ("write" if hasattr(self,"job") else "read-only"))
        if turn["state"] in ("succeeded", "failed", "stopped", "cancelled", "canceled", "interrupted"):
            self.running = False
        return turn

    def stop(self):
        if self.running:
            self.api.request(dict(action="stop", chat=self.chat, request=self.request_id))
            self.running = False


def agent_channel(session, ws, secret, config, commands, output):
    from cryptography.hazmat.primitives.ciphers.aead import AESGCM
    from bridge import AgentWorkspace
    cipher = AESGCM(secret[32:])
    outgoing = incoming = 0
    host = session.host
    task = None
    waiting = None
    fragments = []
    upload = ""
    sent = 0

    def send(event):
        nonlocal outgoing
        outgoing += 1
        nonce = bytes([host]) + outgoing.to_bytes(11, "big")
        body = cipher.encrypt(nonce, json.dumps(event, ensure_ascii=False).encode(), session.topic.encode())
        message(ws, session.topic, dict(seq=outgoing, sender=host, data=enc(body)))

    try:
        if host:
            output(dict(tipo="connected"))
            if commands.get(timeout=10) != "visible":
                return
            message(ws, session.topic, dict(kind="online", proof=hmac.digest(secret[:32], b"online", "sha256").hex()))
        else:
            if "hosted" in config:
                upload=json.dumps(config["hosted"],ensure_ascii=False)
                if len(upload)>32_000_000:
                    raise ValueError()
                sent=12000
                send({"piece":upload[:sent],"last":sent>=len(upload)})
            else:
                send({"prompt": config["prompt"]})
        last = start = time.monotonic()
        check = ping = poll = 0
        while True:
            now = time.monotonic()
            if now-last>20 or now-start>1200:
                return
            if not commands.empty():
                answer=commands.get_nowait()
                if not host or not waiting or answer not in ("yes:"+waiting[0],"no:"+waiting[0]):
                    return
                session.verify()
                approved=answer.startswith("yes:")
                if waiting[0]=="full":
                    if not approved:
                        send(dict(state="Recusado",done=True))
                        return
                    task.start(spec["prompt"],access="full",ceiling=session.agent_access,confirmed=True)
                    send(dict(state="Em execução"))
                else:
                    task.api.ws.answer_task(task.job,dict(interaction=waiting[0],cancelled=not approved,
                        answers={"choice":waiting[1]} if approved else {}))
                waiting=None
            if now >= check:
                session.verify()
                check = now + 6
            if now >= ping:
                publish(ws, "phoenix", "heartbeat", {}, "2")
                send({"ping": True})
                ping = now + 4
            packet = receive(ws, session.topic)
            if packet.get("sender") is (not host) and packet.get("seq") == incoming + 1:
                incoming += 1
                nonce = bytes([not host]) + incoming.to_bytes(11, "big")
                event = json.loads(cipher.decrypt(nonce, base64.urlsafe_b64decode(packet["data"]), session.topic.encode()))
                last = time.monotonic()
                if event.get("stop"):
                    return
                if not host and event.get("next") and sent<len(upload):
                    send({"piece":upload[sent:sent+12000],"last":sent+12000>=len(upload)})
                    sent+=12000
                    continue
                if host and "piece" in event and task is None:
                    session.using_hosted=True
                    session.verify(False)
                    if not isinstance(event["piece"],str) or len(event["piece"])>12000 or len(fragments)>2666:
                        raise ValueError()
                    fragments.append(event["piece"])
                    if not event.get("last"):
                        send({"next":True})
                        continue
                    event={"hosted":json.loads("".join(fragments))}
                    fragments.clear()
                if host and "hosted" in event and task is None:
                    session.using_hosted=True
                    try:
                        session.verify()
                        spec=event["hosted"]
                        task=RemoteTask(AgentWorkspace(Path(os.environ["OPUS_MOBILE_POLICY"])), session.project_token)
                        client=json.dumps([session.owner,session.here,session.project_token])
                        if spec["op"]=="list":
                            send(dict(state="Pronto",done=True,agents=task.directory(client)))
                            return
                        name=task.bind(client,spec)
                        if spec["op"]=="archive":
                            with task.api.transaction() as db:
                                history=db.execute("SELECT history FROM agent_imports WHERE profile=?",(task.bound,)).fetchone()[0]
                            for start_at in range(0,len(history),12000):
                                if start_at%120000==0:
                                    session.verify()
                                send(dict(part=history[start_at:start_at+12000]))
                                time.sleep(.06)
                            send(dict(state="Pronto",done=True))
                            return
                        if spec["op"] in ("create","history"):
                            text=task.history() if spec["op"]=="history" else ""
                            send(dict(state="Pronto",done=True,name=name,text=text))
                            return
                        if spec["op"] not in ("send","run"):
                            raise PermissionError()
                        level=spec.get("access","read") if spec["op"]=="run" else "read"
                        session.requested=level
                        if not permitted(getattr(session,"agent_access","read"),level):
                            send(dict(state="Indisponível",done=True,text="Este modo excede o limite em Dispositivos no PC de destino."))
                            return
                        output(dict(tipo="host-mode",access=level,provider=task.provider))
                        if level=="full":
                            waiting=("full","")
                            output(dict(tipo="host-approval",id="full",detail=spec["prompt"],provider=task.provider))
                            send(dict(state="Aguardando aprovação no destino"))
                            continue
                        task.start(spec["prompt"],access=level,ceiling=getattr(session,"agent_access","read"))
                        send({"state":"Em execução"})
                        output(dict(tipo="task",state="Em execução"))
                    except Exception:
                        send(dict(state="Indisponível",done=True,text="Confira o agente e a permissão de criação no PC de destino."))
                        return
                elif host and "prompt" in event and task is None:
                    session.verify()
                    task = RemoteTask(AgentWorkspace(Path(os.environ["OPUS_MOBILE_POLICY"])), session.project_token)
                    task.start(event["prompt"])
                    send({"state": "Em execução"})
                    output(dict(tipo="task", state="Em execução"))
                elif not host and "part" in event and config.get("hosted",{}).get("op")=="archive":
                    if len(fragments)>2666 or len(event["part"])>12000:
                        raise ValueError()
                    fragments.append(event["part"])
                elif not host and "state" in event:
                    output(dict(tipo="task", state=event["state"], name=event.get("name",""), agents=event.get("agents",[]), text="".join(fragments) if fragments else event.get("text", ""), done=event.get("done", False)))
                    if event.get("done"):
                        return
            if host and task and task.running and now >= poll:
                if not waiting and (card:=task.approval()):
                    waiting=(card[0],card[2])
                    output(dict(tipo="host-approval",id=card[0],detail=card[1],provider=task.provider))
                    send(dict(state="Aguardando aprovação no destino"))
                turn = task.poll()
                poll = now + 1
                if not task.running:
                    session.verify()
                    state = "Concluída" if turn["state"] == "succeeded" else "Interrompida"
                    text = (turn.get("result") or "") if turn["state"] == "succeeded" else ""
                    send(dict(state=state, text=text[:16000] + ("… (continua no PC de origem)" if len(text)>16000 else ""), done=True))
                    output(dict(tipo="task", state=state))
                    return
    finally:
        if task:
            task.stop()
        try:
            send({"stop": True})
        except Exception:
            pass


def run(account, config, helper, commands, output):
    session = Session(account, config)
    with join(account.service(), session.topic) as ws:
        secret = session.pair(ws)
        if session.mode == "agent":
            return agent_channel(session, ws, secret, config, commands, output)
        with socket.socket() as local:
            local.bind(("127.0.0.1", 0))
            address = local.getsockname()
            if session.host:
                local.close()
            else:
                local.listen(5)
            tunnel = Tunnel(session, ws, secret, address)
            child = subprocess.Popen([helper], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True,
                                     encoding="utf-8", creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            try:
                def write(line):
                    child.stdin.write(line + "\n")
                    child.stdin.flush()

                write(json.dumps(dict(host=session.host, mode=session.mode, key=secret[32:].hex(),
                                      interactive=session.mode == "screen" and (not session.host or bool(session.features) or bool(session.drop_root)),
                                      address="%s:%d" % address, folder=session.folder)))
                if session.host:
                    first = json.loads(child.stdout.readline())
                    if first["tipo"] not in ("estado", "listening"):
                        raise ConnectionError()
                    output(dict(tipo="connected", name=session.row["name"]))

                def from_helper():
                    try:
                        for line in child.stdout:
                            if line.startswith("frame "):
                                output(line.strip())
                                continue
                            event = json.loads(line)
                            if event["tipo"] == "approval":
                                event["peer"] = session.row["name"]
                            if event["tipo"] == "estado":
                                event["detalhe"] = session.row["name"]
                            output(event)
                    finally:
                        tunnel.closed.set()

                def to_helper():
                    while True:
                        command = commands.get()
                        if command is None:
                            tunnel.closed.set()
                            return
                        write(command)

                for fn in (from_helper, to_helper):
                    threading.Thread(target=fn, daemon=True).start()
                tunnel.run(None if session.host else local)
            finally:
                try:
                    tunnel.send("stop")
                except Exception:
                    pass
                child.stdin.close()
                child.wait(timeout=4)
                child.stdout.close()


def main():
    config = json.loads(sys.stdin.readline())
    commands = queue.Queue()

    def read():
        for line in sys.stdin:
            commands.put(line.strip())
        # Give the peer a chance to clear its last frame immediately. An idle
        # listener blocked in a join must not outlive the window either.
        commands.put(None)
        time.sleep(12 if config["mode"] == "agent" else 1)
        os._exit(0)

    def output(event):
        print(event if isinstance(event, str) else json.dumps(event), flush=True)

    threading.Thread(target=read, daemon=True).start()
    account = OpusAccount(Path(os.environ["OPUS_MOBILE_POLICY"]).parent / "opus-account")
    try:
        run(account, config, sys.argv[1], commands, output)
    except PermissionError:
        output(dict(tipo="error", detail="Acesso revogado ou computador desvinculado. Atualize a conta."))
    except Exception:
        output(dict(tipo="error", detail="Confira a conexão, o Alvis aberto e as permissões no outro computador."))


if __name__ == "__main__":
    main()
