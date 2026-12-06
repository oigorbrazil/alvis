import contextlib
import importlib.util
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

os.environ.setdefault("CODING_OPUS_AUTO_SETUP", "0")  # never set up the real home from a test
ROOT = Path(__file__).resolve().parent.parent
SCRIPT = ROOT / "skills/coding/scripts/orchestrate.py"
spec = importlib.util.spec_from_file_location("runtime_runner", SCRIPT)
r = importlib.util.module_from_spec(spec)
spec.loader.exec_module(r)

class RuntimeTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="coding-runtime-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.env = {**os.environ, "CODING_OPUS_HOME": str(self.root / "home"),
                    "CODING_OPUS_SESSION": "", "CLAUDE_CODE_SESSION_ID": ""}

    def call(self, script, *args):
        return subprocess.run([sys.executable, str(script), *args], env=self.env,
                              capture_output=True, text=True, encoding="utf-8", timeout=30)

    def copy_runner(self, name):
        skill = self.root / name
        (skill / "scripts").mkdir(parents=True)
        (skill / "references").mkdir()
        script = skill / "scripts/orchestrate.py"
        shutil.copyfile(SCRIPT, script)
        (skill / "SKILL.md").write_text('---\nmetadata:\n  version: "999"\n---\n', encoding="utf-8")
        (skill / "references/briefs.md").write_text(f"Brief from {name}\n", encoding="utf-8")
        return script

    def test_same_session_reuses_runner_and_rejects_another_copy_before_action(self):
        first = self.copy_runner("first")
        second = self.copy_runner("second")
        args = ("--session-id", "fixture", "guide", "briefs")
        self.assertEqual(self.call(first, *args).returncode, 0)
        self.assertEqual(self.call(first, *args).returncode, 0)
        rejected = self.call(second, *args)
        self.assertEqual(rejected.returncode, 2)
        self.assertIn("runtime mismatch", rejected.stderr)
        self.assertIn(str(first.resolve()), rejected.stderr)
        self.assertEqual(rejected.stdout, "")
        self.assertEqual(self.call(second, "--session-id", "another-session", "guide", "briefs").returncode, 0)

    def test_runner_changed_in_place_is_not_silently_used(self):
        script = self.copy_runner("first")
        args = ("--session-id", "fixture", "guide", "briefs")
        self.assertEqual(self.call(script, *args).returncode, 0)
        with script.open("a", encoding="utf-8") as handle:
            handle.write("\n# changed runtime\n")
        self.assertEqual(self.call(script, *args).returncode, 2)

    def test_doctor_returns_an_executable_prefix_and_refuses_a_changed_python(self):
        with mock.patch.dict(os.environ, self.env, clear=True), mock.patch.object(r, "doctor_payload", return_value={}):
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                self.assertEqual(r.main(["doctor"]), 0)
            runtime = json.loads(out.getvalue())["runtime"]
            self.assertEqual(runtime["command"][:2], [str(Path(sys.executable).resolve()), str(SCRIPT)])
            followup = self.call(SCRIPT, *runtime["command"][2:], "guide", "briefs")
            self.assertEqual(followup.returncode, 0, followup.stderr)
            changed = {**r.runtime_identity(), "python": str(self.root / "other-python")}
            with mock.patch.object(r, "runtime_identity", return_value=changed):
                with self.assertRaisesRegex(r.PlanError, "runtime mismatch"):
                    r.session_runtime(runtime["sessionId"])

    def test_guide_uses_only_its_own_reference_and_missing_reference_fails(self):
        script = self.copy_runner("selected")
        result = self.call(script, "guide", "briefs")
        self.assertEqual(result.returncode, 0)
        self.assertIn("Brief from selected", result.stdout)
        self.assertIn("Coding Opus 999", result.stdout)
        missing = self.call(script, "guide", "providers")
        self.assertEqual(missing.returncode, 2)
        self.assertIn("cannot load guide", missing.stderr)
        self.assertNotIn("# Provider adapters", missing.stdout)

    def test_hook_launcher_keeps_the_selected_python_failure(self):
        shell = shutil.which("sh")
        if not shell and os.name == "nt":
            candidate = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Git/bin/bash.exe"
            shell = str(candidate) if candidate.is_file() else None
        if not shell:
            self.skipTest("hook shell unavailable")
        plugin = self.root / "plugin"
        scripts = plugin / "skills/coding/scripts"
        scripts.mkdir(parents=True)
        (scripts / "hook.py").write_text("import sys\nsys.stderr.write('selected Python failed exactly')\nsys.exit(7)\n", encoding="utf-8")
        config = json.loads((ROOT / "hooks/hooks.json").read_text(encoding="utf-8"))
        command = config["hooks"]["UserPromptSubmit"][0]["hooks"][0]["command"]
        environment = {**self.env, "CODING_OPUS_PYTHON": sys.executable, "CLAUDE_PLUGIN_ROOT": str(plugin)}
        result = subprocess.run([shell, "-c", command], env=environment, capture_output=True,
                                text=True, encoding="utf-8", timeout=30)
        self.assertEqual(result.returncode, 7, result.stderr)
        self.assertEqual(result.stderr, "selected Python failed exactly")


if __name__ == "__main__":
    unittest.main()
