import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "skills/coding/scripts"))
import opus_components as components


class ComponentTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        home = mock.patch.object(Path, "home", return_value=self.root)
        home.start()
        self.addCleanup(home.stop)
        env = mock.patch.dict(os.environ, {"CODEX_HOME": str(self.root / ".codex"),
                                            "CLAUDE_CONFIG_DIR": str(self.root / ".claude")})
        env.start()
        self.addCleanup(env.stop)

    def source(self, root, name, value="version one"):
        root.mkdir(parents=True, exist_ok=True)
        (root / "SKILL.md").write_text(f"---\nname: {name}\n---\n{value}\n", encoding="utf-8")
        if name in components.MEMORY_NAMES:
            scripts = root / "scripts"
            scripts.mkdir(exist_ok=True)
            for module in components.MEMORY_MODULES:
                (scripts / (module + ".py")).touch()

    def test_install_update_and_preserve_the_local_checkout(self):
        name = "alvis-memory"
        revision = ["a" * 40]
        targets = components.skill_locations(name)
        self.source(targets["claude"], name, "local edits")

        def git(*args):
            if args[0] == "clone":
                self.source(Path(args[-1]) / "skills" / name, name, revision[0])
            else:
                return revision[0]

        with mock.patch.object(components, "git", side_effect=git):
            report = components.manage(name, "install")["components"][0]
            self.assertEqual((report["codex"], report["claude"]), ("managed", "local"))
            self.assertEqual(components.memory_scripts(), (targets["codex"] / "scripts").resolve())
            with mock.patch.object(components, "deploy", side_effect=AssertionError("Same commit")):
                components.manage(name, "update")
            revision[0] = "b" * 40
            components.manage(name, "update")

        self.assertIn(revision[0], (targets["codex"] / "SKILL.md").read_text(encoding="utf-8"))
        self.assertIn("local edits", (targets["claude"] / "SKILL.md").read_text(encoding="utf-8"))

    def test_missing_component_keeps_the_editor_available(self):
        from editor_server import EditorState
        # Other tests in the same process may have loaded Alvis Memory already.
        loaded = mock.patch.dict(sys.modules)
        loaded.start()
        self.addCleanup(loaded.stop)
        for module in ("knowledge_library", *components.MEMORY_MODULES):
            sys.modules.pop(module, None)
        editor = EditorState(self.root / "policy.json", "test")
        result = editor.library_action({"kind": "notes", "action": "list"})
        self.assertFalse(result["ok"])
        self.assertIn("Alvis Memory", result["error"])
        self.assertTrue(editor.automations()["ok"])
        self.assertFalse(editor.component_action({"name": ["invalid"], "action": "update"})["ok"])

    def test_memory_is_found_under_its_new_name_too(self):
        root = components.skill_locations("alvis-memory")["claude"]
        self.source(root, "alvis-memory")

        self.assertEqual(components.memory_scripts(), (root / "scripts").resolve())

    def test_notes_component_can_be_installed_without_chat_history(self):
        root = components.skill_locations("alvis-memory")["codex"]
        scripts = root / "scripts"
        scripts.mkdir(parents=True)
        (root / "SKILL.md").write_text("---\nname: alvis-memory\n---\n", encoding="utf-8")
        (scripts / "brain.py").touch()

        self.assertTrue(components.valid_skill(root, "alvis-memory"))
        self.assertEqual(components.memory_scripts(("brain",)), scripts.resolve())
        with self.assertRaises(components.ComponentError):
            components.memory_scripts()
