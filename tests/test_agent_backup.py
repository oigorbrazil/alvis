"""A copy of the agents' data: complete, refused when damaged, and restored without leftovers."""
from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import sqlite3
import sys
import time
import unittest
from unittest.mock import patch
import uuid
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
import agent_backup
from agent_backup import AgentBackup
import automation_service
from automations import Automations
import test_opus_agent as shared


class AgentBackupTest(unittest.TestCase):
    setUp, call, finish_chat = (getattr(shared.AgentWorkspaceTest, name) for name in ("setUp", "call", "finish_chat"))

    def refused(self, text, action, **body):
        result = self.workspace.action({"action": action, **body})
        self.assertFalse(result["ok"], result)
        self.assertIn(text, result["error"])

    def prepare(self):
        added = self.call("add-agent", name="Revisor", provider="codex")
        self.agent, self.agent_project = added["id"], added["project"]
        self.chat = self.call("new-chat", project=self.agent_project, agent=self.agent, request=uuid.uuid4().hex)["id"]
        self.ask("primeiro pedido")
        self.finish_chat(self.agent_project, self.chat)
        self.own = self.workspace.home / "standalone" / self.agent / "nota.txt"
        self.own.write_text("antes", encoding="utf-8")
        self.schedules = Automations(self.home / "remote-control")
        self.schedules.create({"name": "Resumo", "prompt": "Resuma", "profile": self.agent, "cron": "0 9 * * *",
                               "preset": "cron", "enabled": False})
        (self.home / "remote-control/config.json").write_text('{"token":"segredo-local"}', encoding="utf-8")
        self.file = self.home / "fora" / "copia.zip"
        self.file.parent.mkdir()

    def ask(self, prompt):
        self.call("send", project=self.agent_project, chat=self.chat, profile=self.agent, request=uuid.uuid4().hex,
                  prompt=prompt, mode="read-only")

    def names(self):
        return sorted(bot["name"] for bot in self.call("projects")["bots"])

    def test_copy_brings_everything_back_and_keeps_the_present_state(self):
        self.prepare()
        empty = self.call("add-agent", name="Vazio", provider="codex")["id"]
        saved = self.call("backup", path=str(self.file))
        self.assertEqual((saved["counts"], saved["skipped"]), ({"profiles": 1, "agents": 2, "chats": 1, "automations": 1}, 0))
        self.assertEqual(self.call("backup-info", path=str(self.file))["counts"], saved["counts"])
        with zipfile.ZipFile(self.file) as package:
            self.assertNotIn(b"segredo-local", b"".join(package.read(name) for name in package.namelist()))
        self.call("add-agent", name="Novo", provider="claude")
        for agent in (self.agent, empty):
            self.call("trash-agent", agent=agent)
            self.call("purge", id=agent)
        self.schedules.remove(self.schedules.listed()[0]["id"])
        self.assertEqual((self.names(), self.own.exists()), (["Novo"], False))

        restored = self.call("restore-backup", path=str(self.file))
        self.assertEqual((self.names(), self.own.read_text(encoding="utf-8")), (["Revisor", "Vazio"], "antes"))
        self.assertTrue((self.workspace.home / "standalone" / empty).is_dir())
        self.assertIn("primeiro pedido", self.call("chat", project=self.agent_project, chat=self.chat)["turns"][0]["prompt"])
        self.assertEqual([item["name"] for item in self.schedules.listed()], ["Resumo"])
        self.ask("depois de restaurar")
        self.finish_chat(self.agent_project, self.chat)
        # Undo: the copy made just before has the agent created later.
        self.call("restore-backup", path=restored["safety"])
        self.assertEqual(self.names(), ["Novo"])
        self.assertEqual([path.name for path in self.home.glob("copia-*")], [])

    def test_waiting_work_comes_back_stopped(self):
        self.prepare()
        with self.workspace.db() as db, self.workspace.jobs.db() as jobs:
            jobs.execute("UPDATE tasks SET state='needs_input'")
            db.execute("""INSERT INTO deliveries(id,agent_id,chat_id,payload,state,position,created,urgent,original_digest,remote)
                VALUES('espera',?,?,'{}','queued',1,?,1,'',0)""", (self.agent, self.chat, agent_backup.now()))
            db.execute("INSERT INTO trash VALUES('principal-antigo','purged','2020-01-01T00:00:00+00:00')")
        self.call("backup", path=str(self.file))
        self.refused("trabalhando", "restore-backup", path=str(self.file))
        with self.workspace.jobs.db() as jobs, self.workspace.db() as db:
            jobs.execute("UPDATE tasks SET state='succeeded'")
            db.execute("DELETE FROM deliveries")
        self.call("restore-backup", path=str(self.file))
        with self.workspace.jobs.db() as jobs, self.workspace.db() as db:
            self.assertEqual([row["state"] for row in jobs.execute("SELECT state FROM tasks")], ["cancelled"])
            self.assertEqual([tuple(row) for row in db.execute("""SELECT d.state,d.urgent,s.paused FROM deliveries d
                JOIN queue_settings s ON s.agent_id=d.agent_id WHERE d.id='espera'""")], [("queued", 0, 1)])
        self.assertFalse(self.workspace.has_pending())

    def test_damaged_or_foreign_files_change_nothing(self):
        self.prepare()
        self.call("backup", path=str(self.file))
        wrong = self.file.with_name("errado.zip")
        wrong.write_bytes(b"nada")
        self.refused("não é uma cópia", "backup-info", path=str(wrong))

        def rebuilt(extra=(), change=None):
            with zipfile.ZipFile(self.file) as source, zipfile.ZipFile(wrong, "w") as target:
                for name in source.namelist():
                    target.writestr(name, (change or {}).get(name, source.read(name)))
                for name in extra:
                    target.writestr(name, "fora")

        for name in ("../fora.txt", "agent-workspace/agents/../../fora.txt", "C:/fora.txt", "coding-opus-orchestrate.json"):
            rebuilt([name])
            self.refused("não é uma cópia", "restore-backup", path=str(wrong))
        manifest = json.dumps({"app": "opus-agent", "format": 2, "counts": {}})
        rebuilt(change={"manifest.json": manifest})
        self.refused("outra versão", "restore-backup", path=str(wrong))
        rebuilt(change={agent_backup.WORKSPACE: b"x" * 5000})
        self.refused("não é uma cópia", "restore-backup", path=str(wrong))
        self.refused(".zip", "backup", path="copia.zip")
        self.refused("outra pasta", "backup", path=str(self.workspace.home / "copia.zip"))
        self.assertEqual((self.names(), self.own.read_text(encoding="utf-8")), (["Revisor"], "antes"))

    def test_a_failure_in_the_middle_returns_to_the_present_state(self):
        self.prepare()
        self.call("backup", path=str(self.file))
        self.call("add-agent", name="Novo", provider="claude")
        self.own.write_text("agora", encoding="utf-8")
        real = agent_backup.copy_database

        def fails(source, target):
            if "nova" in Path(source).parts and Path(target).name == "automations.sqlite3":
                raise sqlite3.OperationalError("disk I/O error")
            real(source, target)

        with patch.object(agent_backup, "copy_database", fails):
            self.refused("nada mudou", "restore-backup", path=str(self.file))
        self.assertEqual((self.names(), self.own.read_text(encoding="utf-8")), (["Novo", "Revisor"], "agora"))

    def test_the_scheduler_leaves_and_comes_back(self):
        self.prepare()
        remote = self.home / "remote-control"
        self.call("backup", path=str(self.file))

        def leave():
            automation_service.stop(remote)
            AgentBackup.wait_scheduler(automation_service, remote)
            # The lock is released a moment before the process ends and lets go of its log.
            for _attempt in range(100):
                try:
                    return (remote / "automation-scheduler.log").unlink(missing_ok=True)
                except PermissionError:
                    time.sleep(.1)

        automation_service.start(self.home / "policy.json", wait=30)
        self.addCleanup(leave)
        self.call("restore-backup", path=str(self.file))
        self.assertTrue(automation_service.running(remote))
        self.assertEqual([item["name"] for item in self.schedules.listed()], ["Resumo"])

    def test_trash_period_is_chosen_and_a_shorter_one_leaves_a_day(self):
        self.prepare()
        self.call("trash-agent", agent=self.agent)
        with self.workspace.db() as db:
            db.execute("UPDATE trash SET deleted=?", ((datetime.now(timezone.utc) - timedelta(days=40)).isoformat(),))
        self.call("limits", trash_days="0")
        self.workspace.purge_expired()
        trash = self.call("trash")
        self.assertEqual((trash["days"], trash["items"][0]["daysLeft"]), (0, None))
        self.call("limits", trash_days="7")
        self.workspace.purge_expired()
        self.assertEqual(self.call("trash")["items"][0]["daysLeft"], 1)
        with self.workspace.db() as db:
            db.execute("UPDATE limit_settings SET updated=?", ((datetime.now(timezone.utc) - timedelta(days=2)).isoformat(),))
        self.workspace.purge_expired()
        self.assertEqual(self.call("trash")["items"], [])
        self.assertEqual(self.call("data")["trashDays"], "7")


if __name__ == "__main__":
    unittest.main()
