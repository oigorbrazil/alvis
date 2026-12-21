"""Session-scoped companion for the Android app. Never expose editor_server."""
from contextlib import contextmanager
import datetime as dt
import hashlib
import hmac
import ipaddress
import json
import os
from pathlib import Path
import secrets
import socket
import ssl
import sys
import tempfile
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = Path(__file__).resolve().parents[1]
for scripts in (Path(os.getenv("OPUS_MOBILE_SCRIPTS") or ROOT / "skills/coding/scripts"),
                Path(os.getenv("LOCALAPPDATA", "")) / "Programs/Alvis/coding/scripts",
                Path(os.getenv("LOCALAPPDATA", "")) / "Programs/Coding Opus/coding/scripts",
                Path.home() / ".agents/skills/coding/scripts"):
    if (scripts / "agent_workspace.py").is_file():
        sys.path.insert(0, str(scripts))
        break
from agent_workspace import AgentWorkspace, RemoteError, field, now
from connector_catalog import SERVICES
from agent_interactions import cards
from agent_connectors import ALWAYS
import project_tools


def public(row, names):
    return {key: row.get(key) for key in names.split()}


class Companion:
    """A PC operator selects one project and its main folder for this session."""
    def __init__(self, workspace, project, permissions=(), scope=None, *, automatic=False):
        self.automatic = automatic
        self.permissions = set(permissions)
        self.scope = scope
        self.ws = workspace
        self.project = project

    @contextmanager
    def transaction(self):
        # Automatic sessions share one database. Scope the remote flags to the
        # caller's transaction so a different phone never inherits a write grant.
        with self.ws.db() as db:
            db.execute("BEGIN IMMEDIATE")
            saved = []
            if self.automatic:
                for table in ("projects", "folders"):
                    row = db.execute(f"SELECT remote,remote_write FROM {table} WHERE id=?", (self.project,)).fetchone()
                    if not row:
                        raise RemoteError("Projeto indisponível.")
                    saved.append((table, tuple(row)))
                    db.execute(f"UPDATE {table} SET remote=1,remote_write=? WHERE id=?",
                               (int("write" in self.permissions), self.project))
            yield db
            for table, previous in saved:
                db.execute(f"UPDATE {table} SET remote=?,remote_write=? WHERE id=?", (*previous, self.project))

    def request(self, data):
        action = data.get("action")
        manage = "manage" in self.permissions
        if action not in ("catalog", "new", "chat", "send", "stop", "task", "answer", "context",
                          "task-status", "rename-chat", "pin-chat", "agent-save", "agent-settings",
                          "files", "review", "notes", "notebook", "routines"):
            raise RemoteError("Ação indisponível no celular.")
        if not manage and action in ("rename-chat", "pin-chat", "agent-save", "agent-settings",
                                     "files", "review", "routines", "task-status"):
            raise RemoteError("Ação indisponível no celular.")
        with self.transaction() as db:
            self.ws.configure_runner(db)
            project = self.ws.project(db, self.project, True)
            folder = self.ws.folder(db, self.project, self.project, True)
            if project["personal"] or not project["remote"] or not folder["remote"]:
                raise RemoteError("O compartilhamento terminou.")

            self.ws.jobs.project_path(self.project)
            if self.scope and [project["workspace_id"], folder["path"]] != self.scope:
                raise RemoteError("O projeto mudou. Confira o acesso no PC.")
            write = bool("write" in self.permissions and folder["remote_write"])
            if action == "notebook":
                if not self.permissions.intersection({"notes", "notebook"}):
                    raise RemoteError("Libere Anotações no PC.")
                from notebook_store import notebook
                return notebook(self.ws.jobs.policy_path, data)
            if action == "notes":
                if "notes" not in self.permissions:
                    raise RemoteError("Libere o Second Brain no PC.")
                return project_tools.notes(self.ws.jobs.policy_path, data)
            if action == "files":
                return project_tools.files(folder["path"], data)

            def run(command, **args):
                return self.ws.dispatch(db, command, {"project": self.project, **args}, True)

            info = run("project")
            agents = [public(a, "id name provider model") for a in info["profiles"]
                      if not a["execution_only"] and not a["voice"]]
            by_id = {a["id"]: a for a in agents}
            ais = {a["provider"]: a for a in info["ais"] if a["provider"] in ("claude", "codex")}
            def model_for(provider):
                model = field(data, "model", 120, optional=True)
                if provider not in ("claude", "codex") or (model and model not in {
                        m["id"] for m in ais.get(provider, {}).get("models", [])}):
                    raise RemoteError("Escolha um modelo disponível no computador.")
                return model
            if action == "review":
                return run("review", folder=self.project)
            if action == "routines":
                return project_tools.routines(self.ws, project, by_id, data)
            if action in ("agent-settings", "agent-save"):
                owner = field(data, "agent", 40, optional=action == "agent-save")
                if owner and owner not in by_id:
                    raise RemoteError("Agente indisponível.")
                if action == "agent-settings":
                    profile = db.execute("SELECT * FROM profiles WHERE id=?", (owner,)).fetchone()
                    return public(dict(profile), "id name provider model instructions revision")
                provider = by_id[owner]["provider"] if owner else field(data, "provider", 20)
                args = dict(name=field(data, "name", 80), provider=provider,
                            instructions=field(data, "instructions", 7000, optional=True),
                            model=model_for(provider))
                if owner:
                    run("edit-agent", agent=owner, revision=data.get("revision"), **args)
                else:
                    owner = run("add-profile", **args)["id"]
                return {"id": owner}
            # A private request can also be present in a later summary or response.
            hidden = {r[0] for r in db.execute("""SELECT DISTINCT c.id FROM chats c
                JOIN turns t ON t.chat_id=c.id WHERE c.project_id=? AND t.private=1""", (self.project,))}
            tasks = {r[0] for r in db.execute("SELECT chat_id FROM agent_tasks")}
            chats = {c["id"]: dict(public(c, "id title agent_id updated state pinned"), task=c["id"] in tasks)
                     for c in info["chats"] if not c["archived"] and c["agent_id"] in by_id
                     and c["folder_id"] == self.project and c["id"] not in hidden}
            if action == "context":
                owner = field(data, "agent", 40)
                if owner not in by_id or not manage:
                    raise RemoteError("Libere a gestão de projetos no PC.")
                # A shared summary can mention an archived, private or secondary-folder chat.
                if any(r["id"] not in chats for r in db.execute(
                        "SELECT id FROM chats WHERE agent_id=?", (owner,))):
                    raise RemoteError("O contexto inclui conversas fora do acesso deste celular.")
                return run("agent-context", agent=owner)
            if action == "catalog":
                with self.ws.jobs.db() as jobs:
                    for row in db.execute("""SELECT t.chat_id,t.task_id FROM turns t JOIN chats c ON c.id=t.chat_id
                            WHERE c.project_id=? AND t.rowid=(SELECT MAX(rowid) FROM turns WHERE chat_id=c.id)""",
                            (self.project,)):
                        entry = chats.get(row["chat_id"])
                        if entry and entry["state"] != "completed":
                            task = jobs.execute("SELECT state FROM tasks WHERE id=?", (row["task_id"],)).fetchone()
                            if task:
                                entry["state"] = task[0]
                                if task[0] in ("running", "starting") and any(
                                        card["state"] == "pending" for card in cards(self.ws.jobs.task_folder(row["task_id"]))):
                                    entry["state"] = "needs_input"
                connected = set()
                for service, allowed in db.execute("SELECT service,agents FROM connectors WHERE state='connected'"):
                    permitted = json.loads(allowed)
                    if not permitted or by_id.keys() & set(permitted):
                        connected.add(service)
                profile = db.execute("SELECT name FROM workspaces WHERE id=?", (project["workspace_id"],)).fetchone()
                return {"computer": socket.gethostname(), "project": project["name"], "profile": profile[0],
                        "folder": folder["label"], "agents": agents, "chats": list(chats.values()),
                        "projectId": self.project, "manage": manage, "write": write,
                        "notes": "notes" in self.permissions, "notebook": bool(self.permissions & {"notes","notebook"}), "ais": list(ais.values()),
                        "connected": sorted(connected.intersection(SERVICES))}
            if action in ("new", "task"):
                agent = field(data, "agent", 40)
                if agent not in by_id:
                    raise RemoteError("Agente indisponível.")
                chat = field(data, "chat", 40)
                if db.execute("SELECT 1 FROM chats WHERE id=?", (chat,)).fetchone() and chat not in chats:
                    raise RemoteError("Conversa indisponível.")
                run("new-chat", request=chat, agent=agent, folder=self.project)
                if action == "new":
                    return {"id": chat}
                db.execute("INSERT OR IGNORE INTO agent_tasks(chat_id,created) VALUES(?,?)", (chat, now()))
            else:
                chat = field(data, "chat", 40)
                if chat not in chats:
                    raise RemoteError("Conversa indisponível neste aparelho.")
                agent = chats[chat]["agent_id"]

            def guided():
                """The work this phone may join: its own request, or any with management, never an edit without that right."""
                turn = self.ws.guided_turn(db, chat)
                return turn if turn and (turn["mobile"] or manage) and (write or turn["mode"] == "read-only") else None
            if action == "task-status":
                if not chats[chat]["task"] or type(data.get("closed")) is not bool:
                    raise RemoteError("Tarefa inválida.")
                return run("task-status", chat=chat, closed=data["closed"])
            if action == "rename-chat":
                return run(action, chat=chat, title=field(data, "title", 80))
            if action == "pin-chat":
                return run(action, chat=chat, pinned=data.get("pinned") is True)
            if action in ("send", "task"):
                provider = field(data, "provider", 20, optional=True) or by_id[agent]["provider"]
                model = model_for(provider)
                if data.get("edit") is True and not write:
                    raise RemoteError("Este celular não tem acesso de edição ao projeto.")
                profile = agent if provider == by_id[agent]["provider"] else provider
                joined = guided() if action == "send" and data.get("steer") is True else None
                if joined and not data.get("provider"):  # the same AI that is working, unless another was chosen
                    profile, model = joined["profile_id"], joined["model"] or ""
                page = run("send", chat=chat, profile=profile, steer=joined is not None,
                           request=field(data, "request", 40), prompt=field(data, "prompt", 24000),
                           model=model, mode="write" if data.get("edit") is True else "read-only")
            elif action in ("stop", "answer"):
                request = field(data, "request", 40)
                turn = db.execute("SELECT mobile,mode FROM turns WHERE id=? AND chat_id=?", (request, chat)).fetchone()
                if not turn or not turn["mobile"] and not manage:
                    raise RemoteError("Gerencie este pedido no computador.")
                if action == "answer":
                    answers = data.get("answers", {})
                    if not isinstance(answers, dict) or ALWAYS in answers.values():
                        raise RemoteError("A permissão permanente só pode ser dada no PC.")
                    if not manage or turn["mode"] == "write" and not write:
                        raise RemoteError("Confira a autorização no computador.")
                    page = run("answer", chat=chat, request=request, interaction=field(data, "interaction", 40),
                               answers=answers, cancelled=data.get("cancelled") is True)
                else:
                    page = run("stop", chat=chat, request=request)
            else:
                page = run("chat", chat=chat, before=field(data, "before", 40, optional=True), seen=True)
            mobile = {r[0] for r in db.execute("SELECT id FROM turns WHERE chat_id=? AND mobile=1", (chat,))}
            if db.execute("SELECT 1 FROM turns WHERE chat_id=? AND private=1", (chat,)).fetchone():
                return {"id": chat, "older": False, "turns": [], "queued": 0, "steering": [], "guides": False}
            return {"id": chat, "older": page["hasOlder"],
                    "checkpoint": page["checkpoint"],
                    "turns": [dict(public(t, "id prompt state result partial created provider model mode"),
                                   mobile=t["id"] in mobile,
                                   steers=[item["steer"] for item in t.get("flow") or [] if "steer" in item],
                                   questions=[dict(public(card, "id kind"),
                                                   questions=[dict(q, options=[v for v in q["options"] if v != ALWAYS])
                                                              for q in card["questions"]])
                                              for card in (t.get("questions") or []) if card["state"] == "pending"
                                              and manage and (write or t["mode"] == "read-only")])
                              for t in page["turns"]],
                    "queued": len([item for item in page["queue"]["items"] if item["chat_id"] == chat and item["state"] == "queued"]),
                    "steering": [item["prompt"] for item in page["queue"]["items"] if item["chat_id"] == chat and item["state"] == "steering"],
                    "guides": guided() is not None}


