"""The native pipe and grants, without connecting to a real account or runner."""
from unittest.mock import Mock, patch
import unittest

import phone_service
import test_bridge
from connector_link import Keys


class AccessTest(unittest.TestCase):
    def setUp(self):
        fixture = test_bridge.MobileTest("test_pairing")
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        fixture.setup_mobile()
        self.fixture = fixture
        self.project = fixture.key
        fixture.call("sharing", project=self.project, remote=False)
        self.account = Mock()
        self.account.keys = Keys(fixture.home / "test-keys")
        self.account.session.return_value = dict(user=dict(id="owner"), device="pc")
        self.account.service.return_value = {"url":"https://example.invalid"}
        self.phone = {"id":"device", "name":"Teste", "system":"Android|op1|test"}
        self.phones = patch.object(phone_service, "phones", return_value=[self.phone])
        self.phones.start()
        self.addCleanup(self.phones.stop)
        mock = patch.object(phone_service,"Internet")
        self.internet = mock.start()
        self.addCleanup(mock.stop)
        self.internet.return_value.stopped.is_set.return_value = False
        self.internet.return_value.status = "ok"
        self.service = self.fresh()
        self.request = dict(action="allow", project=self.project, phone="device", remember=True)
        self.service.handle({"action":"list"})

    def fresh(self):
        return phone_service.PhoneAccess(self.account,self.fixture.workspace)

    def test_session_only_and_eof(self):
        reply = self.service.handle(dict(self.request, remember=False))
        self.assertTrue(reply["active"])
        self.assertTrue(self.service.scope(self.project)[1])
        self.service.stop(revoke=False)
        self.internet.return_value.end.assert_called_once()
        self.assertFalse(self.service.scope(self.project)[1])
        self.assertFalse(self.fresh().handle({"action":"resume"})["active"])

    def test_restore_and_revoke(self):
        self.service.handle(self.request)
        self.service.stop(revoke=False)
        reopened = self.fresh()
        self.assertTrue(reopened.handle({"action":"resume"})["active"])
        self.assertFalse(reopened.handle({"action":"stop"})["active"])
        self.assertFalse(self.fresh().handle({"action":"resume"})["active"])

    def test_different_key_before_approval(self):
        self.phones.target.phones.return_value = [dict(self.phone,system="Android|op1|different")]
        with self.assertRaises(PermissionError):
            self.service.handle(self.request)
        self.internet.assert_not_called()

    def test_changed_identity(self):
        self.service.handle(self.request)
        self.service.stop(revoke=False)
        self.account.session.return_value = dict(user=dict(id="someone"),device="pc")
        self.assertFalse(self.fresh().handle({"action":"resume"})["active"])
        self.assertIsNone(self.account.keys.read("celular"))

    def test_disconnected(self):
        self.service.handle(self.request)
        self.internet.return_value.stopped.is_set.return_value = True
        self.assertFalse(self.service.handle({"action":"state"})["active"])
        self.assertFalse(self.service.scope(self.project)[1])
        self.assertIsNone(self.account.keys.read("celular"))

    def test_extra_projects_and_capabilities(self):
        another=self.fixture.home/"other"
        another.mkdir()
        extra=self.fixture.call("add-agent",path=str(another),name="Extra",provider="codex")["project"]
        self.service.handle({"action":"list"})
        self.service.handle(dict(self.request,manage=True,write=True,notebook=True,extra=[extra]))
        api=self.internet.call_args.args[0]
        with self.assertRaises(phone_service.RemoteError):
            api.request(dict(action="catalog",project="wrong"))
        data=api.request(dict(action="catalog",project=extra))
        self.assertEqual((data["projectId"],len(data["projects"])),(extra,2))
        self.assertTrue(data["manage"] and data["write"])
        self.assertFalse(data["notes"])
        self.assertTrue(data["notebook"])
        self.service.stop(revoke=False)
        self.assertFalse(self.service.scope(extra)[1])
        self.assertFalse(self.service.scope(self.project)[1])
        again=self.fresh()
        again.handle({"action":"resume"})
        self.assertTrue(self.internet.call_args.args[0].request(dict(action="catalog",project=extra))["write"])
        again.stop()

    def test_existing_sharing(self):
        self.fixture.call("sharing", project=self.project, remote=True)
        self.service.handle(self.request)
        self.service.stop()
        self.assertTrue(self.service.scope(self.project)[1])


