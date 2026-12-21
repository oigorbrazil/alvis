"""The run opened while the person is still talking, through the real launch chain and a Codex of our own."""
import json
import os
from pathlib import Path
import shutil
import sys
import tempfile
import time
import unittest
from unittest import mock
import uuid

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))

from agent_workspace import AgentWorkspace  # noqa: E402
import ready_task  # noqa: E402


class ReadyTaskTest(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.addCleanup(directory.cleanup)
        self.home = Path(directory.name)
        tools = self.home / "tools"
        tools.mkdir()
        fake = tools / "fake_codex.py"
        shutil.copy(ROOT / "tests/fake_codex.py", fake)
        self.tools = tools
        if os.name == "nt":
            (tools / "codex.cmd").write_text(f'@echo off\n"{sys.executable}" "{fake}" %*\n', encoding="utf-8")
        else:
            (tools / "codex").write_text(f'#!/bin/sh\nexec "{sys.executable}" "{fake}" "$@"\n', encoding="utf-8")
            (tools / "codex").chmod(0o755)
        environment = mock.patch.dict(os.environ, {"PATH": str(tools) + os.pathsep + os.environ["PATH"],
                                                   "CODEX_HOME": str(self.home / "codex")})
        environment.start()
        self.addCleanup(environment.stop)
        self.workspace = AgentWorkspace(self.home / "policy.json")
        self.jobs = self.workspace.jobs
        self.addCleanup(self.close)
        self.profile = self.call("projects")["workspaces"][0]["id"]
        self.call("voice", workspace=self.profile, provider="codex")

    def close(self):
        self.jobs.discard_ready()
        for process in [*self.jobs.processes.values(), *(process for process, _ in self.jobs.leftovers)]:
            process.wait(timeout=20)

    def call(self, action, **body):
        result = self.workspace.action({"action": action, **body})
        self.assertTrue(result["ok"], result)
        return result

    def heard(self, method):
        lines = [json.loads(line) for file in self.tools.glob("heard-*.jsonl")
                 for line in file.read_text(encoding="utf-8").splitlines() if line.endswith("}")]
        return sorted((line for line in lines if line["method"] == method), key=lambda line: line["at"])

    def until(self, ready, message):
        deadline = time.monotonic() + 25
        while not ready():
            self.assertLess(time.monotonic(), deadline, message)
            time.sleep(.05)

    def ready(self, chat):
        self.assertTrue(self.call("voice-ready", workspace=self.profile, chat=chat)["ready"])

    def ask(self, chat, text):
        place = self.call("voice-send", workspace=self.profile, chat=chat, request=uuid.uuid4().hex, prompt=text)
        turn = {}

        def finished():
            turn.update(self.call("chat", project=place["project"], chat=chat)["turns"][-1])
            return turn["state"] not in ("pending", "queued", "starting", "running", "stopping")
        self.until(finished, "A resposta não chegou.")
        return turn

    def test_codex_slot_survives_a_new_local_chat_and_internal_work_is_temporary(self):
        first, second = uuid.uuid4().hex, uuid.uuid4().hex
        self.assertEqual(self.ask(first, "Primeira conversa")["state"], "succeeded")
        self.ready(second)
        self.assertEqual(self.ask(second, "Outro dia")["state"], "succeeded")
        self.assertEqual(len(self.heard("thread/start")), 1)
        self.assertFalse(self.heard("thread/start")[0]["ephemeral"])
        self.assertEqual(self.heard("thread/resume")[0]["thread"], "thread-1")
        with self.jobs.db() as db:
            self.assertEqual(db.execute("select count(distinct session_id) from tasks").fetchone()[0], 1)
        self.call("voice-tune", workspace=self.profile, request=uuid.uuid4().hex, prompt="Seja breve", now={})
        self.until(lambda: len(self.heard("thread/start")) == 2, "Configuração não abriu.")
        self.assertTrue(self.heard("thread/start")[-1]["ephemeral"])

    def test_private_request_does_not_enter_the_agent_thread(self):
        chat = uuid.uuid4().hex
        self.ask(chat, "Olá")
        self.ask(chat, "Não registre esta conversa. MarcadorPrivado")
        self.ask(chat, "Qual é o próximo passo?")
        self.assertEqual([x["ephemeral"] for x in self.heard("thread/start")], [False, True])
        self.assertEqual(len(self.heard("thread/resume")), 1)
        self.assertNotIn("MarcadorPrivado", self.heard("turn/start")[-1]["text"])

    def test_two_agents_keep_distinct_sessions_and_speed_is_of_one_request(self):
        for name in ("Ana", "Bia"):
            who = self.call("add-agent", name=name, provider="codex", path="")
            for i in range(2):
                chat = uuid.uuid4().hex
                self.call("new-chat", project=who["project"], agent=who["id"], request=chat)
                self.call("send", project=who["project"], chat=chat, profile=who["id"],
                          mode="read-only", request=uuid.uuid4().hex, prompt="Olá", **({"speed": "fast"} if i else {}))
                self.until(lambda: self.call("chat", project=who["project"], chat=chat)["turns"][-1]["state"]=="succeeded", "Sem resposta")
        with self.jobs.db() as db:
            self.assertEqual(db.execute("select count(distinct session_id) from tasks").fetchone()[0], 2)
        self.assertEqual(len(self.heard("thread/start")), 2)
        self.assertEqual(len(self.heard("thread/resume")), 2)
        self.assertEqual([line["tier"] for line in self.heard("turn/start")], [None, "priority"] * 2)

    def test_the_request_uses_the_conversation_that_was_already_open(self):
        chat = uuid.uuid4().hex
        self.ready(chat)
        self.until(lambda: self.heard("thread/start"), "O provedor não abriu antes do pedido.")
        self.assertEqual(self.heard("thread/start")[0]["web"], "web_search=live")  # Alvis searches the internet by itself
        self.assertEqual(self.heard("turn/start"), [])
        waiting = self.jobs.ready["id"]
        self.ready(chat)
        self.assertEqual(self.jobs.ready["id"], waiting)
        with self.jobs.db() as db:
            self.assertEqual(db.execute("SELECT COUNT(*) FROM tasks").fetchone()[0], 0)

        turn = self.ask(chat, "Que dia é hoje?")
        self.assertEqual((turn["state"], turn["result"]), ("succeeded", "Tudo certo."))
        asked, = self.heard("turn/start")
        self.assertEqual(asked["pid"], self.heard("thread/start")[0]["pid"])
        self.assertIn("Que dia é hoje?", asked["text"])
        self.assertIn("agente principal do Alvis", asked["text"])
        self.assertNotIn(ready_task.MARK, asked["text"])
        self.assertFalse(asked["inherited"])
        self.assertIsNone(self.jobs.ready)
        with self.jobs.db() as db:
            self.assertEqual(db.execute("SELECT id FROM tasks").fetchone()[0], waiting)
        self.assertFalse((self.jobs.task_folder(waiting) / ready_task.OPENED).exists())

        # The next call goes on in the same native conversation.
        self.ready(chat)
        self.until(lambda: self.heard("thread/resume"), "A conversa não foi retomada.")
        self.assertEqual(self.ask(chat, "E amanhã?")["state"], "succeeded")
        self.assertEqual(self.heard("turn/start")[1]["pid"], self.heard("thread/resume")[0]["pid"])

    def test_a_different_request_starts_the_usual_way_and_the_open_run_ends_without_asking(self):
        self.ready(uuid.uuid4().hex)
        process, folder = self.jobs.ready["process"], self.jobs.task_folder(self.jobs.ready["id"])
        self.assertEqual(self.ask(uuid.uuid4().hex, "Outra conversa")["state"], "succeeded")
        self.assertEqual(len(self.heard("turn/start")), 1)
        self.jobs.discard_ready()
        self.until(lambda: process.poll() is not None, "A execução sem pedido não terminou.")
        self.assertEqual(len(self.heard("turn/start")), 1)
        self.jobs.sweep_ready()
        self.assertFalse(folder.exists())

    def test_a_run_that_ended_by_itself_is_not_used(self):
        chat = uuid.uuid4().hex
        self.ready(chat)
        ready_task.runner.atomic_write_json(self.jobs.task_folder(self.jobs.ready["id"]) / ready_task.REQUEST, {})
        self.until(lambda: self.jobs.ready["process"].poll() is not None, "A execução não terminou.")
        self.assertEqual(self.ask(chat, "Ainda funciona?")["state"], "succeeded")
        self.assertEqual(len(self.heard("turn/start")), 1)


if __name__ == "__main__":
    unittest.main()
