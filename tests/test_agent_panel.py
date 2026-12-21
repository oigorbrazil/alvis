"""Panel beside a conversation: context measure, what the app sent, files made and changes of the folder."""
import json
import os
import subprocess
import unittest
import uuid

import test_opus_agent as shared
import agent_context


class AgentPanelTest(unittest.TestCase):
    call, finish_chat = (getattr(shared.AgentWorkspaceTest, name) for name in ("call", "finish_chat"))

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)
        self.workspace.brain_folder = lambda: ""  # never the real Second Brain
        self.agent = self.call("add-agent", path=str(self.project), name="Revisor", provider="codex", instructions="Responda em português. " * 20)

    def ask(self, prompt, chat=None, usage=None, **body):
        agent = self.agent
        chat = chat or self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
        self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex, prompt=prompt, mode="read-only", **body)
        self.finish_chat(agent["project"], chat)
        if usage:
            with self.workspace.db() as db:
                task = db.execute("SELECT task_id FROM turns WHERE chat_id=? ORDER BY rowid DESC", (chat,)).fetchone()[0]
            with open(self.workspace.jobs.task_folder(task) / "run/workers/remote/stdout.log", "a", encoding="utf-8") as log:
                log.write("\n" + json.dumps({"type": "context.usage", **usage}) + "\n")
        return chat

    def panel(self, chat="", **body):
        return self.call("panel", project=self.agent["project"], agent=self.agent["id"], chat=chat, **body)

    def git(self, *words):
        subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "core.autocrlf=false", *words], cwd=self.project, check=True, capture_output=True)

    def test_a_new_conversation_has_a_folder_and_no_measure(self):
        page = self.panel()
        self.assertEqual(page["context"], {"working": False, "compacted": ""})
        self.assertEqual((page["files"], page["changes"], page["personal"]), ([], None, False))
        self.assertTrue(os.path.samefile(page["folder"]["path"], self.project))

    def test_the_measure_is_split_by_what_the_app_sent(self):
        chat = self.ask("Confira o frete", usage={"usedTokens": 20000, "windowTokens": 200000, "estimated": False})
        found = self.panel(chat)["context"]
        self.assertEqual((found["used"], found["window"], found["compacts"], found["stale"], found["estimated"]), (20000, 200000, 160000, False, False))
        self.assertEqual(sum(found["parts"].values()), 20000)
        self.assertGreater(found["parts"]["instructions"], 100)
        self.assertTrue(all(count >= 0 for count in found["parts"].values()))
        # A measure smaller than what was sent is never exceeded by its parts.
        small = self.ask("Outra " * 400, usage={"usedTokens": 300, "windowTokens": 200000, "estimated": True})
        parts = self.panel(small)["context"]["parts"]
        self.assertEqual(sum(parts.values()), 300)
        self.assertTrue(all(count >= 0 for count in parts.values()))

    def test_an_answer_without_measure_keeps_the_last_one_as_old(self):
        chat = self.ask("Primeiro", usage={"usedTokens": 5000, "windowTokens": 100000, "estimated": False})
        self.ask("Segundo", chat)
        found = self.panel(chat)["context"]
        self.assertEqual((found["used"], found["stale"]), (5000, True))
        self.ask("Terceiro", chat, reset=True)
        self.assertTrue(self.panel(chat)["context"]["compacted"])

    def test_the_size_of_the_automatic_summary_goes_with_the_requests(self):
        chat = self.ask("Primeiro", usage={"usedTokens": 90000, "windowTokens": 200000, "estimated": False})
        page = lambda **body: self.call("context", project=self.agent["project"], chat=chat, provider="codex", **body)
        self.assertEqual((page()["compact"], page()["steps"], page()["usage"]), (0, [100000, 150000], None))
        self.assertEqual(page(compact=100000)["context"]["compacts"], 100000)
        self.ask("Segundo", chat, speed="fast")
        with self.workspace.db() as db:
            tasks = [row[0] for row in db.execute("SELECT task_id FROM turns WHERE chat_id=? ORDER BY rowid", (chat,))]
        sent = [json.loads((self.workspace.jobs.task_folder(task) / "plan.json").read_text(encoding="utf-8"))["workers"][0]["opusRuntime"] for task in tasks]
        self.assertEqual([(one.get("compact"), one.get("speed")) for one in sent], [(None, None), (100000, "fast")])
        self.assertEqual(page(compact=0)["compact"], 0)
        for wrong in (5, True, "100000"):
            self.assertFalse(self.workspace.action({"action": "context", "project": self.agent["project"], "provider": "codex", "compact": wrong})["ok"])
        self.assertFalse(self.workspace.action({"action": "context", "project": self.agent["project"], "provider": "codex"}, remote=True)["ok"])

    def test_what_claude_counts(self):
        text = """## Context Usage

**Model:** claude-opus-5-5
**Tokens:** 37.4k / 400k (9%)

### Estimated usage by category

| Category | Tokens | Percentage |
|----------|--------|------------|
| System prompt | 3.5k | 0.9% |
| MCP tools (deferred) | 158.2k | 39.6% |
| Skills | 7.9k | 2.0% |
| Custom agents | 307 | 0.1% |
| Messages | 11.5k | 2.9% |
| Free space | 329.6k | 82.4% |
| Autocompact buffer | 33k | 8.3% |

### Memory Files

| Type | Path | Tokens |
|------|------|--------|
| User | C:\\casa\\CLAUDE.md | 1.8k |

### Skills

| Skill | Source | Tokens |
|-------|--------|--------|
| coding | User | 90 |
"""
        found = agent_context.without_skills(agent_context.read_usage(text))
        self.assertEqual((found["used"], found["window"]), (37400, 400000))
        self.assertEqual([(row["name"], row["tokens"], row["kind"]) for row in found["rows"]], [
            ("Mensagens", 19400, "used"), ("Instruções ao sistema", 3500, "used"), ("Agentes personalizados", 307, "used"),
            ("Reserva para o resumo automático", 33000, "reserve"), ("Espaço livre", 329600, "free"), ("Ferramentas MCP (só quando usadas)", 158200, "later")])
        self.assertEqual([(group["name"], group["count"], group["items"][0]["tokens"]) for group in found["groups"]], [("Arquivos de memória", 1, 1800)])
        for other in ("", "/context isn't available in this environment.", "**Tokens:** muitos / 400k"):
            self.assertIsNone(agent_context.without_skills(agent_context.read_usage(other)))

    def test_files_belong_to_the_conversation(self):
        chat, other = self.ask(":make-files: faça"), self.ask("Só converse")
        self.assertEqual({file["name"] for file in self.panel(chat)["files"]}, {"guia-do-frete.md", "precos.csv"})
        self.assertEqual(self.panel(other)["files"], [])
        self.assertEqual(len(self.call("files")["files"]), 3)

    def test_changes_come_from_git(self):
        self.git("init", "-b", "principal")
        (self.project / "novo.txt").write_text("a\n", encoding="utf-8")
        first = self.panel()["changes"]  # no commit yet
        self.assertEqual((first["branch"], [file["state"] for file in first["files"]]), ("principal", ["new"]))
        for name in ("muda.txt", "sai.txt", "ação.txt"):
            (self.project / name).write_text("um\ndois\n", encoding="utf-8")
        self.git("add", "."), self.git("commit", "-m", "início")
        self.assertEqual(self.panel()["changes"], {"branch": "principal", "github": "", "files": [], "total": 0})
        self.git("remote", "add", "origin", "https://alguem:segredo@github.com/dono/loja.git")
        self.assertEqual(self.panel()["changes"]["github"], "https://github.com/dono/loja")
        self.git("remote", "set-url", "origin", "git@gitlab.com:dono/loja.git")
        self.assertEqual(self.panel()["changes"]["github"], "")
        (self.project / "muda.txt").write_text("um\ntrês\nquatro\n", encoding="utf-8")
        (self.project / "ação.txt").write_text("um\n", encoding="utf-8")
        (self.project / "sai.txt").unlink()
        (self.project / "pasta").mkdir()
        (self.project / "pasta/outro.txt").write_text("x\n", encoding="utf-8")
        found = {file["path"]: (file["state"], file.get("added"), file.get("removed")) for file in self.panel()["changes"]["files"]}
        self.assertEqual(found, {"muda.txt": ("changed", 2, 1), "ação.txt": ("changed", 0, 1), "sai.txt": ("removed", 0, 2), "pasta/outro.txt": ("new", None, None)})
        review = self.call("review", project=self.agent["project"], path="ação.txt")["diff"]
        self.assertIn("-dois", review)
        self.assertNotIn("quatro", review)
        self.assertIn("quatro", self.call("review", project=self.agent["project"])["diff"])
        inner = self.call("add-folder", project=self.agent["project"], path=str(self.project / "pasta")) and next(
            folder for folder in self.call("project", project=self.agent["project"])["folders"] if folder["path"].endswith("pasta"))
        self.assertEqual([file["path"] for file in self.panel(folder=inner["id"])["changes"]["files"]], ["outro.txt"])
        for outside in ("../fora.txt", str(self.home / "fora.txt")):
            self.assertFalse(self.workspace.action({"action": "review", "project": self.agent["project"], "path": outside})["ok"])

    def test_only_this_computer_and_only_known_places(self):
        self.assertFalse(self.workspace.action({"action": "panel", "project": self.agent["project"]}, remote=True)["ok"])
        self.assertFalse(self.workspace.action({"action": "panel", "project": self.agent["project"], "chat": "x" * 32})["ok"])
        self.assertFalse(self.workspace.action({"action": "panel", "project": self.agent["project"], "folder": "x" * 32})["ok"])


if __name__ == "__main__":
    unittest.main()
