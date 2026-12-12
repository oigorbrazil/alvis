"""Email authentication and short-lived message relay for Opus Agent."""
from contextlib import closing, contextmanager
from email.message import EmailMessage
from hashlib import sha256
from http import HTTPStatus
from http.cookies import SimpleCookie
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import argparse
import hmac
import json
import os
from pathlib import Path
import re
import secrets
import smtplib
import socket
import sqlite3
import ssl
import threading
import time
from urllib.parse import urlsplit

ASSETS = Path(__file__).resolve().parent.parent / "assets"
COOKIE = "opus_agent_session"
ONLINE_FOR = 25
REQUEST_TTL = 35
REMOTE_ACTIONS = {"projects", "project", "chat", "new-chat", "send", "stop", "review", "task-status", "checkpoint"}
EMAIL_PATTERN = re.compile(r"[A-Za-z0-9.!#$%&'*+/=?^_{|}~-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,63}")
MANIFEST = {
    "name": "Opus Agent", "short_name": "Opus Agent", "start_url": "/mobile", "scope": "/",
    "display": "standalone", "background_color": "#101114", "theme_color": "#101114",
    "icons": [{"src": "/opus-icon.png", "sizes": "any", "type": "image/png"}],
}


class RelayError(Exception):
    def __init__(self, message, status=HTTPStatus.BAD_REQUEST):
        super().__init__(message)
        self.status = status


def digest(secret):
    return sha256(secret.encode()).hexdigest()


def send_email(address, code):
    host = os.environ.get("OPUS_AGENT_SMTP_HOST")
    sender = os.environ.get("OPUS_AGENT_SMTP_FROM")
    if not host or not sender:
        raise RelayError("O envio de e-mail ainda não foi configurado neste servidor.", 503)
    message = EmailMessage()
    message["From"], message["To"] = sender, address
    message["Subject"] = "Seu código do Opus Agent"
    message.set_content(f"Seu código de acesso é {code}. Ele vence em 10 minutos.\n")
    port = int(os.environ.get("OPUS_AGENT_SMTP_PORT", "587"))
    tls = ssl.create_default_context()
    server = smtplib.SMTP_SSL(host, port, timeout=10, context=tls) if port == 465 else smtplib.SMTP(host, port, timeout=10)
    with server as smtp:
        if port != 465:
            smtp.starttls(context=tls)
        username = os.environ.get("OPUS_AGENT_SMTP_USER")
        if username:
            smtp.login(username, os.environ.get("OPUS_AGENT_SMTP_PASSWORD", ""))
        smtp.send_message(message)


