#!/usr/bin/env python3
"""Serve the local Opus Agent app with a per-launch token."""

from __future__ import annotations

import argparse
import json
import sqlite3
import sys
import threading
import time
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import socketserver
from pathlib import Path
from typing import Any, Dict, Tuple

sys.path.insert(0, str(Path(__file__).resolve().parent))
import orchestrate  # noqa: E402  (same folder; local config and provider helpers)
from usage_refresh import UsageRefresh
from account_management import AccountManager
import opus_components
from automations import AutomationError, Automations
import automation_service
import context7_integration
import rtk_integration
from remote_control import stop_legacy_server
from remote_jobs import task_store_home

PAGE = Path(__file__).resolve().parent.parent / "assets" / "editor.html"
MAX_BODY = 1 << 20
# Stop when the page has not pinged for this long (it pings every 20 s), or if it never connects.
IDLE_AFTER_PING = 90
IDLE_BEFORE_FIRST_PING = 600


class LocalHTTPServer(ThreadingHTTPServer):
    """A loopback server that skips HTTPServer's reverse DNS lookup of its own address.

    `HTTPServer.server_bind` calls `socket.getfqdn(host)` only to fill `server_name`; on some
    macOS machines resolving 127.0.0.1 takes tens of seconds and delays every start.
    """

    def server_bind(self) -> None:
        socketserver.TCPServer.server_bind(self)
        host, port = self.server_address[:2]
        self.server_name, self.server_port = host, port


class EditorState:
    def __init__(self, policy_path: Path, token: str) -> None:
        self.policy_path = policy_path
        self.token = token
        self.last_ping = 0.0
        self.started = time.monotonic()
        self.account_lock = threading.Lock()
        self.automation_lock = threading.Lock()
        self.picker_lock = threading.Lock()
        self.integration_lock = threading.Lock()
        self.usage_refresh = UsageRefresh(policy_path)
        self.agent_usage_refresh = UsageRefresh(policy_path)
        self.account_manager = AccountManager(policy_path)
        self.library = None
        self.library_lock = threading.Lock()
        self.components_lock = threading.Lock()
        self.agent_lock = threading.Lock()
        self.workspace = None
        self.device = None

    def agent_action(self, path: str, body: Dict[str, Any]) -> Dict[str, Any]:
        from agent_device import AgentDevice
        from agent_workspace import AgentWorkspace

        with self.agent_lock:
            if self.workspace is None:
                self.workspace = AgentWorkspace(self.policy_path)
                self.device = AgentDevice(self.policy_path, self.workspace)
                self.device.start()
            if path == "/api/agent-device":
                return self.device.action(body)
        return self.workspace.action(body)

    def library_action(self, body: Dict[str, Any]) -> Dict[str, Any]:
        try:
            with self.library_lock:
                if self.library is None:
                    from knowledge_library import KnowledgeLibrary
                    self.library = KnowledgeLibrary(self.policy_path)
            return self.library.action(body)
        except opus_components.ComponentError as error:
            return {"ok": False, "error": str(error)}

    def component_action(self, body: Dict[str, Any]) -> Dict[str, Any]:
        try:
            with self.components_lock:
                return opus_components.manage(body.get("name"), body.get("action"))
        except (OSError, opus_components.ComponentError) as error:
            return {"ok": False, "error": str(error)}

    def updates(self) -> Dict[str, Any]:
        """Compare the installed skill with GitHub (read-only)."""
        import updates

        try:
            return {"ok": True, **updates.check()}
        except updates.UpdateError as error:
            return {"ok": False, "error": str(error)}

    def pick_folder(self, body: Dict[str, Any]) -> Dict[str, Any]:
        """Open this computer's folder dialog (the page cannot read full paths itself)."""
        import folder_picker

        if not self.picker_lock.acquire(blocking=False):
            return {"ok": False, "error": "A janela de pastas já está aberta."}
        try:
            initial = body.get("initial") if isinstance(body.get("initial"), str) else None
            return {"ok": True, "path": folder_picker.pick_folder(initial)}
        except folder_picker.PickerError as error:
            return {"ok": False, "error": str(error)}
        finally:
            self.picker_lock.release()

    def apply_update(self) -> Dict[str, Any]:
        """Replace the installed skill's outdated files with GitHub's, each checked by hash first."""
        import updates

        try:
            return {"ok": True, **updates.apply()}
        except updates.UpdateError as error:
            return {"ok": False, "error": str(error)}

    def automations(self) -> Dict[str, Any]:
        home = task_store_home(self.policy_path)
        try:
            store = Automations(home)
            return {"ok": True, "automations": store.listed(), "running": automation_service.running(home),
                    "projectPaths": store.config().get("projects", {})}
        except (OSError, ValueError, AutomationError, sqlite3.Error) as error:
            return {"ok": False, "error": str(error)}

    def automation_action(self, body: Dict[str, Any]) -> Dict[str, Any]:
        """Manage saved schedules, the local scheduler, and execution history."""
        home = task_store_home(self.policy_path)
        action, automation_id = body.get("action"), body.get("id")
        data = body.get("data") if isinstance(body.get("data"), dict) else {}
        try:
            if action in ("start-scheduler", "stop-scheduler"):
                with self.automation_lock:
                    if action == "start-scheduler":
                        automation_service.start(self.policy_path)
                    else:
                        automation_service.stop(home)
                return self.automations()
            store = Automations(home)
            if action == "create":
                store.create(data)
            elif action == "edit":
                store.edit(str(automation_id), data)
            elif action == "remove":
                store.remove(str(automation_id))
            elif action == "run":
                if not automation_service.running(home):
                    raise AutomationError("Ligue o agendador na aba Automações para executar este pedido.")
                store.request_run(str(automation_id))
            elif action == "runs":
                return {"ok": True, "runs": store.runs(str(automation_id), 30)}
            else:
                raise AutomationError("Ação desconhecida.")
        except (OSError, ValueError, KeyError, TypeError, AutomationError, sqlite3.Error) as error:
            return {"ok": False, "error": str(error)}
        return self.automations()

    def accounts(self) -> Dict[str, Any]:
        try:
            return self.account_manager.snapshot()
        except orchestrate.PlanError as error:
            return {"ok": False, "error": str(error)}

    def models(self) -> Dict[str, Any]:
        try:
            return {"ok": True, "catalog": orchestrate.model_catalog(self.policy_path)}
        except (OSError, orchestrate.PlanError) as error:
            return {"ok": False, "error": str(error)}

    def clis(self) -> Dict[str, Any]:
        try:
            return {"ok": True, "clis": orchestrate.detect_clis()}
        except (OSError, orchestrate.PlanError) as error:
            return {"ok": False, "error": str(error)}

    def usage(self) -> Dict[str, Any]:
        try:
            return {"ok": True, "value": self.usage_refresh.refresh(["claude", "codex"])}
        except (OSError, orchestrate.PlanError) as error:
            return {"ok": False, "error": str(error)}

    def agent_usage(self) -> Dict[str, Any]:
        from agent_usage import snapshot
        try:
            return {"ok": True, **snapshot(self.agent_usage_refresh.refresh(["codex", "claude"], cli_accounts=True))}
        except (OSError, orchestrate.PlanError) as error:
            return {"ok": False, "error": str(error)}

    def order_accounts(self, provider: Any, names: Any) -> Dict[str, Any]:
        if not isinstance(names, list) or not all(isinstance(name, str) for name in names):
            return {"ok": False, "error": "names must be a list of account names"}
        try:
            with self.account_lock:
                orchestrate.order_accounts(self.policy_path, provider, names)
        except orchestrate.PlanError as error:
            return {"ok": False, "error": str(error)}
        return self.accounts()

