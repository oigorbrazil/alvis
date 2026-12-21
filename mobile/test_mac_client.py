"""Mac client against a Windows host, with only the network and provider simulated."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
import os
from pathlib import Path
import queue
import sys
import threading
import unittest
from unittest.mock import patch

import test_pc_relay
import test_bridge
import pc_relay
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "mac-desktop"))
import mac_client


class MacClient(unittest.TestCase):
    def test_pair(self):
        pair = test_pc_relay.PcRelayTest()
        self.addCleanup(pair.doCleanups)
        pair.setUp()
        fixture = test_bridge.MobileTest()
        self.addCleanup(fixture.doCleanups)
        fixture.setUp()
        fixture.setup_mobile()
        project = next(row for row in fixture.call("projects")["projects"] if row["id"] == fixture.key)
        host = pair.config(True, "agent")
        owner = pair.b.session()["user"]["id"]
        with self.assertRaises(PermissionError):
            mac_client.serve(pair.b, dict(discover=True, owner="other"), queue.Queue(), self.fail)
        seen = []
        mac_client.serve(pair.b, dict(discover=True, owner=owner), queue.Queue(), seen.append)
        pc, = seen[0]["computers"]
        self.assertTrue(pc["online"])
        pair.f.good(pair.a, "pc-rights", device=host["device"], peer=host["peer"], hosted=True, confirmAgentAccess=True,
                    agent=pc_relay.project_token(project), agentAccess="auto", screen=False, folder="")

        def exchange(spec):
            wires = [queue.Queue(), queue.Queue()]
            sides = iter([True, False])
            listening = threading.Event()
            @contextmanager
            def join(service, topic):
                side = next(sides)
                listening.set()
                yield side

            def receive(side, topic):
                try:
                    return wires[side].get(timeout=.1)
                except queue.Empty:
                    return {}

            def message(side, topic, packet):
                wires[not side].put(packet)

            commands = queue.Queue()
            commands.put("visible")
            output = []
            with patch("bridge.AgentWorkspace", return_value=fixture.workspace), \
                    patch.dict(os.environ, OPUS_MOBILE_POLICY="fake"), \
                    patch.object(pc_relay, "message", message), patch.object(pc_relay, "receive", receive), \
                    patch.object(pc_relay, "publish"), patch.object(pc_relay, "join", join), ThreadPoolExecutor(2) as pool:
                first = pool.submit(pc_relay.run, pair.a, host, None, commands, lambda row: None)
                self.assertTrue(listening.wait(5))
                request = dict(owner=owner, device=pc["id"], peer=pc["peer"], spec=spec)
                second = pool.submit(mac_client.serve, pair.b, request, queue.Queue(), output.append)
                second.result(30)
                first.result(30)
            return output[-1]

        key = "e" * 32
        self.assertEqual(exchange(dict(op="create", key=key, name="Atlas", provider="codex"))["state"], "Pronto")
        self.assertEqual(exchange(dict(op="list"))["agents"][0]["key"], key)
        run = dict(op="run", key=key, prompt="teste do Mac", access="full", provider="claude")
        self.assertEqual(exchange(run)["state"], "Indisponível")
        run["access"] = "auto"
        self.assertEqual(exchange(run)["state"], "Concluída")
        self.assertEqual(fixture.plans[-1]["workers"][0]["provider"], "claude")
        self.assertIn("teste do Mac", exchange(dict(op="history", key=key))["text"])
