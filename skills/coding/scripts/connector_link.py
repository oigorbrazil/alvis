"""Talks to the services behind the connectors: finds how to sign in, waits for the browser and calls their actions.

Services answer through MCP over HTTPS and OAuth 2.1 with PKCE. Keys stay in this module and in the file that Windows
protects for this account: agents ask for an action by name and only see its answer.
"""
import base64
from contextlib import closing, contextmanager
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import secrets
import sqlite3
import threading
import time
import urllib.error
from urllib.parse import parse_qs, urlencode, urljoin, urlsplit
import urllib.request

from remote_jobs import RemoteError

VERSION, LIMIT = "2025-06-18", 8 * 1024 * 1024
HOME_PORT, SIGN_IN = 47850, 600  # services with a client of the person compare the whole return address
LOCAL = ("127.0.0.1", "localhost", "::1")
DONE = """<!doctype html><html lang="pt-BR"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Alvis</title>
<style>:root{color-scheme:light dark}body{font:16px/1.5 system-ui;display:grid;place-content:center;min-height:90vh;margin:0 24px;text-align:center}
h1{font-size:22px;margin:0 0 6px}p{margin:0;opacity:.75}</style><h1>%s</h1><p>%s</p></html>"""


class Refused(RemoteError):
    """The service no longer accepts the key."""


def address(value, origin=None):
    """Only encrypted addresses, or this computer. A service on the internet cannot send us to something local."""
    text = value.strip() if isinstance(value, str) else ""
    try:
        parts = urlsplit(text)
        host, _port = parts.hostname, parts.port
    except ValueError:
        parts = host = None
    local = bool(host) and host in LOCAL
    inside = origin is None or urlsplit(origin).hostname in LOCAL
    if not host or len(text) > 2000 or parts.username or re.search(r"[\s<>\"]", text) or not (
            parts.scheme == "https" and (inside or not local) or parts.scheme == "http" and local and inside):
        raise RemoteError("Use um endereço que comece com https://.")
    return text


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *_args):
        return None


OPEN = urllib.request.build_opener(NoRedirect)


def send(url, data=None, headers=None, timeout=20, method=None):
    """(status, headers, body). Redirects come back as an answer, so a key never follows one."""
    request = urllib.request.Request(url, data=data, method=method, headers={"User-Agent": "Alvis/1.0", **(headers or {})})
    try:
        with OPEN.open(request, timeout=timeout) as reply:
            body = reply.read(LIMIT + 1)
            status, found = reply.status, reply.headers
    except urllib.error.HTTPError as error:
        with closing(error):
            status, found, body = error.code, error.headers, error.read(65536)
    except (OSError, ValueError) as error:
        raise RemoteError("Não foi possível falar com o serviço. Verifique a internet e tente novamente.") from error
    if len(body) > LIMIT:
        raise RemoteError("O serviço enviou uma resposta grande demais.")
    return status, found, body


def document(url, origin):
    """Public information about the sign-in, or None."""
    for _step in range(4):
        try:
            status, headers, body = send(address(url, origin), headers={"Accept": "application/json"})
        except RemoteError:
            return None
        if status in (301, 302, 303, 307, 308) and headers.get("Location"):
            url = urljoin(url, headers["Location"])
            continue
        try:
            data = json.loads(body) if status == 200 else None
        except ValueError:
            data = None
        return data if isinstance(data, dict) else None
    return None


# --- Signing in -----------------------------------------------------------------------------------------

