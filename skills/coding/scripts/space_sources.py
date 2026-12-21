"""Public data for the spaces, like an index of the central bank or the weather, fetched by the service and not by the site.

The AI writes the addresses once, in fontes.json. The site only reads what was fetched: it cannot choose an address, so what
the person types in it never leaves this computer. Every address has to be public, encrypted and outside the local network.
"""
from concurrent.futures import ThreadPoolExecutor
import datetime as dt
import gzip
import http.client
import ipaddress
import json
import re
import socket
import ssl
import threading
import time
from urllib.parse import quote, urljoin, urlsplit
import zlib

FILE = "fontes.json"
MOST, LIMIT, WAIT, STEPS = 24, 3 * 1024 * 1024, 20, 4
EVERY = {"hora": 3600, "dia": 24 * 3600}
NAME = re.compile(r"[a-z0-9][a-z0-9_-]{0,39}")
HOST = re.compile(r"(?=.{4,253}$)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z][a-z0-9-]{0,61}[a-z0-9]")
DAY = re.compile(r"\{hoje(?:-(\d{1,5}))?(?::([amd/.-]{4,12}))?\}")
KEYS = re.compile(r"(?:^|[?&])(?:api[_-]?key|apikey|appid|access[_-]?token|token|key|secret|password|senha)=", re.IGNORECASE)


class Unreachable(ValueError):
    """The address did not give anything that can be used. The message is for the person and for the AI."""


def declared(text):
    """(how often, {name: address}) from fontes.json, or ValueError that says what is wrong."""
    if not text.strip():
        return "dia", {}
    try:
        data = json.loads(text)
    except ValueError:
        raise ValueError(f"O {FILE} não é um JSON válido.") from None
    sources = data.get("fontes") if isinstance(data, dict) else None
    if not isinstance(sources, dict) or len(sources) > MOST:
        raise ValueError(f"O {FILE} precisa de um objeto fontes com até {MOST} endereços.")
    for name, url in sources.items():
        if not NAME.fullmatch(name):
            raise ValueError(f"A fonte {name[:40]!r} precisa de um nome com letras minúsculas, números e hifens.")
        if not isinstance(url, str):
            raise ValueError(f"A fonte {name} precisa ser um endereço.")
        try:
            checked(dated(url))
        except Unreachable as error:
            raise ValueError(f"{name}: {error}") from None
    every = data.get("atualizar")
    return every if every in EVERY else "dia", sources


def dated(url, today=None):
    """Put the day in the address: {hoje}, {hoje-365} and, with another order, {hoje-365:dd/mm/aaaa}."""
    today = today or dt.date.today()

    def day(found):
        one = today - dt.timedelta(days=min(int(found[1] or 0), 36500))
        return (found[2] or "aaaa-mm-dd").replace("aaaa", f"{one.year:04}").replace("mm", f"{one.month:02}").replace("dd", f"{one.day:02}")

    return DAY.sub(day, url)


def checked(url):
    try:
        parts = urlsplit(url.strip())
        port = parts.port
    except ValueError:
        raise Unreachable("o endereço não é válido.") from None
    host = (parts.hostname or "").lower()
    if parts.scheme != "https" or port not in (None, 443) or parts.username or len(url) > 1500 or re.search(r"[\s\"<>\\{}]", url.strip()):
        raise Unreachable("use um endereço público que comece com https://.")
    if not HOST.fullmatch(host) or host.endswith((".localhost", ".local", ".internal", ".lan", ".home", ".corp", ".test")):
        raise Unreachable("use o nome de um site público.")
    if KEYS.search("?" + parts.query):
        raise Unreachable("esta fonte pede uma chave. Use uma fonte aberta.")
    return parts


class Direct(http.client.HTTPSConnection):
    """Connects to the address that was checked, so a name cannot point to this network after the check."""

    def connect(self):
        try:
            places = socket.getaddrinfo(self.host, 443, type=socket.SOCK_STREAM)
        except OSError:
            raise Unreachable("o site não foi encontrado.") from None
        if not places or any(not ipaddress.ip_address(place[4][0].split("%")[0]).is_global for place in places):
            raise Unreachable("o endereço não é público.")
        problem = None
        for family, kind, protocol, _name, place in places:
            link = socket.socket(family, kind, protocol)
            try:
                link.settimeout(self.timeout)
                link.connect(place)
                self.sock = self._context.wrap_socket(link, server_hostname=self.host)
                return
            except OSError as error:
                link.close()
                problem = error
        raise problem


def unpack(body, coding):
    if coding not in ("gzip", "deflate"):
        return body
    reader = zlib.decompressobj(31 if coding == "gzip" else 15)
    return reader.decompress(body, LIMIT + 1)


class Busy(Unreachable):
    """A passing problem of the site, worth one more try."""


def fetch(url):
    """What is at a public address: JSON already read, or text."""
    try:
        return once(url)
    except Busy:
        time.sleep(1)
        return once(url)


