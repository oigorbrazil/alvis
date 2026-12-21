"""Tasks: requests handed to agents in their own conversations and followed in one page."""
import unittest
import uuid

import test_opus_agent as shared


class AgentTasksTest(unittest.TestCase):
    setUp, call, finish_chat = (getattr(shared.AgentWorkspaceTest, name) for name in ("setUp", "call", "finish_chat"))

    def agent(self, name="Revisor", workspace=""):
        home = workspace or self.call("projects")["workspaces"][0]["id"]
        return self.call("add-agent", workspace=home, name=name, provider="codex", path="")

    def start(self, agent, prompt, mode="read-only", **extra):
        order = dict(agent=agent["id"], prompt=prompt, mode=mode, chat=uuid.uuid4().hex, request=uuid.uuid4().hex, **extra)
        return order, self.call("start-task", **order)

    def lines(self):
        return {line["chat"]: line for line in self.call("tasks")["tasks"]}

    def test_a_task_goes_through_the_sections_until_it_is_seen_and_archived(self):
        other = self.call("add-workspace", name="Trabalho")["id"]
        agent = self.agent(workspace=other)
        self.assertEqual([a["name"] for a in self.call("tasks")["agents"]], ["Revisor"])
        self.assertNotIn("instructions", self.call("tasks")["agents"][0])
        order, place = self.start(agent, "wait pela revisão do contrato")
        self.assertEqual((place["workspace"], place["project"], place["chat"]), (other, agent["project"], order["chat"]))
        line = self.lines()[order["chat"]]
        self.assertEqual((line["section"], line["title"], line["profile"], line["mode"]),
                         ("working", "wait pela revisão do contrato", "Trabalho", "read-only"))
        refused = self.workspace.action({"action": "archive-chat", "project": agent["project"], "chat": order["chat"], "archived": True})
        self.assertIn("trabalhando", refused["error"])
        self.call("stop", project=agent["project"], chat=order["chat"], request=order["request"])
        for _ in range(100):
            if self.lines()[order["chat"]]["state"] == "stopped":
                break
            shared.time.sleep(.05)
        self.assertEqual(self.lines()[order["chat"]]["section"], "done")  # the person stopped it, so there is nothing to tell

        order, _ = self.start(agent, "Resuma o contrato")
        self.finish_chat(agent["project"], order["chat"])
        line = self.lines()[order["chat"]]
        self.assertEqual((line["section"], line["state"]), ("needs_you", "succeeded"))
        self.call("chat", project=agent["project"], chat=order["chat"])
        self.assertEqual(self.lines()[order["chat"]]["section"], "needs_you")  # read by the app, not by the person
        self.call("chat", project=agent["project"], chat=order["chat"], seen=True)
        self.assertEqual(self.lines()[order["chat"]]["section"], "done")
        self.call("archive-chat", project=agent["project"], chat=order["chat"], archived=True)
        self.assertEqual(self.lines()[order["chat"]]["section"], "archived")
        # Another request brings it back, and its answer is new again.
        self.call("send", project=agent["project"], chat=order["chat"], profile=agent["id"], request=uuid.uuid4().hex,
                  prompt="E os prazos?", mode="read-only", model="")
        self.assertIn(self.lines()[order["chat"]]["section"], ("working", "needs_you"))
        self.finish_chat(agent["project"], order["chat"])
        self.assertEqual(self.lines()[order["chat"]]["section"], "needs_you")
        self.call("trash-chat", project=agent["project"], chat=order["chat"])
        self.assertNotIn(order["chat"], self.lines())
        self.call("purge", id=order["chat"])
        with self.workspace.db() as db:
            self.assertIsNone(db.execute("SELECT 1 FROM agent_tasks WHERE chat_id=?", (order["chat"],)).fetchone())

    def test_a_request_sent_twice_is_one_task_with_one_copy_of_the_files(self):
        agent = self.agent()
        note = self.project / "nota.md"
        note.write_text("Prazo: sexta.", encoding="utf-8")
        order, place = self.start(agent, "Leia a nota", files=[str(note)])
        self.assertEqual(self.call("start-task", **order), {**place})
        self.finish_chat(agent["project"], order["chat"])
        turns = self.call("chat", project=agent["project"], chat=order["chat"])["turns"]
        self.assertEqual([[file["name"] for file in turn["attachments"]] for turn in turns], [["nota.md"]])
        changed = self.workspace.action({"action": "start-task", **order, "prompt": "Outra coisa"})
        self.assertIn("outro pedido", changed["error"])
        # A refused file leaves no empty conversation behind.
        chat = uuid.uuid4().hex
        refused = self.workspace.action({"action": "start-task", "agent": agent["id"], "prompt": "Leia", "mode": "read-only", "chat": chat,
                                         "request": uuid.uuid4().hex, "files": [str(self.project / "programa.exe")]})
        self.assertFalse(refused["ok"])
        self.assertNotIn(chat, self.lines())
        self.assertNotIn(chat, [c["id"] for c in self.call("project", project=agent["project"])["chats"]])

    def test_changes_wait_their_turn_and_opus_tasks_are_in_the_same_page(self):
        agent = self.agent()
        first, _ = self.start(agent, "wait pelo sinal", "write")
        second, _ = self.start(agent, "Ajuste o texto", "write")
        lines = self.lines()
        self.assertEqual([(lines[o["chat"]]["section"], lines[o["chat"]]["mode"]) for o in (first, second)], [("working", "write"), ("waiting", "write")])
        self.call("stop", project=agent["project"], chat=first["chat"], request=first["request"])
        for _ in range(100):
            if self.lines()[second["chat"]]["section"] == "needs_you":
                break
            shared.time.sleep(.05)
        self.assertEqual(self.lines()[second["chat"]]["section"], "needs_you")
        self.call("voice", workspace="")
        chat = uuid.uuid4().hex
        self.call("delegate", agent=agent["id"], prompt="Confira o texto.", turn="", chat=chat, request=uuid.uuid4().hex)
        self.finish_chat(agent["project"], chat)
        self.assertEqual((self.lines()[chat]["by_opus"], self.lines()[chat]["section"], self.lines()[first["chat"]]["by_opus"]), (True, "needs_you", False))
        # Tasks from before this page are there, as already seen.
        with self.workspace.db() as db:
            db.execute("DELETE FROM agent_tasks WHERE chat_id=?", (chat,))
        self.workspace.initialize()
        self.assertEqual(self.lines()[chat]["section"], "done")


if __name__ == "__main__":
    unittest.main()
