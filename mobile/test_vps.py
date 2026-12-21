"""Offline service tests with a real temporary workspace and synthetic devices."""
import contextlib
import io
import os
from pathlib import Path
import tempfile
import threading
import unittest
from unittest.mock import patch

import vps
import test_opus_account


class VpsTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.home = Path(temp.name).resolve()
        self.data = self.home / "data"
        env = patch.dict(os.environ)
        env.start()
        self.addCleanup(env.stop)
        self.policy = vps.environment(self.data)
        self.account = vps.OpusAccount(self.data / "opus-account")
        self.ws = vps.AgentWorkspace(self.policy)
        self.control = vps.PhoneAccess(self.account, self.ws)
        self.phone = dict(id="android", system="Android|op1|mock", name="Android")
        for mock in (patch("phone_service.phones", return_value=[self.phone]),
                     patch.object(self.account, "session", return_value=dict(user=dict(id="me"), device="host")),
                     patch.object(self.account, "refresh")):
            mock.start()
            self.addCleanup(mock.stop)
        self.out = contextlib.redirect_stdout(io.StringIO())
        self.out.__enter__()
        self.addCleanup(self.out.__exit__, None, None, None)

    def test_profiles_and_shutdown(self):
        with patch("builtins.input", side_effect=[
                "1", "1", str(self.home/"site"), "s", "2", "Equipe",
                str(self.home/"app"), "n", "1,2", "n", "n", "n", "n"]):
            vps.configure(self.control, self.data)
        grant = self.account.keys.read(vps.GRANT)
        self.assertEqual(len(grant["extra"]), 1)
        self.assertFalse(grant["permissions"])
        self.assertNotEqual(grant["scope"][0], grant["extra"][0]["scope"][0])
        other = self.home / "not-shared"
        other.mkdir()
        denied = vps.call(self.ws, "add-project", path=str(other))["id"]
        done = threading.Event()
        with patch("phone_service.Internet") as net, patch.object(vps,"automation_service") as scheduler:
            session = net.return_value
            session.verified.is_set.return_value = True
            session.stopped.is_set.return_value = False
            session.status = "OK"
            def verify(policy):
                api = net.call_args.args[0]
                for entry in [grant, *grant["extra"]]:
                    result = api.request(dict(action="catalog", project=entry["project"]))
                    self.assertTrue(result["agents"])
                    self.assertEqual(len(result["projects"]), 2)
                    self.assertFalse(result["write"] or result["notes"] or result["manage"])
                with self.assertRaises(vps.RemoteError):
                    api.request(dict(action="catalog", project=denied))
                done.set()
            scheduler.start.side_effect = verify
            self.assertEqual(vps.serve(self.control, self.policy, done), 0)
            scheduler.stop.assert_called_once()
            self.assertEqual(self.account.keys.read(vps.GRANT), grant)
            self.assertFalse(self.control.scope(grant["project"])[1])
            done.clear()
            session.stopped.is_set.return_value = True
            self.assertEqual(vps.serve(self.control, self.policy, done), 2)
            self.assertIsNone(self.account.keys.read(vps.GRANT))
            self.assertEqual(vps.serve(self.control, self.policy, done), 2)
            scheduler.start.assert_called_once()

    def test_folders(self):
        for path in [Path.home(), self.home, self.data, self.data/"secrets", self.home/".ssh", "relative"]:
            with self.assertRaises(ValueError):
                vps.project_folder(str(path), self.data)

    def test_login(self):
        fixture = test_opus_account.OpusAccountTest("runTest")
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        fixture.enter(fixture.open(), "test@example.com")
        server = fixture.open("server")
        with patch("builtins.input", return_value="test@example.com"), \
                patch("vps.getpass", side_effect=lambda _: fixture.cloud.mail[-1]["code"]):
            vps.login(server)
        self.assertEqual(len(server.devices), 2)
        self.assertTrue(server.session())
