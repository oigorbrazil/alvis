"""Two disposable device registrations. Optional live Realtime test, no personal data."""
import base64
import json
import os
import queue
import secrets
import sys
import threading
import time
import unittest
from pathlib import Path
from unittest.mock import patch

import pc_relay
from internet import linked
from phone_service import AutomaticAccess, AgentWorkspace
from opus_account import SERVICE, pc_marker

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tests"))
import test_opus_account

HELPER = ROOT / "pc-share/target/release/alvis-share.exe"


class PcRelayTest(unittest.TestCase):
    def setUp(self):
        f = self.f = test_opus_account.OpusAccountTest("runTest")
        f.setUp()
        self.addCleanup(f.doCleanups)
        self.a, self.b = f.open("a"), f.open("b")
        self.devices = []
        for account in (self.a, self.b):
            f.enter(account)
            kept = account.session()
            self.devices.append(kept["device"])
            prefix = pc_relay.identity(account)[1]
            pc_relay.devices(account, linked(account, kept["user"]["id"], kept["device"]), prefix)
        self.left, self.right = f.home/"left", f.home/"right"
        self.left.mkdir()
        self.right.mkdir()
        self.rows = f.cloud.devices

    def config(self, host, mode="screen"):
        device = self.devices[int(host)]
        return dict(device=device, peer=pc_marker(self.rows[device]), host=host, mode=mode,
                    folder=str(self.left if host else self.right))

    def grant(self, screen=False, folder=""):
        peer = self.config(True)
        return self.f.good(self.a, "pc-rights", device=peer["device"], peer=peer["peer"], screen=screen, folder=str(folder))

    def test_hosting_needs_a_separate_grant(self):
        host=self.config(True,"agent")
        def grant(hosted):
            self.f.good(self.a,"pc-rights",device=host["device"],peer=host["peer"],agent="a"*64,
                        hosted=hosted,screen=False,folder="")
        grant(False)
        session=pc_relay.Session(self.a,host)
        session.using_hosted=True
        with self.assertRaises(PermissionError):
            session.verify(False)
        grant(True)
        session.verify(False)
        grant(False)
        with self.assertRaises(PermissionError):
            session.verify(False)

    def test_agent_permission_ceiling(self):
        cfg=self.config(True,"agent")
        def grant(mode):
            self.f.good(self.a,"pc-rights",device=cfg["device"],peer=cfg["peer"],agent="a"*64,
                hosted=True,agentAccess=mode,confirmAgentAccess=True,screen=False,folder="")
        grant("auto")
        session=pc_relay.Session(self.a,cfg)
        session.using_hosted=True
        session.requested="full"
        with self.assertRaises(PermissionError):
            session.verify(False)
        session.requested="auto"
        session.verify(False)
        grant("ask")
        with self.assertRaises(PermissionError):
            session.verify(False)

    def test_monitor_switch_is_an_independent_grant(self):
        host = dict(self.config(True), monitors=True)
        self.grant(screen=True)
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, host)
        self.f.good(self.a, "pc-rights", device=host["device"], peer=host["peer"], screen=True, monitors=True, folder="")
        session = pc_relay.Session(self.a, host)
        self.grant(screen=True)
        with self.assertRaises(PermissionError):
            session.verify(False)

    def test_scoped_permissions_restart_key_change_and_removal(self):
        host = self.config(True)
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, host)
        original = pc_relay.identity(self.a)[1]
        self.grant(screen=True)
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, dict(host, automatic=True))
        self.f.good(self.a, "pc-rights", device=host["device"], peer=host["peer"], screen=True, automatic=True, folder="")
        direct = pc_relay.Session(self.a, dict(host, automatic=True))
        self.grant(screen=True)
        with self.assertRaises(PermissionError):
            direct.verify(False)
        reloaded = self.f.open("a")
        self.assertEqual(pc_relay.identity(reloaded)[1], original)
        session = pc_relay.Session(reloaded, host)
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, self.config(True, "folder"))
        self.grant(folder=self.left)
        with self.assertRaises(PermissionError):
            session.verify(False)
        folder = pc_relay.Session(self.a, self.config(True, "folder"))
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, dict(self.config(True, "folder"), folder=str(self.right)))
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.b, dict(self.config(False), host=True))
        old = self.rows[self.devices[1]]["system"]
        self.rows[self.devices[1]]["system"] = "P" + "x"*16
        with self.assertRaises(PermissionError):
            folder.verify()
        self.f.bad(self.a, "pc-rights", peer=old, device=self.devices[1], folder="", screen=True)
        self.rows[self.devices[1]]["system"] = old
        self.f.good(self.a, "remove-device", device=self.devices[1])
        self.assertFalse(self.a.keys.read("pc-rights"))
        with self.assertRaises(PermissionError):
            folder.verify()

    def test_registration_without_android_or_project_and_signout(self):
        auto = AutomaticAccess(self.a, AgentWorkspace(self.f.home/"policy.json"))
        self.addCleanup(auto.shutdown)
        other = auto.sync_all()["computers"][0]
        self.assertTrue(other["online"])
        self.assertFalse(other["screen"] or other["folder"])
        self.grant(screen=True)
        session = pc_relay.Session(self.a, self.config(True))
        self.f.good(self.a, "leave")
        with self.assertRaises(PermissionError):
            session.verify(False)
        self.assertIsNone(self.a.keys.read("pc-rights"))

    def test_different_owner_and_android_cannot_receive_grant(self):
        outside = self.f.open("outside")
        self.f.enter(outside, "another@example.com")
        self.f.bad(outside, "pc-rights", device=self.devices[1], peer=self.config(True)["peer"], screen=True, folder="")
        self.rows[self.devices[1]]["system"] = "Android|op1|wrong"
        self.f.bad(self.a, "pc-rights", device=self.devices[1], peer="", screen=True, folder="")

    def test_mobile_suffix_does_not_change_pc_identity(self):
        self.grant(screen=True)
        session = pc_relay.Session(self.a, self.config(True))
        for row in self.rows.values():
            row["system"] += "|auto|op1|" + "a"*44 + "|12345678"
            self.assertEqual(len(row["system"]), 80)
        session.verify()

    def test_duplicate_and_modified_stream_messages(self):
        self.grant(screen=True)
        host = pc_relay.Session(self.a, self.config(True))
        view = pc_relay.Session(self.b, self.config(False))
        secret = secrets.token_bytes(64)
        upstream = pc_relay.Tunnel(host, None, secret, None)
        downstream = pc_relay.Tunnel(view, None, secret, None)
        with patch.object(pc_relay, "message") as publish:
            upstream.send("ping")
        event = publish.call_args.args[-1]
        downstream.handle(dict(event, body=event["body"].replace("ping", "stop")))
        self.assertEqual(downstream.incoming, 0)
        downstream.handle(event)
        self.assertEqual(downstream.incoming, 1)
        with self.assertRaises(ConnectionError):
            downstream.handle(event)

    def test_cannot_impersonate_registered_computer(self):
        self.grant(screen=True)
        host = pc_relay.Session(self.a, self.config(True))
        wrong = pc_relay.enc(secrets.token_bytes(32))
        with self.assertRaises(PermissionError):
            host.shared(wrong, "new-session")

    def test_explicit_folder_required(self):
        peer = self.config(True)
        for invalid in ("relative", str(self.left.anchor), str(self.right/"missing")):
            self.f.bad(self.a, "pc-rights", device=peer["device"], peer=peer["peer"], screen=False, folder=invalid)
        self.assertFalse(self.a.keys.read("pc-rights"))

    def test_remote_grants_are_independent_and_screen_bound(self):
        host = self.config(True)
        for key in ("mouse", "keyboard", "audio", "clipboard"):
            args = dict(device=host["device"], peer=host["peer"], folder="")
            self.f.bad(self.a, "pc-rights", **args, screen=True, **{key: "true"})
            self.f.good(self.a, "pc-rights", **args, screen=False, **{key: True})
            with self.assertRaises(PermissionError):
                pc_relay.Session(self.a, dict(host, **{key: True}))
            self.f.good(self.a, "pc-rights", **args, screen=True, **{key: True})
            active = pc_relay.Session(self.a, dict(host, **{key: True}))
            for other in {"mouse", "keyboard", "audio", "clipboard"} - {key}:
                with self.assertRaises(PermissionError):
                    pc_relay.Session(self.a, dict(host, **{other: True}))
            self.grant(screen=True)
            with self.assertRaises(PermissionError):
                active.verify(False)

    def test_drag_requires_both_permissions_and_same_root(self):
        cfg = self.config(True)
        drag = dict(cfg, drop_root=str(self.left.resolve()))
        self.grant(screen=True)
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, drag)
        def allow(folder):
            self.f.good(self.a, "pc-rights", device=cfg["device"], peer=cfg["peer"],
                        screen=True, folder="", transfer=str(folder))
        allow(self.left)
        active = pc_relay.Session(self.a, drag)
        allow(self.right)
        with self.assertRaises(PermissionError):
            active.verify(False)

    def test_transfer_permission_has_its_own_folder(self):
        peer = self.config(True, "transfer")
        self.grant(folder=self.left)
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, peer)
        self.f.good(self.a, "pc-rights", device=peer["device"], peer=peer["peer"], screen=False, folder="", transfer=str(self.left))
        session = pc_relay.Session(self.a, peer)
        for config in (self.config(True, "folder"), self.config(True, "screen"), dict(peer, folder=str(self.right))):
            with self.assertRaises(PermissionError):
                pc_relay.Session(self.a, config)
        self.grant()
        with self.assertRaises(PermissionError):
            session.verify(False)

    def team_pair(self):
        self.b = self.f.open("colleague")
        self.f.enter(self.b, "colleague@example.org")
        kept = self.b.session()
        self.devices[1] = kept["device"]
        pc_relay.devices(self.b, linked(self.b, kept["user"]["id"], kept["device"]), pc_relay.identity(self.b)[1])
        self.scope = secrets.token_hex(24)
        for i, account in enumerate([self.a, self.b]):
            account.pc_directory = lambda kept, i=i: {"peers": [dict(self.rows[self.devices[1-i]], scope=self.scope)]}
        cfg = self.config(True)
        self.f.good(self.a, "pc-rights", device=cfg["device"], peer=cfg["peer"], scope=self.scope,
                    agent="a"*64, screen=True, automatic=True, folder="")

    def test_team_grant_bound_to_both_memberships(self):
        self.team_pair()
        host = pc_relay.Session(self.a, dict(self.config(True), scope=self.scope))
        viewer = pc_relay.Session(self.b, dict(self.config(False), scope=self.scope))
        self.assertEqual(host.topic, viewer.topic)
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, dict(self.config(True), scope=self.scope, mouse=True))
        self.scope = secrets.token_hex(24)
        with self.assertRaises(PermissionError):
            host.verify()
        with self.assertRaises(PermissionError):
            pc_relay.Session(self.a, dict(self.config(True), scope=self.scope))

    @unittest.skipUnless(os.environ.get("ALVIS_LIVE_PC"), "live broadcast disabled")
    def test_disposable_team_agent_channel(self):
        self.team_pair()
        with patch.dict(os.environ, OPUS_MOBILE_POLICY=str(self.f.home/"policy.json")), patch.object(pc_relay, "RemoteTask") as task:
            task.return_value.running = False
            task.return_value.poll.return_value = {"state":"succeeded","result":"simulação"}
            (commands, host), (_, viewer) = self.pair("agent")
            self.wait(host, "connected")
            task.return_value.start.assert_not_called()
            commands.put("visible")
            self.wait(viewer, "task")
            result = self.wait(viewer, "task")
            self.assertEqual(result["text"], "simulação")
            self.assertTrue(result["done"])
            task.return_value.start.assert_called_once_with("Teste de leitura")

    def pair(self, mode, **rights):
        original = pc_relay.join
        service = json.loads(SERVICE.read_text(encoding="utf8"))
        websocket = patch.object(pc_relay, "join", lambda _, topic: original(service, topic))
        websocket.start()
        self.addCleanup(websocket.stop)
        pipes = []
        for host, account in [(True, self.a), (False, self.b)]:
            commands, events = queue.Queue(), queue.Queue()
            pipes.append((commands, events))
            config = self.config(host, mode)
            if mode == "agent":
                config.update(scope=self.scope, prompt="Teste de leitura")
            if host:
                config.update(rights)
            def runner(acc=account, cfg=config, incoming=commands, outgoing=events):
                try:
                    pc_relay.run(acc, cfg, str(HELPER), incoming, outgoing.put)
                except Exception as exc:
                    outgoing.put(exc)
            thread = threading.Thread(target=runner, daemon=True)
            thread.start()
            self.addCleanup(thread.join, 4)
            self.addCleanup(commands.put, None)
        return pipes

    def wait(self, events, kind):
        until = time.monotonic() + 35
        while time.monotonic() < until:
            event = events.get(timeout=max(1, until-time.monotonic()))
            if isinstance(event, Exception):
                raise event
            if isinstance(event, str) or event.get("tipo") == kind:
                return event
        self.fail(kind)

    @unittest.skipUnless(os.environ.get("ALVIS_LIVE_PC") and HELPER.exists(), "live broadcast disabled")
    def test_duplex_simulated_input_and_sound(self):
        peer = self.config(True)
        rights = dict(mouse=True, keyboard=True, audio=True, clipboard=True)
        self.f.good(self.a, "pc-rights", device=peer["device"], peer=peer["peer"], screen=True, folder="", **rights)
        (host, a), (view, b) = self.pair("screen", **rights)
        self.wait(a, "approval")
        host.put("allow")
        self.wait(a, "ready")
        host.put("QUxWMg==")
        self.assertEqual(self.wait(b, "frame"), "frame QUxWMg==")
        for payload in [b"\x01\x10\x10\x20\x20", b"\x09A", b"\x0aA"]:
            value = base64.b64encode(payload).decode()
            view.put("control " + value)
            self.assertEqual(self.wait(a, "control")["data"], value)
        sound = base64.b64encode(b"\x00\x10\x00\xf0" * 480).decode()
        host.put("sound " + sound)
        self.assertEqual(self.wait(b, "sound")["data"], sound)
        for source, dest in [(host,b),(view,a)]:
            clip = base64.b64encode(secrets.token_bytes(32768)).decode()
            source.put("clip " + clip)
            self.assertEqual(self.wait(dest, "clip")["data"], clip)
        view.put("next 130")
        self.assertEqual(self.wait(a, "ready")["prefs"], 130)
        self.grant(screen=True)
        with self.assertRaises(PermissionError):
            self.wait(a, "ready")

    @unittest.skipUnless(os.environ.get("ALVIS_LIVE_PC") and HELPER.exists(), "live broadcast disabled")
    def test_internet_screen_and_revocation(self):
        self.grant(screen=True)
        (host, a), (view, b) = self.pair("screen")
        self.wait(a, "approval")
        host.put("allow")
        for _ in range(3):
            self.wait(a, "ready")
            frame = base64.b64encode(secrets.token_bytes(146000)).decode()
            host.put(frame)
            self.assertTrue(self.wait(b, "frame") == "frame " + frame)
            view.put("next 149")
        self.assertEqual(self.wait(a, "ready")["prefs"], 149)
        self.grant()
        with self.assertRaises(PermissionError):
            self.wait(a, "ready")

    @unittest.skipUnless(os.environ.get("ALVIS_LIVE_PC") and HELPER.exists(), "live broadcast disabled")
    def test_clipboard_tree_packets_with_screen(self):
        peer = self.config(True)
        self.f.good(self.a, "pc-rights", device=peer["device"], peer=peer["peer"],
                    screen=True, folder="", clipboard=True)
        (host, a), (view, b) = self.pair("screen", clipboard=True)
        self.wait(a, "approval")
        host.put("allow")
        self.wait(a, "ready")
        host.put("QUxWMg==")
        self.assertEqual(self.wait(b, "frame"), "frame QUxWMg==")
        def send(q, packet):
            data = base64.b64encode(packet).decode()
            q.put("clip " + data)
            return data
        for sender, receiver, src, dst in [(host,view,a,b),(view,host,b,a)]:
            chunk = secrets.token_bytes(32768-14)
            frames = [b"\0", b"\x01folder", b"\x03"+(len(chunk)*14).to_bytes(8,"little")+b"item"]
            frames += [b"\x04"+chunk]*14 + [b"\x02",b"\x05"]
            for start in range(0,len(frames),16):
                sent = [send(sender,b"\x07"+(1).to_bytes(4,"little")+i.to_bytes(8,"little")+frame)
                        for i,frame in enumerate(frames[start:start+16],start+1)]
                for expected in sent:
                    self.assertEqual(self.wait(dst,"clip")["data"],expected)
                ack = send(receiver,b"\x08"+(1).to_bytes(4,"little")+(start+len(sent)).to_bytes(8,"little"))
                self.assertEqual(self.wait(src,"clip")["data"],ack)
        view.put("next 130")
        self.assertEqual(self.wait(a,"ready")["prefs"],130)

    @unittest.skipUnless(os.environ.get("ALVIS_LIVE_PC") and HELPER.exists(), "live broadcast disabled")
    def test_screen_drop_without_clipboard_or_controls(self):
        peer = self.config(True)
        self.f.good(self.a, "pc-rights", device=peer["device"], peer=peer["peer"],
                    screen=True, folder="", transfer=str(self.left))
        (host, a), (view, b) = self.pair("screen", drop_root=str(self.left.resolve()))
        self.wait(a, "approval")
        host.put("allow")
        self.wait(a, "ready")
        host.put("QUxWMg==")
        self.assertEqual(self.wait(b, "frame"), "frame QUxWMg==")
        for op in [15, 16]:
            req = base64.b64encode(bytes([op,0,64,0,128,1,0,0,0])).decode()
            view.put("control " + req)
            self.assertEqual(self.wait(a, "control")["data"], req)
            reply = base64.b64encode(bytes([6,1,0,0,0])+b'{"Root":"test","Folder":"","Names":["file"]}').decode()
            host.put("clip " + reply)
            self.assertEqual(self.wait(b, "clip")["data"], reply)
        (self.right/"file").write_bytes(b"drag")
        (_, x), (client, y) = self.pair("transfer")
        self.wait(x, "connected")
        self.wait(y, "ready")
        client.put(json.dumps(dict(action="send", names=["file"], local=str(self.right))))
        self.assertEqual(self.wait(y,"done")["files"],1)
        self.assertEqual((self.left/"file").read_bytes(), b"drag")
        view.put("next 130")
        self.assertEqual(self.wait(a, "ready")["prefs"], 130)

    @unittest.skipUnless(os.environ.get("ALVIS_LIVE_PC") and HELPER.exists(), "live broadcast disabled")
    def test_internet_selected_files(self):
        peer = self.config(True)
        self.f.good(self.a, "pc-rights", device=peer["device"], peer=peer["peer"], screen=False, folder="", transfer=str(self.left))
        (self.left/"somente-a").write_text("local")
        (self.right/"somente-b").write_text("outro")
        source = secrets.token_bytes(354321)
        (self.right/"teste.bin").write_bytes(source)
        (_, a), (client, b) = self.pair("transfer")
        self.wait(a, "connected")
        self.wait(b, "ready")
        client.put(json.dumps(dict(action="list")))
        self.assertEqual(self.wait(b,"items")["items"][0]["name"], "somente-a")
        for action, name in [("send","teste.bin"),("receive","somente-a")]:
            client.put(json.dumps(dict(action=action, names=[name], local=str(self.right))))
            self.assertEqual(self.wait(b,"done")["files"],1)
        self.assertEqual((self.left/"teste.bin").read_bytes(),source)
        self.assertEqual((self.right/"somente-a").read_text(),"local")
        self.assertFalse((self.left/"somente-b").exists())
        self.grant()
        with self.assertRaises(PermissionError):
            self.wait(a, "ready")

    @unittest.skipUnless(os.environ.get("ALVIS_LIVE_PC") and HELPER.exists(), "live broadcast disabled")
    def test_internet_folder(self):
        self.grant(folder=self.left)
        data = secrets.token_bytes(310000)
        (self.left/"from-a.bin").write_bytes(data)
        (_, a), (_, b) = self.pair("folder")
        self.wait(a, "connected")
        self.wait(b, "rodada")
        self.assertEqual((self.right/"from-a.bin").read_bytes(), data)
        (self.right/"from-b.txt").write_text("ok")
        until = time.monotonic() + 18
        while not (self.left/"from-b.txt").exists() and time.monotonic() < until:
            time.sleep(.1)
        self.assertEqual((self.left/"from-b.txt").read_text(), "ok")
