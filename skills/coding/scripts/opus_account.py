"""The person's own Alvis account, separate from the logins of Claude and Codex.

The service behind it is one Supabase project, of the owner of the app, named in `assets/opus-account.json` with its public
key. People create the account or enter with a link sent by e-mail, or with a login they already have, so no password exists here. The session stays in a file that Windows protects for this user, and the window only
receives the profile. Without internet, the last profile keeps showing.
"""
import base64
import binascii
import datetime as dt
import hashlib
from http.server import BaseHTTPRequestHandler
import json
from pathlib import Path
import platform
import re
import secrets
import socket
import threading
import time
from urllib.parse import parse_qs, quote, urlencode, urlsplit
import uuid

from connector_link import Door, Keys, Refused, address, send, show
from remote_jobs import RemoteError

SESSION = "sessao"


def pc_marker(row):
    # 17 characters leave 63 for the Android channel in devices.system.
    value = (row.get("system") or "").split("|", 1)[0]
    return value if re.fullmatch(r"P[A-Za-z0-9_-]{16}", value) else ""


def pc_folder(value):
    if not isinstance(value, str) or not value:
        raise RemoteError("Escolha uma pasta local.")
    path = Path(value)
    if (not path.is_absolute() or value.startswith("\\\\") or not path.is_dir()
            or path.resolve() in (Path(path.anchor), Path.home().resolve())
            or any(p.is_symlink() or getattr(p, "is_junction", lambda: False)() for p in (path, *path.parents))):
        raise RemoteError("Use uma subpasta local sem links ou junções.")
    return str(path.resolve())

SERVICE = Path(__file__).resolve().parents[1] / "assets" / "opus-account.json"
OUTSIDE = ("google", "azure", "github", "apple", "discord")  # azure is the name of Microsoft in the service
LOOK = ("theme", "scale", "code", "chatFont")  # the parts of Aparência that follow the account; the others belong to each computer
PALETTES = {"palette": ("neutral", "black"), "paletteLight": ("neutral", "warm")}  # the background of each theme, dark and light
MISSING = ("PGRST205", "42P01", "42501")  # the table was not created in the project
WAIT = 3600  # the link in the e-mail lasts one hour; a page in the browser waits for ten minutes
WORDS = {
    "email_address_not_authorized": "O serviço ainda não envia e-mail para este endereço. Sem um servidor de e-mail próprio, o Supabase só atende quem faz parte do projeto.",
    "email_address_invalid": "Confira o e-mail e tente de novo.", "validation_failed": "Confira o e-mail e tente de novo.",
    "over_email_send_rate_limit": "O serviço atingiu o limite de e-mails por hora. Tente mais tarde.",
    "over_request_rate_limit": "O serviço pediu uma pausa por excesso de pedidos. Tente daqui a pouco.",
    "signup_disabled": "O serviço de contas não está aceitando contas novas.", "email_provider_disabled": "A entrada por e-mail está desligada no serviço de contas.",
    "otp_disabled": "A entrada por e-mail está desligada no serviço de contas.", "provider_disabled": "Este login está desligado no serviço de contas.",
    "otp_expired": "O código ou o link expirou. Peça outro.", "flow_state_expired": "O link expirou. Peça outro.", "flow_state_not_found": "Este link já foi usado. Peça outro.",
    "bad_code_verifier": "O link não pertence a este pedido. Peça outro.", "user_banned": "Esta conta está bloqueada no serviço.",
}


def text(value, limit=200):
    return value.strip()[:limit] if isinstance(value, str) else ""


def when(value):
    """A moment with its time zone, or None."""
    try:
        found = dt.datetime.fromisoformat(value.strip().replace("Z", "+00:00")) if isinstance(value, str) and value.strip() else None
    except ValueError:
        return None
    return found if found and found.tzinfo else None


def look(value):
    """Only the known parts of the look, as short texts."""
    values = {key: text(value[key], 40) for key in LOOK if isinstance(value, dict) and text(value.get(key), 40)}
    for key, known in PALETTES.items():
        if isinstance(value, dict) and value.get(key) in known:
            values[key] = value[key]
    return values


