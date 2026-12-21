from pathlib import Path
import os
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

from tools import alvis_release as rel


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.root = Path(work.name).resolve()
        change = patch.object(rel, "ROOT", self.root)
        change.start()
        self.addCleanup(change.stop)
        self.dist = self.root / "dist"

    def fixture(self, name):
        path = self.dist / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"old")
        os.utime(path, (1000000000, 1000000000))
        return path

    def test_windows(self):
        old = self.fixture("windows-prior/Alvis-Setup-x64.exe")
        shot = self.fixture("previews/test/chat.png")
        log = self.fixture("queue-smoke.log")
        files = [self.fixture("demo-test/" + n) for n in
                 ("Alvis.dll", "Alvis.runtimeconfig.json", "runtimes/win/native/x.dll")]
        safe = [self.fixture(n) for n in ("demo-test/chat.db", "previews/notes.md",
                 "windows-prior/MainWindow.cs", "mac/Alvis-1.0-Intel.zip", "my-photo.png")]
        current = self.fixture("windows/" + rel.SETUP)
        with rel.release("windows", [rel.SETUP]) as stage:
            (stage / rel.SETUP).write_bytes(b"new")
            recent = self.fixture("previews/current.png")
            os.utime(recent, (time.time()+10, time.time()+10))
        self.assertEqual(current.read_bytes(), b"new")
        self.assertTrue(all(p.exists() for p in safe + [recent]))
        self.assertFalse(any(p.exists() for p in files + [old, shot, log]))

    def test_failure_keeps_previous(self):
        current = self.fixture("windows/" + rel.SETUP)
        shot = self.fixture("previews/broken.png")
        with self.assertRaises(RuntimeError):
            with rel.release("windows", [rel.SETUP]) as stage:
                (stage / rel.SETUP).touch()
        with self.assertRaises(RuntimeError):
            with rel.release("windows", [rel.SETUP]):
                raise RuntimeError("compiler")
        self.assertEqual(current.read_bytes(), b"old")
        self.assertTrue(shot.exists())

    def test_mac_pair(self):
        names = ["Alvis-2.0-Intel.zip", "Alvis-2.0-Apple-Silicon.zip"]
        old = self.fixture("mac/Alvis-1.0-Intel.zip")
        with self.assertRaises(RuntimeError):
            with rel.release("mac", names) as stage:
                (stage / names[0]).write_bytes(b"new")
        self.assertTrue(old.exists())
        with rel.release("mac", names) as stage:
            for name in names:
                (stage / name).write_bytes(b"new")
        self.assertFalse(old.exists())
        self.assertTrue(all((old.parent / n).exists() for n in names))

    def test_locked_second_package_rolls_back(self):
        old = self.fixture("mobile/Alvis.apk")
        second = self.fixture("mobile/Alvis-Mobile.zip")
        replace = os.replace
        def locked(a, b):
            if b == second:
                raise PermissionError()
            replace(a, b)
        with self.assertRaises(PermissionError), patch.object(os, "replace", locked):
            with rel.release("mobile", [old.name, second.name]) as stage:
                for name in (old.name, second.name):
                    (stage / name).write_bytes(b"new")
        self.assertEqual(old.read_bytes(), b"old")
        self.assertEqual(second.read_bytes(), b"old")

    def test_mobile_and_tracked_files(self):
        old = self.fixture("mobile/Opus-Agent.apk")
        tracked = self.fixture("previews/fixture.png")
        subprocess.run(["git", "init", "-q"], cwd=self.root, check=True)
        subprocess.run(["git", "add", "-f", "dist/previews/fixture.png"], cwd=self.root, check=True)
        with rel.release("mobile") as stage:
            (stage / "Alvis.apk").write_bytes(b"apk")
            (stage / "Alvis-Mobile.zip").write_bytes(b"zip")
        self.assertTrue(tracked.exists())
        self.assertFalse(old.exists())

    def test_link(self):
        outside = self.root / "personal"
        outside.mkdir()
        photo = outside / "image.png"
        photo.write_bytes(b"safe")
        self.dist.mkdir()
        link = self.dist / "previews"
        if sys.platform == "win32":
            subprocess.run(["powershell", "-NoProfile", "-Command",
                            "New-Item -ItemType Junction -Path previews -Target ../personal"],
                           cwd=self.dist, check=True, stdout=subprocess.DEVNULL)
            self.assertTrue(link.samefile(outside))
        else:
            link.symlink_to(outside)
        rel.prune(self.dist, "windows", set(), time.time_ns()+1000000000)
        self.assertTrue(photo.exists())