class OpusRelay:
    def __init__(self, home, deliver=send_email):
        home.mkdir(parents=True, exist_ok=True)
        self.path = home / "relay.sqlite3"
        self.deliver = deliver
        self.condition = threading.Condition()
        self.pending = {}
        with self.db() as db:
            db.executescript("""
                CREATE TABLE IF NOT EXISTS codes(
                    email TEXT PRIMARY KEY, verifier TEXT NOT NULL, salt TEXT NOT NULL,
                    expires REAL NOT NULL, attempts INTEGER NOT NULL
                );
                CREATE TABLE IF NOT EXISTS sessions(
                    token TEXT PRIMARY KEY, email TEXT NOT NULL, expires REAL NOT NULL
                );
                CREATE TABLE IF NOT EXISTS pairings(
                    code TEXT PRIMARY KEY, email TEXT NOT NULL, expires REAL NOT NULL
                );
                CREATE TABLE IF NOT EXISTS devices(
                    id TEXT PRIMARY KEY, token TEXT UNIQUE NOT NULL, email TEXT NOT NULL,
                    label TEXT NOT NULL, seen REAL NOT NULL
                );
                CREATE TABLE IF NOT EXISTS rate_limits(
                    scope TEXT PRIMARY KEY, count INTEGER NOT NULL, until REAL NOT NULL
                );
            """)

    @contextmanager
    def db(self):
        with closing(sqlite3.connect(self.path, timeout=8)) as db, db:
            db.row_factory = sqlite3.Row
            yield db

    @staticmethod
    def limit(db, key, ceiling, seconds):
        stamp = time.time()
        db.execute("DELETE FROM rate_limits WHERE until<=?", (stamp,))
        row = db.execute("SELECT count FROM rate_limits WHERE scope=?", (key,)).fetchone()
        if row and row["count"] >= ceiling:
            return False
        db.execute("""
            INSERT INTO rate_limits VALUES(?,1,?)
            ON CONFLICT(scope) DO UPDATE SET count=count+1
        """, (key, stamp + seconds))
        return True

    def request_code(self, address, client):
        code = f"{secrets.randbelow(100000000):08d}"
        salt = secrets.token_hex(16)
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            db.execute("DELETE FROM codes WHERE expires<=?", (time.time(),))
            if not (self.limit(db, "mail-ip:" + client, 12, 600) and self.limit(db, "mail:" + address, 2, 120)):
                raise RelayError("Aguarde antes de pedir outro código.", 429)
            db.execute("INSERT OR REPLACE INTO codes VALUES(?,?,?,?,0)",
                       (address, digest(salt + code), salt, time.time() + 600))
        try:
            self.deliver(address, code)
        except (OSError, smtplib.SMTPException, ValueError):
            raise RelayError("Não foi possível enviar o e-mail. Tente novamente mais tarde.", 503) from None

    def verify(self, address, code, client):
        token = None
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            stamp = time.time()
            if not self.limit(db, "verify:" + client, 45, 600):
                raise RelayError("Muitas tentativas. Aguarde para continuar.", 429)
            row = db.execute("SELECT * FROM codes WHERE email=? AND expires>? AND attempts<6", (address, stamp)).fetchone()
            if row:
                if hmac.compare_digest(row["verifier"], digest(row["salt"] + code)):
                    token = secrets.token_urlsafe(32)
                    db.execute("DELETE FROM codes WHERE email=?", (address,))
                    db.execute("DELETE FROM sessions WHERE expires<=?", (stamp,))
                    db.execute("INSERT INTO sessions VALUES(?,?,?)", (digest(token), address, stamp + 86400 * 14))
                else:
                    db.execute("UPDATE codes SET attempts=attempts+1 WHERE email=?", (address,))
        if not token:
            raise RelayError("Código inválido ou expirado.", 401)
        return token

    def account(self, token):
        with self.db() as db:
            row = db.execute("SELECT email FROM sessions WHERE token=? AND expires>?",
                             (digest(token), time.time())).fetchone()
        if not row:
            raise RelayError("Entre com seu e-mail para continuar.", 401)
        return row["email"]

    def signout(self, token):
        with self.db() as db:
            db.execute("DELETE FROM sessions WHERE token=?", (digest(token),))
        with self.condition:
            for job in self.pending.values():
                if job["session"] == digest(token):
                    job["cancelled"] = True
            self.condition.notify_all()

    def pairing(self, email):
        code = secrets.token_hex(5).upper()
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            db.execute("DELETE FROM pairings WHERE email=? OR expires<=?", (email, time.time()))
            db.execute("INSERT INTO pairings VALUES(?,?,?)", (digest(code), email, time.time() + 300))
        return code

    def pair(self, code, label, client):
        token = secrets.token_urlsafe(32)
        identity = secrets.token_hex(16)
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            if not self.limit(db, "pair:" + client, 36, 300):
                raise RelayError("Muitas tentativas de vínculo. Tente novamente em alguns minutos.", 429)
            key = digest(code.strip().upper())
            row = db.execute("SELECT email FROM pairings WHERE code=? AND expires>?", (key, time.time())).fetchone()
            if row:
                db.execute("DELETE FROM pairings WHERE code=?", (key,))
                db.execute("INSERT INTO devices VALUES(?,?,?,?,0)", (identity, digest(token), row["email"], label))
        if not row:
            raise RelayError("Código de dispositivo inválido ou expirado.")
        return {"id": identity, "token": token, "email": row["email"]}

    def devices(self, email):
        with self.db() as db:
            rows = db.execute("SELECT id,label,seen FROM devices WHERE email=? ORDER BY label", (email,)).fetchall()
        stamp = time.time()
        return [{**dict(row), "online": stamp - row["seen"] < ONLINE_FOR} for row in rows]

    def host(self, token, seen=False):
        with self.db() as db:
            row = db.execute("SELECT * FROM devices WHERE token=?", (digest(token),)).fetchone()
            if row and seen:
                db.execute("UPDATE devices SET seen=? WHERE id=?", (time.time(), row["id"]))
        if not row:
            raise RelayError("Dispositivo desvinculado.", 401)
        return row

    def revoke(self, email, identity):
        with self.db() as db:
            db.execute("DELETE FROM devices WHERE email=? AND id=?", (email, identity))
        with self.condition:
            for job in self.pending.values():
                if job["device"] == identity and job["owner"] == email:
                    job["cancelled"] = True
            self.condition.notify_all()

    def forward(self, email, identity, command, session):
        if not isinstance(command.get("action"), str) or command["action"] not in REMOTE_ACTIONS:
            raise RelayError("Ação remota indisponível.", 403)
        with self.condition:
            if not any(device["id"] == identity and device["online"] for device in self.devices(email)):
                raise RelayError("Computador offline ou indisponível.", 409)
            if sum(job["device"] == identity for job in self.pending.values()) >= 8 or len(self.pending) >= 200:
                raise RelayError("Há muitos pedidos em andamento.", 429)
            key = secrets.token_hex(16)
            job = {"device": identity, "owner": email, "session": digest(session), "command": command,
                   "claimed": False, "cancelled": False, "response": None}
            self.pending[key] = job
            self.condition.notify_all()
            try:
                self.condition.wait_for(lambda: job["cancelled"] or job["response"] is not None, REQUEST_TTL)
                if job["cancelled"]:
                    raise RelayError("Dispositivo ou sessão desvinculada.", 401)
                if job["response"] is None:
                    raise RelayError("O computador demorou para responder. Reabra a conversa para conferir.", 504)
                return job["response"]
            finally:
                self.pending.pop(key, None)

    def poll(self, token):
        identity = self.host(token, seen=True)["id"]
        deadline = time.monotonic() + 8
        with self.condition:
            while True:
                self.host(token)
                for key, job in self.pending.items():
                    if job["device"] == identity and not job["claimed"] and not job["cancelled"]:
                        job["claimed"] = True
                        return {"id": key, "command": job["command"]}
                remaining = deadline - time.monotonic()
                if remaining <= 0:
                    return {}
                self.condition.wait(remaining)

    def complete(self, token, key, result):
        identity = self.host(token, seen=True)["id"]
        with self.condition:
            job = self.pending.get(key)
            if job and job["device"] == identity and not job["cancelled"]:
                job["response"] = result
                self.condition.notify_all()


