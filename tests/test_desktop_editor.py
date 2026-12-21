import io
import json
import os
import zipfile
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

SCRIPTS = Path(__file__).resolve().parent.parent / "skills" / "coding" / "scripts"
sys.path.insert(0, str(SCRIPTS))
import desktop_editor  # noqa: E402


class NativePackageTest(unittest.TestCase):
    def package(self, extra=None):
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, "w") as archive:
            archive.writestr(desktop_editor.NAME, b"native-executable-fixture")
            archive.writestr("LICENSE.txt", b"MIT")
            if extra:
                archive.writestr(extra, b"unexpected")
        return stream.getvalue()

    def test_native_package_unpacks(self):
        with tempfile.TemporaryDirectory() as temporary:
            desktop_editor.unpack(self.package(), Path(temporary))
            self.assertEqual({p.name for p in Path(temporary).iterdir()}, {desktop_editor.NAME, "LICENSE.txt"})

    def test_nothing_is_installed_or_opened_outside_windows(self):
        with mock.patch.object(desktop_editor, "supported", return_value=False), \
                mock.patch.object(desktop_editor, "detach", side_effect=AssertionError("unexpected launch")):
            self.assertIsNone(desktop_editor.ensure_installed(Path("policy.json")))
            self.assertFalse(desktop_editor.open_editor("http://127.0.0.1:5/#token=x", "policy.json"))

    def test_native_package_rejects_extra_and_traversal_paths(self):
        with tempfile.TemporaryDirectory() as temporary:
            for name in ("extra.dll", "../outside.txt"):
                with self.subTest(name=name), self.assertRaises(desktop_editor.DesktopError):
                    desktop_editor.unpack(self.package(name), Path(temporary))
            self.assertEqual(list(Path(temporary).iterdir()), [])


@unittest.skipUnless(os.name == "nt", "Windows shortcuts")

class SetupAppTest(unittest.TestCase):
    def test_the_installed_app_opens_instead_of_the_copy_of_the_skill(self):
        with tempfile.TemporaryDirectory() as temporary, mock.patch.dict(desktop_editor.os.environ, {"LOCALAPPDATA": temporary}), \
                mock.patch.object(desktop_editor, "supported", return_value=True), \
                mock.patch.object(desktop_editor, "interactive", return_value=True), \
                mock.patch.object(desktop_editor, "detach") as detach:
            policy = Path(temporary) / "policy.json"
            self.assertFalse(desktop_editor.open_setup_app(policy))
            app = Path(temporary) / "Programs/Coding Opus/editor" / desktop_editor.NAME
            app.parent.mkdir(parents=True)
            app.write_bytes(b"app")
            app.with_name("launcher.json").write_text(json.dumps({"policy": str(policy)}), encoding="utf-8")
            self.assertFalse(desktop_editor.open_setup_app(Path(temporary) / "other.json"))
            detach.assert_not_called()
            self.assertTrue(desktop_editor.open_setup_app(policy))
            detach.assert_called_once_with([app])
            self.assertEqual(desktop_editor.ensure_installed(policy), app)


class DesktopShortcutTest(unittest.TestCase):
    """The installer never creates a desktop shortcut, but keeps an existing one on the current release."""

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name) / "Editor"
        self.desktop = Path(temp.name) / "\u00c1rea de Trabalho"
        self.desktop.mkdir(parents=True)
        self.old = self.root / "old" / desktop_editor.NAME
        self.new = self.root / "new" / desktop_editor.NAME
        for binary in (self.old, self.new):
            binary.parent.mkdir(parents=True)
            binary.write_bytes(b"")
        self.link = self.desktop / "Alvis.lnk"
        self.former = self.desktop / "Coding Opus.lnk"

    def shell(self, script, **env):
        import subprocess
        return subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", script],
                              capture_output=True, encoding="utf-8", check=True,
                              env={**os.environ, **env}).stdout.strip()

    def make_link(self, target, link=None):
        self.shell("$l=(New-Object -ComObject WScript.Shell).CreateShortcut($env:LINK);"
                   "$l.TargetPath=$env:TARGET;$l.Save()", LINK=str(link or self.link), TARGET=str(target))

    def target(self, link=None):
        return self.shell("(New-Object -ComObject WScript.Shell).CreateShortcut($env:LINK).TargetPath",
                          LINK=str(link or self.link))

    def test_no_shortcut_is_created(self):
        self.assertEqual(desktop_editor.refresh_desktop_shortcut(self.new, self.root, self.desktop), "absent")
        self.assertEqual(list(self.desktop.iterdir()), [])

    def test_an_old_release_shortcut_follows_the_update(self):
        self.make_link(self.old)
        self.assertEqual(desktop_editor.refresh_desktop_shortcut(self.new, self.root, self.desktop), "updated")
        self.assertTrue(os.path.samefile(self.target(), self.new))
        self.assertEqual(desktop_editor.refresh_desktop_shortcut(self.new, self.root, self.desktop), "current")

    def test_a_shortcut_with_the_former_name_and_program_follows_the_update(self):
        legacy = self.old.with_name(desktop_editor.LEGACY_EXE)
        legacy.write_bytes(b"")
        self.make_link(legacy, self.former)
        self.assertEqual(desktop_editor.refresh_desktop_shortcut(self.new, self.root, self.desktop), "updated")
        self.assertTrue(os.path.samefile(self.target(self.former), self.new))
        self.assertFalse(self.link.exists())

    def test_both_names_are_handled_separately(self):
        other = self.root.parent / "Other" / desktop_editor.NAME
        other.parent.mkdir()
        other.write_bytes(b"")
        self.make_link(other, self.former)
        self.make_link(self.old)
        self.assertEqual(desktop_editor.refresh_desktop_shortcut(self.new, self.root, self.desktop), "updated")
        self.assertTrue(os.path.samefile(self.target(), self.new))
        self.assertTrue(os.path.samefile(self.target(self.former), other))

    def test_a_shortcut_to_something_else_is_left_alone(self):
        other = self.root.parent / "Other" / desktop_editor.NAME
        other.parent.mkdir()
        other.write_bytes(b"")
        self.make_link(other)
        self.assertEqual(desktop_editor.refresh_desktop_shortcut(self.new, self.root, self.desktop), "foreign")
        self.assertTrue(os.path.samefile(self.target(), other))
