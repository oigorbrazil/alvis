import base64
import gzip
import json
import os
import time
import unittest
import uuid
from unittest.mock import Mock

from cryptography.exceptions import InvalidTag
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat

from internet import Internet, enc, phones


class InternetTest(unittest.TestCase):
    def setUp(self):
        public = ec.generate_private_key(ec.SECP256R1()).public_key()
        marker = "Android|op1|" + enc(public.public_bytes(Encoding.X962, PublicFormat.CompressedPoint))
        self.phone = dict(id="android", user_id="account", system=marker)
        self.account = Mock()
        self.account.session.return_value = dict(user=dict(id="account"), device="desktop")
        self.rows = self.account.mine.return_value = [
            dict(id="desktop", user_id="account", system="Windows"), self.phone.copy(),
            dict(id="other", user_id="someone", system=marker)]
        self.pc = Internet(Mock(), self.account, "account", "desktop", self.phone)
        self.channel = self.pc.channel

    def test_revocation(self):
        self.assertEqual(phones(self.account, "account", "desktop"), [self.phone])
        self.pc.check()
        self.rows[1]["system"] += "changed"
        with self.assertRaises(PermissionError):
            self.pc.check()
        self.rows.pop(1)
        with self.assertRaises(PermissionError):
            self.pc.check()
        self.account.session.return_value = None
        with self.assertRaises(PermissionError):
            self.pc.check()

    def packet(self, age=0, action="catalog", **fields):
        raw = json.dumps(dict(id=str(uuid.uuid4()), time=time.time()-age, body=dict(action=action, **fields))).encode()
        iv = os.urandom(12)
        return {"data": enc(iv+self.channel.inbox.encrypt(iv, raw, None))}

    def test_encrypted_phone_screen_through_broadcast_and_stop(self):
        from phone_service import AccountProjects
        host = Mock(account=self.account, identity=["account", "desktop"], devices={"android": self.phone})
        self.pc.api = AccountProjects(host, self.phone)
        self.pc.announce = Mock()
        view = self.pc.api.view
        self.assertEqual(view.poll("window", "open")["state"], "waiting")
        jpg = "/9j/" + "A"*87996
        # Simulate the Android peer on the account channel, with no network or capture.
        ws = Mock()
        replies = []
        def send(line):
            msg = json.loads(line)
            if msg["event"] != "broadcast":
                return
            part = msg["payload"]["payload"]
            packet = base64.urlsafe_b64decode(part["data"])
            header = f'{part["id"]}/{part["offset"]}/{part["total"]}'.encode()
            body = self.channel.outbox.decrypt(packet[:12], packet[12:], header)
            replies.append(json.loads(gzip.decompress(body)))

        def receive(timeout):
            if not replies:
                data = dict(op="ready")
            elif len(replies)==1:
                data = dict(op="frame", ticket=replies[0]["ticket"], jpeg=jpg)
            elif len(replies)==2:
                self.assertEqual(view.poll("window","read")["jpeg"], jpg)
                data = dict(op="stop", ticket=replies[0]["ticket"])
            else:
                self.pc.stopped.set()
                raise TimeoutError()
            packet = self.packet(action="phone-screen", **data)
            line = json.dumps(dict(topic=self.channel.topic,event="broadcast",
                                   payload=dict(event="request",payload=packet)))
            self.assertLess(len(line),220000)
            return line

        ws.recv.side_effect, ws.send.side_effect = receive, send
        self.pc.serve(ws)
        self.assertEqual(replies[1:], [{"ok":True}, {"ok":True}])
        self.assertEqual(view.poll("window","read")["state"], "ended")

    def test_screen_packets_do_not_use_the_chat_window(self):
        for i in range(800):
            packet = self.packet(action="phone-screen")
            self.assertEqual(self.channel.unpack(packet)[1]["action"], "phone-screen")
        with self.assertRaises(ValueError):
            self.channel.unpack(packet)
        self.assertEqual(self.channel.unpack(self.packet())[1]["action"], "catalog")

    def test_replay_and_expiry(self):
        packet = self.packet()
        self.assertEqual(self.channel.unpack(packet)[1], {"action":"catalog"})
        with self.assertRaises(ValueError):
            self.channel.unpack(packet)
        with self.assertRaises(ValueError):
            self.channel.unpack(self.packet(180))

    def test_separate_sessions_and_directions(self):
        other = Internet(Mock(), self.account, "account", "desktop", self.phone)
        self.assertNotEqual(other.channel.topic, self.channel.topic)
        with self.assertRaises(InvalidTag):
            other.channel.unpack(self.packet())
        with self.assertRaises(InvalidTag):
            self.channel.unpack(next(self.channel.replies(str(uuid.uuid4()), {"a":"b"})))


if __name__ == "__main__":
    unittest.main()
