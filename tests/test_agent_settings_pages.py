"""What the pages Conta, Armazenamento and Provedores de IA say, over folders of the test. No provider is contacted."""
import datetime as dt
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import unittest
from unittest import mock
import uuid

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))

import agent_activity  # noqa: E402
import agent_providers  # noqa: E402
import agent_storage  # noqa: E402
import state_home  # noqa: E402
from agent_workspace import AgentWorkspace  # noqa: E402


class SettingsPagesTest(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.base = Path(folder.name).resolve()
        self.workspace = AgentWorkspace(self.base / "home/policy.json", launch=lambda *_: None)
        self.workspace.space_ais = lambda: [{"provider": "codex", "usual": "gpt-usual"}, {"provider": "claude", "usual": ""}]
        self.agents = {name: self.act("add-agent", name=name, provider=provider, path="", request=uuid.uuid4().hex)
                       for name, provider in (("Ana", "claude"), ("Bia", "codex"))}

    def act(self, action, **body):
        answer = self.workspace.action({"action": action, **body})
        self.assertTrue(answer.get("ok"), answer)
        return answer

    def request(self, name, days_ago, usage, cost=None, private=0, log=b""):
        agent, task, chat = self.agents[name], uuid.uuid4().hex, uuid.uuid4().hex
        when = (dt.datetime.now().astimezone().replace(hour=12) - dt.timedelta(days=days_ago)).isoformat()
        with self.workspace.db() as db:
            db.execute("INSERT INTO chats(id,project_id,title,updated,agent_id) VALUES(?,?,?,?,?)", (chat, agent["project"], "Conversa de " + name, when, agent["id"]))
            db.execute("INSERT INTO turns(id,chat_id,profile_id,mode,prompt,task_id,created,private) VALUES(?,?,?,'read-only','oi',?,?,?)",
                       (uuid.uuid4().hex, chat, agent["id"], task, when, private))
        folder = self.workspace.jobs.task_folder(task) / "run/workers/remote"
        folder.mkdir(parents=True)
        (folder / "stdout.log").write_bytes(log)
        if usage is not None:
            metrics = {"usage": usage, **({"totalCostUsd": cost} if cost is not None else {})}
            (folder / "outcome.json").write_text(json.dumps({"metrics": metrics, "billedModels": ["claude-opus-5-5"] if cost else []}), encoding="utf-8")
        return chat

    def test_activity_counts_days_streaks_models_and_agents(self):
        usage = lambda n: {"inputTokens": n, "cacheReadTokens": 999, "cacheWriteTokens": 0, "outputTokens": 10}
        for days_ago, tokens in ((1, 90), (2, 190), (10, 40), (11, 40), (12, 40), (400, 5000)):
            self.request("Ana", days_ago, usage(tokens), cost=.5)
        self.request("Bia", 1, usage(20))
        self.request("Bia", 1, None)  # still running: it is a message without tokens
        found = self.act("year")
        self.assertEqual((found["requests"], found["tokens"]), (7, 100 + 200 + 150 + 30))
        self.assertEqual(found["peak"]["tokens"], 200)
        self.assertEqual((found["streak"]["days"], found["longest"]["days"]), (2, 3))  # nothing today yet does not end it
        self.assertEqual(found["cost"], 2.5)
        self.assertFalse(found["costComplete"])
        self.assertEqual([(m["model"], m["tokens"]) for m in found["models"]], [("claude-opus-5-5", 450), ("gpt-usual", 30)])
        self.assertEqual([a["name"] for a in found["agents"]], ["Ana", "Bia"])

    def test_activity_of_who_never_asked_anything(self):
        found = self.act("year")
        self.assertEqual((found["requests"], found["tokens"], found["streak"]["days"], found["longest"]["days"]), (0, 0, 0, 0))
        self.assertIsNone(found["peak"])
        self.assertIsNone(found["cost"])

    def test_usage_adds_up_by_day_provider_model_and_agent(self):
        usage = lambda new, read: {"inputTokens": new, "cacheReadTokens": read, "cacheWriteTokens": 0, "outputTokens": 10}
        self.request("Ana", 1, usage(90, 300), cost=.5)
        self.request("Ana", 2, usage(190, 0), cost=.25)
        self.request("Ana", 40, usage(1000, 0), cost=9)
        self.request("Bia", 1, usage(20, 70))  # its model has no price
        self.request("Bia", 1, {})  # ended, and the provider told nothing
        self.request("Bia", 1, None)  # still running
        found = self.act("usage", days=30)
        total = found["total"]
        self.assertEqual((total["tokens"], total["cacheReadTokens"], total["requests"], total["cost"]), (330, 370, 5, .75))
        self.assertFalse(total["costComplete"])
        self.assertAlmostEqual(total["cacheShare"], 370 / 670)
        self.assertEqual((found["measured"], found["chats"], found["missing"]), (3, 5, [{"provider": "codex", "requests": 1}]))
        self.assertEqual([(one["provider"], one["cost"], one["tokens"]) for one in found["providers"]], [("claude", .75, 300), ("codex", None, 30)])
        self.assertEqual([(one["model"], one["tokens"]) for one in found["models"]], [("claude-opus-5-5", 300), ("gpt-usual", 30)])
        self.assertEqual([one["name"] for one in found["agents"]], ["Ana", "Bia"])
        self.assertEqual([len(one["providers"]) for one in found["daily"]], [1, 2])
        for part in ("providers", "models", "agents"):
            self.assertEqual(sum(one["tokens"] for one in found[part]), total["tokens"], part)
        self.assertEqual(self.act("usage", days=90)["total"]["cost"], 9.75)
        only = self.act("usage", days=30, agent=self.agents["Bia"]["id"])
        self.assertEqual((only["total"]["tokens"], only["total"]["cost"]), (30, None))
        self.assertEqual([one["name"] for one in only["choices"]], ["Ana", "Bia"], "The list of agents does not depend on the one chosen")

    def test_usage_of_who_never_asked_and_of_a_period_out_of_the_list(self):
        found = self.act("usage", days=7)
        self.assertEqual((found["total"]["requests"], found["total"]["cost"], found["daily"], found["since"]), (0, None, [], ""))
        for days in (0, 8, True, "30"):
            self.assertFalse(self.workspace.action({"action": "usage", "days": days}).get("ok"))
        self.assertFalse(self.workspace.action({"action": "usage"}, remote=True).get("ok"), "A phone does not read the usage")

    def test_the_model_that_cost_the_most_names_a_request(self):
        self.request("Ana", 1, {"inputTokens": 5, "cacheReadTokens": 0, "cacheWriteTokens": 0, "outputTokens": 5}, cost=.4)
        path = next((self.base / "home").glob("**/outcome.json"))
        outcome = json.loads(path.read_text(encoding="utf-8"))
        outcome["billedModels"] = ["claude-haiku-5-5", "claude-opus-5-5"]
        outcome["metrics"]["costByModel"] = {"claude-haiku-5-5": .01, "claude-opus-5-5": .39}
        path.write_text(json.dumps(outcome), encoding="utf-8")
        self.assertEqual(self.act("usage", days=7)["models"][0]["model"], "claude-opus-5-5")

    def test_an_old_run_is_not_the_current_one(self):
        day = dt.date(2026, 12, 20)
        current, longest = agent_activity.streaks([day - dt.timedelta(days=n) for n in (2, 3, 4)], day)
        self.assertEqual((current["days"], longest["days"]), (0, 3))

    def test_storage_says_who_takes_the_room_and_keeps_private_titles(self):
        small = self.request("Ana", 1, None, log=b"x" * 1000)
        big = self.request("Bia", 1, None, private=1, log=b"x" * 5000)
        found = self.act("storage")
        self.assertEqual([chat["id"] for chat in found["chats"]], [big, small])
        self.assertEqual(found["chats"][0]["title"], "Conversa privada")
        sizes = {agent["name"]: agent for agent in found["agents"]}
        self.assertGreaterEqual(sizes["Bia"]["size"], 5000)
        self.assertEqual(sizes["Bia"]["chats"], 1)
        self.assertEqual(found["total"], sum(part["size"] for part in found["parts"]))
        self.assertEqual(found["clean"], [])
        self.assertIsNone(self.workspace.storage_places()["releases"], "A test must never reach the real folders")

    def places(self):
        releases = self.base / "releases"
        for name in ("a" * 24, "b" * 24):
            (releases / name).mkdir(parents=True)
            (releases / name / "app.exe").write_bytes(b"x" * 3000)
        (releases / "WebView2").mkdir()
        (releases / "active").write_text("b" * 24, encoding="ascii")
        preferences, former = self.base / "Alvis", self.base / "Former"
        (preferences / "voice").mkdir(parents=True)
        former.mkdir()
        model = preferences / "voice/model.bin"
        model.write_bytes(b"x" * (state_home.BIG + 1))
        os.link(model, former / "model.bin")
        (former / "note.txt").write_bytes(b"x" * 700)
        self.workspace.storage_places = lambda: {"home": self.workspace.home.parent, "preferences": preferences, "program": None,
                                                 "releases": releases, "former": [former]}
        return releases, former, model

    def test_clearing_takes_only_what_is_old(self):
        releases, former, model = self.places()
        (self.workspace.home.parent / "skill-backups/one").mkdir(parents=True)
        (self.workspace.home.parent / "skill-backups/one/a.txt").write_bytes(b"x" * 50)
        found = self.act("storage")
        # The model has two names and one body: removing the old name frees nothing of it.
        self.assertEqual({part["id"]: part["size"] for part in found["clean"]}, {"releases": 3000, "skills": 50, "former": 700})
        self.assertFalse(self.workspace.action({"action": "clear-storage", "part": "agents"}).get("ok"))
        self.assertTrue(model.exists() and former.exists())
        after = self.act("clear-storage", part="releases")
        self.assertEqual(sorted(one.name for one in releases.iterdir()), ["WebView2", "active", "b" * 24])
        self.assertEqual({part["id"] for part in after["clean"]}, {"skills", "former"})
        self.act("clear-storage", part="former")
        self.assertFalse(former.exists())
        self.assertEqual(model.stat().st_size, state_home.BIG + 1)

    def test_no_version_is_old_when_the_one_in_use_is_unknown(self):
        releases, _, _ = self.places()
        (releases / "active").unlink()
        self.assertEqual(self.workspace.leftovers()["releases"], [])

    def test_a_linked_folder_is_never_cleared(self):
        if os.name != "nt":
            self.skipTest("junctions belong to Windows")
        mine = self.base / "mine"
        mine.mkdir()
        (mine / "keep.txt").write_text("keep", encoding="utf-8")
        subprocess.run(["cmd", "/c", "mklink", "/J", str(self.workspace.home.parent / "skill-backups"), str(mine)], check=True, capture_output=True)
        self.act("clear-storage", part="skills")
        self.assertTrue((mine / "keep.txt").exists())

    def test_default_provider(self):
        self.assertEqual(self.act("projects")["newProvider"], "")
        self.act("limits", new_provider="codex")
        self.assertEqual(self.act("projects")["newProvider"], "codex")
        self.assertFalse(self.workspace.action({"action": "limits", "new_provider": "outro"}).get("ok"))

    def programs(self, installed="2.1.9", newest="2.1.10"):
        self.workspace.cli_versions = lambda: {"versions": {"claude": installed, "codex": "0.2.0"}}
        self.workspace.published = lambda package: newest if "claude" in package else "0.1.9"

    def test_an_update_is_offered_only_when_it_is_newer(self):
        self.programs()
        found = self.act("provider-programs")["programs"]
        self.assertEqual((found["claude"]["offers"], found["codex"]["offers"]), (True, False))
        self.programs(installed="")
        self.assertFalse(self.act("provider-programs", force=True)["programs"]["claude"]["offers"])
        self.workspace.published = mock.Mock(side_effect=OSError)
        self.workspace.newest = None
        self.assertFalse(self.act("provider-programs")["programs"]["claude"]["offers"])

    def test_update_runs_once_and_explains_a_failure(self):
        self.programs()
        hold, ran = threading.Event(), []

        def run(command):
            ran.append(command)
            hold.wait(5)
            raise agent_providers.RemoteError("O programa está aberto em outra janela. Feche e tente de novo.")

        self.workspace.run_update = run
        with mock.patch.object(agent_providers, "update_command", return_value=["npm"]):
            self.assertTrue(self.act("update-provider", provider="claude")["programs"]["claude"]["updating"])
            self.act("update-provider", provider="claude")
        self.assertEqual(len(ran), 1)
        hold.set()
        for thread in threading.enumerate():
            if thread.daemon and thread is not threading.current_thread():
                thread.join(5)
        self.assertIn("aberto", self.act("provider-programs")["programs"]["claude"]["problem"])

    def test_update_waits_for_the_request_under_way(self):
        self.programs()
        self.workspace.provider_busy = lambda provider: provider == "claude"
        answer = self.workspace.action({"action": "update-provider", "provider": "claude"})
        self.assertIn("em andamento", answer["error"])

    def test_update_command_follows_how_it_was_installed(self):
        shim = self.base / "bin/claude.exe"
        shim.parent.mkdir()
        shim.write_bytes(b"")
        with mock.patch.object(agent_providers.shutil, "which", side_effect=lambda name: str(shim) if name == "claude" else "npm.exe"):
            self.assertEqual(agent_providers.update_command("claude")[-1], "update")
            (shim.parent / "node_modules/@anthropic-ai/claude-code").mkdir(parents=True)
            self.assertEqual(agent_providers.update_command("claude")[1:], ["install", "-g", "@anthropic-ai/claude-code@latest"])


if __name__ == "__main__":
    unittest.main()