class ScreenTest(unittest.TestCase):
    def test_only_selected_phone_can_send_after_local_open(self):
        view = phone_service.PhoneView()
        other = phone_service.PhoneView()
        request = {"action":"phone-screen", "op":"ready"}
        with self.assertRaises(phone_service.RemoteError):
            view.receive(request)
        self.assertEqual(view.poll("a", "open")["state"], "waiting")
        ticket = view.receive(request)["ticket"]
        send = dict(request, op="frame", ticket=ticket, jpeg="/9j/4AAQSkZJRgABAQAAAQABAAD/2Q==")
        with self.assertRaises(phone_service.RemoteError):
            other.receive(send)
        with self.assertRaises(phone_service.RemoteError):
            view.receive(dict(send, jpeg="bogus"))
        view.receive(send)
        self.assertEqual(view.poll("a","read")["jpeg"],send["jpeg"])
        self.assertNotIn("jpeg",view.poll("a","read"))
        view.poll("a","stop")
        with self.assertRaises(phone_service.RemoteError):
            view.receive(send)
        view.poll("b","open")
        with self.assertRaises(phone_service.RemoteError):
            view.receive(send)
        view.poll("a","stop")
        self.assertEqual(view.poll("b","read")["state"],"waiting")

    def test_timeout_and_stop_from_android(self):
        view=phone_service.PhoneView()
        with patch("phone_service.time.monotonic", return_value=10):
            view.poll("a","open")
            ticket=view.receive({"op":"ready"})["ticket"]
            view.receive({"op":"stop", "ticket":ticket})
            self.assertEqual(view.poll("a","read")["state"],"ended")
            view.poll("b","open")
        with patch("phone_service.time.monotonic", return_value=60):
            with self.assertRaises(phone_service.RemoteError):
                view.receive({"op":"ready"})


