"""The sites of the spaces: their files on this computer and the address where the browser opens them.

Each site has an address of its own, like http://clientes.localhost:47821/, so it can neither read another space nor
reach the service of the app. What a model wrote only runs there, in the browser, without access to the internet.
"""
import contextlib
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import tempfile
import threading
import time
from urllib.parse import unquote
import urllib.request

import orchestrate as runner
from agent_trash import remove_folder
import space_sources

PORTS = range(47821, 47841)
DATA, META, HELPER, ICON = "dados.json", "espaco.json", "espaco.js", "icone.svg"
FRAME = ("<!doctype html><style>html,body{margin:0;height:100%;background:transparent}img{display:block;width:100%;height:100%;object-fit:contain}</style>"
         f"<img src='/{ICON}'>")
FILES, SIZE, DATA_SIZE = 200, 24 * 1024 * 1024, 4 * 1024 * 1024
TYPES = {".html": "text/html; charset=utf-8", ".css": "text/css; charset=utf-8", ".js": "text/javascript; charset=utf-8",
         ".mjs": "text/javascript; charset=utf-8", ".json": "application/json; charset=utf-8", ".txt": "text/plain; charset=utf-8",
         ".csv": "text/csv; charset=utf-8", ".svg": "image/svg+xml", ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg",
         ".webp": "image/webp", ".gif": "image/gif", ".ico": "image/x-icon", ".woff2": "font/woff2", ".woff": "font/woff"}
POLICY = ("default-src 'self' 'unsafe-inline' data: blob:; connect-src 'self'; object-src 'none'; base-uri 'self'; "
          "form-action 'self'; frame-ancestors 'none'")
SLUG = re.compile(r"[a-z0-9](?:[a-z0-9-]{0,46}[a-z0-9])?")
BROWSERS = ("Microsoft/Edge/Application/msedge.exe", "Google/Chrome/Application/chrome.exe")

# What every page uses to keep its data and to read what the service brought from the internet. It also shows a new version
# as soon as the AI finishes one.
SCRIPT = """(() => {
  const revisao = "@REVISAO@";
  let fila = Promise.resolve(), barra, lido;
  function aviso(texto, botao) {
    if (!texto) { barra?.remove(); barra = null; return; }
    if (!barra) {
      barra = document.createElement("div");
      barra.setAttribute("role", "status");
      barra.style.cssText = "position:fixed;left:50%;bottom:20px;transform:translateX(-50%);z-index:2147483647;display:flex;gap:12px;align-items:center;max-width:calc(100vw - 32px);box-sizing:border-box;padding:10px 16px;border-radius:12px;background:#1f1e1b;color:#faf9f5;font:14px/1.4 system-ui,sans-serif;box-shadow:0 8px 30px rgb(0 0 0/.3)";
      document.body.append(barra);
    }
    barra.textContent = texto;
    if (botao) {
      const b = document.createElement("button");
      b.textContent = "Recarregar"; b.onclick = () => location.reload();
      b.style.cssText = "border:0;border-radius:8px;padding:6px 12px;background:#faf9f5;color:#1f1e1b;font:inherit;cursor:pointer";
      barra.append(b);
    }
  }
  async function enviar(texto) {
    let r;
    try { r = await fetch("/dados.json", { method: "PUT", headers: { "Content-Type": "application/json", "X-Espaco": revisao }, body: texto }); }
    catch { aviso("Não salvou: abra o Alvis e tente de novo."); throw new Error("O Alvis está fechado."); }
    if (r.status === 409) { aviso("Este espaço mudou. Recarregue para continuar.", true); throw new Error("O espaço mudou."); }
    if (!r.ok) { aviso("Não foi possível salvar os dados."); throw new Error("Não salvou."); }
    aviso("");
  }
  window.espaco = {
    async ler(padrao = null) {
      const r = await fetch("/dados.json", { cache: "no-store" });
      return r.ok ? r.json() : padrao;
    },
    salvar(dados) {
      const texto = JSON.stringify(dados);
      const envio = fila.catch(() => {}).then(() => enviar(texto));
      fila = envio;
      envio.catch(() => {});
      return envio;
    },
    async internet() {
      const r = await fetch("/_internet", { cache: "no-store" });
      const tudo = r.ok ? await r.json() : { atualizado: "", fontes: {} };
      lido = tudo.marca;
      return tudo;
    },
    async atualizar() {
      let r;
      try { r = await fetch("/_atualizar", { method: "POST", headers: { "Content-Type": "application/json", "X-Espaco": revisao }, body: "{}" }); }
      catch { aviso("Não atualizou: abra o Alvis e tente de novo."); throw new Error("O Alvis está fechado."); }
      if (!r.ok) throw new Error("Não foi possível atualizar agora.");
      aviso("");
      return window.espaco.internet();
    },
  };
  setInterval(async () => {
    try {
      const r = await fetch("/_espaco", { cache: "no-store" });
      if (!r.ok) return;
      const agora = await r.json();
      if (agora.revisao === revisao && (lido === undefined || agora.internet === lido)) return;
      const campo = document.activeElement;
      if (campo && /^(INPUT|TEXTAREA|SELECT)$/.test(campo.tagName) || document.querySelector("dialog[open]")) aviso(agora.revisao === revisao ? "Há dados novos neste espaço." : "Há uma versão nova deste espaço.", true);
      else location.reload();
    } catch { /* the app is closed: saving tells it */ }
  }, 4000);
})();
"""