def once(url):
    until = time.monotonic() + WAIT
    for _step in range(STEPS):
        parts = checked(url)
        link = Direct(parts.hostname, timeout=max(1, until - time.monotonic()), context=ssl.create_default_context())
        try:
            link.request("GET", quote(parts.path or "/", safe="/%:@!$&'()*+,;=~-._") + ("?" + quote(parts.query, safe="/%:@!$&'()*+,;=~-._?") if parts.query else ""),
                         headers={"User-Agent": "Alvis/1.0", "Accept": "application/json, text/csv, application/xml;q=0.9, text/*;q=0.8", "Accept-Encoding": "gzip", "Cache-Control": "no-cache"})
            answer = link.getresponse()
            if answer.status in (301, 302, 303, 307, 308) and answer.headers.get("Location"):
                url = urljoin(url, answer.headers["Location"])
                continue
            if answer.status != 200:
                raise (Busy if answer.status in (304, 408, 429) or answer.status >= 500 else Unreachable)(f"o site respondeu com o erro {answer.status}.")
            body = bytearray()
            while piece := answer.read(65536):
                body += piece
                if len(body) > LIMIT:
                    raise Unreachable("a resposta é grande demais. Peça um período menor.")
                if time.monotonic() > until:
                    raise Unreachable("o site demorou demais para responder.")
            body = unpack(bytes(body), (answer.headers.get("Content-Encoding") or "").lower())
            if len(body) > LIMIT:
                raise Unreachable("a resposta é grande demais. Peça um período menor.")
            return understood(body, answer.headers.get_content_type(), answer.headers.get_content_charset())
        except (OSError, http.client.HTTPException, zlib.error, gzip.BadGzipFile):
            raise Busy("o site não respondeu.") from None
        finally:
            link.close()
    raise Unreachable("o endereço redireciona sem parar.")


def understood(body, kind, charset):
    if kind.startswith(("image/", "audio/", "video/", "font/")) or b"\0" in body[:1000]:
        raise Unreachable("a resposta não é texto nem JSON.")
    try:
        text = body.decode("utf-8-sig")
    except UnicodeDecodeError:
        try:
            text = body.decode(charset if charset and "utf" not in charset else "cp1252", "replace")
        except LookupError:
            text = body.decode("cp1252", "replace")
    try:
        return json.loads(text)
    except ValueError:
        if kind == "application/json" or not text.strip():
            raise Unreachable("a resposta veio vazia ou incompleta.") from None
        if kind == "text/html":
            raise Unreachable("o endereço abre uma página, não dados.") from None
        return text


def collect(sources, before=None):
    """Fetch everything side by side. What fails keeps the last good answer, with the day it came from."""
    before = (before or {}).get("fontes") or {}
    when = dt.datetime.now(dt.timezone.utc).isoformat(timespec="seconds")

    def one(pair):
        name, url = pair
        try:
            return name, {"endereco": url, "atualizado": when, "erro": "", "dados": fetch(dated(url))}
        except Unreachable as error:
            old = before.get(name) or {}
            kept = old if old.get("endereco") == url else {}
            return name, {"endereco": url, "atualizado": kept.get("atualizado", ""), "erro": str(error), "dados": kept.get("dados")}

    if not sources:
        return {"tentado": when, "atualizado": when, "fontes": {}}
    with ThreadPoolExecutor(min(8, len(sources))) as many:
        found = dict(many.map(one, sources.items()))
    good = any(not each["erro"] for each in found.values())
    return {"tentado": when, "atualizado": when if good else (max((each["atualizado"] for each in found.values()), default="")), "fontes": found}


def due(every, sources, kept):
    """Whether it is time to fetch again. A site that changed its addresses does not wait for the next day."""
    if not sources:
        return False
    held = (kept or {}).get("fontes") or {}
    tried = age(kept, "tentado")
    if {name: one.get("endereco") for name, one in held.items()} != sources:
        return True
    return tried > 900 and age(kept, "atualizado") >= EVERY[every]


def age(kept, key):
    try:
        return (dt.datetime.now(dt.timezone.utc) - dt.datetime.fromisoformat((kept or {})[key])).total_seconds()
    except (KeyError, TypeError, ValueError):
        return float("inf")


def sample(value, limit=420):
    """Enough of an answer for the AI to see its shape."""
    text = value if isinstance(value, str) else json.dumps(value, ensure_ascii=False)
    return text if len(text) <= limit else text[:limit] + "…"


class Keeper:
    """Runs one update at a time for each space."""

    def __init__(self):
        self.lock, self.busy = threading.Lock(), {}

    def run(self, key, work, wait=False):
        with self.lock:
            done = self.busy.get(key)
            if done is None:
                done = self.busy[key] = threading.Event()

                def whole():
                    try:
                        work()
                    finally:
                        with self.lock:
                            self.busy.pop(key, None)
                        done.set()

                threading.Thread(target=whole, daemon=True).start()
        if wait:
            done.wait(WAIT + 10)

    def __contains__(self, key):
        with self.lock:
            return key in self.busy