def make_handler(state: EditorState, port: int):
    allowed_hosts = {f"127.0.0.1:{port}", f"localhost:{port}"}

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_args: Any) -> None:  # keep the background process silent
            return

        def _send(self, status: int, body: bytes, content_type: str) -> None:
            self.send_response(status)
            self.send_header("Content-Type", content_type)
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Content-Type-Options", "nosniff")
            self.end_headers()
            self.wfile.write(body)

        def _json(self, status: int, payload: Dict[str, Any]) -> None:
            self._send(status, json.dumps(payload, ensure_ascii=False).encode("utf-8"), "application/json")

        def _guard(self, api: bool) -> bool:
            # Host check blocks DNS rebinding; the token keeps other local pages out of the API.
            if self.headers.get("Host") not in allowed_hosts:
                self._json(403, {"error": "forbidden host"})
                return False
            if api and self.headers.get("X-Coding-Opus-Token") != state.token:
                self._json(401, {"error": "bad token"})
                return False
            return True

        def do_GET(self) -> None:  # noqa: N802
            path = self.path.split("?", 1)[0]
            if path in ("/", "/index.html"):
                if self._guard(api=False):
                    self._send(200, PAGE.read_bytes(), "text/html; charset=utf-8")
                return
            if not self._guard(api=True):
                return
            try:
                if path == "/api/models":
                    self._json(200, state.models())
                elif path == "/api/app-preferences":
                    from app_preferences import preferences
                    self._json(200, preferences())
                elif path == "/api/clis":
                    self._json(200, state.clis())
                elif path == "/api/automations":
                    self._json(200, state.automations())
                elif path == "/api/updates":
                    self._json(200, state.updates())
                elif path == "/api/accounts":
                    self._json(200, state.accounts())
                elif path == "/api/usage":
                    self._json(200, state.usage())
                elif path == "/api/agent-usage":
                    self._json(200, state.agent_usage())
                elif path == "/api/integrations/context7":
                    self._json(200, context7_integration.status())
                elif path == "/api/integrations/rtk":
                    self._json(200, rtk_integration.status())
                elif path == "/api/components":
                    self._json(200, opus_components.status())
                elif path == "/api/ping":
                    state.last_ping = time.monotonic()
                    self._json(200, {"ok": True})
                else:
                    self._json(404, {"error": "not found"})
            except orchestrate.PlanError as error:
                self._json(500, {"error": str(error)})

        def do_POST(self) -> None:  # noqa: N802
            if not self._guard(api=True):
                return
            path = self.path.split("?", 1)[0]
            if path not in ("/api/accounts/order", "/api/accounts/manage", "/api/library",
                            "/api/automations", "/api/updates", "/api/pick-folder", "/api/integrations/context7", "/api/integrations/rtk",
                            "/api/components", "/api/agent-workspace", "/api/agent-device", "/api/app-preferences"):
                self._json(404, {"error": "not found"})
                return
            try:
                length = int(self.headers.get("Content-Length") or 0)
            except ValueError:
                self._json(400, {"ok": False, "error": "body size"})
                return
            if length <= 0 or length > MAX_BODY * 2:
                self._json(413, {"ok": False, "error": "body size"})
                return
            try:
                body = json.loads(self.rfile.read(length).decode("utf-8"))
            except ValueError:
                body = None
            body = body if isinstance(body, dict) else {}
            if path == "/api/app-preferences":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                from app_preferences import preferences
                try:
                    self._json(200, preferences(body))
                except (OSError, ValueError) as error:
                    self._json(400, {"ok": False, "error": str(error)})
                return
            if path in ("/api/agent-workspace", "/api/agent-device"):
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                try:
                    self._json(200, state.agent_action(path, body))
                except (OSError, ValueError, sqlite3.Error):
                    self._json(503, {"ok": False, "error": "O Opus Agent não conseguiu abrir os dados locais."})
                return
            if path == "/api/automations":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                self._json(200, state.automation_action(body))
                return
            if path == "/api/components":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                self._json(200, state.component_action(body))
                return
            if path == "/api/integrations/context7":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                with state.integration_lock:
                    self._json(200, context7_integration.configure(body.get("client")))
                return
            if path == "/api/integrations/rtk":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                with state.integration_lock:
                    self._json(200, rtk_integration.change(body.get("client"), body.get("action")))
                return
            if path == "/api/pick-folder":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                self._json(200, state.pick_folder(body))
                return
            if path == "/api/updates":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                self._json(200, state.apply_update())
                return
            if path == "/api/library":
                if self.headers.get_content_type() != "application/json":
                    self._json(415, {"ok": False, "error": "application/json required"})
                    return
                self._json(200, state.library_action(body))
                return
            if path == '/api/accounts/manage':
                self._json(200, state.account_manager.action(body))
                return
            if path == "/api/accounts/order":
                self._json(200, state.order_accounts(body.get("provider"), body.get("names")))
                return

    return Handler


