#!/usr/bin/env python3
"""Claude Code first-use setup hook."""

from __future__ import annotations

import json
import os
import sys


def orchestrations_home() -> str:
    configured = os.environ.get("CODING_OPUS_HOME")
    if configured:
        return os.path.expanduser(configured)
    policy = os.environ.get("CODING_OPUS_POLICY")
    if policy:
        return os.path.join(os.path.dirname(os.path.expanduser(policy)), "orchestrations")
    if os.name == "nt":
        # orchestrate.py moved the state out of %APPDATA% (see windows_state_dir) and migrates it on first use.
        home = os.environ.get("USERPROFILE") or os.path.expanduser("~")
        base = os.path.join(home, ".alvis")
        if not os.path.exists(base) and os.path.isdir(os.path.join(home, ".coding-opus")):
            base = os.path.join(home, ".coding-opus")  # the former name, until the installer brings the new one
    else:
        base = os.path.join(os.environ.get("XDG_CONFIG_HOME", os.path.expanduser("~/.config")), "coding-opus")
    return os.path.join(base, "orchestrations")


def setup_marker_path() -> str:
    """Written once Alvis is set up (second brain and global rules), so later prompts skip the check."""
    return os.path.join(os.path.dirname(orchestrations_home()), "setup.json")


def first_run_setup(event: dict) -> str:
    """Set Alvis up on the first prompt after the plugin is installed: no /coding install needed.

    Creates or reuses the second brain and writes the coding-opus block of the global rules, like
    `brain.py install --no-desktop` (the app installs itself the first time the editor opens).
    CODING_OPUS_AUTO_SETUP=0 turns this off. Returns context for the model, or "".
    """
    if event.get("hook_event_name", "UserPromptSubmit") != "UserPromptSubmit":
        return ""
    if os.environ.get("CODING_OPUS_AUTO_SETUP") == "0" or os.path.exists(setup_marker_path()):
        return ""
    from opus_components import ComponentError, memory_scripts

    try:
        memory_scripts()
    except ComponentError:
        return "Instale a Alvis Memory em Integrações para configurar o Second Brain.\n"
    from coding_setup import automatic_setup

    report = automatic_setup()
    if report is None:
        return ""  # Set up by hand before the marker existed; now remembered.
    state = "criado" if report.get("created") else "reaproveitado"
    rules = ", ".join(report.get("globalRules") or {}) or "nenhum"
    return (
        "Alvis acabou de se configurar sozinho, no primeiro uso. "
        f"Second brain {state} em {report['secondBrain']}. Regras globais gravadas em: {rules}. "
        "Conte isso ao usuário em uma linha antes de responder, e siga com o pedido dele.\n"
    )


def hook_output(stdin_text: str) -> str:
    if os.environ.get("CODING_OPUS_WORKER") == "1":
        return ""
    try:
        event = json.loads(stdin_text) if stdin_text.strip() else {}
        return first_run_setup(event) if isinstance(event, dict) else ""
    except Exception:  # Retry setup on the next prompt without blocking this one.
        return ""


def main() -> int:
    if os.environ.get("CODING_OPUS_WORKER") == "1":
        return 0
    try:
        stream = getattr(sys.stdin, "buffer", None)
        text = stream.read().decode("utf-8", errors="replace") if stream is not None else sys.stdin.read()
        output = hook_output(text)
        out = getattr(sys.stdout, "buffer", None)
        if out is not None:  # UTF-8 whatever the console code page (cp1252 would garble accents)
            out.write(output.encode("utf-8"))
            out.flush()
        else:
            print(output, end="")
    except Exception:
        pass
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
