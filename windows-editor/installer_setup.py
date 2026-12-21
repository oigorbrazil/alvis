"""Prepare the packaged app and its independent skills during Windows setup."""

import argparse
import contextlib
import json
import os
from pathlib import Path
import sys

APP = Path(__file__).resolve().parent
sys.path.insert(0, str(APP / "coding" / "scripts"))

import opus_components
from desktop_editor import atomic_write
from orchestrate import default_policy_path
import state_home


def use_new_names():
    """Copy what is in the folders of the former names. If it fails, Alvis goes on with the old ones, and setup with the rest."""
    for step in (state_home.move_state, state_home.move_preferences, state_home.pause_hidden_schedules):
        try:
            step()
        except Exception as error:
            print(f"{step.__name__}: {error}", file=sys.stderr)


def configure(install_skills=True):
    use_new_names()
    if install_skills:
        for name in opus_components.REPOS:
            opus_components.manage(name, "install")

        if os.environ.get("CODING_OPUS_AUTO_SETUP") != "0":
            opus_components.activate_memory()
            import brain

            vault = brain.brain_path()
            if not vault.exists():
                args = argparse.Namespace(brain=str(vault), dry_run=False, initialize_empty=False, areas=None)
                with contextlib.redirect_stdout(sys.stderr):
                    brain.install(args)

    launcher = {
        "python": sys.executable,
        "script": str(APP / "coding" / "scripts" / "editor_server.py"),
        "policy": str(default_policy_path().expanduser().resolve()),
    }
    atomic_write(APP / "editor" / "launcher.json", json.dumps(launcher, ensure_ascii=False).encode("utf-8"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--app-only", action="store_true", help="keep the existing client and vault setup")
    configure(install_skills=not parser.parse_args().app_only)
