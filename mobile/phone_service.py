"""Native app's private pipe. EOF (including a desktop crash) ends sharing."""
import json
import secrets
import threading
import time
import os
from pathlib import Path
import sys

if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parent))  # embedded Python ignores PYTHONPATH

from bridge import AgentWorkspace, Companion, RemoteError
from internet import Internet, phones, MARK, ec, linked
from opus_account import OpusAccount
from orchestrate import default_policy_path

GRANT = "celular"


class ProjectAccess:
    """The PC owns the list. A request selects a project, never a path or a permission."""
    def __init__(self, workspace, entries, permissions):
        self.entries = [{"id": e["project"], "label": e["label"]} for e in entries]
        self.targets = {e["project"]: Companion(workspace, e["project"], permissions, e["scope"])
                        for e in entries}

    def request(self, data):
        key = data.get("project") or self.entries[0]["id"]
        if not isinstance(key, str) or key not in self.targets:
            raise RemoteError("Projeto não autorizado neste celular.")
        answer = self.targets[key].request(data)
        if data.get("action") == "catalog":
            answer["projects"] = self.entries
        return answer


class PhoneAccess:
    def __init__(self, account, workspace):
        self.account, self.workspace = account, workspace
        self.session = self.grant = None
        self.restore = []
        self.devices, self.projects = {}, {}
        self.identity = None
        self.notice = ""

    def who(self):
        kept = self.account.session()
        if not kept:
            raise PermissionError()
        return [kept["user"]["id"], kept["device"]]

    def choices(self):
        self.identity = self.who()
        if getattr(self, "pc_mode", False):
            self.rows = linked(self.account, *self.identity)
            self.devices = {k: r for k, r in self.rows.items() if r["system"].startswith("Android" + MARK)}
        else:
            self.devices = {row["id"]: row for row in phones(self.account, *self.identity)}
        data = self.workspace.action({"action": "projects"})
        if not data.get("ok"):
            raise ValueError()
        profiles = {w["id"]: w["name"] for w in data["workspaces"]}
        self.projects = {p["id"]: dict(p, label=profiles[p["workspace_id"]] + " / " + p["name"])
                         for p in data["projects"] if p["available"] and not p["personal"]
                         and any(b["project_id"] == p["id"] for b in data["bots"])}
        return {"phones": [{"id": p["id"], "label": p["name"] + " · " + p["id"][:8]}
                           for p in self.devices.values()],
                "projects": [{"id": p["id"], "label": p["label"]} for p in self.projects.values()]}

    def scope(self, project):
        with self.workspace.db() as db:
            row = self.workspace.project(db, project, False)
            folder = self.workspace.folder(db, project, project, False)
            if row["personal"] or not row["available"]:
                raise ValueError()
            return [row["workspace_id"], folder["path"]], bool(row["remote"] and folder["remote"])

    def enable(self, grant):
        if self.session or self.who() != grant["identity"] or self.account.service()["url"] != grant["service"]:
            raise PermissionError()
        entries = [grant, *grant.get("extra", [])]
        permissions = grant.get("permissions", [])
        for entry in entries:
            if self.scope(entry["project"])[0] != entry["scope"]:
                raise PermissionError()
        api = ProjectAccess(self.workspace, entries, permissions)
        session = Internet(api, self.account, *grant["identity"], grant["phone"])
        # Keep the previous desktop policy. A plain phone never inherits remote write.
        restore = []
        with self.workspace.db() as db:
            db.execute("BEGIN IMMEDIATE")
            for entry in entries:
                key = entry["project"]
                for table in ("projects", "folders"):
                    row = db.execute(f"SELECT remote, remote_write FROM {table} WHERE id=?", (key,)).fetchone()
                    if row is None:
                        raise PermissionError()
                    previous = tuple(row)
                    active = (1, int(bool(row["remote_write"]) or "write" in permissions))
                    if active != previous:
                        db.execute(f"UPDATE {table} SET remote=?,remote_write=? WHERE id=?", (*active, key))
                        restore.append((table, key, previous, active))
        self.restore = restore
        self.grant, self.session = grant, session
        try:
            session.start()
        except Exception:
            self.stop()
            raise

    def prepare_grant(self, data):
        if self.session or self.who() != self.identity:
            raise PermissionError()
        project, phone = self.projects[data["project"]], self.devices[data["phone"]]
        if not any(p["id"] == phone["id"] and p["system"] == phone["system"]
                   for p in phones(self.account, *self.identity)):
            raise PermissionError()
        extra = [self.projects[key] for key in dict.fromkeys(data.get("extra", []))
                 if key != project["id"]]
        grant = {"permissions": [flag for flag in ("manage", "write", "notes", "notebook") if data.get(flag) is True],
                 "extra": [{"project": p["id"], "label": p["label"], "scope": self.scope(p["id"])[0]}
                           for p in extra],
                 "identity": self.identity, "service": self.account.service()["url"], "project": project["id"], "label": project["label"],
                 "scope": self.scope(project["id"])[0], "phone": phone,
                 "remember": data.get("remember") is True}
        return grant

    def allow(self, data):
        grant = self.prepare_grant(data)
        self.enable(grant)
        try:
            if grant["remember"]:
                self.account.keys.save(GRANT, grant)
            else:
                self.forget()
        except Exception:
            self.stop()
            raise

    def resume(self):
        grant = self.account.keys.read(GRANT)
        if grant and grant.get("remember") is True:
            try:
                self.enable(grant)
            except (PermissionError, KeyError, ValueError, RemoteError):
                self.forget()
                self.notice = "A autorização mudou. Confira o celular e o projeto antes de liberar o acesso."

    def forget(self):
        self.account.keys.remove(GRANT)

    def stop(self, revoke=True):
        session, grant = self.session, self.grant
        self.session = self.grant = None
        self.notice = ""
        if session:
            session.end()
        try:
            if revoke:
                self.forget()
        finally:
            if session and self.restore:
                with self.workspace.db() as db:
                    for table, key, previous, active in self.restore:
                        db.execute(f"UPDATE {table} SET remote=?,remote_write=? WHERE id=? AND remote=? AND remote_write=?",
                                   (*previous, key, *active))
            self.restore = []
            if session and session.is_alive():
                session.join(2)

    def state(self):
        if self.session and self.session.stopped.is_set():
            self.stop()
            self.notice = "Acesso encerrado. Confira a conta e os aparelhos."
        if not self.session:
            return {"active": False, "status": self.notice}
        phone = self.grant["phone"]
        return {"active": True, "status": self.session.status, "remember": self.grant["remember"],
                "phone": phone["name"] + " · " + phone["id"][:8], "permissions": self.grant.get("permissions", []),
                "project": ", ".join(e["label"] for e in [self.grant, *self.grant.get("extra", [])])}

    def handle(self, data):
        action = data["action"]
        if action == "list":
            return {**self.choices(), **self.state()}
        if action == "allow":
            self.allow(data)
        elif action == "resume":
            self.resume()
        elif action == "stop":
            self.stop()
        elif action != "state":
            raise ValueError()
        return self.state()