def serve(policy_path: Path, port: int, token: str) -> None:
    state = EditorState(policy_path, token)
    server = LocalHTTPServer(("127.0.0.1", port), make_handler(state, port))

    def watchdog() -> None:
        while True:
            time.sleep(5)
            now = time.monotonic()
            idle = now - state.last_ping if state.last_ping else now - state.started
            limit = IDLE_AFTER_PING if state.last_ping else IDLE_BEFORE_FIRST_PING
            active_chat = False
            if state.workspace is not None:
                try:
                    state.workspace.sync_conversations()
                    active_chat = state.workspace.has_pending()
                except (OSError, ValueError, sqlite3.Error) as error:
                    print(str(error), file=sys.stderr, flush=True)
            if idle > limit and not active_chat and not any(
                    job['state'] == 'pending' for job in state.account_manager.jobs.values()):
                server.shutdown()
                return

    def retire_legacy_panel() -> None:
        with state.automation_lock:
            try:
                if stop_legacy_server(task_store_home(policy_path)):
                    automation_service.start(policy_path)
            except (OSError, AutomationError, sqlite3.Error) as error:
                print(str(error), file=sys.stderr, flush=True)

    threading.Thread(target=retire_legacy_panel, daemon=True).start()
    threading.Thread(target=watchdog, daemon=True).start()
    try:
        server.serve_forever()
    finally:
        state.account_manager.close()


