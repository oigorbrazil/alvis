"""Antigravity (the agy CLI) as the third provider: its login, its weekly quota and one conversation. No real CLI is asked."""
import contextlib
import datetime as dt
import io
import json
import os
from pathlib import Path
import sys
import tempfile
import threading
import unittest
from unittest import mock
import uuid

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
# Tests read the generic playbooks, not the personal default the skill ships.
os.environ.setdefault("CODING_OPUS_BUNDLED_PLAYBOOKS", str(ROOT / "tests/fixtures/playbooks.yaml"))
os.environ.setdefault("CODING_OPUS_TERMINALS", "0")
os.environ.setdefault("CODING_OPUS_AUTO_SETUP", "0")

import account_management
import test_opus_agent as shared
from agent_workspace import AgentWorkspace
from agent_conversation import live_text
from agent_usage import snapshot
import orchestrate as runner
from usage_refresh import UsageRefresh

FAKE = ROOT / "tests/fake_agy.py"


class FakeAgy(unittest.TestCase):
    """Every call to agy reaches tests/fake_agy.py, also when the real CLI is on this computer."""

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.home = Path(folder.name)
        self.policy = self.home / "policy.json"
        original_launch, original_resolve = runner.launch_command, runner.resolve_executable
        for name, value in (("launch_command", lambda place: [sys.executable, str(FAKE)] if place == "fake-agy" else original_launch(place)),
                            ("resolve_executable", lambda name: "fake-agy" if name == "agy" else original_resolve(name))):
            patch = mock.patch.object(runner, name, side_effect=value)
            patch.start()
            self.addCleanup(patch.stop)
        environment = mock.patch.dict(os.environ, {"CODEX_HOME": str(self.home / "codex"), "CODING_OPUS_HOME": str(self.home / "opus"),
                                                   "CODING_OPUS_POLICY": str(self.policy)})
        environment.start()
        self.addCleanup(environment.stop)


class AccountTest(FakeAgy):
    def test_the_login_shows_its_plan_and_models(self):
        manager = account_management.AccountManager(self.policy)
        state = manager.details(force=True)
        self.assertEqual(state["accounts"]["providers"]["agy"], [{"name": "default", "from": "cli", "email": None, "ready": True,
                                                                  "selected": True, "manageable": False, "authenticated": None}])
        self.assertEqual(state["details"]["agy"]["default"], {"state": "in", "plan": "Google · cota semanal",
                                                              "models": "Gemini Helium, Gemini Hydrogen", "groups": "Gemini Models"})

    def test_nobody_signed_in_or_no_cli(self):
        with mock.patch.dict(os.environ, {"FAKE_AGY_LOGGED_OUT": "1"}):
            details = account_management.AccountManager(self.policy).details(force=True)["details"]
        self.assertEqual(details["agy"]["default"], {"state": "out"})
        with mock.patch.object(runner, "resolve_executable", side_effect=runner.PlanError("executable not found: agy")):
            details = account_management.AccountManager(self.policy).details(force=True)["details"]
        self.assertEqual(details["agy"]["default"], {"state": "missing"})

    def test_adding_an_account_is_left_to_its_cli(self):
        result = account_management.AccountManager(self.policy).action({"action": "add", "provider": "agy"})
        self.assertEqual(result, {"ok": False, "error": "invalid-provider"})


class QuotaTest(FakeAgy):
    def test_weekly_quota_reaches_the_page_and_the_ring(self):
        entry = snapshot(UsageRefresh(self.policy).refresh(["codex", "claude", "agy"], cli_accounts=True))["providers"]["agy"]
        self.assertEqual((entry["name"], entry["state"], entry["remainingPercent"]), ("Antigravity", "ok", 97))
        self.assertEqual([(w["id"], w["label"], w["remainingPercent"]) for w in entry["windows"]], [("week", "Semanal", 97)])
        self.assertIn("agy", runner.saved_usage(self.policy))  # the queue reads it to wait for the renewal

    def test_without_the_cli_antigravity_adds_nothing(self):
        with mock.patch.object(runner, "resolve_executable", side_effect=runner.PlanError("executable not found: agy")):
            providers = snapshot(UsageRefresh(self.policy).refresh(["agy"], cli_accounts=True))["providers"]
        self.assertNotIn("agy", providers)
        self.assertEqual(set(snapshot({})["providers"]), {"codex", "claude"})

    def test_family_windows_do_not_limit_every_model(self):
        now = dt.datetime(2030, 1, 1, tzinfo=dt.timezone.utc)
        reading = {"observedAt": now.isoformat(), "windows": {
            "week": {"usedPercent": 10, "resetsAt": "2030-01-05T00:00:00Z"},
            "argon": {"usedPercent": 100, "resetsAt": "2030-01-05T00:00:00Z"}}}
        entry = snapshot({"statuses": {"agy": {"state": "ok"}}, "providers": {"agy": reading}}, now)["providers"]["agy"]
        self.assertEqual(entry["remainingPercent"], 90)