def claims(token):
    """What a signed key says about itself. Nothing is trusted here: it only helps to refuse the wrong key."""
    try:
        part = token.split(".")[1]
        value = json.loads(base64.urlsafe_b64decode(part + "=" * (-len(part) % 4)))
    except (IndexError, ValueError, binascii.Error):
        return {}
    return value if isinstance(value, dict) else {}


def project(value):
    """The address of the project. The one in the browser while the panel is open also works."""
    value = text(value, 2000)
    panel = re.match(r"https://supabase\.com/dashboard/project/([a-z0-9]{10,40})(?:[/?#]|$)", value)
    if panel:
        return f"https://{panel[1]}.supabase.co"
    parts = urlsplit(address(value if "://" in value else "https://" + value))
    return f"{parts.scheme}://{parts.netloc}"


def public_key(value):
    value = text(value, 4000)
    if value.startswith("sb_secret_") or claims(value).get("role") == "service_role":
        raise RemoteError("Esta é a chave secreta, que dá acesso a todas as contas. Use a chave pública (Publishable key).")
    if not re.fullmatch(r"[\w.-]{20,4000}", value):
        raise RemoteError("Cole a chave pública do projeto (Publishable key).")
    return value


class Entry:
    """One attempt to enter: the browser comes back to this computer with a code that only this attempt can use."""

    def __init__(self, kind, email=""):
        self.id, self.kind, self.email = uuid.uuid4().hex, kind, email
        self.state, self.error, self.url, self.answer = "pending", "", "", None
        self.verifier, self.path = secrets.token_urlsafe(48), "/conta/" + secrets.token_urlsafe(16)
        entry = self

        class Back(BaseHTTPRequestHandler):
            timeout = 10

            def log_message(self, *_args):
                return

            def do_GET(self):
                parts = urlsplit(self.path)
                if not secrets.compare_digest(parts.path.encode(), entry.path.encode()):
                    self.send_error(404)
                    return
                fields = {name: values[0] for name, values in parse_qs(parts.query).items()}
                good = bool(fields.get("code"))
                show(self, *(("Login concluído", "Volte ao Alvis. Você já pode fechar esta aba.") if good else
                             ("O login não foi feito", "Volte ao Alvis para tentar de novo.")))
                if entry.answer is None:
                    entry.answer = fields if good or fields.get("error") or fields.get("error_code") else None

        self.door = Door(("127.0.0.1", 0), Back)
        self.door.timeout = .3
        self.back = f"http://127.0.0.1:{self.door.server_port}{self.path}"
        self.challenge = base64.urlsafe_b64encode(hashlib.sha256(self.verifier.encode()).digest()).rstrip(b"=").decode()

    def wait(self):
        limit = time.monotonic() + (WAIT if self.kind == "email" else 600)
        try:
            while self.state == "pending" and self.answer is None and time.monotonic() < limit:
                self.door.handle_request()
        finally:
            self.door.server_close()
        return self.answer

    def public(self):
        return {"id": self.id, "kind": self.kind, "email": self.email, "state": self.state, "error": self.error, "url": self.url}


