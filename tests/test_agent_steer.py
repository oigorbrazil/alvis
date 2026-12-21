"""A message that reaches the agent while it works: the service, and the processes that talk to Codex and Claude."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from unittest import mock
import uuid

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
from agent_codex import AppServer
from agent_steer import NOTE
from agent_steps import answer_after, turn_story
import test_opus_agent as shared


class AgentSteerTest(unittest.TestCase):
    setUp, call = shared.AgentWorkspaceTest.setUp, shared.AgentWorkspaceTest.call

    def begin(self, prompt=":guided: ajuste o contexto", mode="read-only"):
        added = self.call("add-agent", name="Ana", provider="claude")
        self.place, self.agent = {"project": added["project"]}, added["id"]
        self.chat = self.call("new-chat", **self.place, agent=self.agent, request=uuid.uuid4().hex, direct=True)["id"]
        self.first = self.say(prompt, mode=mode)
        self.until(lambda page: page["guides"])

    def say(self, prompt, mode="read-only", **body):
        request = uuid.uuid4().hex
        self.call("send", **self.place, chat=self.chat, profile=self.agent, request=request, prompt=prompt, mode=mode, **body)
        return request

    def page(self):
        return self.call("chat", **self.place, chat=self.chat)

    def until(self, ready):
        deadline = time.monotonic() + 20
        while time.monotonic() < deadline:
            page = self.page()
            if ready(page):
                return page
            time.sleep(.03)
        self.fail(page)

    def release(self):
        with self.workspace.db() as db:
            tasks = [row[0] for row in db.execute("SELECT task_id FROM turns")]
        for task in tasks:
            (self.workspace.jobs.task_folder(task) / "release").touch()

    def ended(self, turns):
        return self.until(lambda page: len(page["turns"]) == turns and all(t["state"] == "succeeded" for t in page["turns"]) and not page["queue"]["items"])

    def test_the_message_joins_the_work_and_the_answer(self):
        self.begin()
        self.say("use o prazo novo", steer=True)
        page = self.until(lambda page: not page["queue"]["items"])
        turn, = page["turns"]
        self.assertEqual(turn["state"], "running")  # nothing was stopped
        self.assertEqual([next(iter(item)) for item in turn["flow"]], ["group", "text", "steer", "group"])
        self.assertEqual(turn["flow"][2]["steer"], "use o prazo novo")
        self.release()
        turn, = self.ended(1)["turns"]
        self.assertEqual(turn["tail"], "Pronto, com o que você pediu no caminho.")
        context = self.call("agent-context", **self.place, agent=self.agent)
        self.assertIn("use o prazo novo", json.dumps(context, ensure_ascii=False))

    def test_a_message_just_read_is_never_shown_twice(self):
        self.begin()
        with mock.patch.object(self.workspace, "settle_steers"):  # the moment before the queue is put in order
            self.say("use o prazo novo", steer=True)
            page = self.until(lambda page: any("steer" in item for item in page["turns"][0]["flow"]))
        self.assertEqual(page["queue"]["items"], [])
        self.release()
        self.ended(1)

    def test_what_the_agent_did_not_read_is_answered_next(self):
        self.begin(":guided-deaf: ajuste")
        self.say("mais uma coisa", steer=True)
        item, = self.page()["queue"]["items"]
        self.assertEqual((item["state"], item["prompt"]), ("steering", "mais uma coisa"))
        self.assertTrue(self.workspace.has_pending())
        self.release()
        self.assertEqual([turn["prompt"] for turn in self.ended(2)["turns"]], [":guided-deaf: ajuste", "mais uma coisa"])

    def test_only_words_for_the_same_agent_and_permission_go_along(self):
        self.begin()
        self.say("altere o arquivo", mode="write", steer=True)
        self.say("com outro modelo", model="outro", steer=True)
        self.say("na fila")
        items = self.page()["queue"]["items"]
        self.assertEqual([(item["state"], item["guides"]) for item in items], [("queued", False), ("queued", False), ("queued", True)])
        refused = self.workspace.action({"action": "queue", **self.place, "chat": self.chat, "operation": "steer", "delivery": items[0]["id"]})
        self.assertIn("continua na fila", refused["error"])
        self.call("queue", **self.place, chat=self.chat, operation="steer", delivery=items[2]["id"])
        self.until(lambda page: len(page["queue"]["items"]) == 2)
        for item in items[:2]:
            self.call("queue", **self.place, chat=self.chat, operation="cancel", delivery=item["id"])
        self.release()
        self.ended(1)

    def test_a_message_waits_when_nothing_is_running(self):
        self.begin()
        self.release()
        page = self.ended(1)
        self.assertFalse(page["guides"])
        self.say("depois", steer=True)
        self.ended(2)

    def test_an_answer_that_begins_like_an_earlier_text_stays_whole(self):
        self.assertEqual(answer_after([{"text": "Oi"}], "Oi de novo"), "Oi de novo")
        self.assertEqual(answer_after([{"text": "Oi"}], "Oi\n\nde novo"), "de novo")


class ProviderTest(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.addCleanup(directory.cleanup)
        self.task = Path(directory.name)
        self.box = self.task / "run/workers/remote/steer"
        self.identity = uuid.uuid4().hex

    def drop(self):
        deadline = time.monotonic() + 15
        while not self.box.is_dir() and time.monotonic() < deadline:
            time.sleep(.01)
        (self.box / f"1-{self.identity}.json").write_text(json.dumps({"id": self.identity, "text": "então"}), encoding="utf-8")

    def claude(self, prompt, steer=True):
        process = subprocess.Popen([sys.executable, str(ROOT / "skills/coding/scripts/agent_claude.py"), "--steer", str(self.box), "--",
                                    sys.executable, str(ROOT / "tests/fake_claude.py")], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        if steer:
            threading.Thread(target=self.drop, daemon=True).start()
        output, _ = process.communicate(prompt.encode(), timeout=40)
        self.assertEqual(process.returncode, 0)
        self.assertFalse(self.box.exists())
        (self.box.parent).mkdir(parents=True, exist_ok=True)
        (self.box.parent / "stdout.log").write_bytes(output)
        return [json.loads(line) for line in output.splitlines()]

    def test_claude_reads_the_message_between_two_steps(self):
        events = self.claude("work")
        self.assertEqual([event["type"] for event in events], ["assistant", "user.steer", "assistant", "result"])
        self.assertEqual(events[1], {"type": "user.steer", "id": self.identity, "text": "então"})
        self.assertEqual(events[-1]["result"], "Com então")

    def test_claude_answers_next_what_arrived_at_the_end(self):
        events = self.claude("late")
        self.assertEqual([event["type"] for event in events], ["assistant", "user.steer", "assistant", "result"])
        self.assertEqual((events[-1]["result"], events[-1]["usage"]), ("Segunda: então", {"input_tokens": 5, "output_tokens": 2}))
        flow = turn_story(self.task, "succeeded")[2]
        self.assertEqual([next(iter(item)) for item in flow], ["text", "steer"])
        self.assertEqual(answer_after(flow, events[-1]["result"]), "Segunda: então")

    def test_claude_ends_by_itself_without_a_message(self):
        self.assertEqual([event["type"] for event in self.claude("alone", False)], ["assistant", "result"])

    def test_codex_receives_the_message_in_the_turn(self):
        script = self.task / "server.py"
        script.write_text('''
import json, sys
def write(**frame): print(json.dumps(frame), flush=True)
def event(name, **more): write(method=name, params={"threadId": "t", "turnId": "u", **more})
for line in sys.stdin:
    frame = json.loads(line); method = frame.get("method"); params = frame.get("params") or {}
    if method in ("thread/start",): write(id=frame["id"], result={"thread": {"id": "t"}})
    elif method == "turn/start":
        write(id=frame["id"], result={"turn": {"id": "u"}})
        event("item/completed", item={"id": "0", "type": "userMessage", "content": params["input"]})
    elif method == "turn/steer":
        assert params["expectedTurnId"] == "u"
        write(id=frame["id"], result={"turnId": "u"})
        event("item/completed", item={"id": "1", "type": "userMessage", "clientId": params["clientUserMessageId"], "content": params["input"]})
        event("item/completed", item={"id": "2", "type": "agentMessage", "text": params["input"][0]["text"][-5:]})
        write(method="turn/completed", params={"threadId": "t", "turn": {"id": "u", "status": "completed"}})
    elif "id" in frame: write(id=frame["id"], result={})
''', encoding="utf-8")
        process = subprocess.Popen([sys.executable, "-X", "utf8", str(script)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding="utf-8")
        self.addCleanup(process.stdout.close)  # last: the reader only lets go of it when the process ends
        self.addCleanup(process.wait)
        self.addCleanup(process.stdin.close)
        threading.Thread(target=self.drop, daemon=True).start()
        said = []
        server = AppServer(process)
        server.emit = lambda event, **fields: said.append((event, fields))
        args = type("Args", (), dict(resume=None, mode="read-only", model=None, effort=None, cwd=str(self.task), output=self.task / "result.md", steer=str(self.box)))
        server.run(args, "trabalhe")
        self.assertIn(("user.steer", {"id": self.identity, "text": "então"}), said)
        self.assertEqual((self.task / "result.md").read_text(encoding="utf-8"), "então")
        self.assertFalse(self.box.exists())
        self.assertTrue(NOTE.endswith("\n\n"))


if __name__ == "__main__":
    unittest.main()