class ConversationTest(FakeAgy):
    def run_worker(self, managed):
        plan = self.home / "plan.json"
        worker = {"id": "remote", "provider": "agy", "mode": "read-only", "cwd": str(self.home), "task": "Diga oi ao Alvis"}
        plan.write_text(json.dumps({"version": 1, "workers": [worker]}), encoding="utf-8")
        run = self.home / ("managed" if managed else "plain")
        back = Path.cwd()
        os.chdir(self.home)  # the worker works inside the checkout that leads the run
        self.addCleanup(os.chdir, back)
        with mock.patch.dict(os.environ, {"OPUS_AGENT_MANAGED_CONVERSATION": "1"} if managed else {}), \
                contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()) as err:
            code = runner._dispatch_cli(["run", str(plan), "--run-dir", str(run), "--policy", str(self.policy)], legacy=True)
        self.assertEqual(code, 0, err.getvalue())
        return run, runner.read_json(run / "workers/remote/outcome.json")

    def test_a_chat_turn_streams_its_text_and_counts_its_tokens(self):
        run, outcome = self.run_worker(managed=True)
        self.assertEqual(outcome["status"], "succeeded")
        self.assertEqual(outcome["sessionId"], "7d0c2c55-0000-4000-8000-00000000a6e1")
        self.assertEqual((run / "workers/remote/result.md").read_text(encoding="utf-8").strip(), "Oi! Tudo pronto.")
        usage = outcome["metrics"]["usage"]
        # input_tokens already holds the cache reads; thinking is inside output_tokens.
        self.assertEqual(runner.normalized_usage(usage), {"inputTokens": 200, "cacheReadTokens": 1000, "cacheWriteTokens": 0, "outputTokens": 40})
        self.assertEqual(runner.reported_total_tokens(usage), 240)
        self.assertEqual(live_text(self.task_of(run)).strip(), "Oi! Tudo pronto.")

    def task_of(self, run):
        """live_text reads run/workers/remote/stdout.log under the folder of the task."""
        task = self.home / "task"
        (task / "run/workers/remote").mkdir(parents=True, exist_ok=True)
        (task / "run/workers/remote/stdout.log").write_bytes((run / "workers/remote/stdout.log").read_bytes())
        return task

    def test_a_partial_answer_shows_while_it_is_written(self):
        task = self.home / "task"
        (task / "run/workers/remote").mkdir(parents=True)
        events = [{"event": "init", "conversation_id": "c"},
                  {"event": "step_update", "step_update": {"conversation_id": "c", "step_index": 1, "step_type": "agent_response", "text_delta": "Lendo "}},
                  {"event": "step_update", "step_update": {"conversation_id": "c", "step_index": 1, "step_type": "agent_response", "text_delta": "os arquivos"}}]
        (task / "run/workers/remote/stdout.log").write_text("\n".join(map(json.dumps, events)) + "\n", encoding="utf-8")
        self.assertEqual(live_text(task), "Lendo os arquivos")

    def test_outside_the_chat_it_keeps_the_single_json_answer(self):
        _, outcome = self.run_worker(managed=False)
        self.assertEqual(outcome["status"], "succeeded")
        self.assertEqual(runner.normalized_usage(outcome["metrics"]["usage"])["cacheReadTokens"], 1000)
        args = runner.build_invocation({"provider": "agy", "mode": "read-only", "model": None, "effort": None, "resume": "c-1",
                                        "task": "x", "mcp": False}, self.home, self.home, {}, threading.Lock(), 60)[0]
        self.assertEqual(args[args.index("--output-format") + 1], "json")
        self.assertEqual(args[args.index("--conversation") + 1], "c-1")


class AgentTest(unittest.TestCase):
    """An agent can be made on Antigravity or moved to it; the chat sends its requests to agy."""
    call = shared.AgentWorkspaceTest.call

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)
        self.workspace.agy_models = lambda: [("gemini-helium-high", "Gemini Helium (High)")]  # never the real CLI

    def test_an_agent_runs_on_antigravity(self):
        ais = {one["provider"]: one for one in self.workspace.space_ais()}
        self.assertEqual((ais["agy"]["name"], ais["agy"]["models"][0]["id"]), ("Antigravity", "gemini-helium-high"))
        agent = self.call("add-agent", name="Pesquisa", provider="agy", path=str(self.project), model="gemini-helium-high")
        chat = self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
        self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex,
                  prompt="Olá", mode="read-only", model="")
        worker = self.plans[-1]["workers"][0]
        self.assertEqual((worker["provider"], worker["model"]), ("agy", "gemini-helium-high"))
        # Antigravity has no saved accounts: the run refused any plan that named one.
        self.assertNotIn("account", worker)
        self.assertEqual(AgentWorkspace.validate_options({"provider": "agy"}), '{"provider": "agy"}')
        refused = self.workspace.action({"action": "add-agent", "name": "Outro", "provider": "kimi", "path": ""})
        self.assertEqual(refused["error"], "Escolha Codex, Claude ou Antigravity.")

    def test_without_the_cli_the_picker_has_no_antigravity(self):
        self.workspace.agy_models = lambda: None
        self.assertEqual([one["provider"] for one in self.workspace.space_ais()], ["claude", "codex"])

if __name__ == "__main__":
    unittest.main()