class Unusable(ValueError):
    """What came out is not a site that can be opened."""


def collect(folder):
    """The files of a site that may be shown, checked one by one. Links to other places never count."""
    found, size = {}, 0
    for base, folders, names in os.walk(folder):
        folders[:] = [name for name in folders if not name.startswith(".") and not runner_link(Path(base, name))]
        for name in names:
            path = Path(base, name)
            if name.startswith(".") or path.suffix.lower() not in TYPES or runner_link(path):
                continue
            size += path.stat().st_size
            if len(found) >= FILES or size > SIZE:
                raise Unusable("O site ficou grande demais.")
            found[path.relative_to(folder).as_posix()] = path.read_bytes()
    if not found.get("index.html", b"").strip():
        raise Unusable("A IA terminou sem criar a página.")
    if DATA in found:
        try:
            json.loads(found[DATA].decode("utf-8-sig"))
        except ValueError:
            raise Unusable("Os dados do site vieram em um formato que não abre.") from None
    return found


def sources_of(folder):
    """(how often, {name: address}) that the site in this folder reads from the internet."""
    try:
        return space_sources.declared((Path(folder) / space_sources.FILE).read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeDecodeError):
        return "dia", {}


def runner_link(path):
    return path.is_symlink() or getattr(path, "is_junction", lambda: False)()


def browser():
    if os.environ.get("OPUS_SPACE_PREVIEW") == "0":
        return None
    for root in filter(None, (os.environ.get(key) for key in ("ProgramFiles(x86)", "ProgramFiles", "LOCALAPPDATA"))):
        for name in BROWSERS:
            if Path(root, name).is_file():
                return Path(root, name)
    return None


# Only the temporary preview origin receives this listener, before any site script.
PREVIEW_LISTENER = b"""<script>(()=>{
  let sent = false;
  function report(reason) {
    if (sent || !reason) return;
    sent = true;
    fetch('/_preview_error', {method:'POST', body:String(reason).slice(0,200),
      keepalive:true}).catch(()=>{});
  }
  addEventListener('error', e=>report(e.error || e.message));
  addEventListener('unhandledrejection', e=>report(e.reason || 'Unhandled rejection'));
})();</script>"""


@contextlib.contextmanager
def preview_server(sites, identity, slug):
    revision = sites.find(slug)
    if not revision or revision[0] != identity:
        raise OSError("Space unavailable")
    errors = []
    with Server(("127.0.0.1", 0), handler(sites, 0, (slug, revision, errors))) as server:
        thread = threading.Thread(target=server.serve_forever, args=(0.1,), daemon=True)
        thread.start()
        try:
            yield f"http://{slug}.localhost:{server.server_port}/", revision, errors
        finally:
            server.shutdown()
            thread.join()


