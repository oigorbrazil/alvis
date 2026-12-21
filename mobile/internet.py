"""Account-scoped, opt-in Android transport. Only encrypted packets leave the PC."""
import base64
import datetime as dt
import gzip
import hashlib
import hmac
import json
import os
import platform
import threading
import time
from urllib.parse import quote

from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.hazmat.primitives.ciphers.aead import AESGCM
from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat
from websockets.sync.client import connect
from bridge import RemoteError

MARK = "|op1|"
COLUMNS = "/rest/v1/devices?select=id,user_id,name,system,seen_at"


def enc(raw):
    return base64.urlsafe_b64encode(raw).decode()


def key_of(row):
    return row["system"].split(MARK, 1)[1].split("|")[0]


def linked(account, owner, desktop):
    session = account.session()
    if not session or (session["user"]["id"], session["device"]) != (owner, desktop):
        raise PermissionError("Entre novamente no Alvis.")
    rows = account.mine(COLUMNS + "&user_id=eq." + quote(owner))
    devices = {r["id"]: r for r in rows if r["user_id"] == owner}
    if desktop not in devices:
        raise PermissionError("Computador desconectado da conta.")
    return devices


def phones(account, owner, desktop):
    return [row for row in linked(account, owner, desktop).values()
            if row["system"].startswith("Android" + MARK)]


class Channel:
    def __init__(self, owner, desktop, phone, key=None):
        self.key = key or ec.generate_private_key(ec.SECP256R1())
        self.public = enc(self.key.public_key().public_bytes(Encoding.X962, PublicFormat.CompressedPoint))
        peer = ec.EllipticCurvePublicKey.from_encoded_point(ec.SECP256R1(), base64.urlsafe_b64decode(key_of(phone)))
        salt = f"opus-v1/{owner}/{desktop}/{phone['id']}".encode()
        prk = hmac.digest(salt, self.key.exchange(ec.ECDH(), peer), "sha256")

        def derive(label):
            return hmac.digest(prk, label + b"\x01", "sha256")

        self.topic = "realtime:opus-" + derive(b"topic").hex()
        self.inbox, self.outbox = AESGCM(derive(b"request")), AESGCM(derive(b"reply"))
        self.seen = {}
        self.frames = {}

    def unpack(self, payload):
        packet = base64.urlsafe_b64decode(payload["data"])
        raw = self.inbox.decrypt(packet[:12], packet[12:], None)
        data = json.loads(raw)
        nonce, now = data["id"], time.time()
        if not isinstance(nonce, str) or len(nonce) != 36 or abs(now - int(data["time"])) > 90:
            raise ValueError("expired")
        if not isinstance(data["body"], dict):
            raise ValueError("invalid")
        # Screen traffic has its own bounded replay window, separate from chat quota.
        frames = data["body"].get("action") == "phone-screen"
        seen = self.frames if frames else self.seen
        if len(seen) >= (1200 if frames else 300):
            for key in [k for k, until in seen.items() if until < now]:
                del seen[key]
        if nonce in seen or len(seen) >= (1200 if frames else 300):
            raise ValueError("duplicate or throttled")
        seen[nonce] = now + 185
        return nonce, data["body"]

    def replies(self, nonce, result):
        raw = json.dumps(result, ensure_ascii=False, separators=(",", ":")).encode()
        if len(raw) > 12000000:
            raw = b'{"error":"Conversa grande demais. Abra no PC."}'
        body = gzip.compress(raw, compresslevel=3)
        size = 120000
        for i in range(0, len(body), size):
            iv = os.urandom(12)
            header = f"{nonce}/{i}/{len(body)}".encode()
            yield {"id": nonce, "offset": i, "total": len(body),
                   "data": enc(iv + self.outbox.encrypt(iv, body[i:i+size], header))}


def publish(ws, topic, event, payload, ref="1"):
    ws.send(json.dumps(dict(topic=topic, event=event, payload=payload, ref=ref)))