def certificate(ip):
    from cryptography import x509
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.asymmetric import ec
    key = ec.generate_private_key(ec.SECP256R1())
    name = x509.Name([x509.NameAttribute(x509.NameOID.COMMON_NAME, "Alvis")])
    start = dt.datetime.now(dt.timezone.utc)
    cert = (x509.CertificateBuilder().subject_name(name).issuer_name(name).public_key(key.public_key())
            .serial_number(x509.random_serial_number()).not_valid_before(start - dt.timedelta(minutes=10))
            .not_valid_after(start + dt.timedelta(hours=9))
            .add_extension(x509.SubjectAlternativeName([x509.IPAddress(ipaddress.ip_address(ip))]), False)
            .sign(key, hashes.SHA256()))
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.minimum_version = ssl.TLSVersion.TLSv1_2
    with tempfile.TemporaryDirectory() as temp:
        pem = Path(temp) / "tls.pem"
        pem.write_bytes(cert.public_bytes(serialization.Encoding.PEM) + key.private_bytes(
            serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
        ctx.load_cert_chain(pem)
    return ctx, cert.fingerprint(hashes.SHA256()).hex()


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, status, payload):
        raw = json.dumps(payload, ensure_ascii=False).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(raw)

    def do_POST(self):
        session = self.server
        if self.path != "/opus" or self.headers.get("Origin") or self.headers.get_content_type() != "application/json":
            return self.reply(400, {})
        try:
            size = int(self.headers.get("Content-Length", "-1"))
            if not 0 < size <= 120000:
                return self.reply(413, {})
            raw = self.rfile.read(size)
            data = json.loads(raw)
            if not isinstance(data, dict):
                return self.reply(400, {})
            auth = self.headers.get("Authorization", "")
            with session.lock:
                if time.monotonic() >= session.expires or not session.active:
                    return self.reply(410, {})
                if session.invite and hmac.compare_digest(auth, "Bearer " + session.invite) and data.get("action") == "pair":
                    session.invite = ""
                    session.token = secrets.token_urlsafe(32)
                    session.expires = time.monotonic() + 8 * 3600
                    response = {"token": session.token}
                elif session.token and hmac.compare_digest(auth, "Bearer " + session.token):
                    if data.get("action") == "disconnect":
                        session.active = False
                        response = {}
                    else:
                        response = session.api.request(data)
                else:
                    return self.reply(401, {})
            self.reply(200, response)
        except RemoteError as error:
            self.reply(409, {"error": str(error)[:250]})
        except (ValueError, TypeError, RecursionError):
            self.reply(400, {})
        except Exception:
            self.reply(500, {"error": "Confira a execução no computador."})


class Server(ThreadingHTTPServer):
    allow_reuse_address = False

    def __init__(self, ip, api):
        self.ctx, pin = certificate(ip)
        self.api = api
        self.invite = secrets.token_urlsafe(32)
        self.token = ""
        self.active = True
        self.expires = time.monotonic() + 300
        self.lock = threading.Lock()
        super().__init__((ip, 0), Handler)
        self.code = f"https://{ip}:{self.server_port}/opus#{pin}.{self.invite}"

    def finish_request(self, request, client_address):
        request.settimeout(12)
        try:
            with self.ctx.wrap_socket(request, server_side=True) as conn:
                super().finish_request(conn, client_address)
        except OSError:
            pass

    def start(self):
        threading.Thread(target=self.serve_forever, daemon=True).start()

    def end(self):
        self.active = False
        self.shutdown()
        self.server_close()
