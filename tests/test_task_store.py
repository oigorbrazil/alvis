import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
SCRIPTS = ROOT / "skills/coding/scripts" if (ROOT / "skills/coding/scripts").is_dir() else ROOT / "coding/scripts"
sys.path.insert(0, str(SCRIPTS))
from opus_components import ComponentError
try:
    from chat_memory import ChatMemory
except ComponentError:
    ChatMemory = None
import remote_jobs
from remote_jobs import RemoteError, RemoteJobs


class TaskStoreTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        project = self.root / "project"
        project.mkdir()
        brain = self.root / "brain"
        brain.mkdir()
        if ChatMemory is not None:
            ChatMemory(str(brain)).enable()
        self.config = {"state_dir": str(self.root / "state"), "projects": {"project": str(project.resolve())},
                       "brain": str(brain),
                       "allow_write": False}
        self.launches = []

        def launch(folder, task_id):
            self.launches.append(task_id)
            process = subprocess.Popen([sys.executable, str(Path(__file__).with_name("fake_remote_runner.py")), str(folder)],
                                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                       creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
            # A test that failed before stopping its task must not leave the fake runner waiting.
            self.addCleanup(lambda: (process.poll() is None and process.kill(), process.wait(timeout=10)))
            return process
        self.jobs = RemoteJobs(self.config, launch=launch)

    def finished(self, task_id):
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            task = self.jobs.get_task(task_id)
            if task["state"] not in ("starting", "running", "stopping"):
                return task
            time.sleep(.02)
        self.fail("Fake task did not finish")

    def test_real_process_lifecycle_retry_resume_and_memory(self):
        task = self.jobs.start("project", "codex", "Find the issue", "request-1")
        retry = self.jobs.start("project", "codex", "Find the issue", "request-1")
        self.assertEqual(retry["id"], task["id"])
        self.assertEqual(len(self.launches), 1)
        done = self.finished(task["id"])
        self.assertEqual(done["state"], "succeeded")
        self.assertIn("ação concluída", done["result"])
        followup = self.jobs.send(task["session_id"], "Continue", "request-2")
        plan = json.loads((self.jobs.task_folder(followup["id"]) / "plan.json").read_text(encoding="utf-8"))
        self.assertEqual(plan["workers"][0]["resume"], "fake-native")
        self.finished(followup["id"])
        sessions = self.jobs.list_sessions()
        self.assertEqual(len(sessions), 1)
        if ChatMemory is not None:
            memory = ChatMemory(self.config["brain"])
            self.assertEqual(len(memory.read(sessions[0]["memory_id"])["messages"]), 4)
        else:
            self.assertFalse(sessions[0]["memory_id"])

    def test_explicit_agent_transfer_and_project_boundary(self):
        first = self.jobs.start("project", "claude", "Review", "first")
        self.finished(first["id"])
        transferred = self.jobs.continue_with(first["session_id"], "codex", "Finish", "transfer")
        plan = json.loads((self.jobs.task_folder(transferred["id"]) / "plan.json").read_text(encoding="utf-8"))
        self.assertEqual(plan["workers"][0]["provider"], "codex")
        self.assertNotIn("resume", plan["workers"][0])
        self.assertIn("Review", plan["workers"][0]["task"])
        self.finished(transferred["id"])
        with self.assertRaises(RemoteError):
            self.jobs.start("../other", "claude", "No", "unsafe")
        with self.assertRaises(RemoteError):
            self.jobs.start("project", "claude", "No", "write", mode="write")

    def settled_locally(self, task_id):
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            self.jobs.refresh()
            with self.jobs.db() as db:
                state = db.execute("SELECT state FROM tasks WHERE id=?", (task_id,)).fetchone()[0]
            if state not in ("starting", "running", "stopping"):
                return state
            time.sleep(.02)
        self.fail("Fake task did not finish")

    def test_answer_that_arrives_during_the_check_is_not_an_interruption(self):
        task = self.jobs.start("project", "codex", "Review", "race")
        self.jobs.processes[task["id"]].wait(timeout=10)
        read, stale = remote_jobs.runner.read_optional_json, [None, None]
        with mock.patch.object(remote_jobs.runner, "read_optional_json",
                               side_effect=lambda path: stale.pop() if stale else read(path)):
            self.jobs.refresh()
        self.assertEqual(stale, [])
        self.assertEqual(self.settled_locally(task["id"]), "succeeded")

    def test_local_folder_runs_outside_the_workspace_project_list(self):
        folder = self.root / "automation-folder"
        folder.mkdir()
        task = self.jobs.start(str(folder), "claude", "Review", "local", mode="write", folder=str(folder))
        plan = json.loads((self.jobs.task_folder(task["id"]) / "plan.json").read_text(encoding="utf-8"))
        self.assertEqual(Path(plan["workers"][0]["cwd"]), folder.resolve())
        self.assertEqual(self.settled_locally(task["id"]), "succeeded")  # the service still settles it
        # The automation itself continues its session in that folder, and a retry returns the same task.
        again = self.jobs.start(str(folder), "claude", "Next", "local-2", mode="write", session_id=task["session_id"],
                                folder=str(folder))
        self.assertEqual(again["session_id"], task["session_id"])
        self.assertEqual(self.jobs.start(str(folder), "claude", "Next", "local-2", mode="write",
                                         session_id=task["session_id"], folder=str(folder))["id"], again["id"])
        other = self.root / "other-folder"
        other.mkdir()
        with self.assertRaisesRegex(RemoteError, "não encontrada"):  # never another folder's session
            self.jobs.start(str(other), "claude", "No", "cross", mode="write", session_id=task["session_id"],
                            folder=str(other))
        self.assertEqual(self.settled_locally(again["id"]), "succeeded")
        # The workspace API has no access to sessions in folders outside its project list.
        self.assertEqual(self.jobs.list_sessions(), [])
        with self.assertRaisesRegex(RemoteError, "não encontrada"):
            self.jobs.get_task(task["id"])
        with self.assertRaisesRegex(RemoteError, "não encontrada"):
            self.jobs.send(task["session_id"], "Continue", "workspace-followup")
        with self.assertRaisesRegex(RemoteError, "não encontrada"):
            self.jobs.continue_with(task["session_id"], "codex", "Finish", "workspace-transfer")
        with self.assertRaisesRegex(RemoteError, "não autorizado"):  # a path is never accepted as a project name
            self.jobs.start(str(folder.resolve()), "claude", "No", "path-as-key")
        with self.assertRaises(RemoteError):
            self.jobs.start("x", "claude", "No", "missing", folder=str(self.root / "missing"))

    def test_busy_project_refuses_overlap_and_stop_interrupts(self):
        task = self.jobs.start("project", "codex", "wait for stop", "slow")
        with self.assertRaises(RemoteError):
            self.jobs.start("project", "claude", "Overlap", "overlap")
        self.jobs.stop(task["id"])
        done = self.finished(task["id"])
        self.assertIn(done["state"], ("stopped", "interrupted"))

    def test_controller_restart_recovers_saved_session(self):
        task = self.jobs.start("project", "claude", "One", "one")
        self.finished(task["id"])
        replacement = RemoteJobs(self.config)
        self.assertEqual(replacement.get_task(task["id"])["state"], "succeeded")
        self.assertEqual(replacement.list_sessions()[0]["native_id"], "fake-native")

    def test_request_id_cannot_change_its_operation(self):
        task = self.jobs.start("project", "claude", "One", "one")
        self.finished(task["id"])
        with self.assertRaises(RemoteError):
            self.jobs.start("project", "claude", "Different", "one")
        self.assertEqual(len(self.launches), 1)

    @unittest.skipIf(ChatMemory is None, "O teste de integração requer a Alvis Memory instalada.")
    def test_private_request_does_not_enter_shared_memory(self):
        task = self.jobs.start("project", "codex", "não registre este pedido privado", "private")
        self.finished(task["id"])
        self.assertEqual(ChatMemory(self.config["brain"]).search(), [])

    @unittest.skipIf(ChatMemory is None, "O teste de integração requer a Alvis Memory instalada.")
    def test_disabled_memory_is_not_backfilled_after_reenabling(self):
        memory = ChatMemory(self.config["brain"])
        (memory.root / "config.json").write_text('{"enabled":false}', encoding="utf-8")
        task = self.jobs.start("project", "codex", "Private while disabled", "disabled")
        self.finished(task["id"])
        memory.enable()
        self.jobs.list_sessions()
        self.assertEqual(memory.search(), [])
