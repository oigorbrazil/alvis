"""Automations that run as an agent: its queue, its instructions and its conversations."""
import datetime as dt
import os
import subprocess
import sys
import time
import unittest
from unittest import mock

import test_opus_agent
from agent_automations import LinkedAgents
import automation_service
from automations import AutomationError, Automations

NINE = dt.datetime(2026, 11, 23, 9, 0)


# The scheduler itself, with only the provider replaced.
SCHEDULER = """
import os, subprocess, sys
from pathlib import Path
sys.path.insert(0, sys.argv[1])
import automation_service
from remote_jobs import RemoteJobs
RemoteJobs.launch_runner = lambda self, folder, _task: subprocess.Popen(
    [sys.executable, sys.argv[2], str(folder)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
automation_service.serve(Path(sys.argv[3]))
"""


class NoJobs:
    def start(self, *_args, **_options):
        raise AssertionError("A linked automation must not start a task of its own.")


class AgentAutomationsTest(unittest.TestCase):
    setUp, call = test_opus_agent.AgentWorkspaceTest.setUp, test_opus_agent.AgentWorkspaceTest.call

    def prepare(self, **body):
        added = self.call("add-agent", path=str(self.project), name="Revisor", provider="codex", instructions="Seja breve e cite arquivos.")
        self.agents = LinkedAgents(self.home, workspace=self.workspace)
        self.store = Automations(self.home / "remote-control", agents=self.agents)
        data = {"name": "Revisão diária", "prompt": "Revise o projeto", "profile": added["id"], "cron": "0 9 * * *",
                "preset": "cron", "reuse_session": True, **body}
        return added["project"], added["id"], self.store.create(data, NINE - dt.timedelta(hours=1))

    def tick(self, days=0):
        self.store.tick(NoJobs(), NINE + dt.timedelta(days=days))

    def settle(self, automation, status):
        deadline = time.monotonic() + 8
        while time.monotonic() < deadline:
            self.agents.advance(self.store.open_requests)
            run = self.store.runs(automation)[0]
            if run["status"] == status:
                return run
            time.sleep(.05)
        self.fail(f"{run['status']}: {run['detail']}")

    def test_answers_stay_in_one_conversation_of_the_agent(self):
        project, agent, item = self.prepare()
        self.assertEqual((item["agent"], item["projects"]), ("codex", [str(self.project.resolve())]))
        self.tick()
        first = self.settle(item["id"], "completed")
        self.assertTrue(first["result"])
        self.assertFalse(self.agents.pending)
        self.assertIn("Seja breve e cite arquivos.", self.plans[0]["workers"][0]["task"])
        chats = self.call("project", project=project)["chats"]
        self.assertEqual([(c["id"], c["title"], c["agent_id"]) for c in chats], [(first["chat"], "Revisão diária", agent)])
        # A new title chosen by the user stays, and the next day answers in the same place.
        self.call("rename-chat", project=project, chat=first["chat"], title="Minhas revisões")
        self.tick(1)
        second = self.settle(item["id"], "completed")
        self.assertEqual(second["chat"], first["chat"])
        page = self.call("chat", project=project, chat=first["chat"])
        self.assertEqual([turn["id"] for turn in page["turns"]], [first["id"], second["id"]])
        self.assertEqual(self.call("project", project=project)["chats"][0]["title"], "Minhas revisões")
        listed = self.store.listed()[0]
        self.assertEqual((listed["linked"]["name"], listed["last"]["chat"]), ("Revisor", first["chat"]))
        # In the trash, the conversation is left alone and another one takes its place.
        self.call("trash-chat", project=project, chat=first["chat"])
        self.assertEqual(self.store.runs(item["id"])[0]["status"], "removed")
        self.tick(2)
        self.assertNotEqual(self.settle(item["id"], "completed")["chat"], first["chat"])

    def test_the_result_follows_the_answer_to_the_other_provider(self):
        _, _, item = self.prepare(prompt=":limit-codex: Revise o projeto")
        self.call("limits", on_limit="switch")
        self.tick()
        run = self.settle(item["id"], "completed")
        self.assertFalse(self.agents.pending)
        notice = self.store.notices()[0]
        self.assertNotEqual(notice["turn"], run["id"])
        self.assertEqual(notice["turn"], self.call("activity")["activities"][0]["id"])

    def test_the_first_start_is_still_creating_the_database(self):
        self.prepare()
        with self.workspace.db() as db:
            db.execute("DROP TABLE trash")
        self.assertEqual(self.agents.listed(), [])
        self.assertEqual(self.agents.states(["any"]), {})

    def test_one_conversation_per_run_with_the_settings_of_the_moment(self):
        project, agent, item = self.prepare(reuse_session=False)
        self.tick()
        first = self.settle(item["id"], "completed")
        self.call("edit-agent", project=project, agent=agent, name="Revisora", model="", instructions="Regra nova", revision=1)
        self.tick(1)
        second = self.settle(item["id"], "completed")
        self.assertNotEqual(first["chat"], second["chat"])
        self.assertEqual(["Regra nova" in plan["workers"][0]["task"] for plan in self.plans], [False, True])
        self.assertEqual(self.store.listed()[0]["linked"]["name"], "Revisora")

    def test_an_unfinished_run_is_not_repeated_and_waits_its_turn(self):
        project, agent, item = self.prepare(mode="write")
        chat = self.call("new-chat", project=project, agent=agent, request="a" * 32)["id"]
        self.call("send", project=project, chat=chat, profile=agent, request="b" * 32, prompt="simulate streaming work", mode="read-only")
        self.tick()
        self.assertEqual(self.store.runs(item["id"])[0]["status"], "waiting")
        self.tick(1)
        self.assertEqual([run["status"] for run in self.store.runs(item["id"])], ["skipped_busy", "waiting"])
        self.call("stop", project=project, chat=chat, request="b" * 32)
        # The skipped run does not hide the request that is still open.
        deadline = time.monotonic() + 8
        while self.store.runs(item["id"])[1]["status"] != "completed" and time.monotonic() < deadline:
            self.agents.advance(self.store.open_requests)
            time.sleep(.05)
        self.assertEqual(self.store.runs(item["id"])[1]["status"], "completed")

    def test_a_deleted_agent_stops_its_automation(self):
        project, agent, item = self.prepare()
        self.call("trash-agent", agent=agent)
        self.store.request_run(item["id"])
        self.tick()
        self.assertEqual([run["status"] for run in self.store.runs(item["id"])], ["skipped_agent"] * 2)
        self.assertEqual(self.plans, [])
        with self.assertRaisesRegex(AutomationError, "não está mais disponível"):
            self.store.edit(item["id"], {"prompt": "Outro"})
        self.assertFalse(self.store.edit(item["id"], {"enabled": False})["enabled"])
        self.call("purge", id=agent)
        self.assertIsNone(self.store.listed()[0]["linked"])
        # It can go on without an agent, in a folder of its own choice.
        free = self.store.edit(item["id"], {"profile": "", "agent": "claude", "projects": [str(self.project)]})
        self.assertEqual((free["profile"], free["agent"], free["last_session"]), (None, "claude", None))

    def test_limits_of_a_linked_automation(self):
        _, agent, item = self.prepare()
        with self.assertRaisesRegex(AutomationError, "pasta dele"):
            self.store.edit(item["id"], {"isolate": True, "mode": "write", "reuse_session": False})
        with self.assertRaisesRegex(AutomationError, "24000"):
            self.store.edit(item["id"], {"prompt": "x" * 24001})

    def test_scheduler_process_answers_beside_the_app(self):
        project, _, item = self.prepare(enabled=False)  # its schedule is in the past for a real clock
        home = self.home / "remote-control"
        self.store.request_run(item["id"])
        scheduler = subprocess.Popen([sys.executable, "-c", SCHEDULER, str(test_opus_agent.ROOT / "skills/coding/scripts"),
                                      str(test_opus_agent.ROOT / "tests/fake_remote_runner.py"), str(self.home / "policy.json")],
                                     creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
        try:
            deadline = time.monotonic() + 25
            while self.store.runs(item["id"])[0]["status"] != "completed" and time.monotonic() < deadline:
                self.call("projects")  # the open app reads the same files meanwhile
                time.sleep(.1)
            run = self.store.runs(item["id"])[0]
            self.assertEqual(run["status"], "completed", run)
            self.assertTrue(automation_service.running(home))
            self.assertFalse(automation_service.outdated(home))
            self.assertEqual(self.plans, [])
            self.assertEqual(self.call("chat", project=project, chat=run["chat"])["turns"][0]["state"], "succeeded")
        finally:
            automation_service.stop(home)
            scheduler.wait(timeout=15)

    def test_scheduler_of_an_older_version_is_noticed(self):
        home = self.home / "remote-control"
        home.mkdir()
        with mock.patch.object(automation_service, "running", return_value=True):
            self.assertTrue(automation_service.outdated(home))
            (home / "automation-scheduler.version").write_text(automation_service.VERSION, encoding="utf-8")
            self.assertFalse(automation_service.outdated(home))
        self.assertFalse(automation_service.outdated(home))


if __name__ == "__main__":
    unittest.main()