def discover(url, challenge=""):
    """Where the person signs in: (resource information, sign-in server), or None when there is nowhere."""
    parts = urlsplit(url)
    root, path = f"{parts.scheme}://{parts.netloc}", parts.path.rstrip("/")
    named = re.search(r'resource_metadata="?([^",\s]+)', challenge or "")
    about = {}
    for place in dict.fromkeys(([named[1]] if named else []) + [f"{root}/.well-known/oauth-protected-resource{path}", f"{root}/.well-known/oauth-protected-resource"]):
        about = document(place, url) or {}
        if about:
            break
    servers = about.get("authorization_servers")
    issuer = servers[0] if isinstance(servers, list) and servers and isinstance(servers[0], str) else root
    where = urlsplit(issuer)
    base, inner = f"{where.scheme}://{where.netloc}", where.path.rstrip("/")
    for place in dict.fromkeys((f"{base}/.well-known/oauth-authorization-server{inner}", f"{base}/.well-known/openid-configuration{inner}",
                                f"{base}{inner}/.well-known/openid-configuration", f"{base}{inner}/.well-known/oauth-authorization-server")):
        server = document(place, url)
        if server and server.get("authorization_endpoint") and server.get("token_endpoint"):
            for key in ("authorization_endpoint", "token_endpoint", "registration_endpoint", "revocation_endpoint"):
                if server.get(key):
                    address(server[key], url)
            methods = server.get("code_challenge_methods_supported")
            if methods and "S256" not in methods:
                raise RemoteError("O login deste serviço não é seguro o bastante para ser usado aqui.")
            return about, server
    return None


def register(server, back, scope):
    """Most services let an app introduce itself before the person signs in."""
    if not server.get("registration_endpoint"):
        raise RemoteError("Este serviço pede um cliente OAuth criado por você. Preencha o Client ID e o Client Secret.")
    offered = server.get("token_endpoint_auth_methods_supported") or ["client_secret_basic"]
    method = next((one for one in ("none", "client_secret_post", "client_secret_basic") if one in offered), "none")
    body = {"client_name": "Alvis", "redirect_uris": [back], "grant_types": ["authorization_code", "refresh_token"],
            "response_types": ["code"], "token_endpoint_auth_method": method, **({"scope": scope} if scope else {})}
    status, _headers, reply = send(server["registration_endpoint"], json.dumps(body).encode(), {"Content-Type": "application/json", "Accept": "application/json"})
    try:
        client = json.loads(reply)
    except ValueError:
        client = {}
    if status not in (200, 201) or not isinstance(client, dict) or not isinstance(client.get("client_id"), str):
        raise RemoteError("Este serviço só aceita aplicativos aprovados por ele, e o Alvis ainda não está na lista." if status in (400, 401, 403)
                          else "O serviço não concluiu a conexão. Tente novamente mais tarde.")
    return {"client_id": client["client_id"], "client_secret": client.get("client_secret") or "", "method": client.get("token_endpoint_auth_method") or method}


def token(key, fields):
    """Trade a code or a refresh token for a key to use now."""
    body = {**fields, "client_id": key["client_id"], **({"resource": key["resource"]} if key.get("resource") else {})}
    headers = {"Content-Type": "application/x-www-form-urlencoded", "Accept": "application/json"}
    if key.get("client_secret"):
        if key.get("method") == "client_secret_basic":
            pair = urlencode({"a": key["client_id"]})[2:] + ":" + urlencode({"a": key["client_secret"]})[2:]
            headers["Authorization"] = "Basic " + base64.b64encode(pair.encode()).decode()
        else:
            body["client_secret"] = key["client_secret"]
    status, _headers, reply = send(key["token_endpoint"], urlencode(body).encode(), headers)
    try:
        data = json.loads(reply)
    except ValueError:
        data = {}
    if status != 200 or not isinstance(data, dict) or not isinstance(data.get("access_token"), str):
        if status in (400, 401, 403):
            raise Refused("O serviço não aceitou o login. Conecte de novo.")
        raise RemoteError("O serviço não concluiu o login. Tente novamente.")
    try:
        lasts = float(data.get("expires_in") or 0)
    except (TypeError, ValueError):
        lasts = 0
    return {**key, "access": data["access_token"], "refresh": data.get("refresh_token") or key.get("refresh", ""),
            "until": time.time() + lasts if lasts > 0 else 0}


class Door(ThreadingHTTPServer):  # browsers also open connections that they leave idle
    allow_reuse_address = False  # on Windows it would let two sign-ins share the same door

    def server_bind(self):  # without the slow reverse lookup of its own address
        self.socket.bind(self.server_address)
        self.server_address = self.socket.getsockname()
        self.server_name, self.server_port = self.server_address[:2]


