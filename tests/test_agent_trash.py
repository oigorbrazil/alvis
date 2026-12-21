"""Deleting agents and profiles: hidden, restorable, and removed without leftovers."""
from datetime import datetime, timedelta, timezone
import os
from pathlib import Path
import sqlite3
import stat
import sys
import time
from unittest.mock import patch
import uuid

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
import agent_trash
from agent_workspace import AgentWorkspace
from test_opus_agent import AgentWorkspaceTest as Base


class AgentTrashTest(Base):
    def refused(self, action, text, **body):
        result = self.workspace.action({"action": action, **body})
        self.assertFalse(result["ok"], result)
        self.assertIn(text, result["error"])

    def ask(self, agent, prompt, project, chat=None, profile=None, mode="read-only"):
        chat = chat or self.call("new-chat", project=project, agent=agent, request=uuid.uuid4().hex)["id"]
        request = uuid.uuid4().hex
        self.call("send", project=project, chat=chat, profile=profile or agent, request=request,
                  prompt=prompt, mode=mode)
        return chat, request

    def agents(self, **body):
        return [bot["id"] for bot in self.call("projects", **body)["bots"]]

    def rows(self, table, database="workspace.sqlite3"):
        home = self.workspace.home if database.startswith("workspace") else self.workspace.jobs.home
        with sqlite3.connect(home / database) as db:
            count = db.execute(f"SELECT COUNT(*) FROM {table}").fetchone()[0]
        db.close()
        return count

    def test_agent_restores_with_its_conversations_and_is_blocked_meanwhile(self):
        added = self.call("add-agent", name="Revisor", provider="codex")
        project, agent = added["project"], added["id"]
        chat, _ = self.ask(agent, "primeiro pedido", project)
        self.finish_chat(project, chat)
        self.call("trash-agent", agent=agent)
        self.assertNotIn(agent, self.agents())
        self.assertIsNone(self.call("projects")["recent"])
        self.assertEqual(self.call("project", project=project)["chats"], [])
        self.refused("chat", "Lixeira", project=project, chat=chat)
        self.refused("new-chat", "Lixeira", project=project, agent=agent, request=uuid.uuid4().hex)
        item, = self.call("trash")["items"]
        self.assertEqual((item["name"], item["chats"], item["daysLeft"]), ("Revisor", 1, 30))
        AgentWorkspace(self.home / "policy.json")  # a restart keeps it in the trash
        self.assertNotIn(agent, self.agents())
        self.call("restore", id=agent)
        self.assertIn(agent, self.agents())
        self.assertEqual(len(self.call("chat", project=project, chat=chat)["turns"]), 1)
        self.refused("restore", "não está mais", id=agent)

    def test_working_agent_and_queued_requests_stop_the_deletion(self):
        added = self.call("add-agent", path=str(self.project), name="Ocupado", provider="codex")
        project, agent = added["project"], added["id"]
        spare = self.call("add-workspace", name="Outro")["id"]
        chat, request = self.ask(agent, "simulate streaming work", project)
        self.refused("trash-agent", "trabalhando", agent=agent)
        self.refused("trash-workspace", "trabalhando", workspace="principal")
        _, queued = self.ask(agent, "depois", project, chat)
        self.call("queue", project=project, chat=chat, operation="pause")
        self.call("stop", project=project, chat=chat, request=request)
        for _ in range(100):
            turns = self.call("chat", project=project, chat=chat)["turns"]
            if turns[-1]["state"] not in ("starting", "running", "stopping"):
                break
            time.sleep(.05)
        self.refused("trash-agent", "fila", agent=agent)
        self.call("queue", project=project, chat=chat, operation="cancel", delivery=queued)
        self.call("trash-agent", agent=agent)
        # Moving the agents does not need them idle or empty.
        self.call("trash-workspace", workspace="principal", destination=spare)

    def test_purge_removes_everything_of_the_agent_and_nothing_else(self):
        linked = self.project / "codigo.py"
        linked.write_text("print(1)", encoding="utf-8")
        first = self.call("add-agent", path=str(self.project), name="Primeiro", provider="codex")
        project, agent = first["project"], first["id"]
        other = self.call("add-profile", project=project, name="Segundo", provider="claude")["id"]
        mine, _ = self.ask(agent, "conversa do primeiro", project)
        self.finish_chat(project, mine)
        shared, _ = self.ask(other, "conversa do segundo", project)
        self.finish_chat(project, shared)
        self.ask(other, "o primeiro responde aqui", project, shared, profile=agent)
        self.finish_chat(project, shared)
        source = self.home / "nota.txt"
        source.write_text("anexo", encoding="utf-8")
        self.call("attach", project=project, chat=mine, path=str(source))
        self.call("memory", project=project, agent=agent, operation="save", text="Lembrar disto", inclusion="essential")
        self.refused("purge", "não está mais", id=agent)
        self.call("trash-agent", agent=agent)
        self.call("purge", id=agent)
        self.assertEqual(self.call("trash")["items"], [])
        self.assertEqual(self.agents(), [other])
        self.assertTrue(linked.is_file())
        self.assertFalse((self.workspace.home / "agents" / agent).exists())
        # The answer it gave in another agent's conversation stays, with its name.
        self.assertEqual([turn["profile"] for turn in self.call("chat", project=project, chat=shared)["turns"]],
                         ["Segundo", "Primeiro"])
        self.assertNotIn(agent, [p["id"] for p in self.call("project", project=project)["profiles"]])
        self.assertEqual((self.rows("chats"), self.rows("attachments"), self.rows("agent_memories")), (1, 0, 0))
        self.assertEqual(self.rows("tasks", "jobs.sqlite3"), 2)
        self.assertEqual(len(list((self.workspace.jobs.home / "tasks").iterdir())), 2)

    def test_profile_moves_its_agents_or_takes_them_along(self):
        self.refused("trash-workspace", "pelo menos um perfil", workspace="principal")
        work = self.call("add-workspace", name="Trabalho")["id"]
        agent = self.call("add-agent", workspace=work, path=str(self.project), name="Do trabalho", provider="codex")["id"]
        result = self.call("trash-workspace", workspace=work, destination="principal")
        self.assertIn(agent, self.agents(workspace="principal"))
        self.call("restore", id=work, moved=result["moved"])
        self.assertEqual((self.agents(workspace="principal"), self.agents(workspace=work)), ([], [agent]))
        self.call("trash-agent", agent=agent)
        self.call("trash-workspace", workspace=work)
        self.refused("restore", "Restaure primeiro o perfil Trabalho", id=agent)
        self.refused("add-agent", "Lixeira", workspace="principal", path=str(self.project), name="Novo", provider="codex")
        self.refused("add-agent", "Perfil indisponível", workspace=work, name="Novo", provider="codex")
        # The name is free again; the restored profile takes another one.
        self.call("add-workspace", name="Trabalho")
        self.call("restore", id=work)
        self.assertIn("Trabalho (2)", [w["name"] for w in self.call("projects")["workspaces"]])
        self.call("trash-workspace", workspace=work)
        self.call("purge", id=work)
        self.assertEqual(self.call("trash")["items"], [])
        self.assertTrue(self.project.is_dir())
        self.call("add-agent", workspace="principal", path=str(self.project), name="Novo", provider="codex")

    def test_deleted_first_profile_does_not_come_back(self):
        kept = self.call("add-workspace", name="Pessoal")["id"]
        self.call("trash-workspace", workspace="principal")
        self.call("purge", id="principal")
        self.workspace = AgentWorkspace(self.home / "policy.json")
        self.assertEqual([w["id"] for w in self.call("projects")["workspaces"]], [kept])

    def test_expired_items_go_and_a_locked_file_only_postpones(self):
        expired, recent = (self.call("add-agent", name=name, provider="codex")["id"] for name in ("Antigo", "Recente"))
        for agent in (expired, recent):
            self.call("trash-agent", agent=agent)
        private = self.workspace.home / "standalone" / expired
        read_only = private / "objeto"
        read_only.write_text("git", encoding="utf-8")
        os.chmod(read_only, stat.S_IREAD)
        with self.workspace.db() as db:
            for agent, days in ((expired, 31), (recent, 29)):
                db.execute("UPDATE trash SET deleted=? WHERE id=?",
                           ((datetime.now(timezone.utc) - timedelta(days=days)).isoformat(), agent))
        with patch.object(agent_trash, "remove_folder", side_effect=PermissionError("em uso")), patch("sys.stderr"):
            self.workspace.purge_expired()
        self.assertEqual(len(self.call("trash")["items"]), 2)
        self.workspace.purge_expired()
        item, = self.call("trash")["items"]
        self.assertEqual((item["id"], item["daysLeft"]), (recent, 1))
        self.assertFalse(private.exists())

    def chats(self, project):
        return [(chat["title"], chat["pinned"], chat["archived"])
                for chat in self.call("project", project=project)["chats"]]

    def test_conversations_are_renamed_pinned_and_archived(self):
        added = self.call("add-agent", name="Organizado", provider="codex")
        project, agent = added["project"], added["id"]
        old, _ = self.ask(agent, "primeira", project)
        self.finish_chat(project, old)
        new, _ = self.ask(agent, "segunda", project)
        self.finish_chat(project, new)
        self.call("rename-chat", project=project, chat=old, title="  Plano   da versão ")
        self.refused("rename-chat", "title", project=project, chat=old, title=" ")
        self.assertEqual(self.chats(project), [("segunda", False, False), ("Plano da versão", False, False)])
        self.call("pin-chat", project=project, chat=old, pinned=True)
        self.assertEqual(self.chats(project)[0], ("Plano da versão", True, False))
        # The home screen resumes the latest conversation that is still in the list.
        self.call("archive-chat", project=project, chat=new, archived=True)
        self.assertEqual(self.chats(project)[-1], ("segunda", False, True))
        listed = self.call("projects")
        self.assertEqual((listed["recent"]["chat"], listed["bots"][0]["latest_chat"]), (old, old))
        self.call("archive-chat", project=project, chat=old, archived=True)
        listed = self.call("projects")
        self.assertEqual((listed["recent"], listed["bots"][0]["latest_chat"]), (None, None))
        # A new request brings an archived conversation back, under the name the user gave it.
        self.ask(agent, "continua", project, old)
        self.finish_chat(project, old)
        self.assertEqual(self.chats(project), [("Plano da versão", False, False), ("segunda", False, True)])

    def test_deleted_conversation_leaves_the_context_and_comes_back(self):
        added = self.call("add-agent", path=str(self.project), name="Dono", provider="codex")
        project, agent = added["project"], added["id"]
        first, _ = self.ask(agent, "assunto girassol", project)
        self.finish_chat(project, first)
        second, _ = self.ask(agent, "outro assunto", project)
        self.finish_chat(project, second)
        context = lambda: self.call("agent-context", project=project, agent=agent)["markdown"]
        found = lambda: self.call("history", project=project, agent=agent, query="girassol")["results"]
        self.assertIn("girassol", context())
        self.assertTrue(found())
        self.call("trash-chat", project=project, chat=first)
        self.assertNotIn("girassol", context())
        self.assertFalse(any("girassol" in hit["text"] for hit in found()))
        self.refused("history", "indisponível", project=project, agent=agent, operation="read", turn=self.turn(first))
        for action in ("chat", "rename-chat", "trash-chat"):
            self.refused(action, "Lixeira", project=project, chat=first, title="x")
        self.assertNotIn(first, [item["chat"] for item in self.call("activity")["activities"]])
        item, = self.call("trash")["items"]
        self.assertEqual((item["kind"], item["name"], item["agent_name"], item["requests"]),
                         ("chat", "assunto girassol", "Dono", 1))
        self.call("trash-agent", agent=agent)
        self.assertEqual([item.get("chats") for item in self.call("trash")["items"]], [1, None])
        self.refused("restore", "Restaure primeiro o agente Dono", id=first)
        self.call("restore", id=agent)
        self.call("restore", id=first)
        self.assertIn("girassol", context())
        self.call("trash-chat", project=project, chat=first)
        self.call("purge", id=first)
        self.assertEqual(self.call("trash")["items"], [])
        self.assertEqual((self.rows("chats"), self.rows("turns"), self.rows("tasks", "jobs.sqlite3")), (1, 1, 1))

    def turn(self, chat):
        with self.workspace.db() as db:
            return db.execute("SELECT id FROM turns WHERE chat_id=?", (chat,)).fetchone()["id"]

    def test_working_or_queued_conversation_stays(self):
        added = self.call("add-agent", path=str(self.project), name="Ocupado", provider="codex")
        project, agent = added["project"], added["id"]
        idle, _ = self.ask(agent, "pronta", project)
        self.finish_chat(project, idle)
        chat, request = self.ask(agent, "simulate streaming work", project)
        waiting, queued = self.ask(agent, "espera", project, mode="write")
        for action in ("trash-chat", "archive-chat"):
            self.refused(action, "trabalhando nesta conversa", project=project, chat=chat, archived=True)
            self.refused(action, "fila desta conversa", project=project, chat=waiting, archived=True)
        # Another conversation of the same agent is free to go.
        self.call("trash-chat", project=project, chat=idle)
        self.call("rename-chat", project=project, chat=chat, title="Em andamento")
        self.call("queue", project=project, chat=waiting, operation="cancel", delivery=queued)
        self.call("stop", project=project, chat=chat, request=request)

    def test_agent_purge_takes_its_deleted_conversations(self):
        added = self.call("add-agent", path=str(self.project), name="Dono", provider="codex")
        project, agent = added["project"], added["id"]
        helper = self.call("add-profile", project=project, name="Ajudante", provider="claude")["id"]
        chat, _ = self.ask(agent, "pedido", project)
        self.finish_chat(project, chat)
        self.ask(agent, "ajuda", project, chat, profile=helper)
        self.finish_chat(project, chat)
        self.call("trash-agent", agent=helper)
        self.call("purge", id=helper)
        self.call("trash-chat", project=project, chat=chat)
        self.call("trash-agent", agent=agent)
        self.call("purge", id=agent)
        self.assertEqual(self.call("trash")["items"], [])
        # The name kept for the helper goes with the last conversation that showed it.
        self.assertEqual((self.rows("trash"), self.rows("chats")), (0, 0))
        with self.workspace.db() as db:
            self.assertIsNone(db.execute("SELECT 1 FROM profiles WHERE id IN (?,?)", (agent, helper)).fetchone())

    def test_other_devices_cannot_delete(self):
        agent = self.call("add-agent", name="Local", provider="codex")["id"]
        for action in ("trash", "trash-agent", "trash-chat", "archive-chat", "rename-chat", "pin-chat", "restore", "purge"):
            self.assertFalse(self.workspace.action({"action": action, "agent": agent, "id": agent}, remote=True)["ok"])


# The inherited workflows already run in their own file.
for name in [name for name in dir(Base) if name.startswith("test_")]:
    setattr(AgentTrashTest, name, None)
del Base
