"""Configure the Context7 MCP using the clients' native user settings. The app sets it up by default."""

import json
import os
from pathlib import Path
import subprocess

from orchestrate import PlanError, is_batch_file, launch_command, resolve_executable

URL = "https://mcp.context7.com/mcp"
PACKAGE = "@upstash/context7-mcp"
PACKAGE_VERSION = "4.9.6"
CLIENTS = ("codex", "claude")


def mcp_command(executable, *args):
    return subprocess.run(
        [*launch_command(executable), "mcp", *args],
        stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
        text=True, encoding="utf-8", errors="replace", timeout=12, check=True,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    ).stdout


def registered_status(name, settings, enabled=True):
    if ((settings.get("url") or "").rstrip("/") == URL
            or any(arg == PACKAGE or arg.startswith(PACKAGE + "@") for arg in settings.get("args") or [])):
        return "configured" if enabled else "existing-disabled"
    if name == "context7":
        return "existing-config"
    return None


def codex_context7(executable):
    for server in json.loads(mcp_command(executable, "list", "--json")):
        status = registered_status(server["name"], server["transport"], server.get("enabled", True))
        if status:
            return status
    return None


def claude_context7():
    # --scope user stores its servers in .claude.json, including with a custom config directory.
    config_dir = Path(os.environ.get("CLAUDE_CONFIG_DIR") or Path.home()).expanduser()
    try:
        config = json.loads((config_dir / ".claude.json").read_text(encoding="utf-8-sig"))
    except FileNotFoundError:
        return None

    for name, server in config.get("mcpServers", {}).items():
        status = registered_status(name, server)
        if status:
            return status
    return None


def codex_runtime():
    npx = resolve_executable("npx")
    launcher = launch_command(npx)
    if not is_batch_file(launcher[0]):
        return launcher
    # Register the npm entry point directly on Windows. Codex's --url setup
    # starts interactive OAuth for Context7, and stdio keeps setup in the editor.
    cli = Path(npx).parent / "node_modules" / "npm" / "bin" / "npx-cli.js"
    if not cli.is_file():
        raise PlanError("npm entry point missing")
    return [resolve_executable("node"), str(cli)]


def client_setup(client):
    try:
        executable = resolve_executable(client)
    except PlanError:
        return "missing-client", None, []

    try:
        existing = codex_context7(executable) if client == "codex" else claude_context7()
    except (OSError, ValueError, TypeError, AttributeError, KeyError, subprocess.SubprocessError):
        return "check-error", None, []
    if existing:
        return existing, executable, []

    if client == "claude":
        args = ["add", "--scope", "user", "--transport", "http", "context7", URL]
    else:
        try:
            runtime = codex_runtime()
        except PlanError:
            return "missing-runtime", None, []
        args = ["add", "context7", "--", *runtime, "-y", f"{PACKAGE}@{PACKAGE_VERSION}"]
    return "ready", executable, args


def status():
    return {"ok": True, "clients": {client: client_setup(client)[0] for client in CLIENTS}}


def configure(client):
    if client not in CLIENTS:
        return {"ok": False, "error": "invalid-client"}
    state, executable, args = client_setup(client)
    if state == "ready":
        try:
            mcp_command(executable, *args)
        except (OSError, subprocess.SubprocessError):
            return {"ok": False, "error": "configure-error"}
        state = client_setup(client)[0]
    if state != "configured":
        return {"ok": False, "error": "configure-error"}
    return status()


def configure_default(marker):
    """Set Context7 up once per client. A client is settled when it has any Context7 setup; it is never redone,
    so one the person removed stays removed. A missing client or Node is tried again on a later open."""
    try:
        settled = set(json.loads(Path(marker).read_text(encoding="utf-8")))
    except (OSError, ValueError, TypeError):
        settled = set()
    for client in CLIENTS:
        if client in settled:
            continue
        state = client_setup(client)[0]
        if state == "ready":
            configure(client)
            state = client_setup(client)[0]
        if state in ("configured", "existing-config", "existing-disabled"):
            settled.add(client)
    Path(marker).parent.mkdir(parents=True, exist_ok=True)
    Path(marker).write_text(json.dumps(sorted(settled)), encoding="utf-8")
    return status()
