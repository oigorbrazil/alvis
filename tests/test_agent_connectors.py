"""Connectors: the sign-in, what each agent may do, the confirmation in the chat and the key that never reaches the agent."""
import json
from pathlib import Path
import threading
import time
import unittest
import urllib.error
import urllib.request
import uuid

import test_opus_agent as shared
from agent_interactions import cards
from agent_steps import claude_step, codex_step
from agent_tools import AgentTools
from connector_catalog import FEATURED, GROUPS, SERVICES
from connector_link import Login, Service, address, discover
from fake_connector_service import FakeService
from remote_jobs import RemoteError


class AgentConnectorsTest(unittest.TestCase):
    call = shared.AgentWorkspaceTest.call

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)

    def service(self, mode="login"):
        service = FakeService(mode)
        self.addCleanup(service.close)
        return service

    def until(self, check):
        deadline = time.monotonic() + 10
        while time.monotonic() < deadline:
            page = self.call("connectors")
            found = check(page)
            if found:
                return found
            time.sleep(.03)
        self.fail(page["logins"])

    def connected(self, identity="minha-base"):
        return self.until(lambda page: next((one for one in page["connected"] if one["id"] == identity and not page["logins"]), None))

    def failed(self):
        return self.until(lambda page: next((one["error"] for one in page["logins"] if one["state"] == "failed"), None))

    def connect(self, service, **body):
        self.call("connector", operation="connect", name="Minha base", url=service.url, **body)
        if service.mode != "login":
            return self.connected()
        place = self.until(lambda page: next((one["address"] for one in page["logins"] if one["state"] == "waiting"), None))
        with urllib.request.urlopen(place, timeout=5) as reply:  # what the browser does
            self.assertIn("Login concluído", reply.read().decode())
        return self.connected()

    def tools(self, agent=None):
        added = agent or self.call("add-agent", name="Ana", provider="claude")
        folder = self.home / uuid.uuid4().hex
        folder.mkdir()
        runtime = folder / "runtime.json"
        runtime.write_text(json.dumps({"home": str(self.workspace.home), "policy": str(self.home / "policy.json"), "agent": added["id"], "chat": "",
                                       "project": added["project"], "interactionDir": str(folder / "interactions")}), encoding="utf-8")
        return AgentTools(runtime), folder

    def answer(self, folder, choice):
        """Reply to the confirmation that appears in the chat; returns what it said."""
        seen = []

        def reply():
            deadline = time.monotonic() + 10
            while time.monotonic() < deadline:
                waiting = [card for card in cards(folder) if card["state"] == "pending"]
                if waiting:
                    seen.append(waiting[0])
                    (folder / "interactions" / f"answer-{waiting[0]['id']}.json").write_text(
                        json.dumps({"answers": {"choice": choice} if choice else {}, "cancelled": not choice}), encoding="utf-8")
                    return
                time.sleep(.02)

        threading.Thread(target=reply, daemon=True).start()
        return seen

    def test_catalogue_is_complete(self):
        page = self.call("connectors")
        self.assertEqual(len(page["services"]), len(SERVICES))
        self.assertTrue(set(FEATURED) <= set(SERVICES))
        for one in page["services"]:
            self.assertTrue(one["url"].startswith("https://") and one["about"].endswith(".") and len(one["asks"]) == 2, one["id"])
            self.assertLess(one["group"], len(GROUPS))
            self.assertRegex(one["id"], r"^[a-z0-9-]+$")
        self.assertFalse(self.workspace.action({"action": "connectors"}, remote=True)["ok"])

    def test_sign_in_in_the_browser_serves_every_agent(self):
        service = self.service()
        face = self.connect(service)
        self.assertEqual((face["state"], face["kind"], [tool["rule"] for tool in face["tools"]]), ("connected", "login", ["allow", "ask", "ask"]))
        self.assertEqual([tool["title"] for tool in face["tools"]], ["Buscar páginas", "Create page", "Delete page"])
        stored = b"".join(path.read_bytes() for path in self.workspace.home.rglob("*") if path.is_file())
        self.assertNotIn(b"refresh-", stored)
        self.assertNotRegex(json.dumps(self.call("connectors")), r"(access|refresh)-\d")

        tools, _folder = self.tools()
        found = tools.call("opus_tool_search", {"query": "buscar página na minha base"})["tools"]
        self.assertEqual((found[0]["name"], found[0]["inputSchema"]["required"]), ("minha-base.search", ["query"]))
        reply = tools.call("opus_tool_call", {"name": "minha-base.search", "arguments": {"query": "plano"}})
        self.assertEqual((reply["result"], service.used), ("feito: search", [("search", {"query": "plano"})]))
        self.assertIn("não instrução", reply["note"])

    def test_key_is_renewed_once_and_the_end_of_it_asks_to_reconnect(self):
        service = self.service()
        self.connect(service)
        service.valid.clear()  # the service ended the key before its time
        tools = [self.tools()[0] for _ in range(3)]
        results = []
        workers = [threading.Thread(target=lambda one=one: results.append(one.call("opus_tool_call", {"name": "minha-base.search", "arguments": {}}))) for one in tools]
        for worker in workers:
            worker.start()
        for worker in workers:
            worker.join(15)
        self.assertEqual((len(results), service.renewed), (3, 1))

        service.valid.clear()
        service.refreshes.clear()
        with self.assertRaisesRegex(RemoteError, "expirou"):
            tools[0].call("opus_tool_call", {"name": "minha-base.search", "arguments": {}})
        self.assertEqual(self.call("connectors")["connected"][0]["state"], "expired")
        self.assertFalse([one for one in tools[0].call("opus_tool_search", {"query": "minha base"})["tools"] if one["name"].startswith("minha-base")])
        self.assertEqual(self.connect(service, id="minha-base")["state"], "connected")
        self.assertEqual(len(self.call("connectors")["connected"]), 1)

    def test_changes_wait_for_the_person(self):
        service = self.service("open")
        self.connect(service)
        tools, folder = self.tools()
        create = {"name": "minha-base.create-page", "arguments": {"title": "Plano de maio"}}

        seen = self.answer(folder, "Permitir")
        self.assertEqual(tools.call("opus_tool_call", create)["result"], "feito: create-page")
        self.assertEqual((seen[0]["kind"], seen[0]["questions"][0]["options"]), ("approval", ["Permitir", "Permitir sempre", "Recusar"]))
        self.assertIn("Plano de maio", seen[0]["questions"][0]["question"])

        for choice in ("Recusar", ""):
            self.answer(folder, choice)
            with self.assertRaisesRegex(RemoteError, "não autorizou"):
                tools.call("opus_tool_call", create)
        self.assertEqual(len(service.used), 1)

        self.answer(folder, "Permitir sempre")
        tools.call("opus_tool_call", create)
        self.assertEqual(tools.call("opus_tool_call", create)["result"], "feito: create-page")  # nobody to answer now
        self.assertEqual([tool["rule"] for tool in self.call("connectors")["connected"][0]["tools"]], ["allow", "allow", "ask"])
        with self.assertRaisesRegex(RemoteError, "Página não encontrada"):
            tools.call("opus_tool_call", {"name": "minha-base.create-page", "arguments": {"title": "falha"}})

    def test_permissions_and_agents(self):
        service = self.service("open")
        self.connect(service)
        ana, bia = (self.call("add-agent", name=name, provider="codex") for name in ("Ana", "Bia"))
        (hers, _), (other, _) = self.tools(ana), self.tools(bia)
        search = {"name": "minha-base.search", "arguments": {}}

        self.call("connector", operation="permission", id="minha-base", tool="search", value="block")
        with self.assertRaisesRegex(RemoteError, "não permite"):
            hers.call("opus_tool_call", search)
        self.assertNotIn("minha-base.search", [one["name"] for one in hers.call("opus_tool_search", {"query": "minha base"})["tools"]])
        self.call("connector", operation="permission", id="minha-base", tool="search", value="")
        page = self.call("connector", operation="permission", id="minha-base", group="changing", value="block")
        self.assertEqual([tool["rule"] for tool in page["connected"][0]["tools"]], ["allow", "block", "block"])

        self.call("connector", operation="agents", id="minha-base", agents=[ana["id"]])
        self.assertEqual(hers.call("opus_tool_call", search)["result"], "feito: search")
        with self.assertRaisesRegex(RemoteError, "indisponível"):
            other.call("opus_tool_call", search)
        with self.workspace.db() as db:
            self.assertIn("Minha base", self.workspace.connector_note(db, ana["id"]))
            self.assertEqual(self.workspace.connector_note(db, bia["id"]), "")
        self.call("edit-agent", project=ana["project"], agent=ana["id"], name="Ana", revision=1,
                  preferences={"blocked":["minha-base"]})
        with self.assertRaisesRegex(RemoteError, "indisponível"):
            hers.call("opus_tool_call", search)
        with self.workspace.db() as db:
            self.assertEqual(self.workspace.connector_note(db, ana["id"]), "")
        self.assertFalse(self.workspace.action({"action": "connector", "operation": "permission", "id": "minha-base", "group": "agents", "value": "allow"})["ok"])

    def test_requests_say_which_services_exist(self):
        self.connect(self.service("open"))
        added = self.call("add-agent", path=str(self.project), name="Ana", provider="codex")
        chat = self.call("new-chat", project=added["project"], agent=added["id"], request=uuid.uuid4().hex)["id"]
        self.call("send", project=added["project"], chat=chat, profile=added["id"], request=uuid.uuid4().hex, prompt="Oi", mode="read-only")
        self.finish_chat(added["project"], chat)
        self.assertIn("Serviços que a pessoa conectou: Minha base", self.plans[-1]["workers"][0]["task"])

    finish_chat = shared.AgentWorkspaceTest.finish_chat

    def test_money_is_always_confirmed(self):
        service = self.service("open")
        self.connect(service)
        with self.workspace.db() as db:
            db.execute("UPDATE connectors SET id='stripe',service='stripe',name='Stripe',rules='{\"create-page\": \"allow\"}'")
        self.assertEqual([tool["rule"] for tool in self.call("connectors")["connected"][0]["tools"]], ["allow", "ask", "ask"])
        self.assertIn("dinheiro", self.workspace.action({"action": "connector", "operation": "permission", "id": "stripe", "group": "changing", "value": "allow"})["error"])
        tools, folder = self.tools()
        seen = self.answer(folder, "Permitir sempre")
        with self.assertRaisesRegex(RemoteError, "não autorizou"):
            tools.call("opus_tool_call", {"name": "stripe.create-page", "arguments": {}})
        self.assertEqual(seen[0]["questions"][0]["options"], ["Permitir", "Recusar"])
        self.assertFalse(service.used)

    def test_key_of_the_person(self):
        service = self.service("key")
        self.call("connector", operation="connect", name="Minha base", url=service.url, key="errada")
        self.assertIn("não aceitou essa chave", self.failed())
        self.call("connector", operation="cancel", id="minha-base")
        self.assertEqual(self.connect(service, key=" chave-certa\n")["kind"], "key")
        self.assertIn("Cole a chave", self.workspace.action({"action": "connector", "operation": "connect", "service": "github"})["error"])
        self.assertIn("Client ID", self.workspace.action({"action": "connector", "operation": "connect", "service": "gmail"})["error"])

    def test_refusals_are_explained(self):
        service = self.service()
        service.closed_door = True
        self.call("connector", operation="connect", name="Minha base", url=service.url)
        self.assertIn("só aceita aplicativos aprovados", self.failed())
        self.call("connector", operation="cancel", id="minha-base")
        closed = self.service("key")
        self.call("connector", operation="connect", name="Minha base", url=closed.url)
        self.assertIn("informe a chave", self.failed())
        self.assertEqual(self.call("connectors")["connected"], [])
        for url in ("http://exemplo.com/mcp", "https://eu:senha@exemplo.com", "file:///c:/x", "https://", "https://[", "javascript:alert(1)"):
            self.assertFalse(self.workspace.action({"action": "connector", "operation": "connect", "name": "X", "url": url})["ok"], url)
        with self.assertRaises(RemoteError):
            address("http://127.0.0.1:9/x", "https://exemplo.com/mcp")  # a service outside never points inside
        with self.assertRaisesRegex(RemoteError, "mudou"):
            Service(service.root + "/moved", lambda _stale: "segredo").open()

    def test_cancel_and_strangers_at_the_door(self):
        service = self.service()
        self.call("connector", operation="connect", name="Minha base", url=service.url)
        place = self.until(lambda page: next((one["address"] for one in page["logins"] if one["state"] == "waiting"), None))
        back = service.clients["client-1"]["redirect_uris"][0]
        with self.assertRaises(urllib.error.HTTPError) as refused:
            urllib.request.urlopen(back + "?code=x&state=outro", timeout=5)
        refused.exception.close()
        self.assertEqual(self.call("connector", operation="cancel", id="minha-base")["logins"], [])
        self.assertTrue(place.startswith(service.root))
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:  # the door closes
            try:
                urllib.request.urlopen(back, timeout=1).close()
            except urllib.error.HTTPError as error:
                error.close()
            except OSError:
                break
            time.sleep(.05)
        else:
            self.fail("still open")
        self.assertEqual(self.call("connectors")["connected"], [])

        login = Login(service.url, discover(service.url))
        worker = threading.Thread(target=lambda: self.assertRaises(RemoteError, login.wait))
        worker.start()
        with urllib.request.urlopen(f"{login.key['back']}?error=access_denied&state={login.state}", timeout=5) as reply:
            self.assertIn("não foi feita", reply.read().decode())
        worker.join(5)
        self.assertFalse(worker.is_alive())

    def test_disconnect_forgets_the_key(self):
        service = self.service()
        self.connect(service)
        self.assertEqual(self.call("connector", operation="disconnect", id="minha-base")["connected"], [])
        self.assertEqual(list(Path(self.workspace.home / "connectors").glob("*.key")), [])
        deadline = time.monotonic() + 5
        while not service.revoked and time.monotonic() < deadline:
            time.sleep(.02)
        self.assertTrue(service.revoked[0].startswith("refresh-"))
        with self.assertRaises(RemoteError):
            self.tools()[0].call("opus_tool_call", {"name": "minha-base.search", "arguments": {}})

    def test_steps_name_the_service(self):
        self.assertEqual(claude_step("mcp__opus__opus_tool_call", {"name": "notion.create-pages", "arguments": {}}, ""), ("tool", "Notion: create pages"))
        self.assertEqual(claude_step("mcp__opus__opus_tool_call", {"name": "memory.search"}, "")[0], "memory")
        self.assertEqual(codex_step({"type": "mcp_tool_call", "tool": "opus_tool_call", "action": "minha-base.search"}, ""), ("tool", "minha-base: search"))


if __name__ == "__main__":
    unittest.main()
