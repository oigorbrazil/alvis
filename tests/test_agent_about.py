"""The text about the person reaches every agent of its profile, and no other."""
import sqlite3
import unittest
import uuid

import test_opus_agent as shared
from agent_workspace import AgentWorkspace


class AgentAboutTest(unittest.TestCase):
    setUp, call, finish_chat = (getattr(shared.AgentWorkspaceTest, name) for name in ("setUp", "call", "finish_chat"))

    def sent(self):
        """The last request as the provider receives it."""
        with self.workspace.jobs.db() as db:
            return db.execute("SELECT prompt FROM tasks ORDER BY rowid DESC LIMIT 1").fetchone()["prompt"]

    def ask(self, agent, chat=None):
        chat = chat or self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
        self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex,
                  prompt="Olá", mode="read-only", model="")
        self.finish_chat(agent["project"], chat)
        return chat, self.sent()

    def test_every_agent_of_the_profile_reads_it(self):
        home = self.call("projects")["workspaces"][0]["id"]
        other = self.call("add-workspace", name="Trabalho")["id"]
        loose = self.call("add-agent", workspace=home, name="Pessoal", provider="claude", path="", instructions="Seja breve.")
        linked = self.call("add-agent", workspace=home, name="Código", provider="codex", path=str(self.project))
        foreign = self.call("add-agent", workspace=other, name="Vizinho", provider="codex", path="")
        chat, before = self.ask(loose)
        self.assertNotIn("Sobre a pessoa", before)

        saved = self.call("about", workspace=home, about="  Trabalho com cerâmica. ", replies="Direto ao ponto.")
        self.assertEqual((saved["about"], saved["replies"], saved["agents"]), ("Trabalho com cerâmica.", "Direto ao ponto.", 2))
        for agent, talk in ((loose, chat), (linked, None)):
            prompt = self.ask(agent, talk)[1]
            self.assertIn("Sobre a pessoa\nTrabalho com cerâmica.", prompt)
            self.assertIn("Como ela prefere as respostas\nDireto ao ponto.", prompt)
        self.assertNotIn("cerâmica", self.ask(foreign)[1])
        # The agent's own instructions come first, and the request stays last.
        prompt = self.ask(loose, chat)[1]
        self.assertLess(prompt.index("Seja breve."), prompt.index("cerâmica"))
        self.assertLess(prompt.index("cerâmica"), prompt.index("Pedido atual"))

        self.call("about", workspace=home, about="")
        prompt = self.ask(loose, chat)[1]
        self.assertNotIn("cerâmica", prompt)
        self.assertIn("Direto ao ponto.", prompt)

    def test_the_longest_text_still_leaves_room_for_the_request(self):
        home = self.call("projects")["workspaces"][0]["id"]
        agent = self.call("add-agent", workspace=home, name="Cheio", provider="codex", path="", instructions="i" * 7000)
        self.call("about", workspace=home, about="a" * 2000, replies="r" * 2000)
        chat = self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
        for _ in range(2):
            self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex,
                      prompt="p" * 24000, mode="read-only", model="", reset=True)
            self.finish_chat(agent["project"], chat)
        prompt = self.sent()
        self.assertIn("p" * 24000, prompt)
        self.assertIn("a" * 2000, prompt)

    def test_refuses_what_it_cannot_keep(self):
        home = self.call("projects")["workspaces"][0]["id"]
        self.call("about", workspace=home, about="Fica")
        for body in ({"workspace": home, "about": "x" * 2001}, {"workspace": home, "replies": 3}, {"workspace": "outro", "about": "x"}):
            self.assertFalse(self.workspace.action({"action": "about", **body})["ok"])
        self.assertFalse(self.workspace.action({"action": "about", "workspace": home}, remote=True)["ok"])
        self.assertEqual(self.call("about", workspace=home)["about"], "Fica")

    def test_a_file_from_before_this_gains_the_text(self):
        home = self.call("projects")["workspaces"][0]["id"]
        file = self.workspace.home / "workspace.sqlite3"
        db = sqlite3.connect(file)
        for name in ("about", "replies"):
            db.execute(f"ALTER TABLE workspaces DROP COLUMN {name}")
        db.commit()
        db.close()
        self.workspace = AgentWorkspace(self.home / "policy.json")
        self.assertEqual(self.call("about", workspace=home)["about"], "")


if __name__ == "__main__":
    unittest.main()
