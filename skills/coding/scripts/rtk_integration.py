"""Optional RTK (Rust Token Killer) integration: status, hook setup and measured savings.

RTK filters routine terminal output before the agent reads it. The editor never installs the
binary; it only reports what is there and runs RTK's own `rtk init` for a client on request.
"""

import json
import os
from pathlib import Path
import subprocess

from orchestrate import PlanError, launch_command, resolve_executable

CLIENTS = ("codex", "claude")
INSTALL = {"nt": "winget install rtk-ai.rtk"}
DEFAULT_INSTALL = "brew install rtk"
INIT = {"claude": ["init", "-g", "--auto-patch"], "codex": ["init", "-g", "--codex"]}
REMOVE = {"claude": ["init", "-g", "--uninstall"], "codex": ["init", "-g", "--codex", "--uninstall"]}


def run(executable, *args, timeout=20):
    return subprocess.run(
        [*launch_command(executable), *args],
        stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
        text=True, encoding="utf-8", errors="replace", timeout=timeout,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )


def claude_home():
    return Path(os.environ.get("CLAUDE_CONFIG_DIR") or Path.home() / ".claude").expanduser()


def codex_home():
    return Path(os.environ.get("CODEX_HOME") or Path.home() / ".codex").expanduser()


def mentions_hook(path, client):
    try:
        text = path.read_text(encoding="utf-8-sig")
    except OSError:
        return False
    return f"rtk hook {client}" in text or (client == "claude" and "rtk-rewrite" in text)


def hooked(client):
    if client == "claude":
        return mentions_hook(claude_home() / "settings.json", "claude")
    home = codex_home()
    # A global Codex setup writes RTK.md beside its config; a hook entry may also exist.
    return mentions_hook(home / "hooks.json", "codex") or (home / "RTK.md").is_file()


def binary():
    """The rtk executable and its version, or a reason it cannot be used."""
    try:
        executable = resolve_executable("rtk")
    except PlanError:
        return None, None, "missing"
    try:
        version = run(executable, "--version", timeout=8)
        # Another crate is also called rtk; only RTK has the gain dashboard.
        gain = run(executable, "gain", "--help", timeout=8)
    except (OSError, subprocess.SubprocessError):
        return executable, None, "check-error"
    if version.returncode != 0 or gain.returncode != 0:
        return executable, None, "other-rtk"
    return executable, version.stdout.strip().splitlines()[0][:80] if version.stdout.strip() else "", "installed"


def savings(executable):
    try:
        result = run(executable, "gain", "--all", "--format", "json", timeout=15)
        summary = json.loads(result.stdout).get("summary") if result.returncode == 0 else None
    except (OSError, subprocess.SubprocessError, ValueError, AttributeError):
        return None
    if not isinstance(summary, dict):
        return None
    fields = ("total_commands", "total_input", "total_output", "total_saved", "avg_savings_pct")
    numbers = {key: summary.get(key) for key in fields}
    return numbers if all(isinstance(value, (int, float)) for value in numbers.values()) else None


def status():
    executable, version, state = binary()
    report = {"ok": True, "state": state, "version": version,
              "install": INSTALL.get(os.name, DEFAULT_INSTALL), "clients": {}, "savings": None}
    if state == "installed":
        report["clients"] = {client: "configured" if hooked(client) else "ready" for client in CLIENTS}
        report["savings"] = savings(executable)
    return report


def change(client, action):
    if client not in CLIENTS or action not in ("enable", "disable"):
        return {"ok": False, "error": "invalid-request"}
    executable, _, state = binary()
    if state != "installed":
        return {"ok": False, "error": state}
    try:
        result = run(executable, *(INIT if action == "enable" else REMOVE)[client], timeout=60)
    except (OSError, subprocess.SubprocessError):
        return {"ok": False, "error": "command-error"}
    if result.returncode != 0 or hooked(client) != (action == "enable"):
        return {"ok": False, "error": "command-error"}
    return status()