class OpusAccount:
    def __init__(self, home, service=None):
        self.home, self.named = Path(home), service
        self.keys, self.lock, self.entry = Keys(self.home), threading.RLock(), None
        self.team_plan = None
        self.methods, self.devices = None, None  # what the service offered and the last list of devices

    # --- The service ------------------------------------------------------------------------------------

    def service(self):
        try:
            data = self.named if self.named is not None else json.loads(SERVICE.read_text(encoding="utf-8"))
            return {"url": project(data["url"]), "key": public_key(data["key"])}
        except (OSError, ValueError, KeyError, TypeError, RemoteError):
            return None

    def call(self, path, body=None, access="", method=None, extra=None, timeout=20):
        """The answer of the service, or an error in the person's words."""
        service = self.service()
        if not service:
            raise RemoteError("As contas ainda não foram abertas nesta versão do Alvis.")
        headers = {"apikey": service["key"], "Accept": "application/json", **({"Authorization": "Bearer " + access} if access else {}), **(extra or {})}
        data = None if body is None else json.dumps(body).encode()
        if data is not None:
            headers["Content-Type"] = "application/json"
        status, _headers, reply = send(service["url"] + path, data, headers, timeout, method)
        try:
            found = json.loads(reply) if reply else {}
        except ValueError:
            found = None
        if 200 <= status < 300 and found is not None:
            return found
        found = found if isinstance(found, dict) else {}
        code = next((one for one in (found.get("error_code"), found.get("code"), found.get("error")) if isinstance(one, str)), "")
        words = WORDS.get(code)
        if status in (400, 401, 403):
            raise Refused(words or "O serviço de contas não aceitou o pedido.", code)
        raise RemoteError(words or ("O serviço pediu uma pausa por excesso de pedidos. Tente daqui a pouco." if status == 429
                                    else "O serviço de contas não respondeu como esperado. Tente de novo."), code)

    def offers(self):
        found = self.call("/auth/v1/settings")
        outside = found.get("external") if isinstance(found, dict) else None
        if not isinstance(outside, dict):
            raise RemoteError("O serviço de contas não respondeu como esperado. Tente de novo.")
        return {name: outside.get(name) is True for name in ("email", *OUTSIDE)}

    # --- The session ------------------------------------------------------------------------------------

    def session(self):
        kept, service = self.keys.read(SESSION), self.service()
        return kept if kept and kept.get("refresh") and service and kept.get("project") == service["url"] else None

    def keep(self, reply, before=None):
        """Saves what the service answered. The person's data comes from the service, never from the key."""
        user = reply.get("user") if isinstance(reply, dict) else None
        if not isinstance(user, dict) or not text(user.get("id")) or not text(reply.get("access_token"), 1) or not text(reply.get("refresh_token"), 1):
            raise RemoteError("O serviço de contas não concluiu o login. Tente de novo.")
        try:
            lasts = float(reply.get("expires_in") or 3600)
        except (TypeError, ValueError):
            lasts = 3600
        kept = {**(before or {"device": str(uuid.uuid4()), "pendingRegistration": True, "project": self.service()["url"], "entered": dt.datetime.now(dt.timezone.utc).isoformat()}),
                "access": reply["access_token"], "refresh": reply["refresh_token"], "until": time.time() + lasts, "user": self.person(user)}
        self.keys.save(SESSION, kept)
        return kept

    @staticmethod
    def person(user):
        about = user.get("user_metadata") if isinstance(user.get("user_metadata"), dict) else {}
        return {"id": text(user.get("id"), 64), "email": text(user.get("email"), 320), "name": text(about.get("display_name") or about.get("name") or about.get("full_name"), 80),
                "since": text(user.get("created_at"), 64)}

    def current(self, stale=""):
        """A session to use now. One process renews it at a time, because each renewal ends the previous key."""
        def good(kept):
            return kept and kept["access"] != stale and kept["until"] > time.time() + 60

        kept = self.session()
        if good(kept):
            return kept
        with self.keys.turn():
            kept = self.session()
            if good(kept):
                return kept
            if not kept:
                raise Refused("Entre na sua conta do Alvis.")
            try:
                return self.keep(self.call("/auth/v1/token?grant_type=refresh_token", {"refresh_token": kept["refresh"]}), kept)
            except Refused:
                self.keys.save(SESSION, {"ended": True, "email": kept["user"]["email"]})
                self.devices = None
                raise Refused("A sessão deste aparelho foi encerrada. Entre de novo.") from None

    def mine(self, path, body=None, method=None, extra=None):
        """A request in the name of the person."""
        kept = self.current()
        try:
            return self.call(path, body, kept["access"], method, extra)
        except Refused as error:
            if error.args[1:] and error.args[1] in ("42501", "validation_failed"):
                raise
            return self.call(path, body, self.current(kept["access"])["access"], method, extra)

    # --- Entering ---------------------------------------------------------------------------------------

    def begin(self, kind, email="", create=True):
        if self.session():
            raise RemoteError("Você já entrou. Saia da conta para usar outra.")
        if not self.service():
            raise RemoteError("As contas ainda não foram abertas nesta versão do Alvis.")
        self.cancel()
        entry = Entry(kind, email)
        fields = {"code_challenge": entry.challenge, "code_challenge_method": "s256"}
        try:
            if kind != "email":
                asks = {"google": {"prompt": "select_account"}, "azure": {"scopes": "email"}}.get(kind, {})  # Microsoft only sends the e-mail when asked
                entry.url = self.service()["url"] + "/auth/v1/authorize?" + urlencode({"provider": kind, "redirect_to": entry.back, **asks, **fields})
            else:
                self.call("/auth/v1/otp?redirect_to=" + quote(entry.back, safe=""), {"email": email, "create_user": create, "data": {}, **fields})
        except RemoteError as error:
            entry.door.server_close()
            if not create and error.args[1:] == ("otp_disabled",):
                raise RemoteError("Não existe uma conta com este e-mail. Confira o endereço ou crie a conta.", "no_account") from None
            raise
        except BaseException:
            entry.door.server_close()
            raise
        self.entry = entry
        threading.Thread(target=self.follow, args=(entry,), daemon=True).start()

    def follow(self, entry):
        answer = entry.wait()
        with self.lock:
            if entry.state != "pending":
                return
            if not answer:
                entry.state, entry.error = "error", "O login não foi concluído a tempo. Tente de novo."
                return
            if not answer.get("code"):
                entry.state = "error"
                entry.error = WORDS.get(answer.get("error_code", "")) or ("O login foi cancelado." if answer.get("error") == "access_denied" else "O serviço não concluiu o login. Tente de novo.")
                return
            self.finish(entry, "/auth/v1/token?grant_type=pkce", {"auth_code": answer["code"], "code_verifier": entry.verifier})

    def finish(self, entry, path, body):
        try:
            self.keep(self.call(path, body))
        except RemoteError as error:
            entry.state, entry.error = "error", str(error.args[0])
            return
        entry.state = "complete"
        self.devices = None

    def code(self, value):
        entry, value = self.entry, re.sub(r"\s", "", value) if isinstance(value, str) else ""
        if not entry or entry.state != "pending" or entry.kind != "email":
            raise RemoteError("Peça um novo e-mail para entrar.")
        if not re.fullmatch(r"\d{6,10}", value):
            raise RemoteError("Digite o código que está no e-mail, só com números.")
        try:
            self.keep(self.call("/auth/v1/verify", {"type": "email", "email": entry.email, "token": value}))
        except Refused as error:  # the link and the code keep working after a typing mistake
            raise RemoteError("O serviço não aceitou este código. Confira ou peça outro e-mail.") from error
        entry.state, self.devices = "complete", None

    def cancel(self):
        if self.entry and self.entry.state == "pending":
            self.entry.state = "cancelled"

    # --- The person and the devices ---------------------------------------------------------------------

    def refresh(self):
        """Reads the profile again, marks this device as seen and lists the others."""
        kept = self.current()
        user = self.mine("/auth/v1/user")
        with self.keys.turn():
            now = self.session()
            if now:
                self.keys.save(SESSION, {**now, "user": self.person(user)})
        try:
            stamp = {"seen_at": dt.datetime.now(dt.timezone.utc).isoformat()}
            if kept.get("pendingRegistration"):
                self.mine("/rest/v1/devices?on_conflict=id", {"id": kept["device"], "name": text(socket.gethostname(), 80) or "Computador",
                          "system": text(f"{platform.system()} {platform.release()}", 80), **stamp}, "POST",
                          {"Prefer": "resolution=merge-duplicates,return=minimal"})
                with self.keys.turn():
                    now = self.session()
                    if now and now["device"] == kept["device"]:
                        now.pop("pendingRegistration", None)
                        self.keys.save(SESSION, now)
            else:
                # Never recreate an unlinked device or overwrite the active channel.
                self.mine("/rest/v1/devices?id=eq." + quote(kept["device"], safe=""), stamp, "PATCH")
            rows = self.mine("/rest/v1/devices?select=id,name,system,created_at,seen_at&order=seen_at.desc")
            if not isinstance(rows, list):
                raise RemoteError("Não foi possível listar os aparelhos.")
            if not any(row.get("id") == kept["device"] for row in rows):
                with self.keys.turn():
                    now = self.session()
                    if now and now["device"] == kept["device"]:
                        self.keys.save(SESSION, {"ended": True, "email": now["user"]["email"]})
                        self.clear_devices()
                self.devices = None
                raise RemoteError("A sessão deste aparelho foi encerrada. Entre de novo.")
            self.devices = []
            for row in rows:
                system = text(row.get("system"), 80)
                device = {"id": text(row.get("id")), "name": text(row.get("name"), 80),
                          "system": system.split("|op1|")[0].removesuffix("|auto"), "since": text(row.get("created_at")),
                          "seen": text(row.get("seen_at")), "here": row.get("id") == kept["device"]}
                if system.startswith("Android|op1|"):
                    device["permissions"], scopes = self.phone_rights(kept, row)
                    device["limited"] = scopes is not None
                if pc_marker(row):
                    device["system"] = "Windows"
                    device["pc"] = pc_marker(row)
                    access = self.pc_rights(kept, row)
                    device["screen"] = access.get("screen", False)
                    device["automatic"] = access.get("automatic", False)
                    device["monitors"] = access.get("monitors", False)
                    for option in ("mouse", "keyboard", "audio", "clipboard"):
                        device[option] = access.get("screen") is True and access.get(option) is True
                    device["agent"] = access.get("agent", "")
                    device["hosted"] = access.get("hosted", False)
                    device["agentAccess"] = access.get("agentAccess","read")
                    device["transfer"] = access.get("transfer", "")
                self.devices.append(device)
        except RemoteError as error:
            if error.args[1:] and error.args[1] in MISSING:
                self.devices = "missing"
            elif not self.session():
                raise

    def appearance(self, values, changed):
        """The newest look wins, of this computer or of the account. Without the table in the project nothing changes here."""
        mine, here = look(values), when(changed)
        kept = self.current()
        try:
            rows = self.mine("/rest/v1/preferences?select=appearance,changed_at&limit=1")
        except RemoteError as error:
            if error.args[1:] and error.args[1] in MISSING:
                return {"values": None, "from": "here", "missing": True}
            raise
        row = rows[0] if isinstance(rows, list) and rows and isinstance(rows[0], dict) else None
        theirs = when(row.get("changed_at")) if row else None
        if row and theirs and (here is None or theirs >= here):
            return {"values": look(row.get("appearance")), "changed": theirs.isoformat(), "from": "account"}
        if not mine and not row:
            return {"values": None, "from": "here"}
        stamp = (here or dt.datetime.now(dt.timezone.utc)).isoformat()
        self.mine("/rest/v1/preferences?on_conflict=user_id", {"user_id": kept["user"]["id"], "appearance": mine, "changed_at": stamp}, "POST",
                  {"Prefer": "resolution=merge-duplicates,return=minimal"})
        return {"values": mine, "changed": stamp, "from": "here"}

    def rename(self, name):
        name = " ".join(text(name, 400).split())
        if not name or len(name) > 80:
            raise RemoteError("Escreva um nome com até 80 letras.")
        user = self.mine("/auth/v1/user", {"data": {"display_name": name}}, "PUT")
        with self.keys.turn():
            now = self.session()
            if now:
                self.keys.save(SESSION, {**now, "user": self.person(user)})

    def clear_devices(self):
        self.keys.remove("celular")
        self.keys.remove("device-rights")
        self.keys.remove("pc-rights")

    def pc_directory(self, kept, op="list", team=None):
        result = self.mine("/rest/v1/rpc/alvis_computers", {"req": {
            "op": op, "team": team, "actor": kept["user"]["id"], "device": kept["device"]}})
        if not isinstance(result, dict) or result.get("error"):
            raise RemoteError("Não foi possível atualizar os computadores da equipe.")
        return result

    def pc_rights(self, kept, row):
        grant = (self.keys.read("pc-rights") or {}).get(row["id"], {})
        if (pc_marker(row) and grant.get("peer") == pc_marker(row)
                and grant.get("scope", "") == row.get("scope", "")
                and grant.get("identity") == [kept["project"], kept["user"]["id"], kept["device"]]):
            return grant
        return {}

    def phone_rights(self, kept, phone):
        identity = [kept["user"]["id"], kept["device"]]
        rights = (self.keys.read("device-rights") or {}).get(phone["id"], {})
        if rights.get("identity") == identity and rights.get("system") == phone["system"]:
            return rights["permissions"], None
        old = self.keys.read("celular") or {}
        if (old.get("remember") and old.get("identity") == identity and old.get("service") == kept["project"]
                and old.get("phone", {}).get("id") == phone["id"] and old["phone"]["system"] == phone["system"]):
            return old.get("permissions", []), {e["project"]: e["scope"] for e in [old, *old.get("extra", [])]}
        return [], None

    def device_action(self, body):
        kept = self.current()
        key = body.get("device")
        if not isinstance(key, str) or not re.fullmatch("[a-zA-Z0-9-]{1,64}", key) or key == kept["device"]:
            raise RemoteError("Selecione outro aparelho.")
        rows = self.mine("/rest/v1/devices?select=id,user_id,system")
        owner = kept["user"]["id"]
        row = next((r for r in rows if r["id"] == key and r["user_id"] == owner), None)
        if body["action"] == "pc-rights" and body.get("scope"):
            row = next((r for r in self.pc_directory(kept)["peers"]
                        if r["id"] == key and r["scope"] == body["scope"]), None)
        if not row or not any(r["id"] == kept["device"] and r["user_id"] == owner for r in rows):
            raise RemoteError("Aparelho indisponível. Atualize a conta.")
        rights = self.keys.read("device-rights") or {}
        computers = self.keys.read("pc-rights") or {}
        if body["action"] == "remove-device":
            self.mine("/rest/v1/devices?id=eq." + key + "&user_id=eq." + quote(owner, safe=""), method="DELETE")
            rights.pop(key, None)
            computers.pop(key, None)
            self.keys.save("pc-rights", computers)
            if (self.keys.read("celular") or {}).get("phone", {}).get("id") == key:
                self.keys.remove("celular")
        elif body["action"] == "pc-rights":
            if (not pc_marker(row) or body.get("peer") != pc_marker(row) or type(body.get("screen")) is not bool
                    or type(body.get("automatic", False)) is not bool or type(body.get("monitors", False)) is not bool
                    or any(type(body.get(k, False)) is not bool for k in ("mouse", "keyboard", "audio", "clipboard"))
                    or not isinstance(body.get("folder"), str) or not isinstance(body.get("transfer", ""), str)):
                raise RemoteError("O computador mudou. Atualize a conta antes de autorizar.")
            folder = pc_folder(body["folder"]) if body["folder"] else ""
            transfer = pc_folder(body["transfer"]) if body.get("transfer") else ""
            agent = body.get("agent", "")
            if not isinstance(agent, str) or agent and not re.fullmatch(r"[a-f0-9]{64}", agent):
                raise RemoteError("Escolha um projeto disponível.")
            level=body.get("agentAccess","read")
            if level not in ("read","ask","auto","full") or level!="read" and not (
                    agent and not row.get("scope") and row["user_id"]==owner and body.get("hosted") is True
                    and body.get("confirmAgentAccess") is True):
                raise RemoteError("Confirme a permissão de execução neste computador.")
            if transfer or folder or body["screen"] or agent:
                computers[key] = dict(identity=[kept["project"], owner, kept["device"]], peer=pc_marker(row),
                                      scope=row.get("scope", ""), agent=agent, agentAccess=level,
                                      hosted=bool(agent and not row.get("scope") and row["user_id"]==owner and body.get("hosted") is True),
                                      screen=body["screen"], automatic=body["screen"] and body.get("automatic", False),
                                      monitors=body["screen"] and body.get("monitors", False), folder=folder, transfer=transfer,
                                      **{k: body["screen"] and body.get(k, False) for k in ("mouse", "keyboard", "audio", "clipboard")})
            else:
                computers.pop(key, None)
            self.keys.save("pc-rights", computers)
        else:
            flags = body.get("permissions")
            if (not row["system"].startswith("Android|op1|") or not isinstance(flags, list)
                    or any(f not in ("manage", "write", "notebook", "notes") for f in flags)):
                raise RemoteError("Permissões inválidas.")
            rights[key] = dict(system=row["system"], identity=[owner, kept["device"]], permissions=flags)
        if body["action"] != "pc-rights":
            self.keys.save("device-rights", rights)
        self.refresh()

    def leave(self):
        """Leaves on this computer even when the service does not answer. A login still on its way does not enter afterwards."""
        self.cancel()
        kept = self.session()
        if kept:
            try:
                kept = self.current()
                self.call("/rest/v1/devices?id=eq." + quote(kept["device"], safe=""), access=kept["access"], method="DELETE", timeout=8)
            except RemoteError:
                pass
            try:
                self.call("/auth/v1/logout?scope=local", {}, kept["access"], timeout=8)
            except RemoteError:
                pass
        self.clear_devices()
        self.keys.remove("pc-identity")
        self.keys.remove(SESSION)
        self.entry = self.devices = None

    def leave_others(self):
        self.clear_devices()
        kept = self.current()
        self.mine("/auth/v1/logout?scope=others", {})
        try:
            self.mine("/rest/v1/devices?id=neq." + quote(kept["device"], safe=""), method="DELETE")
        except RemoteError:
            pass
        self.refresh()

    # --- The window -------------------------------------------------------------------------------------

    def state(self):
        service, kept = self.service(), self.keys.read(SESSION) or {}
        session = self.session()
        return {"ok": True, "configured": bool(service), "project": service["url"] if service else "", "methods": self.methods, "signedIn": bool(session),
                "user": {**session["user"], "entered": session.get("entered", "")} if session else None, "ended": kept.get("email", "") if kept.get("ended") else "",
                "devices": self.devices if isinstance(self.devices, list) and session else None, "devicesMissing": self.devices == "missing",
                "login": self.entry.public() if self.entry else None}

    def busy(self):
        return bool(self.entry and self.entry.state == "pending")

    def teams(self, body):
        actor = self.current()["user"]["id"]
        if body.get("actor") != actor:
            raise RemoteError("A conta mudou. Abra Equipes de novo.")
        op, team = body.get("op"), body.get("team")

        def rpc(operation, **values):
            request = {"actor": actor, "team": team, "op": operation, **values}
            try:
                result = self.mine("/rest/v1/rpc/alvis_teams", {"req": request})
            except RemoteError as exc:
                if exc.args[1:2] == ("PGRST202",):
                    raise RemoteError("Equipes ainda não foi ativado no servidor do Alvis. Aplique teams.sql no Supabase.") from None
                raise
            if not isinstance(result, dict) or result.get("error"):
                raise RemoteError(result.get("error") if isinstance(result, dict) else "Resposta inválida de Equipes.")
            return result

        if op not in ("preview", "copy"):
            if op not in ("list", "create", "invite", "accept", "decline", "remove", "cancel", "leave", "delete", "open", "save", "read"):
                raise RemoteError("Ação de equipe desconhecida.")
            return rpc(op, **{key: body[key] for key in ("name", "email", "query", "page", "id", "revision", "title", "text") if key in body})

        from knowledge_library import brain, folder_names, note_paths, note_detail, redirected, relative_note
        try:
            root = brain.brain_path()
            if redirected(root) or not root.is_dir():
                raise RemoteError("Confira a pasta do Cérebro antes de compartilhar.")
            root = root.resolve()
            if op == "preview":
                files = {}
                for _, path in note_paths(root, folder_names(root)):
                    name = path.relative_to(root).as_posix()
                    files[name] = note_detail(relative_note(root, name), name)["revision"]
                if not files:
                    raise RemoteError("O Cérebro ainda não tem notas para compartilhar.")
                token = secrets.token_urlsafe()
                self.team_plan = (actor, team, root, token, time.monotonic(), files)
                return {"count": len(files), "token": token}
            plan, self.team_plan = self.team_plan, None
            if not plan or plan[:4] != (actor, team, root, body.get("token")) or time.monotonic() - plan[4] > 600:
                raise RemoteError("Abra de novo a prévia de compartilhamento.")
            files = plan[5]
            batch = rpc("begin")["batch"]
            try:
                chunk, size = [], 0
                for name, revision in files.items():
                    note = note_detail(relative_note(root, name), name)
                    if note["revision"] != revision:
                        raise RemoteError("Uma nota mudou. Confira a cópia e tente novamente.")
                    chunk.append({"path": name, "title": note["title"], "text": note["text"]})
                    size += len(note["text"])
                    if size >= 250000 or len(chunk) >= 100:
                        rpc("upload", batch=batch, notes=chunk)
                        chunk, size = [], 0
                if chunk:
                    rpc("upload", batch=batch, notes=chunk)
                return rpc("publish", batch=batch, count=len(files))
            except Exception:
                try:
                    rpc("abort", batch=batch)
                except (RemoteError, OSError):
                    pass  # Unpublished notes stay hidden and are replaced on retry.
                raise
        except (brain.BrainError, OSError, UnicodeError):
            raise RemoteError("Não foi possível ler todas as notas. Confira a pasta e tente novamente.") from None

    def action(self, body):
        action = body.get("action")
        try:
            if action == "state":  # never waits for the internet
                return self.state()
            extra = {}
            with self.lock:
                if action == "pc-team":
                    session = self.current()
                    if session["user"]["id"] != body.get("actor") or body.get("op") not in ("hide", "share"):
                        raise RemoteError("Confira a conta e a equipe selecionada.")
                    self.pc_directory(session, body["op"], body.get("team"))
                    return {"ok": True}
                if action == "team-files":
                    actor = self.current()["user"]["id"]
                    if body.get("actor") != actor or body.get("op") not in (
                            "news", "list", "begin", "put", "finish", "get", "receipt", "revoke"):
                        raise RemoteError("Confira a conta e a ação de arquivos.")
                    fields = ("actor", "op", "team", "id", "recipient", "name", "days", "bytes", "data", "n", "page")
                    req = {key: body[key] for key in fields if key in body}
                    result = self.mine("/rest/v1/rpc/alvis_files", {"req": req})
                    if not isinstance(result, dict) or result.get("error"):
                        raise RemoteError(result.get("error") if isinstance(result, dict) else "Falha na transferência.")
                    return {**result, "ok": True}
                if action == "teams":
                    return {**self.teams(body), "ok": True}
                if action == "methods":
                    self.methods = self.offers()
                elif action == "outside":
                    if body.get("provider") not in OUTSIDE:
                        raise RemoteError("Escolha um dos logins da tela.")
                    self.begin(body["provider"])
                elif action == "email":
                    email = text(body.get("email"), 320)
                    if not re.fullmatch(r"[^\s@]+@[^\s@]+\.[^\s@]+", email):
                        raise RemoteError("Confira o e-mail e tente de novo.")
                    self.begin("email", email, body.get("create") is not False)
                elif action == "code":
                    self.code(body.get("code"))
                elif action == "cancel":
                    self.cancel()
                elif action == "refresh":
                    self.refresh()
                elif action == "appearance":
                    extra["appearance"] = self.appearance(body.get("appearance"), body.get("changed"))
                elif action == "rename":
                    self.rename(body.get("name"))
                elif action in ("remove-device", "device-rights", "pc-rights"):
                    self.device_action(body)
                elif action == "leave":
                    self.leave()
                elif action == "leave-others":
                    self.leave_others()
                else:
                    raise RemoteError("Ação desconhecida.")
                return {**self.state(), **extra}
        except RemoteError as error:
            return {"ok": False, "error": str(error.args[0])}
        except OSError:
            return {"ok": False, "error": "Não foi possível guardar a conta neste computador. Tente de novo."}

    def close(self):
        self.cancel()
