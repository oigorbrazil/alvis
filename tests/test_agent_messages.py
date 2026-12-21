"""Going on from a message, going back to it and pinning it. Nothing that was said is lost."""
import json
from pathlib import Path
import sys
import time
import uuid

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
from agent_messages import MESSAGE_ACTIONS
from agent_workspace import REMOTE_ACTIONS
from test_opus_agent import AgentWorkspaceTest as Base


class AgentMessagesTest(Base):
    def start(self, provider="claude"):
        added = self.call("add-agent", name="Ana " + provider, provider=provider)
        self.place, self.agent = {"project": added["project"]}, added["id"]
        self.chat = self.call("new-chat", **self.place, agent=self.agent, request=uuid.uuid4().hex, direct=True)["id"]
        return [self.say(text) for text in ("primeiro", "segundo", "terceiro")]

    def say(self, prompt, chat=None, files=()):
        request = uuid.uuid4().hex
        self.call("send", **self.place, chat=chat or self.chat, profile=self.agent, request=request, prompt=prompt, mode="read-only", attachments=list(files))
        self.finish_chat(self.place["project"], chat or self.chat)
        return request

    def page(self, chat=None):
        return self.call("chat", **self.place, chat=chat or self.chat)

    def asked(self, chat=None):
        return [turn["prompt"] for turn in self.page(chat)["turns"]]

    def session(self, request):
        """The provider session the request ran in, and whether it went on from an earlier one."""
        with self.workspace.db() as db:
            task = db.execute("SELECT task_id FROM turns WHERE id=?", (request,)).fetchone()[0]
        worker, = json.loads((self.workspace.jobs.task_folder(task) / "plan.json").read_text(encoding="utf-8"))["workers"]
        return worker

    def refused(self, action, text, **body):
        result = self.workspace.action({"action": action, **self.place, **body})
        self.assertFalse(result["ok"], result)
        self.assertIn(text, result["error"])

    def test_goes_on_from_an_answer_in_another_conversation(self):
        for provider in ("claude", "codex"):
            with self.subTest(provider):
                _, second, _ = self.start(provider)
                fork = self.call("fork-chat", **self.place, chat=self.chat, turn=second)
                self.assertEqual((self.asked(), self.asked(fork["id"])), (["primeiro", "segundo", "terceiro"], ["primeiro", "segundo"]))
                self.assertEqual([t["result"] for t in self.page(fork["id"])["turns"]], [t["result"] for t in self.page()["turns"][:2]])
                self.assertEqual(self.call("project", **self.place, agent=self.agent, direct=True)["direct_chat"], fork["id"])
                # The session of the provider also holds "terceiro", so the new conversation does not enter it.
                worker = self.session(self.say("outro caminho", fork["id"]))
                self.assertFalse(worker.get("resume"))
                self.assertIn("segundo", worker["task"])
                self.assertNotIn("terceiro", worker["task"].split("Contexto da conversa")[-1])
                self.assertEqual(self.asked(), ["primeiro", "segundo", "terceiro"])

    def test_the_message_can_be_written_again_in_the_new_conversation(self):
        first, second, _ = self.start()
        fork = self.call("fork-chat", **self.place, chat=self.chat, turn=second, before=True)
        self.assertEqual((fork["draft"], self.asked(fork["id"])), ("segundo", ["primeiro"]))
        empty = self.call("fork-chat", **self.place, chat=self.chat, turn=first, before=True)
        self.assertEqual((empty["draft"], self.asked(empty["id"])), ("primeiro", []))

    def test_goes_back_and_returns(self):
        _, second, _ = self.start()
        before = self.page()["checkpoint"]
        back = self.call("rewind-chat", **self.place, chat=self.chat, turn=second)
        self.assertEqual((back["draft"], len(back["turns"]), self.asked()), ("segundo", 2, ["primeiro"]))
        aside, = [chat for chat in self.call("project", **self.place)["chats"] if chat["id"] == back["aside"]]
        self.assertTrue(aside["archived"])
        self.assertEqual(self.asked(back["aside"]), ["segundo", "terceiro"])
        self.call("rejoin-chat", **self.place, chat=self.chat, aside=back["aside"], mark=back["mark"])
        self.assertEqual((self.asked(), self.page()["checkpoint"]), (["primeiro", "segundo", "terceiro"], before))
        self.refused("rejoin-chat", "não estão mais guardadas", chat=self.chat, aside=back["aside"], mark=back["mark"])
        self.assertTrue(self.session(self.say("quarto")).get("resume"))  # as if nothing had happened

    def test_the_agent_forgets_what_was_taken_out(self):
        for provider in ("claude", "codex"):
            with self.subTest(provider):
                _, second, _ = self.start(provider)
                back = self.call("rewind-chat", **self.place, chat=self.chat, turn=second)
                worker = self.session(self.say("outro segundo"))
                self.assertFalse(worker.get("resume"))
                self.assertNotIn("terceiro", worker["task"].split("Contexto da conversa")[-1])
                self.refused("rejoin-chat", "já continuou", chat=self.chat, aside=back["aside"], mark=back["mark"])
                self.assertEqual(self.asked(), ["primeiro", "outro segundo"])

    def test_files_follow_the_message(self):
        self.start()
        note = self.home.parent / "nota.txt"
        note.write_text("conteúdo", encoding="utf-8")
        file = self.call("attach", **self.place, chat=self.chat, path=str(note))["attachment"]["id"]
        request = self.say("com anexo", files=[file])
        fork = self.call("fork-chat", **self.place, chat=self.chat, turn=request)
        self.assertEqual([a["name"] for a in self.page(fork["id"])["turns"][-1]["attachments"]], ["nota.txt"])
        back = self.call("rewind-chat", **self.place, chat=self.chat, turn=request)
        again, = back["attachments"]
        self.say("de novo", files=[again["id"]])
        self.assertEqual([a["name"] for a in self.page()["turns"][-1]["attachments"]], ["nota.txt"])

    def test_pins_are_listed_and_do_not_follow_a_copy(self):
        _, second, _ = self.start()
        self.call("pin-message", **self.place, chat=self.chat, turn=second, pinned=True)
        page = self.page()
        self.assertEqual(([pin["id"] for pin in page["pins"]], [bool(t["pinned"]) for t in page["turns"]]), ([second], [False, True, False]))
        self.assertTrue(page["pins"][0]["text"])
        self.assertEqual(self.page(self.call("fork-chat", **self.place, chat=self.chat, turn=second)["id"])["pins"], [])
        self.call("pin-message", **self.place, chat=self.chat, turn=second, pinned=False)
        self.assertEqual(self.page()["pins"], [])

    def test_a_copy_counts_once_and_outlives_the_first_conversation(self):
        _, _, third = self.start()
        asked = self.call("year")["requests"]
        fork = self.call("fork-chat", **self.place, chat=self.chat, turn=third)["id"]
        self.assertEqual(self.call("year")["requests"], asked)
        self.assertFalse(next(a for a in self.call("activity")["activities"] if a["chat"] == fork)["notify"])
        said = [t["result"] for t in self.page(fork)["turns"]]
        self.call("trash-chat", **self.place, chat=self.chat)
        self.call("purge", id=self.chat)
        self.assertEqual([t["result"] for t in self.page(fork)["turns"]], said)

    def test_only_this_computer_and_only_when_idle(self):
        self.assertFalse(REMOTE_ACTIONS.intersection(MESSAGE_ACTIONS))
        self.start()
        self.refused("rewind-chat", "não está mais", chat=self.chat, turn="outra")
        running = uuid.uuid4().hex
        self.call("send", **self.place, chat=self.chat, profile=self.agent, request=running, prompt="simulate streaming work", mode="read-only")
        self.refused("rewind-chat", "trabalhando", chat=self.chat, turn=running)
        self.refused("fork-chat", "Espere", chat=self.chat, turn=running)
        self.call("stop", **self.place, chat=self.chat, request=running)
        for _ in range(100):
            if self.page()["turns"][-1]["state"] == "stopped":
                break
            time.sleep(.05)
        self.assertEqual(len(self.call("rewind-chat", **self.place, chat=self.chat, turn=running)["turns"]), 1)
