"""Run saved automations in a local background process without a network listener."""

import argparse
from contextlib import closing, contextmanager
import os
from pathlib import Path
import sqlite3
import subprocess
import sys
import time

from agent_automations import LinkedAgents
from automations import AutomationError, Automations, local_now
from remote_jobs import RemoteJobs, task_store_home

# Raise it when a scheduler left running by an older version must be replaced.
VERSION = "3"


@contextmanager
def scheduler_lock(home):
    """One scheduler per task store. SQLite releases the lock even after a crash."""
    home.mkdir(parents=True, exist_ok=True)
    with closing(sqlite3.connect(home / "automation-scheduler.lock", timeout=0)) as db:
        try:
            db.execute("BEGIN EXCLUSIVE")
        except sqlite3.OperationalError as error:
            if "locked" not in str(error).lower():
                raise
            yield False
        else:
            yield True


def running(home):
    if not (home / "automation-scheduler.lock").is_file() or (home / "automation-scheduler.stop").exists():
        return False
    with scheduler_lock(home) as acquired:
        return not acquired


def outdated(home):
    """The scheduler outlives the app, so an update finds the previous code still running."""
    version = home / "automation-scheduler.version"
    return running(home) and not (version.is_file() and version.read_text(encoding="utf-8") == VERSION)


def restart(policy):
    stop(task_store_home(policy))
    start(policy, wait=700)  # a local check may take its ten minutes before the old one leaves


def start(policy, wait=5):
    home = task_store_home(policy)
    if running(home):
        return
    stop_file = home / "automation-scheduler.stop"
    deadline = time.monotonic() + wait
    while stop_file.exists():
        with scheduler_lock(home) as acquired:
            if acquired:
                stop_file.unlink(missing_ok=True)
                break
        if time.monotonic() >= deadline:
            raise AutomationError("O agendador está concluindo uma execução. Tente ligá-lo novamente em instantes.")
        time.sleep(.1)

    from remote_control import stop_legacy_server
    stop_legacy_server(home)
    home.mkdir(parents=True, exist_ok=True)
    env = {**os.environ, "ORCA_BACKGROUND_LAUNCH": "1", "PYTHONUTF8": "1"}
    for key in ("CODING_OPUS_SESSION", "CLAUDE_CODE_SESSION_ID", "CODEX_THREAD_ID", "CODEX_SESSION_ID"):
        env.pop(key, None)
    with (home / "automation-scheduler.log").open("ab") as log:
        process = subprocess.Popen([sys.executable, str(Path(__file__).resolve()), str(policy.resolve())],
                                   stdin=subprocess.DEVNULL, stdout=log, stderr=log, env=env,
                                   creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0,
                                   start_new_session=os.name != "nt")
    deadline = time.monotonic() + 10
    while time.monotonic() < deadline:
        if running(home):
            return
        if process.poll() is not None:
            break
        time.sleep(.1)
    raise AutomationError("O agendador não iniciou. Consulte automation-scheduler.log.")


def stop(home):
    home.mkdir(parents=True, exist_ok=True)
    (home / "automation-scheduler.stop").touch()


def serve(policy):
    home = task_store_home(policy)
    automations = Automations(home, agents=LinkedAgents(home.parent, policy))
    legacy = automations.config()
    jobs = RemoteJobs({"state_dir": str(home), "policy_path": str(policy),
                       "projects": legacy.get("projects", {}), "brain": legacy.get("brain")})
    with scheduler_lock(home) as acquired:
        if not acquired:
            return
        (home / "automation-scheduler.version").write_text(VERSION, encoding="utf-8")
        next_tick = next_advance = 0.0
        while not (home / "automation-scheduler.stop").exists():
            try:
                jobs.refresh()
            except Exception as error:
                print(f"Task monitor failed ({type(error).__name__})", file=sys.stderr, flush=True)
            if time.monotonic() >= next_tick:
                try:
                    automations.tick(jobs)
                except Exception as error:
                    print(f"Automation scheduler failed ({type(error).__name__})", file=sys.stderr, flush=True)
                next_tick = time.monotonic() + 15
            if time.monotonic() >= next_advance:
                try:
                    automations.agents.advance(automations.open_requests)
                except Exception as error:
                    print(f"Agent queue failed ({type(error).__name__})", file=sys.stderr, flush=True)
                try:
                    automations.agents.advance_workflows(local_now())
                except Exception as error:
                    print(f"Workflows failed ({type(error).__name__})", file=sys.stderr, flush=True)
                next_advance = time.monotonic() + 5
            time.sleep(1)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("policy", type=Path)
    serve(parser.parse_args().policy)