def join(service, topic):
    url = service["url"].replace("https://", "wss://") + "/realtime/v1/websocket?vsn=1.0.0&apikey=" + quote(service["key"])
    ws = connect(url, open_timeout=9, close_timeout=1, max_size=220000)
    try:
        publish(ws, topic, "phx_join", {"config": {"broadcast": {"self": False, "ack": False}, "private": False}})
        answer = json.loads(ws.recv(timeout=9))
        if answer["event"] != "phx_reply" or answer["payload"]["status"] != "ok":
            raise OSError("Realtime indisponível")
        return ws
    except Exception:
        ws.close()
        raise


class Internet(threading.Thread):
    def __init__(self, api, account, owner, desktop, phone, key=None):
        super().__init__(daemon=True)
        self.api, self.account, self.owner, self.desktop, self.phone = api, account, owner, desktop, phone
        self.channel = Channel(owner, desktop, phone, key)
        self.stopped = threading.Event()
        self.verified = threading.Event()
        self.status = "Conectando…"
        self.system = (platform.system() + " " + platform.release())[:20]
        self.advert = self.system + MARK + self.channel.public + "|" + phone["id"][:8]

    def check(self):
        rows = linked(self.account, self.owner, self.desktop)
        if rows.get(self.phone["id"], {}).get("system") != self.phone["system"] or self.stopped.is_set():
            raise PermissionError("Acesso encerrado.")

    def announce(self, clear=False):
        path = "/rest/v1/devices?id=eq." + quote(self.desktop) + "&user_id=eq." + quote(self.owner)
        if clear:
            path += "&system=eq." + quote(self.advert)
        self.account.mine(path, {"system": self.system if clear else self.advert,
                         "seen_at": dt.datetime.now(dt.timezone.utc).isoformat()}, "PATCH")

    def serve(self, ws):
        topic = self.channel.topic
        heartbeat = checked_until = 0
        while not self.stopped.is_set():
            if time.monotonic() >= heartbeat:
                self.check()
                self.announce()
                publish(ws, "phoenix", "heartbeat", {}, "2")
                heartbeat = time.monotonic() + 23
                self.status = "Disponível para o celular pela internet."
            try:
                packet = json.loads(ws.recv(timeout=1))
            except TimeoutError:
                continue
            if packet.get("event") in ("phx_error", "phx_close"):
                raise OSError()
            if packet.get("topic") != topic or packet.get("event") != "broadcast":
                continue
            try:
                nonce, data = self.channel.unpack(packet["payload"]["payload"])
            except Exception:
                continue
            # Keep ordinary commands checked individually. Frames share at most
            # four seconds of account verification and still require a live viewer.
            if data.get("action") != "phone-screen" or time.monotonic() >= checked_until:
                self.check()
                checked_until = time.monotonic() + 4
            try:
                result = self.api.request(data)
            except RemoteError as exc:
                result = {"error": str(exc)[:250]}
            except Exception:
                result = {"error": "Confira a execução no computador."}
            for reply in self.channel.replies(nonce, result):
                if self.stopped.is_set():
                    return
                publish(ws, topic, "broadcast", {"type": "broadcast", "event": "reply", "payload": reply}, "3")
            self.status = "Celular conectado · último pedido às " + time.strftime("%H:%M")

    def run(self):
        delay = 2
        try:
            while not self.stopped.is_set():
                try:
                    self.check()
                    self.verified.set()
                    with join(self.account.service(), self.channel.topic) as ws:
                        delay = 2
                        self.serve(ws)
                except PermissionError:
                    self.status = "A conta ou o aparelho foi desconectado."
                    break
                except Exception:
                    self.status = "Sem conexão. Tentando novamente…"
                    self.stopped.wait(delay)
                    delay = min(delay * 2, 45)
        finally:
            self.stopped.set()
            try:
                self.announce(clear=True)
            except Exception:
                pass

    def end(self):
        self.stopped.set()