SANDBOX_BLOCKED = (
    "O sandbox de quem rodou o comando bloqueou o servidor local do editor (127.0.0.1). "
    "Abra o app Opus Agent fora do chat (Launchpad, Spotlight, menu Iniciar ou de aplicativos), "
    "ou rode o comando fora do sandbox."
)
CODEX_SANDBOX_HINT = (
    " No Codex: aprove rodar o comando fora do sandbox ou habilite network_access na seção "
    "[sandbox_workspace_write] de ~/.codex/config.toml."
)


def sandbox_blocked(cause: object) -> bool:
    """A local bind or connect refused by a sandbox (Codex's seatbelt, Claude Code's sandbox...),
    not a busy port: EPERM/EACCES, as an exception or in the server's error output."""
    import errno

    if isinstance(cause, OSError):
        return cause.errno in (errno.EPERM, errno.EACCES)
    text = str(cause)
    return "Operation not permitted" in text or "PermissionError" in text or "Permission denied" in text


def sandbox_message() -> str:
    import os

    codex = bool(os.environ.get("CODEX_SANDBOX") or os.environ.get("CODEX_SANDBOX_NETWORK_DISABLED"))
    return SANDBOX_BLOCKED + (CODEX_SANDBOX_HINT if codex else "")


def launch(policy_path: Path, open_browser: bool) -> Dict[str, Any]:
    """Start the server as a detached process, wait until it answers, and open the page."""
    import os
    import secrets
    import socket
    import subprocess

    token = secrets.token_urlsafe(24)
    log_path = policy_path.parent / "editor-server.log"
    try:
        policy_path.parent.mkdir(parents=True, exist_ok=True)
        log = log_path.open("ab")
        start = log.tell()
    except OSError:
        log, start = None, 0
    options: Dict[str, Any] = {"stdin": subprocess.DEVNULL, "stdout": subprocess.DEVNULL,
                               "stderr": log if log is not None else subprocess.DEVNULL}

    def failed() -> SystemExit:
        try:
            with log_path.open("rb") as handle:  # only what this launch wrote, not older runs
                handle.seek(start)
                tail = handle.read().decode("utf-8", errors="replace").strip().splitlines()[-6:]
        except OSError:
            tail = []
        if sandbox_blocked("\n".join(tail)):
            return SystemExit(sandbox_message())
        return SystemExit("the editor server did not start" + (": " + " | ".join(tail) if tail else ""))

    if os.name == "nt":
        options["creationflags"] = 0x00000008 | 0x00000200 | 0x08000000  # detached, new group, no window
    else:
        options["start_new_session"] = True
    def start_server() -> Tuple[int, Any]:
        deadline = time.monotonic() + 30  # slow CI machines can take a while to bind
        for _attempt in range(3):
            # The port is free when probed but released before the server binds it; another process
            # can take it in between, and the server then exits at once. Try again on a fresh port.
            try:
                with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as probe:
                    probe.bind(("127.0.0.1", 0))
                    port = probe.getsockname()[1]
            except OSError as error:
                if sandbox_blocked(error):
                    raise SystemExit(sandbox_message()) from error
                raise
            command = [sys.executable, str(Path(__file__).resolve()), "--policy", str(policy_path),
                       "--port", str(port), "--token=" + token]  # a token may start with "-"
            process = subprocess.Popen(command, **options)
            while True:
                try:
                    with socket.create_connection(("127.0.0.1", port), timeout=0.5):
                        return port, process
                except OSError as error:
                    if sandbox_blocked(error):
                        process.kill()
                        raise SystemExit(sandbox_message()) from error
                    if process.poll() is not None:
                        break
                    if time.monotonic() > deadline:
                        process.kill()
                        raise failed()
                    time.sleep(0.2)
        raise failed()

    try:
        port, process = start_server()
    finally:
        if log is not None:
            log.close()  # the server keeps its own copy of the handle
    url = f"http://127.0.0.1:{port}/#token={token}"
    opened = False
    if open_browser:
        from desktop_editor import open_editor
        opened = open_editor(url, policy_path) or webbrowser.open(url)
    return {"url": url, "pid": process.pid, "opened": bool(opened)}


def main() -> int:
    parser = argparse.ArgumentParser(description="Serve the Opus Agent app on 127.0.0.1")
    parser.add_argument("--policy", type=Path)
    parser.add_argument("--launch", action="store_true", help="start a detached server and print its URL")
    parser.add_argument("--no-open", action="store_true", help="with --launch, do not open a browser")
    parser.add_argument("--port", type=int)
    parser.add_argument("--token")
    args = parser.parse_args()
    policy_path = (args.policy or orchestrate.default_policy_path()).expanduser().resolve()
    if args.launch:
        print(json.dumps(launch(policy_path, not args.no_open)))
        return 0
    if args.port is None or not args.token:
        parser.error("--port and --token are required without --launch")
    serve(policy_path, args.port, args.token)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