class PhoneView:
    """One expiring viewer per authenticated phone. Only the desktop pipe can open it."""
    def __init__(self):
        self.lock = threading.Lock()
        self.clear()

    def clear(self):
        self.viewer = self.ticket = self.jpeg = ""
        self.last_read = self.started = self.frame_at = None

    def expire(self, now):
        if self.viewer and (now-self.last_read > 12 or
                            (self.frame_at is None and now-self.started > 120) or
                            (self.frame_at is not None and now-self.frame_at > 12)):
            self.clear()

    def poll(self, viewer, op):
        with self.lock:
            now = time.monotonic()
            self.expire(now)
            if op == "open" and viewer:
                self.clear()
                self.viewer, self.ticket = viewer, secrets.token_urlsafe(24)
                self.started = now
            if not viewer or self.viewer != viewer:
                return {"state":"ended"}
            if op == "stop":
                self.clear()
                return {"state":"ended"}
            self.last_read = now
            reply = {"state":"waiting" if self.frame_at is None else "live"}
            if self.jpeg:
                reply["jpeg"], self.jpeg = self.jpeg, ""
            return reply

    def receive(self, data):
        with self.lock:
            now = time.monotonic()
            self.expire(now)
            op = data.get("op")
            if self.viewer and op == "ready" and self.frame_at is None:
                return {"ticket": self.ticket}
            if not self.viewer or data.get("ticket") != self.ticket:
                raise RemoteError("No PC, abra Dispositivos e clique em Ver tela neste celular.")
            if op == "stop":
                self.clear()
                return {"ok":True}
            if op != "frame":
                raise RemoteError("Transmissão inválida.")
            jpeg = data.get("jpeg", "")
            if jpeg:
                if not isinstance(jpeg, str) or len(jpeg) > 90000 or not jpeg.startswith("/9j/"):
                    raise RemoteError("Quadro inválido.")
                self.jpeg = jpeg
            elif self.frame_at is None:
                raise RemoteError("Sem imagem.")
            self.frame_at = now
            return {"ok":True}


class AccountProjects:
    """Rights live on this computer and are checked again for every request."""
    def __init__(self, host, phone):
        self.host = host
        self.phone = phone
        self.view = PhoneView()

    def request(self, data):
        host = self.host
        kept = host.account.session()
        if (not kept or [kept["user"]["id"], kept["device"]] != host.identity
                or host.devices.get(self.phone["id"], {}).get("system") != self.phone["system"]):
            raise RemoteError("Aparelho desvinculado.")
        if data.get("action") == "phone-screen":
            return self.view.receive(data)
        permissions, scopes = host.account.phone_rights(kept, self.phone)
        entries = []
        for entry in host.entries:
            project = entry["project"]
            allowed = permissions if scopes is None or scopes.get(project) == entry["scope"] else []
            entries.append((entry, allowed))
        if not entries:
            raise RemoteError("Adicione um projeto com agentes no computador.")
        selected = data.get("project") or entries[0][0]["project"]
        for entry, allowed in entries:
            if selected == entry["project"]:
                result = Companion(host.workspace, selected, allowed, entry["scope"], automatic=True).request(data)
                if data.get("action") == "catalog":
                    result["projects"] = [dict(id=e["project"], label=e["label"]) for e, _ in entries]
                return result
        raise RemoteError("Projeto indisponível.")


