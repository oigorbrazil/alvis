"""The conversation archive's on/off switch: same as `chat_memory.py enable|disable`, never touching the real home."""

import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "skills" / "coding" / "scripts"))
from opus_components import ComponentError, memory_scripts
try:
    memory_scripts()
except ComponentError:
    raise unittest.SkipTest("O teste de integração requer a Alvis Memory instalada.")

from brain import BrainError  # noqa: E402
from chat_memory import ChatMemory  # noqa: E402
from knowledge_library import memory_switch  # noqa: E402


class MemorySwitchTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = Path(temp.name)
        self.brain = root / "brain"
        self.brain.mkdir()
        self.claude, self.codex = root / "claude", root / "codex"
        self.claude.mkdir()
        self.codex.mkdir()
        (self.claude / "settings.json").write_text(json.dumps({"hooks": {"Stop": [
            {"hooks": [{"type": "command", "command": "keep-me"}]}]}}), encoding="utf-8")
        patch = mock.patch.dict(os.environ, {"CLAUDE_CONFIG_DIR": str(self.claude), "CODEX_HOME": str(self.codex)})
        patch.start()
        self.addCleanup(patch.stop)
        self.memory = ChatMemory(str(self.brain))

    def test_on_installs_the_session_context_and_off_keeps_the_history(self):
        result = memory_switch(self.memory, True, True)
        self.assertTrue(result["enabled"])
        self.assertTrue(self.memory.enabled())
        settings = json.loads((self.claude / "settings.json").read_text(encoding="utf-8"))
        commands = {event: [hook["command"] for group in groups for hook in group["hooks"]]
                    for event, groups in settings["hooks"].items()}
        self.assertEqual(sorted(commands), ["SessionStart", "Stop"])  # nothing records the chat's turns
        self.assertEqual(commands["Stop"], ["keep-me"])
        self.assertEqual(len(commands["SessionStart"]), 1)
        self.assertIn("chat_memory.py", commands["SessionStart"][0])
        codex = json.loads((self.codex / "hooks.json").read_text(encoding="utf-8"))
        self.assertEqual(list(codex["hooks"]), ["SessionStart"])
        self.assertEqual(sorted(Path(path).name for path in result["rules"]), ["AGENTS.md", "CLAUDE.md"])

        self.assertEqual(memory_switch(self.memory, True, False), {"enabled": False})
        self.assertFalse(self.memory.enabled())
        self.assertTrue((self.memory.root / "memory.sqlite3").is_file())
        self.assertTrue(memory_switch(self.memory, True, True)["enabled"])  # back on, idempotent
        self.assertEqual(json.loads((self.claude / "settings.json").read_text(encoding="utf-8")), settings)

    def test_refuses_bad_input_and_a_missing_brain(self):
        with self.assertRaises(BrainError):
            memory_switch(self.memory, True, "yes")
        with self.assertRaises(BrainError):
            memory_switch(self.memory, False, True)
        self.assertEqual(memory_switch(self.memory, False, False), {"enabled": False})


if __name__ == "__main__":
    unittest.main()
