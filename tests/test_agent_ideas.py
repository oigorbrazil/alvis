"""Ideas: the ones the app knows, the ones Opus thinks up on request, and how each becomes work."""
import datetime as dt
import json
import time
import unittest
from unittest import mock
import uuid

import test_opus_agent as shared
import agent_ideas


def written(**changes):
    return {"titulo": "Organize o frete", "descricao": "Um guia curto.", "tema": "trabalho", "icone": "file", "destaque": True,
            "passos": ["Lê as notas."], "tipo": "tarefa", "pedido": "Reúna as regras.", **changes}


class AgentIdeasTest(unittest.TestCase):
    call = shared.AgentWorkspaceTest.call

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)
        self.waiting, self.titles = 0, []
        self.workspace.inbox_notes = lambda: self.waiting  # never the real Second Brain
        self.workspace.note_titles = lambda: self.titles

    def agent(self, name="Escritor", mode="read-only"):
        home = self.call("projects")["workspaces"][0]["id"]
        added = self.call("add-agent", workspace=home, name=name, provider="codex", path="")
        with self.workspace.db() as db:
            db.execute("UPDATE profiles SET default_mode=? WHERE id=?", (mode, added["id"]))
        return added

    def idea(self, operation, **body):
        return self.call("idea", operation=operation, **body)

    def refused(self, operation, **body):
        result = self.workspace.action({"action": "idea", "operation": operation, **body})
        self.assertFalse(result["ok"], result)
        return result["error"]

    def titled(self, page=None):
        return {idea["title"]: idea for idea in (page or self.call("ideas"))["ideas"]}

    def think(self, **body):
        self.assertTrue(self.idea("think", request=uuid.uuid4().hex, **body)["thinking"])
        return self.settled()

    def settled(self):
        deadline = time.monotonic() + 15
        while time.monotonic() < deadline:
            page = self.call("ideas")
            if not page["thinking"]:
                return page
            time.sleep(.05)
        self.fail("Opus did not finish")

    def asked(self):
        return self.plans[-1]["workers"][0]["task"]

    def test_the_app_suggests_only_what_is_missing_and_costs_nothing(self):
        self.assertEqual({idea["id"] for idea in self.call("ideas")["ideas"]}, {"app-voice"})  # nobody to do the rest
        agent = self.agent()
        page = self.titled()
        self.assertIn("Resumo da manhã", page)
        self.assertNotIn("app-inbox", [idea["id"] for idea in page.values()])
        self.waiting = 5
        self.assertIn("Dê um lugar para as 5 notas da caixa de entrada", self.titled())
        self.call("workflow", operation="create", id=uuid.uuid4().hex, model="morning", agent=agent["id"])
        page = self.titled()
        self.assertNotIn("Resumo da manhã", page)
        self.assertEqual(self.plans, [])

    def test_a_conversation_left_for_days_comes_back_unless_it_is_private(self):
        agent = self.agent()
        chats = []
        for prompt in ("ajuste o frete", "não registre: assunto privado"):
            chat = self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
            self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex, prompt=prompt, mode="read-only")
            shared.AgentWorkspaceTest.finish_chat(self, agent["project"], chat)
            chats.append(chat)
        self.assertFalse([one for one in self.call("ideas")["ideas"] if one["kind"] == "chat"])  # they are from today
        with self.workspace.db() as db:
            for days, chat in zip((9, 4), chats):
                db.execute("UPDATE chats SET updated=? WHERE id=?", ((dt.datetime.now(dt.timezone.utc) - dt.timedelta(days=days)).isoformat(), chat))
        found = [one for one in self.call("ideas")["ideas"] if one["kind"] == "chat"]
        self.assertEqual([(one["place"]["chat"], one["place"]["project"], one["place"]["agent"]) for one in found], [(chats[0], agent["project"], agent["id"])])
        self.assertIn("há 9 dias", found[0]["text"])

    def test_opus_thinks_once_per_request_and_the_ideas_lead_the_page(self):
        writer = self.agent(mode="write")
        order = uuid.uuid4().hex
        self.assertTrue(self.idea("think", request=order)["thinking"])
        self.idea("think", request=order)
        self.idea("think", request=uuid.uuid4().hex)  # one at a time
        page = self.settled()
        self.idea("think", request=order)  # asked again after a lost answer
        self.assertEqual((len(self.plans), page["problem"]), (1, ""))
        self.assertTrue(page["updated"])
        worker = self.plans[0]["workers"][0]
        self.assertEqual(worker["access"] if "access" in worker else worker.get("mode", "read-only"), "read-only")
        top = [idea for idea in page["ideas"] if idea["featured"]]
        self.assertEqual([idea["kind"] for idea in top], ["task", "routine", "talk"])
        self.assertEqual((top[0]["agent"], top[0]["mode"]), (writer["id"], "write"))
        self.assertEqual(top[1]["schedule"], "Dias úteis às 08:00")
        # No conversation is created for it.
        self.assertEqual(self.call("tasks")["tasks"], [])
        page = self.think(like=top[0]["id"])
        self.assertIn("Transforme as anotações do frete em um guia: Um guia curto", self.asked())
        self.assertIn("Mais uma no caminho dos orçamentos", self.titled(page))
        self.assertEqual([idea["title"] for idea in page["ideas"] if idea["featured"]], [idea["title"] for idea in top])
        # The same titles do not come twice.
        page = self.think()
        self.assertIn("Não vieram ideias novas", page["problem"])

    def test_an_idea_never_gives_an_agent_more_permission(self):
        self.agent()
        guide = self.titled(self.think())["Transforme as anotações do frete em um guia"]
        self.assertEqual(guide["mode"], "read-only")

    def test_what_is_sent_leaves_private_and_personal_things_out(self):
        agent = self.agent()
        for prompt in ("Revise a senha=abc123segredo do contrato", "não registre: assunto que ninguém pode ver", "Veja <private>a parte escondida</private> do texto"):
            chat = self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
            self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex, prompt=prompt, mode="read-only")
            shared.AgentWorkspaceTest.finish_chat(self, agent["project"], chat)
        self.titles = ["Regras do frete"]
        self.call("about", workspace=self.call("projects")["workspaces"][0]["id"], about="Cuido de uma loja de livros.")
        self.idea("dismiss", id="app-voice")
        self.idea("reason", id="app-voice", reason="unrelated")
        self.think()
        text = self.asked()
        for part in ("Cuido de uma loja de livros.", "Regras do frete", "Escritor", "Chame o Alvis sem tocar no teclado (Não combina comigo)"):
            self.assertIn(part, text)
        self.assertEqual("do contrato" in text, agent_ideas.can_redact())
        for part in ("abc123segredo", "ninguém pode ver", "parte escondida"):
            self.assertNotIn(part, text)

    def test_without_a_way_to_remove_secrets_no_request_goes_along(self):
        agent = self.agent()
        chat = self.call("new-chat", project=agent["project"], agent=agent["id"], request=uuid.uuid4().hex)["id"]
        self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex, prompt="Revise a senha=abc123segredo do contrato", mode="read-only")
        shared.AgentWorkspaceTest.finish_chat(self, agent["project"], chat)
        with mock.patch.object(agent_ideas, "can_redact", return_value=False):
            self.think()
        self.assertNotIn("do contrato", self.asked())

    def test_personal_notes_do_not_enter_the_titles(self):
        import knowledge_library
        entries = [{"id": "50-Pessoal/exame.md", "title": "Exame"}, {"id": "30-Projetos/loja.md", "title": "Loja"}]
        with mock.patch.object(knowledge_library.KnowledgeLibrary, "action", return_value={"ok": True, "value": {"entries": entries}}):
            self.workspace.brain_folder = lambda: "x"
            self.assertEqual(agent_ideas.AgentIdeas.note_titles(self.workspace), ["Loja"])

    def test_dismissed_ideas_stay_away_and_can_come_back(self):
        self.agent()
        self.think()
        for title in ("Transforme as anotações do frete em um guia", "Resumo da manhã"):
            idea = self.titled()[title]
            page = self.idea("dismiss", id=idea["id"])
            self.assertNotIn(title, self.titled(page))
            self.assertIn("lista", self.refused("reason", id=idea["id"], reason="outro"))
            self.assertIn(title, self.titled(self.idea("restore", id=idea["id"])))
        self.assertIn("não está mais disponível", self.refused("dismiss", id="nada"))
        before = self.titled()
        for idea in before.values():
            page = self.idea("dismiss", id=idea["id"])
        self.assertEqual((page["ideas"], page["dismissed"]), ([], len(before)))
        page = self.idea("reset")
        self.assertEqual((set(self.titled(page)), page["dismissed"]), (set(before), 0))

    def test_a_task_starts_with_what_was_reviewed_and_the_idea_leaves(self):
        agent = self.agent()
        idea = self.titled(self.think())["Transforme as anotações do frete em um guia"]
        order = dict(agent=agent["id"], prompt="Reúna só as regras de 2026.", mode="read-only", chat=uuid.uuid4().hex, request=uuid.uuid4().hex)
        place = self.idea("start", id=idea["id"], **order)
        self.assertEqual(place["chat"], order["chat"])
        self.assertIn("Reúna só as regras de 2026.", self.asked())
        self.idea("start", id=idea["id"], **order)  # asked again after a lost answer
        self.assertEqual([task["chat"] for task in self.call("tasks")["tasks"]], [order["chat"]])
        self.assertNotIn(idea["title"], self.titled())

    def test_scoped_round_belongs_to_the_selected_agent(self):
        writer, reviewer = self.agent(), self.agent("Revisor")
        with self.workspace.db() as db:
            for person, text in ((writer, "entrega principal"), (reviewer, "outra especialidade")):
                db.execute("INSERT INTO agent_memories(id,agent_id,text,inclusion,origin,updated) VALUES(?,?,?,'essential','manual','')",
                           (uuid.uuid4().hex, person["id"], text))
        self.assertIn("categoria", self.refused("think", request=uuid.uuid4().hex, scope="agent", focus="missing"))
        for person in (writer, reviewer):
            page = self.think(scope="agent", focus=person["id"])
            self.assertTrue(any(i["by_opus"] and i["scope"] == "agent" and i["agent"] == person["id"] for i in page["ideas"]))
            self.assertEqual("entrega principal" in self.asked(), person == writer)
            self.assertEqual("outra especialidade" in self.asked(), person == reviewer)

    def test_team_ideas_create_an_editable_manual_chain(self):
        writer = self.agent()
        self.assertIn("Faltam agentes", self.refused("think", scope="team", request=uuid.uuid4().hex))
        reviewer = self.agent("Revisor")
        page = self.think(scope="team", focus=reviewer["id"])
        pair = self.titled(page)["Revise o guia em dupla"]
        self.assertEqual((pair["agent"], pair["reviewer"], pair["mode"]), (reviewer["id"], writer["id"], "read-only"))
        identity = uuid.uuid4().hex
        order = dict(id=pair["id"], agent=reviewer["id"], workflow=identity, prompt="Primeiro", review="Segundo")
        self.assertIn("dupla", self.refused("start", reviewer=reviewer["id"], **order))
        self.idea("start", reviewer=writer["id"], **order)
        flow = self.call("workflow", operation="open", id=identity)["workflow"]
        nodes = flow["doc"]["nodes"]
        self.assertFalse(flow["enabled"])
        self.assertEqual(nodes[0]["when"], "manual")
        self.assertEqual([(n["agent"], n["prompt"], n["mode"]) for n in nodes[1:3]],
                         [(reviewer["id"], "Primeiro", "read-only"), (writer["id"], "Segundo", "read-only")])
        self.assertEqual(len(flow["doc"]["edges"]), 3)
        self.assertEqual(len(self.plans), 1)

    def test_a_routine_becomes_a_paused_workflow(self):
        agent = self.agent()
        page = self.titled(self.think())
        routine, morning = page["Receba os pedidos parados toda manhã"], page["Resumo da manhã"]
        for idea in (routine, morning):
            identity = uuid.uuid4().hex
            for _ in range(2):
                self.assertEqual(self.idea("start", id=idea["id"], workflow=identity, agent=agent["id"], prompt="Liste os parados.")["workflow"], identity)
            flow = self.call("workflow", operation="open", id=identity)["workflow"]
            blocks = {node["kind"]: node for node in flow["doc"]["nodes"]}
            self.assertEqual((flow["name"], flow["enabled"], blocks["agent"]["agent"]), (idea["title"], False, agent["id"]))
        self.assertIn("agente", self.refused("start", id=page["Encontre o que ficou para depois"]["id"], agent="nada", prompt="x", mode="read-only",
                                             chat=uuid.uuid4().hex, request=uuid.uuid4().hex).lower())

    def test_the_daily_round_is_off_until_the_person_turns_it_on(self):
        self.agent()
        self.call("ideas")
        self.assertEqual(self.plans, [])
        self.assertTrue(self.idea("auto", enabled=True)["thinking"])
        self.settled()
        self.call("ideas")
        self.assertEqual(len(self.plans), 1)
        with self.workspace.db() as db:
            self.workspace.idea_setting(db, "tried", (dt.datetime.now(dt.timezone.utc) - dt.timedelta(hours=21)).isoformat())
        self.assertTrue(self.call("ideas")["thinking"])
        self.idea("auto", enabled=False)
        self.settled()

    def test_a_round_can_be_stopped(self):
        self.agent()
        self.idea("think", request=uuid.uuid4().hex)
        page = self.idea("stop")
        self.assertEqual((page["thinking"], page["problem"]), (False, ""))

    def test_answers_out_of_the_format_are_left_out(self):
        answer = json.dumps({"ideias": [written(), written(titulo="Sem tipo", tipo="comprar"), written(pedido=""), "texto", written(titulo="x" * 200, tema="app", icone="foguete"),
                                        written(titulo="Rotina", tipo="rotina", quando="sempre", hora=99, altera_arquivos=True)]})
        found = agent_ideas.read_answer("Claro!\n```json\n" + answer + "\n```")
        self.assertEqual([idea["kind"] for idea in found], ["task", "task", "routine"])
        self.assertEqual((len(found[1]["title"]), found[1]["group"], found[1]["icon"]), (agent_ideas.TITLE, "trabalho", "bulb"))
        self.assertEqual((found[2]["when"], found[2]["hour"], found[2]["edits"]), ("weekdays", 8, False))
        for broken in ("", "Não sei.", "{quebrado}", '{"ideias":"nada"}', "[1]"):
            self.assertEqual(agent_ideas.read_answer(broken), [])


if __name__ == "__main__":
    unittest.main()