class AccountChannel(Internet):
    # All channels use the same host key but derive different topics and AES
    # keys. Only the coordinator publishes the host's availability.
    def announce(self, clear=False):
        pass


class AutomaticAccess(PhoneAccess):
    def __init__(self, account, workspace):
        super().__init__(account, workspace)
        self.entries, self.sessions = [], {}
        self.key = ec.generate_private_key(ec.SECP256R1())
        self.advertised = None
        self.pc_mode = False
        self.prefix = ""

    def sync_all(self):
        from pc_relay import identity, devices
        self.pc_mode = True
        if not self.account.session():
            self.shutdown()
            return {"active": False, "unlinked": True}
        self.prefix = identity(self.account)[1]
        reply = self.sync()
        if not reply.get("unlinked"):
            from pc_relay import project_token
            try:
                directory = self.account.pc_directory(self.account.session())
            except (RemoteError, OSError):
                directory = {}
                reply["directoryError"] = "Equipes indisponíveis. Atualize os computadores."
            reply["shared"] = directory.get("shared", [])
            reply["projects"] = [dict(token=project_token(p), label=p["label"]) for p in self.projects.values()]
            reply["computers"] = devices(self.account, self.rows, self.prefix, self.advertised, directory)
            reply["phones"] = [dict(id=k, name=s.phone["name"], ready=s.verified.is_set() and not s.stopped.is_set())
                               for k, s in self.sessions.items()]
        return reply

    def screen(self, request):
        session = self.sessions.get(request["phone"])
        if (not session or session.stopped.is_set() or not session.verified.is_set()
                or self.identity != self.who() or request["owner"] != self.identity[0]):
            return {"state":"ended"}
        return session.api.view.poll(request["viewer"], request["op"])

    def shutdown(self):
        self.devices = {}
        for session in self.sessions.values():
            session.end()
        self.sessions.clear()
        if self.advertised:
            try:
                Internet.announce(self.advertised, clear=True)
            except Exception:
                pass
            self.advertised = None

    def sync(self):
        try:
            identity = self.who()
            if self.identity and self.identity != identity:
                self.shutdown()
            self.choices()
        except PermissionError:
            self.shutdown()
            return {"active": False, "unlinked": True}
        self.entries = [dict(project=p["id"], label=p["label"], scope=[p["workspace_id"], p["path"]])
                        for p in self.projects.values()]
        for key, session in list(self.sessions.items()):
            if session.stopped.is_set() or self.devices.get(key, {}).get("system") != session.phone["system"]:
                session.end()
                del self.sessions[key]
        for key, phone in self.devices.items():
            if key not in self.sessions:
                try:
                    session = AccountChannel(AccountProjects(self, phone), self.account, *self.identity, phone, self.key)
                except (ValueError, IndexError, TypeError):
                    continue
                session.start()
                self.sessions[key] = session
        if not self.sessions:
            self.shutdown()
            return {"active": False}
        # Old Android versions recognize the suffix for a single device.
        legacy = (self.account.keys.read(GRANT) or {}).get("phone", {}).get("id")
        first = self.sessions.get(legacy) or next(iter(self.sessions.values()))
        if self.prefix:
            first.system = self.prefix
        first.advert = (self.prefix or first.system[:14]) + "|auto" + MARK + first.channel.public + "|" + first.phone["id"][:8]
        if any(s.verified.is_set() and not s.stopped.is_set() for s in self.sessions.values()):
            Internet.announce(first)
            self.advertised = first
        return {"active": True, "count": len(self.sessions)}


def main():
    policy = Path(os.getenv("OPUS_MOBILE_POLICY") or default_policy_path())
    control = PhoneAccess(OpusAccount(policy.parent / "opus-account"), AgentWorkspace(policy))
    automatic = AutomaticAccess(control.account, control.workspace)
    try:
        for line in sys.stdin:
            try:
                request = json.loads(line)
                if request["action"] == "computers":
                    reply = automatic.sync_all()
                elif request["action"] == "watch-phone":
                    reply = automatic.screen(request)
                else:
                    reply = automatic.sync() if request["action"] == "auto" else control.handle(request)
            except PermissionError:
                reply = {"error": "A conta ou o aparelho mudou. Atualize os aparelhos."}
            except Exception:
                reply = {"error": "Confira a internet, a conta e a pasta do projeto. Atualize os aparelhos."}
            print(json.dumps(reply), flush=True)
    finally:
        automatic.shutdown()
        control.stop(revoke=False)


if __name__ == "__main__":
    main()
