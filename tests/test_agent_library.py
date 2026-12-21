"""Library: what enters it, how it is organised and what can be browsed."""
import os
from pathlib import Path
import unittest
import uuid

import test_opus_agent as shared
import agent_library


class AgentLibraryTest(unittest.TestCase):
    call, finish_chat = (getattr(shared.AgentWorkspaceTest, name) for name in ("call", "finish_chat"))

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)
        self.workspace.brain_folder = lambda: ""  # never the real Second Brain
        self.agent = self.call("add-agent", path=str(self.project), name="Revisor", provider="codex")

    def ask(self, prompt, agent=None, attachments=()):
        agent = agent or self.agent
        chat = self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
        sent = [self.call("attach", project=agent["project"], chat=chat, path=str(path))["attachment"]["id"] for path in attachments]
        self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex, prompt=prompt, mode="read-only", attachments=sent)
        self.finish_chat(agent["project"], chat)
        return chat

    def files(self, page=None):
        return {file["name"]: file for file in (page or self.call("files"))["files"]}

    def file(self, operation, **body):
        return self.call("file", operation=operation, **body)

    def refused(self, operation, **body):
        result = self.workspace.action({"action": "file", "operation": operation, **body})
        self.assertFalse(result["ok"], result)
        return result["error"]

    def test_files_made_and_sent_arrive_with_their_conversation(self):
        note = self.home / "pedido.txt"
        note.write_text("Lista", encoding="utf-8")
        (self.project / "antigo.md").write_text("já existia", encoding="utf-8")
        os.utime(self.project / "antigo.md", (1, 1))
        chat = self.ask(":make-files: confira `antigo.md`", attachments=[note])
        files = self.files()
        self.assertEqual(set(files), {"guia-do-frete.md", "frete.py", "precos.csv", "pedido.txt"})
        self.assertEqual([(files[name]["kind"], files[name]["source"], files[name]["code"]) for name in ("guia-do-frete.md", "frete.py", "precos.csv", "pedido.txt")],
                         [("document", "made", False), ("code", "made", True), ("sheet", "made", False), ("document", "sent", False)])
        self.assertTrue(all(file["chat"] == chat and file["agent_name"] == "Revisor" for file in files.values()))
        self.assertTrue(files["guia-do-frete.md"]["turn"])
        # Each request is read once, and a file that left the disk leaves the page.
        (self.project / "precos.csv").unlink()
        self.assertNotIn("precos.csv", self.files())
        with self.workspace.db() as db:
            self.assertEqual(db.execute("SELECT COUNT(*) FROM library_seen").fetchone()[0], 1)

    def test_private_requests_and_work_under_way_stay_out(self):
        note = self.home / "segredo.txt"
        note.write_text("x", encoding="utf-8")
        self.ask("não registre :make-files:", attachments=[note])
        self.assertEqual(self.files(), {})

    def test_a_personal_agent_brings_everything_in_its_folder(self):
        home = self.call("projects")["workspaces"][0]["id"]
        writer = self.call("add-agent", workspace=home, name="Escritor", provider="codex", path="")
        with self.workspace.db() as db:
            place = Path(db.execute("SELECT path FROM folders WHERE project_id=?", (writer["project"],)).fetchone()[0])
        (place / "fotos").mkdir()
        (place / "fotos/capa.png").write_bytes(b"x")
        (place / "script.py").write_text("x", encoding="utf-8")
        for hidden in (".env", "node_modules/a.js"):
            (place / hidden).parent.mkdir(exist_ok=True)
            (place / hidden).write_text("x", encoding="utf-8")
        files = self.files()
        self.assertEqual({name: (file["kind"], file["code"], file["chat"]) for name, file in files.items()}, {"capa.png": ("image", False, ""), "script.py": ("code", False, "")})

    def test_folders_favourites_and_what_is_taken_out(self):
        self.ask(":make-files:")
        guide = self.files()["guia-do-frete.md"]["id"]
        folder = uuid.uuid4().hex
        for _ in range(2):  # asked again after a lost answer
            page = self.file("folder", id=folder, name="Frete", agent=self.agent["id"])
        self.assertEqual([one["name"] for one in page["folders"]], ["Frete"])
        self.assertIn("Já existe", self.refused("folder", id=uuid.uuid4().hex, name="frete", agent=self.agent["id"]))
        self.file("favorite", ids=[guide], on=True)
        page = self.file("move", ids=[guide], folder=folder)
        self.assertEqual((self.files(page)["guia-do-frete.md"]["folder"], self.files(page)["guia-do-frete.md"]["favorite"]), (folder, True))
        self.assertEqual(self.file("rename", id=folder, name="Entregas")["folders"][0]["name"], "Entregas")
        page = self.file("remove-folder", id=folder)
        self.assertEqual((page["folders"], self.files(page)["guia-do-frete.md"]["folder"]), ([], ""))
        self.assertIn("disponível", self.refused("move", ids=[guide], folder=folder))
        self.assertEqual(self.files(self.file("restore-folder", id=folder))["guia-do-frete.md"]["folder"], folder)
        page = self.file("hide", ids=[guide], on=True)
        self.assertNotIn("guia-do-frete.md", self.files(page))
        self.assertTrue((self.project / "guia-do-frete.md").is_file())  # only the library changed
        self.assertIn("guia-do-frete.md", self.files(self.file("hide", ids=[guide], on=False)))
        for body in ({"ids": []}, {"ids": "x", "on": True}, {"ids": [guide], "on": "sim"}):
            self.refused("favorite", **body)

    def test_folders_of_an_agent_and_folders_inside_folders(self):
        self.ask(":make-files:")
        other = self.call("add-agent", path=str(self.project), name="Outro", provider="claude")
        guide = self.files()["guia-do-frete.md"]["id"]
        mine, inner, theirs, old = (uuid.uuid4().hex for _ in range(4))
        self.file("folder", id=mine, name="Frete", agent=self.agent["id"])
        self.file("folder", id=inner, name="2026", parent=mine)
        page = self.file("folder", id=theirs, name="Frete", agent=other["id"])  # the same name, for another agent
        self.assertEqual({one["id"]: (one["agent"], one["parent"]) for one in page["folders"]},
                         {mine: (self.agent["id"], ""), inner: (self.agent["id"], mine), theirs: (other["id"], "")})
        # Every folder has an owner. One from before, for everyone, is not shown and what it held is outside folders.
        self.refused("folder", id=uuid.uuid4().hex, name="Todos")
        with self.workspace.db() as db:
            db.execute("INSERT INTO library_folders(id,name,created) VALUES(?,'Antiga','')", (old,))
            db.execute("INSERT INTO library_marks(id,folder) VALUES(?,?)", (guide, old))
        page = self.call("files")
        self.assertEqual((len(page["folders"]), self.files(page)["guia-do-frete.md"]["folder"]), (3, ""))
        self.assertIn("disponível", self.refused("move", ids=[guide], folder=old))
        self.assertIn("só os arquivos", self.refused("move", ids=[guide], folder=theirs))
        self.file("move", ids=[guide], folder=inner)
        self.assertIn("dela mesma", self.refused("nest", id=mine, parent=inner))
        self.assertIn("mesmo agente", self.refused("nest", id=inner, parent=theirs))
        # Without the folder in the middle, what it held goes up, and comes back with it.
        page = self.file("remove-folder", id=inner)
        self.assertEqual(self.files(page)["guia-do-frete.md"]["folder"], mine)
        page = self.file("remove-folder", id=mine)
        self.assertEqual(self.files(page)["guia-do-frete.md"]["folder"], "")
        self.file("restore-folder", id=inner)
        page = self.file("restore-folder", id=mine)
        self.assertEqual((self.files(page)["guia-do-frete.md"]["folder"], next(one["parent"] for one in page["folders"] if one["id"] == inner)), (inner, mine))
        self.assertEqual(next(one["parent"] for one in self.file("nest", id=inner, parent="")["folders"] if one["id"] == inner), "")
        self.assertTrue(next(one["favorite"] for one in self.file("favorite", ids=[mine], on=True)["folders"] if one["id"] == mine))
        last = mine
        for step in range(3):
            last, before = uuid.uuid4().hex, last
            self.file("folder", id=last, name=f"Nível {step}", parent=before)
        self.assertIn("até 4", self.refused("folder", id=uuid.uuid4().hex, name="Fundo", parent=last))
        self.file("folder", id=(pair := uuid.uuid4().hex), name="Par", parent=inner)
        self.assertIn("até 4", self.refused("nest", id=inner, parent=before))

    def test_browsing_stays_inside_the_known_folders(self):
        (self.project / "docs").mkdir()
        (self.project / "docs/plano.md").write_text("x", encoding="utf-8")
        (self.project / ".env").write_text("CHAVE=1", encoding="utf-8")
        self.ask("oi")
        top = self.file("browse")["entries"]
        self.assertEqual([entry["name"] for entry in top], ["project", "Contexto dos agentes"])
        root = top[0]["root"]
        page = self.file("browse", root=root)
        self.assertEqual([(entry["name"], entry["folder"]) for entry in page["entries"]], [("docs", True)])
        page = self.file("browse", root=root, path="docs")
        self.assertEqual((page["trail"], page["entries"][0]["name"], page["entries"][0]["kind"]), (["docs"], "plano.md", "document"))
        for path in ("..", "docs/../../policy.json", str(self.home), ".env"):
            self.refused("browse", root=root, path=path)
        self.refused("browse", root="folder:nada")
        memory = self.file("browse", root="memory")["entries"]
        self.assertIn("Revisor", [entry["name"] for entry in memory])

    def test_paths_outside_the_project_and_broken_logs_are_ignored(self):
        outside = self.home / "fora.md"
        outside.write_text("x", encoding="utf-8")
        inside = self.project / "dentro.md"
        inside.write_text("x", encoding="utf-8")
        roots = [self.project.resolve()]
        found = agent_library.AgentLibrary.made([str(outside), "../fora.md", "dentro.md", "nada.md", "\0"], ["dentro.md"], self.project, roots, "2026-11-01T00:00:00+00:00")
        self.assertEqual([path.name for path in found], ["dentro.md"])
        log = self.home / "run/workers/remote"
        log.mkdir(parents=True)
        (log / "stdout.log").write_text('{"tool_use" quebrado\n["file_change"]\n{"message":{"content":"x"},"a":"tool_use"}\n{"item":{"type":"file_change","changes":["x",{"kind":"add"}]}}', encoding="utf-8")
        self.assertEqual(agent_library.written(self.home), [])
        self.assertEqual(agent_library.mentioned("[a](https://x.com) e `docs/b.md` e [c](<c d.md>)"), ["docs/b.md", "c d.md"])


if __name__ == "__main__":
    unittest.main()