class SpaceSites:
    def __init__(self, home, find):
        """`find(slug)` tells which space has that address: its id and its revision."""
        self.home, self.find = Path(home), find
        self.mark = hashlib.sha256(str(self.home.resolve()).encode()).hexdigest()[:20]
        self.lock, self.starting = threading.RLock(), threading.Lock()
        self.server, self.port, self.seen = None, 0, float("-inf")
        self.shooting, self.tried, self.faults = set(), {}, {}
        self.keeper, self.looked = space_sources.Keeper(), {}

    # --- Files --------------------------------------------------------------------------------------

    def folder(self, identity, *inside):
        return self.home.joinpath(identity, *inside)

    def made(self, identity):
        return (self.folder(identity, "site") / "index.html").is_file()

    def data(self, identity):
        with contextlib.suppress(OSError):
            return hashlib.sha256((self.folder(identity, "site") / DATA).read_bytes()).hexdigest()
        return ""

    def draft(self, identity, request, meta):
        """A copy to work on, so the site stays in use and a failure never reaches it."""
        self.clean(identity)
        self.looked.pop(identity, None)
        draft = self.folder(identity, "rascunho-" + hashlib.sha256(request.encode()).hexdigest()[:8])
        with self.lock:
            if self.made(identity):
                shutil.copytree(self.folder(identity, "site"), draft)
            else:
                draft.mkdir(parents=True)
        (draft / META).write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
        return draft

    def clean(self, identity):
        for old in (*self.folder(identity).glob("rascunho-*"), self.folder(identity, "pergunta")):
            with contextlib.suppress(OSError):  # a run that was just stopped may still hold it
                remove_folder(old)
        for old in self.folder(identity).glob("conferido-*"):
            with contextlib.suppress(OSError):
                old.unlink()

    def take(self, identity, draft, data_before):
        """Put the draft in place. Returns whether anything changed and whether the person's own data was kept over the new one."""
        files = collect(draft)
        site = self.folder(identity, "site")
        with self.lock:
            current = collect(site) if self.made(identity) else {}
            kept = False
            if current and self.data(identity) != data_before:  # typed in the site while the AI was working
                kept = files.get(DATA) != current.get(DATA)
                files[DATA] = current[DATA]
            if {**files, META: b""} == {**current, META: b""}:
                return False, False
            fresh = self.folder(identity, "novo")
            remove_folder(fresh)
            for name, content in files.items():
                (fresh / name).parent.mkdir(parents=True, exist_ok=True)
                (fresh / name).write_bytes(content)
            if current:
                old = self.folder(identity, "anterior")
                remove_folder(old)
                site.rename(old)
            try:
                fresh.rename(site)
            except OSError:
                if current:
                    old.rename(site)
                raise
        return True, kept

    def back(self, identity, data_after):
        """Return to the version before. What the person typed since then stays."""
        with self.lock:
            site, old = self.folder(identity, "site"), self.folder(identity, "anterior")
            if not old.is_dir():
                return False
            if self.data(identity) != data_after and (site / DATA).is_file():
                shutil.copyfile(site / DATA, old / DATA)
            away = self.folder(identity, "desfeito")
            remove_folder(away)
            site.rename(away)
            old.rename(site)
            with contextlib.suppress(OSError):
                remove_folder(away)
        return True

    # --- The internet -----------------------------------------------------------------------------------

    def internet(self, identity):
        """What was fetched for this site the last time."""
        kept = runner.read_optional_json(self.folder(identity, "internet.json"))
        return kept if isinstance(kept, dict) else {}

    def keep(self, identity, found):
        target = self.folder(identity, "internet.json")
        with self.lock, contextlib.suppress(OSError):
            if target.parent.is_dir():
                fresh = target.with_suffix(".new")
                fresh.write_text(json.dumps(found, ensure_ascii=False), encoding="utf-8")
                os.replace(fresh, target)

    def sources(self, identity):
        try:
            return sources_of(self.folder(identity, "site"))
        except ValueError:
            return "dia", {}

    def refresh(self, identity, wait=False, now=True):
        """Bring the data again. Without `now`, only when the last one is old enough."""
        if not now:
            if time.monotonic() - self.looked.get(identity, float("-inf")) < 60:
                return False
            self.looked[identity] = time.monotonic()
        every, sources = self.sources(identity)
        before = self.internet(identity)
        if not sources or not (space_sources.age(before, "tentado") > 15 if now else space_sources.due(every, sources, before)):
            return False
        self.keeper.run(identity, lambda: self.keep(identity, space_sources.collect(sources, before)), wait)
        return True

    def check(self, identity, draft):
        """Try the addresses of a draft before it goes in place. The answer stays in a file, for whoever asks next."""
        target = self.folder(identity, f"conferido-{draft.name}.json")

        def work():
            try:
                every, sources = sources_of(draft)
                found = {"erro": "", "a_cada": every, "achado": space_sources.collect(sources, self.internet(identity))}
            except ValueError as error:
                found = {"erro": str(error), "a_cada": "dia", "achado": {"fontes": {}}}
            with contextlib.suppress(OSError):
                fresh = target.with_suffix(".new")
                fresh.write_text(json.dumps(found, ensure_ascii=False), encoding="utf-8")
                os.replace(fresh, target)

        self.keeper.run(target.name + identity, work)

    def checked(self, identity, draft):
        target = self.folder(identity, f"conferido-{draft.name}.json")
        found = runner.read_optional_json(target)
        if isinstance(found, dict):
            with contextlib.suppress(OSError):
                target.unlink()
            return found
        return None

    def forget(self, identity):
        with self.lock, contextlib.suppress(OSError):
            remove_folder(self.folder(identity))

    # --- The address ----------------------------------------------------------------------------------

    def start(self):
        """Serve, or find the one that already does: two windows of the app use the same data."""
        with self.starting:
            if self.server:
                return self.port
            self.home.mkdir(parents=True, exist_ok=True)
            kept = self.home / "porta"
            with contextlib.suppress(OSError, ValueError):
                self.port = self.port or int(kept.read_text(encoding="ascii"))
            for port in dict.fromkeys((*((self.port,) if self.port in PORTS else ()), *PORTS)):
                try:
                    self.server = Server(("127.0.0.1", port), handler(self, port))
                except OSError:
                    if self.ours(port):
                        self.port = port
                        return port
                    continue
                threading.Thread(target=self.server.serve_forever, daemon=True).start()
                self.port = port
                with contextlib.suppress(OSError):
                    kept.write_text(str(port), encoding="ascii")
                return port
            self.port = 0
            return 0

    def ours(self, port):
        try:
            request = urllib.request.Request(f"http://127.0.0.1:{port}/", headers={"Host": f"opus.localhost:{port}"})
            opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
            with opener.open(request, timeout=1) as answer:
                return answer.read(64).decode("ascii", "ignore") == self.mark
        except (OSError, ValueError):
            return False

    def address(self, slug):
        port = self.start() if slug else 0
        return f"http://{slug}.localhost:{port}/" if port else ""

    def in_use(self):
        """A site left open in the browser keeps saving after the window of the app is closed."""
        return self.server is not None and time.monotonic() - self.seen < 150  # a hidden tab asks once a minute

    def close(self):
        with self.starting:
            if self.server:
                self.server.shutdown()
                self.server.server_close()
                self.server = None

    # --- The picture ------------------------------------------------------------------------------------

    def picture(self, identity):
        return self.drawn(identity, "previa.png")

    def icon(self, identity):
        """The little drawing that the AI made for the space, if there is one."""
        return self.drawn(identity, "icone.png") if (self.folder(identity, "site") / ICON).is_file() else ("", "")

    def drawn(self, identity, name):
        path = self.folder(identity, name)
        with contextlib.suppress(OSError):
            return str(path), str(path.stat().st_mtime_ns)
        return "", ""

    def shoot(self, identity, slug):
        """Open the site out of sight to have a picture of it and to notice an error in its code."""
        path, program = self.folder(identity, "previa.png"), browser()
        with self.lock:
            if not program or identity in self.shooting or not self.made(identity):
                return
            site = self.folder(identity, "site")
            newest = max((one.stat().st_mtime for one in (site / "index.html", site / DATA, self.folder(identity, "internet.json")) if one.is_file()))
            old = path.is_file() and path.stat().st_mtime >= newest
            if (old or time.monotonic() - self.tried.get(identity, float("-inf")) < 20):
                return
            self.shooting.add(identity)
            self.tried[identity] = time.monotonic()

        def photograph(place, page, size, target, *more):
            shot = Path(place) / target.name
            done = subprocess.run(
                [str(program), "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-extensions",
                 "--disable-sync", "--disable-background-networking", "--disable-component-update", "--hide-scrollbars", "--mute-audio",
                 "--no-proxy-server", f"--window-size={size}", "--virtual-time-budget=3500", *more,
                 f"--user-data-dir={Path(place) / 'perfil'}", f"--screenshot={shot}", page],
                stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=45,
                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            # With an update pending, Edge hands the page to another process and returns at once.
            waited = time.monotonic() + 20
            while done.returncode == 0 and not shot.is_file() and time.monotonic() < waited:
                time.sleep(0.25)
            if shot.is_file():
                time.sleep(0.25)  # the other process may still be writing it
            return shot

        def work():
            try:
                with tempfile.TemporaryDirectory(prefix="opus-espaco-", ignore_cleanup_errors=True) as place, \
                        preview_server(self, identity, slug) as (address, revision, errors):
                    drawing, small = site / ICON, self.folder(identity, "icone.png")
                    images = []
                    if drawing.is_file() and not (small.is_file() and small.stat().st_mtime >= drawing.stat().st_mtime):
                        images.append((photograph(place, address + "_icone", "512,512", small, "--default-background-color=00000000"), small))
                    shot = photograph(place, address, "1280,800", path)
                    images.append((shot, path))
                    with self.lock:
                        if self.find(slug) != revision or not self.made(identity):
                            return
                        for source, target in images:
                            if source.is_file():
                                fresh = target.with_suffix(".new")
                                shutil.copyfile(source, fresh)
                                os.replace(fresh, target)
                        if errors or shot.is_file():
                            self.faults[identity] = errors[0] if errors else ""
            except (OSError, subprocess.SubprocessError):
                pass
            finally:
                self.shooting.discard(identity)

        threading.Thread(target=work, daemon=True).start()


class Server(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = os.name != "nt"  # on Windows it would let two programs share the port

    def server_bind(self):
        if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):
            self.socket.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        self.socket.bind(self.server_address)  # without the reverse DNS lookup of HTTPServer
        self.server_address = self.socket.getsockname()
        self.server_name, self.server_port = self.server_address[:2]


def handler(sites, port, preview=None):
    end = f".localhost:{port}"

    class Handler(BaseHTTPRequestHandler):
        timeout = 30

        def log_message(self, *_args):
            return

        def answer(self, status, body=b"", kind="text/plain; charset=utf-8"):
            self.send_response(status)
            for name, value in (("Content-Type", kind), ("Content-Length", str(len(body))), ("Cache-Control", "no-store"),
                                ("Content-Security-Policy", POLICY), ("X-Content-Type-Options", "nosniff"), ("Referrer-Policy", "no-referrer"),
                                ("Cross-Origin-Resource-Policy", "same-origin")):
                self.send_header(name, value)
            self.end_headers()
            if self.command != "HEAD":
                self.wfile.write(body)

        def space(self):
            """The address names the space. Any other Host is refused, which also stops DNS rebinding."""
            host = (self.headers.get("Host") or "").lower()
            suffix = f".localhost:{self.server.server_port}" if preview else end
            slug = host[:-len(suffix)] if host.endswith(suffix) else ""
            if preview:
                if slug == preview[0] and sites.find(slug) == preview[1]:
                    return preview[1]
                self.answer(404)
                return None
            if slug == "opus" and self.command == "GET":
                self.answer(200, sites.mark.encode())
                return None
            found = sites.find(slug) if SLUG.fullmatch(slug) else None
            if not found:
                self.answer(404, "Este espaço não existe mais.".encode())
            return found

        def do_GET(self):  # noqa: N802
            found = self.space()
            if not found:
                return
            identity, revision = found
            sites.seen = time.monotonic()
            name = unquote(self.path.split("?", 1)[0].split("#", 1)[0]).lstrip("/") or "index.html"
            if name == "_espaco":
                sites.refresh(identity, now=False)  # an open page gets the data of the day by itself
                return self.answer(200, json.dumps({"revisao": str(revision), "internet": sites.drawn(identity, "internet.json")[1]}).encode(), TYPES[".json"])
            if name == "_internet":
                found, mark = sites.internet(identity), sites.drawn(identity, "internet.json")[1]
                declared = sites.sources(identity)[1]
                return self.answer(200, json.dumps({"atualizado": found.get("atualizado", "") if declared else "", "marca": mark, "fontes": {
                    key: {part: one.get(part) for part in ("atualizado", "erro", "dados")} for key, one in (found.get("fontes") or {}).items() if key in declared}},
                    ensure_ascii=False).encode(), TYPES[".json"])
            if name == "_icone":
                return self.answer(200, FRAME.encode(), TYPES[".html"])
            if name == HELPER:
                return self.answer(200, SCRIPT.replace("@REVISAO@", str(revision)).encode(), TYPES[".js"])
            kind = TYPES.get(Path(name).suffix.lower())
            if not kind or "\\" in name or ":" in name or any(part.startswith(".") or not part for part in name.split("/")):
                return self.answer(404)
            site = sites.folder(identity, "site").resolve()
            with sites.lock:
                try:
                    path = (site / name).resolve()
                    body = path.read_bytes() if path.is_relative_to(site) else None
                except (OSError, ValueError):
                    body = None
            if preview and name == "index.html" and body:
                doctype = re.match(br"(?:\xef\xbb\xbf)?\s*(?:<!doctype\s+html[^>]*>)?", body, re.I)
                pos = doctype.end()
                body = body[:pos] + PREVIEW_LISTENER + body[pos:]
            return self.answer(404) if body is None else self.answer(200, body, kind)

        do_HEAD = do_GET  # noqa: N815

        def do_POST(self):  # noqa: N802
            found = self.space()
            if not found:
                return
            identity, revision = found
            sites.seen = time.monotonic()
            try:
                size = int(self.headers.get("Content-Length") or 0)
            except ValueError:
                size = -1
            if not 0 <= size <= 1000:
                self.close_connection = True
                return self.answer(413)
            data = self.rfile.read(size)
            if preview:
                if self.path != "/_preview_error" or self.headers.get("Origin") != "http://" + self.headers["Host"]:
                    return self.answer(403)
                message = data.decode("utf-8", "replace").strip()[:200]
                if message and not preview[2]:
                    preview[2].append(message)
                return self.answer(204)
            if self.path != "/_atualizar" or self.headers.get("Origin") != "http://" + (self.headers.get("Host") or "").lower():
                return self.answer(403)
            if self.headers.get("X-Espaco") != str(revision):
                return self.answer(409)
            sites.refresh(identity, wait=True)
            return self.answer(204)

        def do_PUT(self):  # noqa: N802
            if preview:
                self.close_connection = True
                return self.answer(403)
            found = self.space()
            if not found:
                return
            identity, revision = found
            sites.seen = time.monotonic()
            try:
                size = int(self.headers.get("Content-Length") or 0)
            except ValueError:
                size = 0
            if not 0 < size <= DATA_SIZE:
                self.close_connection = True
                return self.answer(413)
            body = self.rfile.read(size)
            # Only the pages of this very site: another page on the computer has another origin.
            if self.path != "/" + DATA or self.headers.get("Origin") != "http://" + (self.headers.get("Host") or "").lower():
                return self.answer(403)
            if self.headers.get_content_type() != "application/json":
                return self.answer(415)
            if self.headers.get("X-Espaco") != str(revision):
                return self.answer(409)
            try:
                json.loads(body)
            except ValueError:
                return self.answer(400)
            with sites.lock:
                again = sites.find((self.headers.get("Host") or "").lower()[:-len(end)])
                if not again or again[1] != revision or not sites.made(identity):
                    return self.answer(409)
                target = sites.folder(identity, "site") / DATA
                fresh = target.with_name(DATA + ".new")
                fresh.write_bytes(body)
                os.replace(fresh, target)
            return self.answer(204)

    return Handler
