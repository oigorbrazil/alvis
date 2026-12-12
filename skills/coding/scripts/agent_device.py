"""Keep an explicitly linked computer available to the Opus Agent relay."""
from pathlib import Path
import argparse
import json
import os
import sqlite3
import subprocess
import sys
import time
from urllib.error import HTTPError, URLError
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener

from agent_workspace import AgentWorkspace, field
from automation_service import scheduler_lock
from desktop_editor import atomic_write
from orchestrate import atomic_write_json
from remote_jobs import RemoteError

STARTUP_MARKER = "' Managed by Opus Agent"


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *_args, **_kwargs):
        return None


def relay_origin(raw):
    try:
        url = urlsplit(raw.strip())
        local = url.hostname in ("127.0.0.1", "localhost", "::1")
        if (url.scheme != "https" and not (url.scheme == "http" and local)) or not url.hostname:
            raise ValueError()
        if url.path not in ("", "/") or url.query or url.fragment or url.username or url.password:
            raise ValueError()
        if url.port == 0:
            raise ValueError()
    except ValueError:
        raise RemoteError("Use o endereço HTTPS do serviço ou HTTP em localhost para teste.") from None
    return f"{url.scheme}://{url.netloc}"


def relay_call(origin, verb, body=None, token=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    request = Request(origin + "/relay/host/" + verb, data=json.dumps(body or {}).encode(), headers=headers)
    try:
        with build_opener(NoRedirect).open(request, timeout=12) as response:
            result = json.loads(response.read(6_000_001))
    except HTTPError as error:
        try:
            message = json.loads(error.read(4000)).get("error")
        except (ValueError, OSError):
            message = None
        raise RemoteError(message or "Não foi possível conectar ao serviço.") from error
    except (URLError, TimeoutError, OSError, ValueError) as error:
        raise RemoteError("Não foi possível conectar ao serviço.") from error
    if not isinstance(result, dict) or not result.get("ok"):
        raise RemoteError("O serviço devolveu uma resposta inválida.")
    return result


class AgentDevice:
    def __init__(self, policy, workspace, startup_path=None):
        self.policy = Path(policy).resolve()
        self.workspace = workspace
        self.home = workspace.home / "device"
        self.home.mkdir(parents=True, exist_ok=True)
        self.path = self.home / "connection.json"
        roaming = os.environ.get("APPDATA")
        self.startup_path = startup_path or (
            Path(roaming) / "Microsoft/Windows/Start Menu/Programs/Startup/Opus Agent.vbs"
            if os.name == "nt" and roaming else None)

    def config(self):
        try:
            return json.loads(self.path.read_text(encoding="utf-8"))
        except FileNotFoundError:
            return None

    def start(self):
        if not self.config():
            return
        with scheduler_lock(self.home) as available:
            if not available:
                return
            options = {"creationflags": subprocess.DETACHED_PROCESS | subprocess.CREATE_NO_WINDOW} if os.name == "nt" else {"start_new_session": True}
            subprocess.Popen([sys.executable, str(Path(__file__).resolve()), str(self.policy)],
                             stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                             **options)

    def autostart(self):
        try:
            return bool(self.startup_path and self.startup_path.is_file()
                        and self.startup_path.read_text(encoding="utf-16").startswith(STARTUP_MARKER))
        except (OSError, UnicodeError):
            return False

    def configure_autostart(self, enabled):
        path = self.startup_path
        if path is None:
            raise RemoteError("A inicialização automática está disponível no Windows.")
        if path.exists() and not self.autostart():
            raise RemoteError("Já existe outro arquivo com este nome na pasta Inicializar.")
        if not enabled:
            path.unlink(missing_ok=True)
            return
        command = subprocess.list2cmdline([sys.executable, str(Path(__file__).resolve()), str(self.policy)])
        lines = STARTUP_MARKER + '\nCreateObject("Wscript.Shell").Run "' + command.replace('"', '""') + '", 0, False\n'
        path.parent.mkdir(parents=True, exist_ok=True)
        atomic_write(path, lines.encode("utf-16"))

    def action(self, body):
        try:
            return {**self.respond(body), "autostartAvailable": self.startup_path is not None,
                    "autostart": self.autostart()}
        except (RemoteError, OSError, ValueError, KeyError) as error:
            return {"ok": False, "error": str(error)}

    def respond(self, body):
        if body.get("action") == "autostart":
            self.configure_autostart(body.get("enabled") is True)
            if body.get("enabled") is True:
                self.start()
            body = {"action": "status"}
        current = self.config()
        if body.get("action") == "pair":
            if current:
                raise RemoteError("Desvincule o computador antes de trocar de conta ou serviço.")
            origin = relay_origin(field(body, "origin", 400))
            label = field(body, "label", 80)
            result = relay_call(origin, "pair", {"label": label, "code": field(body, "code", 22)})
            current = {"origin": origin, "label": label, "email": result["email"], "token": result["token"]}
            atomic_write_json(self.path, current)
            self.start()
            return {"ok": True, "linked": True, "online": False,
                    **{key: current[key] for key in ("origin", "label", "email")}}
        if body.get("action") == "unlink":
            if current:
                try:
                    relay_call(current["origin"], "revoke", token=current["token"])
                except RemoteError:
                    pass
                self.path.unlink(missing_ok=True)
            return {"ok": True, "linked": False}
        if body.get("action") != "status":
            raise RemoteError("Ação desconhecida.")
        if not current:
            return {"ok": True, "linked": False}
        try:
            online = relay_call(current["origin"], "status", token=current["token"]).get("online", False)
            return {"ok": True, "linked": True, "online": online,
                    **{key: current[key] for key in ("origin", "label", "email")}}
        except RemoteError as error:
            return {"ok": True, "linked": True, "online": False, "offlineReason": str(error),
                    **{key: current[key] for key in ("origin", "label", "email")}}

    def run(self):
        with scheduler_lock(self.home) as acquired:
            if not acquired:
                return
            synced = 0.0
            while current := self.config():
                origin, token = current["origin"], current["token"]
                try:
                    if time.monotonic() - synced >= 10:
                        self.workspace.sync_conversations()
                        synced = time.monotonic()
                    result = relay_call(origin, "poll", token=token)
                    if result.get("id") and self.config() == current:
                        response = self.workspace.action(result["command"], remote=True)
                        relay_call(origin, "complete", {"id": result["id"], "result": response}, token)
                except RemoteError as error:
                    if isinstance(error.__cause__, HTTPError) and error.__cause__.code == 401:
                        if self.config() == current:
                            self.path.unlink(missing_ok=True)
                        return
                    time.sleep(5)
                except (OSError, ValueError, KeyError, sqlite3.Error):
                    time.sleep(5)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("policy", type=Path)
    args = parser.parse_args()
    AgentDevice(args.policy, AgentWorkspace(args.policy)).run()

