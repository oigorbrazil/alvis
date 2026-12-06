"""RTK integration: status, hook detection and init calls, without a real rtk binary."""

import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "skills" / "coding" / "scripts"))
import rtk_integration  # noqa: E402
from orchestrate import PlanError  # noqa: E402

SUMMARY = {"summary": {"total_commands": 12, "total_input": 9000, "total_output": 1800,
                       "total_saved": 7200, "avg_savings_pct": 80.0}}


class FakeRtk:
    """Answers like RTK and, for init, writes what the real command writes."""

    def __init__(self, claude, codex, gain=0):
        self.claude, self.codex, self.gain, self.calls = claude, codex, gain, []

    def __call__(self, executable, *args, timeout=20):
        self.calls.append(list(args))
        out, code = "", 0
        if args == ("--version",):
            out = "rtk 0.40.0\n"
        elif args[:2] == ("gain", "--help"):
            code = self.gain
        elif args[:1] == ("gain",):
            out = json.dumps(SUMMARY)
        elif args == tuple(rtk_integration.INIT["claude"]):
            (self.claude / "settings.json").write_text(json.dumps({"hooks": {"PreToolUse": [
                {"matcher": "Bash", "hooks": [{"type": "command", "command": "rtk hook claude"}]}]}}))
        elif args == tuple(rtk_integration.REMOVE["claude"]):
            (self.claude / "settings.json").write_text("{}")
        elif args == tuple(rtk_integration.INIT["codex"]):
            (self.codex / "RTK.md").write_text("Use rtk.")
        return subprocess.CompletedProcess(args, code, out, "")


class RtkIntegrationTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.claude, self.codex = Path(temp.name) / "claude", Path(temp.name) / "codex"
        self.claude.mkdir()
        self.codex.mkdir()
        patcher = mock.patch.dict(os.environ, {"CLAUDE_CONFIG_DIR": str(self.claude), "CODEX_HOME": str(self.codex)})
        patcher.start()
        self.addCleanup(patcher.stop)

    def use(self, fake, found=True):
        def resolve(name):
            if not found:
                raise PlanError("missing")
            return "C:/bin/rtk.exe"
        for name, value in (("run", fake), ("resolve_executable", resolve)):
            patcher = mock.patch.object(rtk_integration, name, value)
            patcher.start()
            self.addCleanup(patcher.stop)

    def test_missing_binary_shows_the_install_command_and_runs_nothing(self):
        fake = FakeRtk(self.claude, self.codex)
        self.use(fake, found=False)
        report = rtk_integration.status()
        self.assertEqual((report["state"], report["clients"]), ("missing", {}))
        self.assertTrue(report["install"])
        self.assertEqual(rtk_integration.change("claude", "enable"), {"ok": False, "error": "missing"})
        self.assertEqual(fake.calls, [])

    def test_another_tool_named_rtk_is_not_used(self):
        fake = FakeRtk(self.claude, self.codex, gain=2)
        self.use(fake)
        self.assertEqual(rtk_integration.status()["state"], "other-rtk")
        self.assertEqual(rtk_integration.change("codex", "enable")["error"], "other-rtk")

    def test_enable_and_disable_each_client_and_read_savings(self):
        fake = FakeRtk(self.claude, self.codex)
        self.use(fake)
        report = rtk_integration.status()
        self.assertEqual((report["state"], report["version"]), ("installed", "rtk 0.40.0"))
        self.assertEqual(report["clients"], {"codex": "ready", "claude": "ready"})
        self.assertEqual(report["savings"]["total_saved"], 7200)

        self.assertEqual(rtk_integration.change("claude", "enable")["clients"]["claude"], "configured")
        self.assertIn(rtk_integration.INIT["claude"], fake.calls)
        self.assertEqual(rtk_integration.change("codex", "enable")["clients"],
                         {"codex": "configured", "claude": "configured"})
        self.assertEqual(rtk_integration.change("claude", "disable")["clients"]["claude"], "ready")

    def test_a_change_that_did_not_take_effect_is_an_error(self):
        fake = FakeRtk(self.claude, self.codex)
        self.use(fake)
        # Nothing is written for a Codex removal in the fake, so RTK.md stays and the hook is still on.
        rtk_integration.change("codex", "enable")
        self.assertEqual(rtk_integration.change("codex", "disable"), {"ok": False, "error": "command-error"})
        self.assertEqual(rtk_integration.change("gemini", "enable")["error"], "invalid-request")
        self.assertEqual(rtk_integration.change("claude", "install")["error"], "invalid-request")


if __name__ == "__main__":
    unittest.main()
