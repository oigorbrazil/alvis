"""Programs of this computer: what the agent is offered, what reaches the app and what comes back."""
import json
import os
import threading
import unittest
import uuid

import test_opus_agent as shared
import agent_pc
from agent_steps import claude_step
from agent_tools import AgentTools
from remote_jobs import RemoteError


def serve(name, answers, received):
    """One connection of the app: an empty line first, as it does while the person decides."""
    import _winapi
    pipe = _winapi.CreateNamedPipe("\\\\.\\pipe\\" + name, _winapi.PIPE_ACCESS_DUPLEX, _winapi.PIPE_WAIT, 1, 65536, 65536, 0, _winapi.NULL)

    def run():
        try:
            _winapi.ConnectNamedPipe(pipe)
        except OSError:
            pass
        received.append(json.loads(_winapi.ReadFile(pipe, 65536)[0]))
        try:
            for answer in answers:
                _winapi.WriteFile(pipe, answer)
        except OSError:
            received.append("left")
        done.wait(5)
        _winapi.CloseHandle(pipe)

    done = threading.Event()
    thread = threading.Thread(target=run, daemon=True)
    thread.start()
    return done, thread


@unittest.skipUnless(os.name == "nt", "named pipes of Windows")
class AgentPcTest(unittest.TestCase):
    call = shared.AgentWorkspaceTest.call

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)
        self.added = self.call("add-agent", name="Ana", provider="claude")
        self.pipe = "Alvis.Pc." + uuid.uuid4().hex

    def tools(self, **more):
        folder = self.home / uuid.uuid4().hex
        folder.mkdir()
        runtime = folder / "runtime.json"
        runtime.write_text(json.dumps({"home": str(self.workspace.home), "policy": str(self.home / "policy.json"), "agent": self.added["id"], "chat": "",
                                       "project": self.added["project"], "interactionDir": str(folder / "interactions"), **more}), encoding="utf-8")
        return AgentTools(runtime), folder

    def use(self, tools, name, **data):
        return tools.call("opus_tool_call", {"name": name, "arguments": data})

    def test_only_offered_while_the_app_listens_and_on_this_computer(self):
        tools, _ = self.tools()
        offered = lambda which: {one["name"] for one in which.call("opus_tool_search", {"query": "clicar pc"})["tools"]} & set(agent_pc.CATALOG)
        self.assertFalse(offered(tools))
        with self.assertRaisesRegex(RemoteError, "desligado"):
            self.use(tools, "pc.screen")
        self.call("pc-control", pipe=self.pipe)
        self.assertEqual(offered(tools), set(agent_pc.CATALOG))
        self.assertFalse(offered(self.tools(remote=True)[0]))
        with self.assertRaisesRegex(RemoteError, "neste computador"):
            self.use(self.tools(remote=True)[0], "pc.screen")
        with self.assertRaisesRegex(RemoteError, "precisa estar aberto"):
            self.use(tools, "pc.screen")
        # The explanation follows the choice of the person, and turning it off clears both.
        home = self.workspace.home
        self.assertIn(agent_pc.ASKS, agent_pc.note(home, False))
        self.assertIn(agent_pc.VOICE_ASKS, agent_pc.note(home, True))
        self.call("pc-control", pipe=self.pipe, free=True)
        for spoken in (False, True):
            self.assertIn(agent_pc.FREE, agent_pc.note(home, spoken))
            self.assertNotIn(agent_pc.ASKS, agent_pc.note(home, spoken))
            self.assertNotIn(agent_pc.VOICE_ASKS, agent_pc.note(home, spoken))
        self.call("pc-control", pipe="")
        self.assertFalse(offered(tools))
        self.assertEqual((agent_pc.note(home, False), agent_pc.note(home, True)), ("", agent_pc.VOICE_OFF))

    def test_the_phone_cannot_point_the_agents_somewhere_else(self):
        self.assertFalse(self.workspace.action({"action": "pc-control", "pipe": self.pipe}, remote=True)["ok"])
        self.assertFalse(self.workspace.action({"action": "pc-control", "pipe": "other\\pipe"})["ok"])
        self.assertFalse(agent_pc.pipe_name(self.workspace.home))

    def test_the_request_reaches_the_app_and_secrets_stay_out_of_the_answer(self):
        self.call("pc-control", pipe=self.pipe)
        result = {"window": "Banco", "items": ["#1 campo “Cartão” = “4111 1111 1111 1111”", "#2 botão “Pedido 1234567812345678”"],
                  "text": ["Seu código é 482913", "senha: hunter22", "O resultado é 42"]}
        received = []
        done, thread = serve(self.pipe, [b"\n", b"\n" + json.dumps({"ok": True, "result": result}).encode() + b"\n"], received)
        tools, folder = self.tools()
        answer = self.use(tools, "pc.click", id=2)
        done.set()
        thread.join(5)
        self.assertEqual(received[0], {"id": 2, "op": "click", "run": folder.name, "agent": "Ana"})
        shown = json.dumps(answer, ensure_ascii=False)
        for secret in ("4111", "482913", "hunter22"):
            self.assertNotIn(secret, shown)
        self.assertIn("1234567812345678", shown)
        self.assertIn("O resultado é 42", shown)

    def test_a_refusal_and_a_stopped_request_are_errors(self):
        self.call("pc-control", pipe=self.pipe)
        tools, folder = self.tools()
        done, thread = serve(self.pipe, [json.dumps({"ok": False, "error": "A pessoa não aprovou esta ação."}).encode() + b"\n"], [])
        with self.assertRaisesRegex(RemoteError, "não aprovou"):
            self.use(tools, "pc.press", keys="enter")
        done.set()
        thread.join(5)
        (folder / "run").mkdir()
        (folder / "run/stop").write_text("")
        done, thread = serve(self.pipe, [b"\n"], [])
        with self.assertRaisesRegex(RemoteError, "parou"):
            self.use(tools, "pc.press", keys="enter")
        done.set()
        thread.join(5)
        with self.assertRaises(ValueError):
            self.use(tools, "pc.click", id=1, force=True)

    def test_the_steps_say_what_was_done(self):
        self.assertEqual(claude_step("mcp__opus__opus_tool_call", {"name": "pc.click", "arguments": {"id": 1}}, ""), ("tool", "o PC: clicar"))


if __name__ == "__main__":
    unittest.main()
