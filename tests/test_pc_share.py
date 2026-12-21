"""Two real Alvis helper processes. Loopback, disposable folders and synthetic frames only."""
import base64
import json
from pathlib import Path
import queue
import secrets
import socket
import subprocess
import tempfile
import threading
import time
import unittest

HELPER = Path(__file__).resolve().parents[1] / "pc-share/target/release/alvis-share.exe"


class Peer:
    def __init__(self, config):
        self.events = queue.Queue()
        self.child = subprocess.Popen([str(HELPER)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                      text=True, encoding="utf-8", creationflags=subprocess.CREATE_NO_WINDOW)
        self.reader = threading.Thread(target=self.pump, daemon=True)
        self.reader.start()
        self.send(json.dumps(config))

    def pump(self):
        for line in self.child.stdout:
            self.events.put(line.rstrip())
        self.events.put(None)

    def send(self, line):
        self.child.stdin.write(line+"\n")
        self.child.stdin.flush()

    def event(self, kind):
        msg = json.loads(self.events.get(timeout=6))
        if msg["tipo"] != kind:
            raise AssertionError(msg)
        return msg

    def close(self):
        self.child.stdin.close()
        try:
            self.child.wait(4)
        except subprocess.TimeoutExpired:
            self.child.kill()
            self.child.wait()
            raise
        finally:
            self.reader.join(2)
            self.child.stdout.close()


@unittest.skipUnless(HELPER.exists(), "Build native-desktop first")
class PcShareTest(unittest.TestCase):
    def setUp(self):
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            self.address = f"127.0.0.1:{sock.getsockname()[1]}"
        self.key = secrets.token_hex(16)

    def start(self, host, mode="screen", folder="", key=None, interactive=False):
        peer = Peer(dict(mode=mode, host=host, address=self.address, key=key or self.key, folder=str(folder), interactive=interactive))
        self.addCleanup(peer.close)
        return peer

    def connect(self, interactive=False):
        host = self.start(True, interactive=interactive)
        host.event("listening")
        view = self.start(False, interactive=interactive)
        view.event("waiting")
        self.assertEqual(host.event("approval")["peer"], "127.0.0.1")
        return host, view

    def file_pair(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        remote, local = Path(tmp.name)/"origem", Path(tmp.name)/"local"
        remote.mkdir()
        local.mkdir()
        host = self.start(True, "transfer", remote)
        host.event("listening")
        client = self.start(False, "transfer")
        client.event("ready")
        return remote,local,client

    def test_selected_files_subfolders_and_collisions(self):
        remote,local,client = self.file_pair()
        (remote/"alvo").mkdir()
        (remote/"outra.txt").write_text("intacto")
        (local/"não enviar").write_bytes(b"fora")
        (local/"vídeos").mkdir()
        (local/"vídeos"/"vazia").mkdir()
        data = secrets.token_bytes(2300123)
        (local/"vídeos"/"clipe.dat").write_bytes(data)
        (local/"zero.txt").touch()
        def transfer(action,names):
            client.send(json.dumps(dict(action=action,remote="alvo",local=str(local),names=names)))
            while True:
                msg=json.loads(client.events.get(timeout=8))
                if msg["tipo"]!="progress":
                    self.assertEqual(msg["tipo"],"done")
                    return msg
        names=["vídeos","zero.txt"]
        first=transfer("send",names)
        self.assertEqual((first["files"],first["folders"]),(2,2))
        self.assertEqual((remote/"alvo"/"vídeos"/"clipe.dat").read_bytes(),data)
        self.assertFalse((remote/"alvo"/"não enviar").exists())
        (local/"zero.txt").write_text("preservado")
        self.assertEqual(transfer("send",names)["skipped"],2)
        self.assertEqual(transfer("receive",names)["skipped"],2)
        self.assertEqual((local/"zero.txt").read_text(),"preservado")
        self.assertEqual((remote/"alvo"/"zero.txt").stat().st_size,0)
        local=Path(local,"download")
        local.mkdir()
        self.assertEqual(transfer("receive",names)["files"],2)
        self.assertTrue((local/"vídeos"/"vazia").is_dir())
        self.assertEqual((local/"vídeos"/"clipe.dat").read_bytes(),data)
        self.assertFalse((local/"outra.txt").exists())
        self.assertFalse((remote/".systemshare").exists())

    def test_transfer_rejects_parent_path(self):
        remote,local,client = self.file_pair()
        client.send(json.dumps(dict(action="list",remote="..")))
        client.event("error")
        self.assertEqual(list(remote.iterdir()),[])

    def test_cancel_download_discards_temporary_file(self):
        remote, local, client = self.file_pair()
        with (remote/"large.bin").open("wb") as output:
            output.truncate(128*1024*1024)
        client.send(json.dumps(dict(action="receive", local=str(local), names=["large.bin"])))
        deadline = time.monotonic()+5
        while not list(local.glob(".alvis-part-*")) and time.monotonic()<deadline:
            time.sleep(.003)
        self.assertTrue(list(local.glob(".alvis-part-*")))
        client.child.stdin.close()
        client.child.wait(timeout=5)
        self.assertEqual(list(local.iterdir()),[])
        self.assertEqual((remote/"large.bin").stat().st_size,128*1024*1024)

    def test_transfer_rejects_unselected_child(self):
        remote,local,client = self.file_pair()
        client.send(json.dumps(dict(action="send",local=str(local),names=["../origem"])))
        client.event("error")
        self.assertEqual(list(remote.iterdir()),[])

    def test_duplex_without_video_ack(self):
        host, view = self.connect(interactive=True)
        with self.assertRaises(queue.Empty):
            view.events.get(timeout=.15)
        host.send("allow")
        host.event("ready")
        host.send("QUxWMg==")
        self.assertEqual(view.events.get(timeout=4), "frame QUxWMg==")
        for n in range(16):
            sound = base64.b64encode(bytes([n, 0]) * 960).decode()
            data = base64.b64encode(bytes([9, 65+n])).decode()
            host.send("sound " + sound)
            view.send("control " + data)
            self.assertEqual(view.event("sound")["data"], sound)
            self.assertEqual(host.event("control")["data"], data)
        view.send("next 132")
        self.assertEqual(host.event("ready")["prefs"], 132)
        view.send("control " + base64.b64encode(bytes(256)).decode())
        host.event("error")
        view.event("error")

    def test_clipboard_duplex_and_bounds(self):
        host, view = self.connect(interactive=True)
        host.send("allow")
        host.event("ready")
        for source, dest in [(host, view), (view, host)]:
            for size in [1, 32768]:
                data = base64.b64encode(secrets.token_bytes(size)).decode()
                source.send("clip " + data)
                self.assertEqual(dest.event("clip")["data"], data)
        view.send("clip " + base64.b64encode(bytes(32769)).decode())
        host.event("error")

    def test_legacy_session_rejects_control(self):
        host, view = self.connect()
        host.send("allow")
        host.event("ready")
        host.send("QUxWMg==")
        self.assertEqual(view.events.get(timeout=4), "frame QUxWMg==")
        view.send("control CUE=")
        view.event("error")
        host.event("error")

    def test_explicit_consent_and_viewer_stop(self):
        host, view = self.connect()
        with self.assertRaises(queue.Empty):
            view.events.get(timeout=.25)
        host.send("allow")
        for n in [234567, 32768]:
            host.event("ready")
            frame = base64.b64encode(secrets.token_bytes(n)).decode()
            host.send(frame)
            self.assertEqual(view.events.get(timeout=5), "frame "+frame)
            view.send("next")
        host.event("ready")
        view.child.stdin.close()
        view.child.wait(3)
        host.send(frame)
        host.event("error")

    def test_display_preferences_limited_to_six_bits(self):
        host, view = self.connect()
        host.send("allow")
        self.assertEqual(host.event("ready")["prefs"], 1)
        for prefs in [128, 159, 191, 192]:
            host.send("QUxWMg==")
            self.assertEqual(view.events.get(timeout=5), "frame QUxWMg==")
            view.send("next " + str(prefs))
            if prefs < 192:
                self.assertEqual(host.event("ready")["prefs"], prefs)
        view.event("error")
        host.event("error")

    def test_reject_and_stop_before_first_frame(self):
        host, view = self.connect()
        host.child.stdin.close()
        host.child.wait(3)
        view.event("error")

    def test_invalid_key(self):
        host = self.start(True)
        host.event("listening")
        view = self.start(False, key="different-passphrase")
        host.event("error")
        view.event("error")

    def test_single_sync_per_folder(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        first = self.start(True, "folder", tmp.name)
        first.event("estado")
        again = self.start(False, "folder", tmp.name)
        self.assertIn("já está sincronizando", again.event("error")["detail"])

    def test_folder_client_cannot_open_screen_even_with_same_key(self):
        with tempfile.TemporaryDirectory() as folder:
            host = self.start(True)
            host.event("listening")
            client = self.start(False, "folder", folder)
            host.event("error")
            client.child.stdin.close()
            client.child.wait(3)

    def test_two_way_edits_and_trash(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        a, b = Path(tmp.name)/"casa", Path(tmp.name)/"escritório"
        a.mkdir()
        b.mkdir()
        name = "reunião.txt"
        (a/name).write_text("one")
        (b/"second.txt").write_text("two")
        host = self.start(True, "folder", a)
        self.assertEqual(host.event("estado")["estado"], "aguardando")
        self.start(False, "folder", b)

        def until(predicate):
            for _ in range(120):
                if predicate():
                    return
                time.sleep(.1)
            self.fail("Synchronization timed out")

        until(lambda: (b/name).exists() and (a/"second.txt").exists())
        self.assertEqual((b/name).read_text(), "one")
        (b/name).write_text("changed at work")
        until(lambda: (a/name).exists() and (a/name).read_text()=="changed at work")
        (a/"second.txt").unlink()
        until(lambda: not (b/"second.txt").exists())
        self.assertEqual(next((b/".systemshare/lixeira").rglob("second.txt")).read_text(), "two")
        host.child.stdin.close()
        host.child.wait(3)
        (b/name).write_text("after stop")
        time.sleep(1.5)
        self.assertEqual((a/name).read_text(), "changed at work")


if __name__ == "__main__":
    unittest.main()
