"""A read-only run opened before its request exists, so a spoken request does not wait for processes to start.

The service opens it when the person calls the assistant. The provider loads the conversation and then waits for
the text. Nothing is sent to the model before that, and an unused run closes by itself.
"""
import json
import os
from pathlib import Path
import shutil
import time
import uuid

import orchestrate as runner

ENV = "OPUS_AGENT_READY"
MARK = "[[opus-ready-request]]"  # stands for the request in the plan opened ahead of it
REQUEST, OPENED = "request.json", "ready.json"
WAIT_SECONDS = 75
USE_SECONDS = 60  # an older run may be about to give up


def wait_for_request(path, stop, process=None, seconds=WAIT_SECONDS):
    """The request, or "" when nobody asked, it was stopped or the provider ended first."""
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if stop.exists() or (process is not None and process.poll() is not None):
            break
        try:
            return json.loads(path.read_text(encoding="utf-8")).get("task") or ""
        except (OSError, ValueError):
            time.sleep(.03)
    return ""


def ready_key(*parts):
    return json.dumps(parts, sort_keys=True, ensure_ascii=False)


class ReadyTasks:
    """One run at a time waits for the request; another one that does not match takes its place."""
    ready, leftovers = None, ()

    def prepare(self, project, agent, mode, model=None, session_id=None, *, account=None, runtime=None, effort=None):
        """Open the run. False when it cannot be opened ahead: the request then starts the usual way."""
        if mode != "read-only" or not self.config.get("agent_workspace"):
            return False
        path = self.project_path(project)
        with self.lock:
            session = {"native_id": None, "account": account, "worktree": None}
            if session_id:
                with self.db() as db:
                    session = self.own_session(db, session_id, project, False)
                if not session["native_id"]:
                    return False
            key = ready_key(project, agent, mode, model or "", session["native_id"], account, effort or "", runtime)
            if self.usable(key):
                return True
            self.discard_ready()
            self.sweep_ready()
            task_id = uuid.uuid4().hex
            folder = self.task_folder(task_id)
            folder.mkdir(parents=True)
            runner.atomic_write_json(folder / OPENED, {"opened": time.time()})
            plan = self.task_plan(task_id, session, agent, mode, self.workspace_path(path, session), MARK,
                                  model=model, effort=effort, account=account, runtime=runtime)
            runner.atomic_write_json(folder / "plan.json", plan)
            process = self.launch(folder, task_id, {ENV: str(folder / REQUEST)})
            self.ready = {"key": key, "id": task_id, "process": process, "opened": time.monotonic()}
            return True

    def usable(self, key):
        return bool(self.ready and self.ready["key"] == key and self.ready["process"].poll() is None
                    and time.monotonic() - self.ready["opened"] < USE_SECONDS)

    def take_ready(self, key):
        """The id and the process of the run that waits for exactly this request."""
        if not self.usable(key):
            return None, None
        found, self.ready = self.ready, None
        return found["id"], found["process"]

    def discard_ready(self):
        if self.ready:
            folder = self.task_folder(self.ready["id"])
            runner.atomic_write_json(folder / REQUEST, {})
            self.leftovers = (*self.leftovers, (self.ready["process"], folder))
            self.ready = None

    def sweep_ready(self):
        """Folders of runs that nobody used, including those left by a service that was closed."""
        waiting = []
        for process, folder in self.leftovers:
            if process.poll() is None:
                waiting.append((process, folder))
            else:
                shutil.rmtree(folder, ignore_errors=True)
        self.leftovers = tuple(waiting)
        for mark in (self.home / "tasks").glob("*/" + OPENED):
            try:
                old = time.time() - mark.stat().st_mtime > WAIT_SECONDS * 4
            except OSError:
                continue
            if old:
                shutil.rmtree(mark.parent, ignore_errors=True)


def hand_over(folder, prompt):
    (folder / OPENED).unlink(missing_ok=True)
    runner.atomic_write_json(folder / REQUEST, {"task": prompt})


def pending_request():
    """In the runner: where the request will appear, read once so that nothing it starts inherits it."""
    value = os.environ.pop(ENV, None)
    return Path(value) if value else None