def show(handler, title, text):
    """The page the person sees when the browser returns."""
    page = (DONE % (title, text)).encode()
    handler.send_response(200)
    for name, value in (("Content-Type", "text/html; charset=utf-8"), ("Content-Length", str(len(page))), ("Cache-Control", "no-store"),
                        ("Content-Security-Policy", "default-src 'none'; style-src 'unsafe-inline'"), ("Referrer-Policy", "no-referrer")):
        handler.send_header(name, value)
    handler.end_headers()
    handler.wfile.write(page)


class Login:
    """One sign-in: it knows the address to open and receives the person back."""

    def __init__(self, url, found, client=None, scopes=None, extra=None, resource=True):
        about, server = found
        self.state, self.verifier, self.issuer = secrets.token_urlsafe(24), secrets.token_urlsafe(48), server.get("issuer")
        self.answer, self.over = None, False
        login = self

        class Back(BaseHTTPRequestHandler):
            timeout = 10

            def log_message(self, *_args):
                return

            def do_GET(self):
                parts = urlsplit(self.path)
                fields = {name: values[0] for name, values in parse_qs(parts.query).items()}
                if parts.path != "/conexao" or not secrets.compare_digest(fields.get("state", "").encode(), login.state.encode()):
                    self.send_error(404)
                    return
                good = bool(fields.get("code")) and fields.get("iss", login.issuer) == login.issuer
                show(self, *(("Login concluído", "Volte ao Alvis. Você já pode fechar esta aba.") if good else
                             ("A conexão não foi feita", "Volte ao Alvis para tentar de novo.")))
                login.answer = fields["code"] if good else ""

        try:
            self.door = Door(("127.0.0.1", HOME_PORT), Back)
        except OSError:
            if client and not extra:
                raise RemoteError("Outra conexão está em andamento. Conclua ou cancele e tente de novo.") from None
            self.door = Door(("127.0.0.1", 0), Back)
        try:
            self.door.timeout = .3
            back = f"http://127.0.0.1:{self.door.server_port}/conexao"
            scope = " ".join(scopes or [one for one in about.get("scopes_supported") or [] if isinstance(one, str)])
            known = client or register(server, back, scope)
            offered = server.get("token_endpoint_auth_methods_supported") or []
            self.key = {"method": "client_secret_basic" if offered and "client_secret_post" not in offered else "client_secret_post", **known,
                        "back": back, "token_endpoint": server["token_endpoint"], "revocation_endpoint": server.get("revocation_endpoint") or "",
                        "resource": (about.get("resource") or url) if resource else ""}
            challenge = base64.urlsafe_b64encode(hashlib.sha256(self.verifier.encode()).digest()).rstrip(b"=").decode()
            fields = {"response_type": "code", "client_id": self.key["client_id"], "redirect_uri": back, "state": self.state, "code_challenge": challenge,
                      "code_challenge_method": "S256", **({"scope": scope} if scope else {}), **({"resource": self.key["resource"]} if resource else {}), **(extra or {})}
            entry = server["authorization_endpoint"]
            self.address = entry + ("&" if "?" in entry else "?") + urlencode(fields)
        except BaseException:
            self.door.server_close()
            raise

    def wait(self):
        """The key, when the person returns from the browser."""
        limit = time.monotonic() + SIGN_IN
        try:
            while self.answer is None and not self.over and time.monotonic() < limit:
                self.door.handle_request()
        finally:
            self.door.server_close()
        if not self.answer:
            raise RemoteError("A conexão foi cancelada." if self.over or self.answer == "" else "O login não foi concluído a tempo. Tente de novo.")
        return token(self.key, {"grant_type": "authorization_code", "code": self.answer, "redirect_uri": self.key["back"], "code_verifier": self.verifier})


def revoke(key):
    """Tell the service to forget the key. Without an answer, removing it from this computer already ends the access."""
    secret = key.get("refresh") or key.get("access")
    if secret and key.get("revocation_endpoint"):
        try:
            send(key["revocation_endpoint"], urlencode({"token": secret, "client_id": key["client_id"],
                 **({"client_secret": key["client_secret"]} if key.get("client_secret") else {})}).encode(), {"Content-Type": "application/x-www-form-urlencoded"}, timeout=8)
        except RemoteError:
            pass