def handler(relay, origin):
    secure = origin.startswith("https://")

    class Handler(BaseHTTPRequestHandler):
        def setup(self):
            super().setup()
            self.connection.settimeout(42)

        def log_message(self, *_args):
            pass

        def respond(self, status, value, kind="application/json", cookie=None):
            if kind == "application/json":
                value = json.dumps(value, ensure_ascii=False).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", kind)
            self.send_header("Content-Length", str(len(value)))
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Content-Type-Options", "nosniff")
            self.send_header("Referrer-Policy", "no-referrer")
            self.send_header("X-Frame-Options", "DENY")
            self.send_header("Content-Security-Policy",
                             "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; "
                             "font-src 'self' data:; img-src 'self' data:; connect-src 'self'; "
                             "manifest-src 'self'; worker-src 'self'; base-uri 'none'; frame-ancestors 'none'")
            if secure:
                self.send_header("Strict-Transport-Security", "max-age=31536000")
            if cookie is not None:
                age = 86400 * 14 if cookie else 0
                self.send_header("Set-Cookie", f"{COOKIE}={cookie}; Max-Age={age}; Path=/; HttpOnly; SameSite=Strict"
                                 + ("; Secure" if secure else ""))
            self.end_headers()
            try:
                self.wfile.write(value)
            except (BrokenPipeError, ConnectionResetError, socket.timeout):
                pass

        def do_GET(self):
            route = urlsplit(self.path).path
            if route in ("/", "/mobile"):
                return self.respond(200, (ASSETS / "editor.html").read_bytes(), "text/html; charset=utf-8")
            if route == "/opus-agent.webmanifest":
                return self.respond(200, MANIFEST)
            if route == "/opus-icon.png":
                return self.respond(200, (ASSETS / "coding-opus-app.png").read_bytes(), "image/png")
            if route == "/opus-worker.js":
                return self.respond(200, b"self.addEventListener('fetch', () => {});", "text/javascript")
            self.respond(404, {"ok": False, "error": "Página indisponível."})

        def do_POST(self):
            try:
                received = self.headers.get("Origin")
                if received and received != origin:
                    raise RelayError("Origem inválida.", 403)
                if self.headers.get_content_type() != "application/json":
                    raise RelayError("Envie JSON.", 415)
                size = int(self.headers.get("Content-Length", "0"))
                if not 0 < size <= 6_000_000:
                    raise RelayError("Pedido fora do limite.", 413)
                body = json.loads(self.rfile.read(size))
                if not isinstance(body, dict):
                    raise ValueError()
                route = urlsplit(self.path).path
                value, cookie = self.dispatch(route, body)
                self.respond(200, value, cookie=cookie)
            except RelayError as error:
                self.respond(error.status, {"ok": False, "error": str(error)})
            except (ValueError, TypeError):
                self.respond(400, {"ok": False, "error": "Pedido inválido."})
            except (sqlite3.Error, OSError):
                self.respond(503, {"ok": False, "error": "Servidor indisponível."})

        def dispatch(self, route, body):
            client = self.client_address[0]
            if route in ("/relay/auth/code", "/relay/auth/verify"):
                raw = body.get("email")
                email = raw.strip().lower() if isinstance(raw, str) else ""
                if len(email) > 254 or not EMAIL_PATTERN.fullmatch(email):
                    raise RelayError("Digite um e-mail válido.")
                if route.endswith("/code"):
                    relay.request_code(email, client)
                    return {"ok": True}, None
                code = body.get("code")
                if not isinstance(code, str) or not re.fullmatch(r"[0-9]{8}", code):
                    raise RelayError("Digite o código de oito dígitos.")
                return {"ok": True, "email": email}, relay.verify(email, code, client)
            if route == "/relay/host/pair":
                code, label = body.get("code"), body.get("label")
                if not isinstance(code, str) or not re.fullmatch(r"[a-fA-F0-9]{10}", code.strip()):
                    raise RelayError("Digite o código de vínculo de dez caracteres.")
                if not isinstance(label, str) or not 1 <= len(label.strip()) <= 80:
                    raise RelayError("Digite um nome para o computador.")
                return {"ok": True, **relay.pair(code, label.strip(), client)}, None
            if route.startswith("/relay/host/"):
                token = self.headers.get("Authorization", "").removeprefix("Bearer ")
                if route.endswith("/poll"):
                    return {"ok": True, **relay.poll(token)}, None
                if route.endswith("/complete") and isinstance(body.get("id"), str) and isinstance(body.get("result"), dict):
                    relay.complete(token, body["id"], body["result"])
                    return {"ok": True}, None
                if route.endswith("/status"):
                    row = relay.host(token)
                    return {"ok": True, "online": time.time() - row["seen"] < ONLINE_FOR}, None
                if route.endswith("/revoke"):
                    row = relay.host(token)
                    relay.revoke(row["email"], row["id"])
                    return {"ok": True}, None
                raise RelayError("Ação desconhecida.", 404)
            cookies = SimpleCookie(self.headers.get("Cookie", ""))
            token = cookies[COOKIE].value if COOKIE in cookies else ""
            email = relay.account(token)
            if route == "/relay/auth/signout":
                relay.signout(token)
                return {"ok": True}, ""
            if route == "/relay/devices":
                return {"ok": True, "email": email, "devices": relay.devices(email)}, None
            if route == "/relay/pairing":
                return {"ok": True, "code": relay.pairing(email)}, None
            identity = body.get("device")
            if isinstance(identity, str) and route == "/relay/revoke":
                relay.revoke(email, identity)
                return {"ok": True}, None
            if isinstance(identity, str) and route == "/relay/workspace" and isinstance(body.get("command"), dict):
                return relay.forward(email, identity, body["command"], token), None
            raise RelayError("Ação desconhecida.", 404)

    return Handler


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--home", type=Path, required=True)
    parser.add_argument("--port", type=int, default=8094)
    parser.add_argument("--origin")
    args = parser.parse_args()
    origin = (args.origin or f"http://127.0.0.1:{args.port}").rstrip("/")
    if not (origin.startswith("https://") or origin == f"http://127.0.0.1:{args.port}"):
        parser.error("Use a origem pública HTTPS ou o endereço local padrão.")
    with ThreadingHTTPServer(("127.0.0.1", args.port), handler(OpusRelay(args.home), origin)) as server:
        print(f"Opus Agent: {origin}/mobile", flush=True)
        server.serve_forever()


if __name__ == "__main__":
    main()

