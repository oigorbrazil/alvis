import importlib.util
import json
import os
import sqlite3
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
SCRIPT = ROOT / "skills" / "coding" / "scripts" / "orchestrate.py"
spec = importlib.util.spec_from_file_location("state_location_orchestrate", SCRIPT)
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)
sys.path.insert(0, str(SCRIPT.parent))
import agent_library
import hook
import state_home


@unittest.skipUnless(os.name == "nt", "the state folder moved out of %APPDATA% on Windows only")
class StateLocationTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="coding-opus-state-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.profile = self.root / "profile"
        self.appdata = self.profile / "AppData" / "Roaming"
        self.appdata.mkdir(parents=True)
        environment = {key: value for key, value in os.environ.items()
                       if key not in ("CODING_OPUS_POLICY", "CODING_OPUS_HOME")}
        patcher = mock.patch.dict(os.environ, {**environment, "USERPROFILE": str(self.profile),
                                               "APPDATA": str(self.appdata)}, clear=True)
        patcher.start()
        self.addCleanup(patcher.stop)

    def test_the_state_lives_in_the_home_folder(self):
        self.assertEqual(runner.default_policy_path(), self.profile / ".alvis" / "coding-opus-orchestrate.json")
        self.assertEqual(runner.orchestrations_home(), self.profile / ".alvis" / "orchestrations")

    def test_the_former_folder_is_used_until_the_new_one_exists(self):
        (self.profile / ".coding-opus").mkdir()
        for name in (".coding-opus", ".alvis"):
            (self.profile / name).mkdir(exist_ok=True)
            self.assertEqual(runner.windows_state_dir(), self.profile / name)
            self.assertEqual(state_home.state_dir(), self.profile / name)
            self.assertEqual(Path(hook.orchestrations_home()), self.profile / name / "orchestrations")

    def test_the_appdata_state_is_copied_once_and_kept(self):
        legacy = self.appdata / "CodingOpus"
        (legacy / "orchestrations" / "20261110-run").mkdir(parents=True)
        (legacy / "coding-opus-playbooks.yaml").write_text("version: 1\n", encoding="utf-8")
        (legacy / "orchestrations" / "current.json").write_text(
            json.dumps({"folder": str(legacy / "orchestrations" / "20261110-run")}), encoding="utf-8")
        target = self.profile / ".alvis"

        self.assertEqual(runner.default_policy_path().parent, target)
        self.assertEqual((target / "coding-opus-playbooks.yaml").read_text(encoding="utf-8"), "version: 1\n")
        current = json.loads((target / "orchestrations" / "current.json").read_text(encoding="utf-8"))
        self.assertEqual(Path(current["folder"]), target / "orchestrations" / "20261110-run")
        self.assertIn(str(legacy), (target / "MIGRATED_FROM.txt").read_text(encoding="utf-8"))
        self.assertTrue((legacy / "coding-opus-playbooks.yaml").is_file())

        (legacy / "coding-opus-playbooks.yaml").write_text("version: 2\n", encoding="utf-8")
        runner.default_policy_path()
        self.assertEqual((target / "coding-opus-playbooks.yaml").read_text(encoding="utf-8"), "version: 1\n")

    def test_the_installer_brings_everything_to_the_new_names(self):
        old, new = self.profile / ".coding-opus", self.profile / ".alvis"
        place = old / "agent-workspace" / "standalone" / "a1"
        place.mkdir(parents=True)
        (place / "nota.txt").write_text(str(old), encoding="utf-8")
        (old / "agent-workspace" / "plan.json").write_text(json.dumps({"cwd": str(place), "other": str(old) + "-extra", "web": old.as_posix() + "/x",
                                                                         "inner": json.dumps({"cwd": str(place)})}), encoding="utf-8")
        database = old / "agent-workspace" / "workspace.sqlite3"
        db = sqlite3.connect(database)
        db.execute("CREATE TABLE projects(id TEXT PRIMARY KEY, path TEXT UNIQUE)")
        db.execute("CREATE TABLE library_files(id TEXT PRIMARY KEY, path TEXT)")
        db.execute("CREATE TABLE library_marks(id TEXT PRIMARY KEY, favorite INTEGER)")
        db.execute("INSERT INTO projects VALUES('p',?)", (str(place).upper(),))
        file = place / "nota.txt"
        db.execute("INSERT INTO library_files VALUES(?,?)", (agent_library.identity_of(file), str(file)))
        db.execute("INSERT INTO library_marks VALUES(?,1)", (agent_library.identity_of(file),))
        db.commit()
        db.close()
        chats = self.profile / ".claude" / "projects"
        (chats / state_home.slug(place)).mkdir(parents=True)
        (chats / state_home.slug(place) / "s.jsonl").write_text("{}", encoding="utf-8")
        before = {path: path.read_bytes() for path in old.rglob("*") if path.is_file()}

        with mock.patch.object(state_home, "rewrite", side_effect=OSError("cheio")), self.assertRaises(OSError):
            state_home.move_state()
        self.assertEqual([path.name for path in self.profile.iterdir() if path.name.startswith(".alvis")], [])
        self.assertTrue(state_home.move_state())

        self.assertEqual({path: path.read_bytes() for path in old.rglob("*") if path.is_file()}, before)
        home = new / "agent-workspace" / "standalone" / "a1"
        plan = json.loads((new / "agent-workspace" / "plan.json").read_text(encoding="utf-8"))
        self.assertEqual((plan["cwd"], plan["web"], json.loads(plan["inner"])["cwd"]), (str(home), new.as_posix() + "/x", str(home)))
        self.assertEqual(plan["other"], str(old) + "-extra")
        db = sqlite3.connect(new / "agent-workspace" / "workspace.sqlite3")
        self.assertEqual(Path(db.execute("SELECT path FROM projects").fetchone()[0]), home)
        self.assertEqual(db.execute("SELECT path,favorite FROM library_files JOIN library_marks USING(id) WHERE id=?",
                                    (agent_library.identity_of(home / "nota.txt"),)).fetchone(), (str(home / "nota.txt"), 1))
        db.close()
        self.assertTrue((chats / state_home.slug(home) / "s.jsonl").is_file())
        (new / "nova.txt").write_text("", encoding="utf-8")
        self.assertTrue(state_home.move_state())  # once only
        self.assertTrue((new / "nova.txt").is_file())

    def test_a_schedule_that_no_screen_shows_is_paused_and_kept(self):
        from automations import Automations
        home = state_home.state_dir() / "remote-control"
        home.mkdir(parents=True)
        with Automations(home).db() as db:
            columns = {row[1]: row for row in db.execute("PRAGMA table_info(automations)")}
            for identity, mode, profile in (("claude", "read-only", ""), ("escreve", "write", "p1"), ("celular", "read-only", "p1")):
                values = {name: "" if "TEXT" in row[2].upper() else 0 for name, row in columns.items() if row[3] and row[4] is None}
                values.update(id=identity, mode=mode, profile=profile, enabled=1, next_run="2030-01-01T09:00", check_mode="none", isolate=0)
                db.execute(f"INSERT INTO automations({','.join(values)}) VALUES({','.join('?' * len(values))})", tuple(values.values()))
        state_home.pause_hidden_schedules()
        with Automations(home).db() as db:
            rows = {row[0]: (row[1], row[2]) for row in db.execute("SELECT id,enabled,next_run FROM automations")}
        self.assertEqual(rows, {"claude": (0, None), "escreve": (0, None), "celular": (1, "2030-01-01T09:00")})

    def test_the_choices_of_the_window_come_with_the_voice_linked(self):
        local = self.profile / "AppData" / "Local"
        old, new = local / "Opus Agent", local / "Alvis"
        (old / "voice").mkdir(parents=True)
        (old / "voice" / "modelo.bin").write_bytes(b"0" * state_home.BIG)
        (old / "behavior.json").write_text("{}", encoding="utf-8")
        with mock.patch.dict(os.environ, {"LOCALAPPDATA": str(local)}):
            state_home.move_preferences()
            (new / "behavior.json").write_text('{"a":1}', encoding="utf-8")
            state_home.move_preferences()
        self.assertTrue((new / state_home.READY).exists())
        self.assertTrue(os.path.samefile(old / "voice" / "modelo.bin", new / "voice" / "modelo.bin"))
        self.assertEqual(((old / "behavior.json").read_text(encoding="utf-8"), (new / "behavior.json").read_text(encoding="utf-8")), ("{}", '{"a":1}'))


if __name__ == "__main__":
    unittest.main()