# --- Keys on this computer ------------------------------------------------------------------------------

def protect(data, back=False):
    """Windows ties the content to this account. Elsewhere the file itself is closed to other people."""
    if os.name != "nt":
        return data
    import ctypes
    from ctypes import wintypes

    class Blob(ctypes.Structure):
        _fields_ = [("size", wintypes.DWORD), ("data", ctypes.POINTER(ctypes.c_char))]

    holder = ctypes.create_string_buffer(data, len(data))
    given, made = Blob(len(data), ctypes.cast(holder, ctypes.POINTER(ctypes.c_char))), Blob()
    work = ctypes.windll.crypt32.CryptUnprotectData if back else ctypes.windll.crypt32.CryptProtectData
    if not work(ctypes.byref(given), None, None, None, None, 1, ctypes.byref(made)):  # 1: never opens a window
        raise RemoteError("O Windows não abriu a chave guardada. Conecte de novo.")
    try:
        return ctypes.string_at(made.data, made.size)
    finally:
        free = ctypes.windll.kernel32.LocalFree
        free.argtypes = [ctypes.c_void_p]
        free(ctypes.cast(made.data, ctypes.c_void_p))


class Keys:
    """One protected file for each connection. The app and the agents running now share them."""

    def __init__(self, home):
        self.home = Path(home)

    def path(self, identity):
        if not re.fullmatch(r"[a-z0-9-]{1,64}", identity):
            raise RemoteError("Conexão inválida.")
        return self.home / (identity + ".key")

    @contextmanager
    def turn(self):
        """A key is renewed by one process at a time: services cancel a refresh token that is used twice."""
        self.home.mkdir(parents=True, exist_ok=True)
        with closing(sqlite3.connect(self.home / "turn.sqlite3", timeout=60, isolation_level=None)) as db:
            db.execute("BEGIN IMMEDIATE")
            try:
                yield
            finally:
                db.execute("ROLLBACK")

    def read(self, identity):
        try:
            data = json.loads(protect(self.path(identity).read_bytes(), back=True))
        except (OSError, ValueError, RemoteError):
            return None
        return data if isinstance(data, dict) else None

    def save(self, identity, key):
        self.home.mkdir(parents=True, exist_ok=True)
        path = self.path(identity)
        fresh = path.with_name(f"{path.name}.{secrets.token_hex(4)}")
        handle = os.open(fresh, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
        try:
            with os.fdopen(handle, "wb") as stream:
                stream.write(protect(json.dumps(key).encode()))
            for attempt in range(10):
                try:
                    os.replace(fresh, path)
                    break
                except PermissionError:  # another process is reading it
                    if attempt == 9:
                        raise
                    time.sleep(.05)
        finally:
            fresh.unlink(missing_ok=True)

    def remove(self, identity):
        self.path(identity).unlink(missing_ok=True)

    def current(self, identity, stale=""):
        """The key to use now, renewed when it is about to end or when the service refused `stale`."""
        def good(key):
            return bool(key) and key["access"] != stale and not (key.get("until") and key["until"] < time.time() + 60)

        key = self.read(identity)
        if good(key):
            return key["access"]
        with self.turn():
            key = self.read(identity)
            if good(key):
                return key["access"]
            if not key or not key.get("refresh"):
                raise Refused("A conexão expirou.")
            key = token(key, {"grant_type": "refresh_token", "refresh_token": key["refresh"]})
            self.save(identity, key)
            return key["access"]


# --- Actions --------------------------------------------------------------------------------------------

class Service:
    """One conversation with a service. `key` gives the current key, and another one when the last was refused."""

    def __init__(self, url, key=None):
        self.url, self.key = address(url), key
        self.session, self.version, self.count, self.challenge = "", "", 0, ""

    def post(self, message, timeout):
        access = self.key("") if self.key else ""
        for attempt in (0, 1):
            headers = {"Content-Type": "application/json", "Accept": "application/json, text/event-stream"}
            if access:
                headers["Authorization"] = "Bearer " + access
            if self.session:
                headers["Mcp-Session-Id"] = self.session
            if self.version:
                headers["MCP-Protocol-Version"] = self.version
            status, found, body = send(self.url, json.dumps(message).encode(), headers, timeout)
            if status == 401 and self.key and not attempt:
                access = self.key(access)
                continue
            break
        if status == 401:
            self.challenge = found.get("WWW-Authenticate") or ""
            raise Refused("O serviço pede login.")
        if status == 403:
            raise RemoteError("O serviço recusou. A sua conta pode não ter permissão para isso.")
        if status == 429:
            raise RemoteError("O serviço pediu uma pausa por excesso de pedidos. Tente daqui a pouco.")
        if status not in (200, 202, 204):
            raise RemoteError(f"O serviço respondeu com erro ({status})." if status >= 400 else "O endereço do serviço mudou.")
        self.session = found.get("Mcp-Session-Id") or self.session
        return found.get("Content-Type") or "", body

    def ask(self, method, params=None, timeout=30):
        self.count += 1
        kind, body = self.post({"jsonrpc": "2.0", "id": self.count, "method": method, "params": params or {}}, timeout)
        text = body.decode("utf-8", "replace")
        if "text/event-stream" in kind:
            parts = ["\n".join(line[5:].lstrip() for line in event.splitlines() if line.startswith("data:")) for event in re.split(r"\r?\n\r?\n", text)]
        else:
            parts = [text]
        for part in parts:
            try:
                reply = json.loads(part)
            except ValueError:
                continue
            for one in reply if isinstance(reply, list) else [reply]:
                if isinstance(one, dict) and one.get("id") == self.count and ("result" in one or "error" in one):
                    if "error" in one:
                        raise RemoteError(str((one["error"] or {}).get("message") or "O serviço não concluiu a ação.")[:500])
                    return one["result"] if isinstance(one["result"], dict) else {}
        raise RemoteError("O serviço respondeu em um formato que o Alvis não entende.")

    def open(self):
        result = self.ask("initialize", {"protocolVersion": VERSION, "capabilities": {}, "clientInfo": {"name": "alvis", "title": "Alvis", "version": "1"}})
        self.version = str(result.get("protocolVersion") or VERSION)[:20]
        self.post({"jsonrpc": "2.0", "method": "notifications/initialized"}, 20)
        return result

    def actions(self):
        """Every action the service offers to this account."""
        found, cursor = [], None
        for _page in range(20):
            page = self.ask("tools/list", {"cursor": cursor} if cursor else {})
            for tool in page.get("tools") or []:
                if not isinstance(tool, dict) or not re.fullmatch(r"[\w./:-]{1,120}", str(tool.get("name") or "")):
                    continue
                hints = tool.get("annotations") if isinstance(tool.get("annotations"), dict) else {}
                found.append({"name": tool["name"], "title": str(tool.get("title") or hints.get("title") or "")[:120],
                              "about": str(tool.get("description") or "")[:4000], "reads": hints.get("readOnlyHint") is True,
                              "schema": tool.get("inputSchema") if isinstance(tool.get("inputSchema"), dict) else {"type": "object"}})
            cursor = page.get("nextCursor")
            if not cursor or len(found) >= 400:
                break
        return found[:400]

    def use(self, name, arguments):
        result = self.ask("tools/call", {"name": name, "arguments": arguments}, 150)
        words = []
        for part in result.get("content") or []:
            if isinstance(part, dict) and part.get("type") == "text":
                words.append(str(part.get("text") or ""))
            elif isinstance(part, dict) and isinstance(part.get("resource"), dict) and part["resource"].get("text"):
                words.append(str(part["resource"]["text"]))
            elif isinstance(part, dict) and part.get("uri"):
                words.append(str(part["uri"]))
            elif isinstance(part, dict):
                words.append(f"[{part.get('type') or 'conteúdo'} que não pode ser mostrado aqui]")
        text = "\n".join(words).strip() or (json.dumps(result["structuredContent"], ensure_ascii=False) if result.get("structuredContent") else "Concluído, sem resposta.")
        if result.get("isError"):
            raise RemoteError(text[:2000])
        return text


def in_background(work):
    threading.Thread(target=work, daemon=True).start()