class AutomaticTest(unittest.TestCase):
    def test_two_phones_default_scope_and_removal(self):
        import test_opus_account
        import test_internet
        fixture = test_opus_account.OpusAccountTest("runTest")
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        account = fixture.open()
        fixture.enter(account)
        ws = phone_service.AgentWorkspace(fixture.home/"policy.json")
        host = phone_service.AutomaticAccess(account,ws)
        self.addCleanup(host.shutdown)
        self.assertFalse(host.sync()["active"])
        for name in ("phone-one", "phone-two"):
            key = test_internet.InternetTest("test_revocation")
            key.setUp()
            fixture.cloud.devices[name] = dict(id=name, name=name, user_id=account.session()["user"]["id"],
                                              system=key.phone["system"], seen_at="2026-12-17")
        with patch.object(phone_service.AccountChannel,"start",lambda s:s.verified.set()):
            devices = host.sync_all()
            self.assertFalse(devices["projects"])
            self.assertEqual({p["id"] for p in devices["phones"] if p["ready"]}, {"phone-one","phone-two"})
            one, two = host.sessions.values()
            watch = dict(phone=one.phone["id"], owner="other-owner", viewer="desktop", op="open")
            self.assertEqual(host.screen(watch)["state"], "ended")
            watch["owner"] = host.identity[0]
            self.assertEqual(host.screen(watch)["state"], "waiting")
            request = dict(action="phone-screen", op="ready")
            ticket = one.api.request(request)["ticket"]
            with self.assertRaises(phone_service.RemoteError):
                two.api.request(request)
            with self.assertRaises(phone_service.RemoteError):
                two.api.request(dict(request, op="frame", ticket=ticket))
            with self.assertRaises(phone_service.RemoteError):
                one.api.request(dict(request, op="frame", ticket=ticket))
            frame = dict(request, op="frame", ticket=ticket, jpeg="/9j/4AAQSkZJRgABAQAAAQABAAD/2Q==")
            self.assertTrue(one.api.request(frame)["ok"])
            self.assertEqual(host.screen(dict(watch,op="read"))["jpeg"],frame["jpeg"])
            self.assertTrue(one.api.request(dict(frame, jpeg=""))["ok"])
            self.assertEqual(host.screen(dict(watch,op="read"))["state"], "live")
            self.assertEqual(host.screen(dict(watch,op="stop"))["state"], "ended")
        folder = fixture.home/"project"
        folder.mkdir()
        project = ws.action(dict(action="add-project", path=str(folder)))["id"]
        with patch.object(phone_service.AccountChannel,"start",lambda s:s.verified.set()):
            self.assertEqual(host.sync_all()["count"], 2)
            advert = fixture.cloud.devices[account.session()["device"]]["system"]
            self.assertTrue(advert.startswith("P") and "|auto|op1|" in advert)
            self.assertLessEqual(len(advert), 80)
            a, b = host.sessions.values()
            self.assertNotEqual(a.channel.topic, b.channel.topic)
            self.assertEqual(a.channel.public, b.channel.public)
            self.assertFalse(a.api.request(dict(action="catalog"))["write"])
            self.assertFalse(b.api.request(dict(action="catalog"))["manage"])
            fixture.good(account,"device-rights", device=a.phone["id"],permissions=["write","manage"])
            self.assertTrue(a.api.request(dict(action="catalog"))["manage"])
            self.assertTrue(a.api.request(dict(action="catalog"))["write"])
            self.assertFalse(b.api.request(dict(action="catalog"))["write"])
            self.assertFalse(host.scope(project)[1])
            for action in ("notes", "notebook", "files"):
                with self.assertRaises(phone_service.RemoteError):
                    b.api.request(dict(action=action))
            first, second = a.phone["id"], b.phone["id"]
            fixture.good(account, "device-rights", device=second, permissions=["notebook"])
            host.shutdown()
            host = phone_service.AutomaticAccess(account, ws)
            self.addCleanup(host.shutdown)
            self.assertEqual(host.sync_all()["count"], 2)
            after = fixture.cloud.devices[account.session()["device"]]["system"]
            self.assertEqual(after.split("|")[0], advert.split("|")[0])
            self.assertNotEqual(after.split("|op1|")[1], advert.split("|op1|")[1])
            a, b = host.sessions[first], host.sessions[second]
            for session, expected in ((a, {"write", "manage"}), (b, {"notebook"})):
                catalog = session.api.request(dict(action="catalog"))
                flags = ("write", "manage", "notebook", "notes")
                self.assertEqual({flag for flag in flags if catalog[flag]}, expected)
            self.assertIn("|auto|op1|",fixture.cloud.devices[account.session()["device"]]["system"])
            fixture.good(account,"remove-device",device=a.phone["id"])
            with self.assertRaises(PermissionError):
                a.check()
            self.assertEqual(host.sync()["count"],1)
            self.assertTrue(a.stopped.is_set())
            remaining = b.api.request(dict(action="catalog"))
            self.assertTrue(remaining["agents"])
            self.assertTrue(remaining["notebook"])
            self.assertEqual(set(account.keys.read("device-rights")), {second})
            fixture.good(account, "device-rights", device=second, permissions=[])
            self.assertFalse(b.api.request(dict(action="catalog"))["notebook"])
            with self.assertRaises(phone_service.RemoteError):
                b.api.request(dict(action="notebook", op="list"))
            fixture.good(account,"leave")
            self.assertFalse(account.keys.read("device-rights"))
            self.assertFalse(host.sync()["active"])
            self.assertTrue(b.stopped.is_set())


if __name__ == "__main__":
    unittest.main()
