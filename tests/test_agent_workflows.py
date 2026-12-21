"""Workflows: the board, its runs through the agents' queues, the approvals and the schedule."""
import datetime as dt
import json
import time
import unittest
import uuid

import test_opus_agent as shared
from agent_automations import LinkedAgents
import agent_workflows

NINE = dt.datetime(2026, 11, 23, 9, 0)  # a Monday


class AgentWorkflowsTest(unittest.TestCase):
    call = shared.AgentWorkspaceTest.call

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)
        home = self.call("projects")["workspaces"][0]["id"]
        self.agent = self.call("add-agent", workspace=home, name="Revisor", provider="codex", path="")["id"]
        self.notes = []
        self.workspace.write_note = lambda title, text: self.notes.append((title, text)) or "00-Inbox/nota.md"

    def flow(self, operation, identity, **body):
        return self.call("workflow", operation=operation, id=identity, **body)

    def refused(self, operation, identity, **body):
        result = self.workspace.action({"action": "workflow", "operation": operation, "id": identity, **body})
        self.assertFalse(result["ok"], result)
        return result["error"]

    def board(self, nodes, edges):
        """A new workflow with these blocks: {id: fields} and (from, to[, branch])."""
        identity = uuid.uuid4().hex
        page = self.flow("create", identity)["workflow"]
        doc = {"nodes": [{"id": key, "x": 0, "y": 0, **fields} for key, fields in nodes.items()],
               "edges": [{"from": edge[0], "to": edge[1], "branch": edge[2] if len(edge) > 2 else ""} for edge in edges]}
        self.flow("save", identity, revision=page["revision"], doc=doc)
        return identity

    def ask(self, prompt="Resuma", **fields):
        return {"kind": "agent", "agent": self.agent, "prompt": prompt, **fields}

    def start(self, identity, **body):
        return self.flow("run", identity, run=uuid.uuid4().hex, **body)["run"]

    def settle(self, identity, *states):
        deadline = time.monotonic() + 10
        while time.monotonic() < deadline:
            run = self.flow("open", identity)["run"]
            if run["state"] in states:
                return run
            time.sleep(.04)
        self.fail(json.dumps(run, ensure_ascii=False, indent=1))

    def asked(self):
        return [plan["workers"][0]["task"].rsplit("\n\nPedido atual\n", 1)[-1].split("\n\nSe houver decisões", 1)[0] for plan in self.plans]

    def test_the_answer_of_a_block_reaches_the_next_one_and_the_output(self):
        identity = self.board({"t": {"kind": "trigger"}, "s": {"kind": "text", "name": "Assunto", "text": "Frete"},
                               "a": self.ask(name="Rascunho"), "b": self.ask("Corrija"), "n": {"kind": "output", "to": "note", "text": "Texto final"},
                               "o": {"kind": "output"}, "x": {"kind": "note", "text": "lembrete"}},
                              [("t", "a"), ("s", "a"), ("a", "b"), ("b", "n"), ("b", "o")])
        self.start(identity)
        run = self.settle(identity, "done")
        self.assertEqual({key: step["state"] for key, step in run["steps"].items()}, dict.fromkeys("tsabno", "done"))
        first, second = self.asked()
        self.assertTrue(first.startswith("Resuma\n\n") and first.endswith("Frete"), first)
        self.assertIn(agent_workflows.DATA, first)
        self.assertTrue(second.endswith("Resposta de teste · ação concluída"), second)
        self.assertEqual(self.notes[0][1], "Resposta de teste · ação concluída")
        self.assertTrue(self.notes[0][0].startswith("Texto final · "))
        # Every request stayed in a conversation of the agent, named after the block, and is not a task of its own.
        place = run["steps"]["a"]["chat"]
        chat = self.call("chat", project=place["project"], chat=place["id"])
        self.assertEqual(chat["turns"][0]["prompt"], first)
        self.assertEqual(self.call("tasks")["tasks"], [])
        activity = self.call("activity")
        self.assertEqual({item["workflow"] for item in activity["activities"]}, {"Novo workflow"})
        self.assertEqual([(n["state"], n["text"]) for n in activity["workflows"]], [("output", "Resposta de teste · ação concluída")])
        # The same conversation answers the next run, unless the block asks for a new one.
        self.start(identity)
        again = self.settle(identity, "done")
        self.assertEqual(again["steps"]["a"]["chat"]["id"], place["id"])
        self.assertEqual(len(self.flow("runs", identity)["runs"]), 2)
        self.assertEqual(self.flow("open", identity, run=run["id"])["run"]["id"], run["id"])
        self.assertEqual(self.flow("result", identity, run=run["id"], node="b")["result"], "Resposta de teste · ação concluída")

    def test_a_condition_opens_one_path_and_a_join_takes_what_arrives(self):
        identity = self.board({"t": {"kind": "trigger"}, "s": {"kind": "text", "text": "Nada mudou hoje."}, "c": {"kind": "condition", "value": "NAO MUDOU"},
                               "l": {"kind": "condition", "test": "lacks", "value": "não mudou"}, "y": {"kind": "output", "text": "sim"},
                               "n": {"kind": "output", "text": "não"}, "j": {"kind": "output"}},
                              [("t", "c"), ("s", "c"), ("c", "y", "yes"), ("c", "l", "no"), ("l", "n", "yes"), ("c", "j", "yes"), ("l", "j", "yes")])
        self.start(identity)
        steps = self.settle(identity, "done")["steps"]
        self.assertEqual((steps["c"]["branch"], steps["l"]["branch"]), ("no", "yes"))
        self.assertEqual((steps["y"]["state"], steps["n"]["state"], steps["j"]["state"]), ("skipped", "done", "done"))
        self.assertEqual(steps["j"]["result"], "Nada mudou hoje.")
        self.assertEqual([agent_workflows.answer_of(text) for text in ("**Sim.** Porque", "Não", "yes", "Talvez sim", "")], ["yes", "no", "yes", None, None])

    def test_an_agent_may_decide_and_must_say_yes_or_no(self):
        identity = self.board({"t": {"kind": "trigger"}, "a": self.ask(), "c": {"kind": "condition", "test": "ask", "agent": self.agent, "value": "É urgente?"},
                               "o": {"kind": "output"}}, [("t", "a"), ("a", "c"), ("c", "o", "yes")])
        self.start(identity)
        run = self.settle(identity, "failed")
        self.assertIn("Sim ou Não", run["detail"])
        self.assertEqual(run["steps"]["o"]["state"], "skipped")
        self.assertIn("Pergunta: É urgente?", self.asked()[1])
        page = self.flow("open", identity)["workflow"]
        page["doc"]["nodes"][2]["value"] = "É urgente? :answer-yes:"
        self.flow("save", identity, revision=page["revision"], doc=page["doc"])
        self.start(identity, start="c")
        run = self.settle(identity, "done")
        self.assertEqual((run["steps"]["a"]["reused"], run["steps"]["c"]["branch"], run["steps"]["o"]["result"]),
                         (True, "yes", "Resposta de teste · ação concluída"))
        self.assertEqual(len(self.plans), 3)  # the first block was not asked again

    def test_an_approval_waits_for_the_person(self):
        identity = self.board({"t": {"kind": "trigger"}, "s": {"kind": "text", "text": "Rascunho"}, "p": {"kind": "approval", "text": "Pode seguir?"},
                               "o": {"kind": "output"}}, [("t", "p"), ("s", "p"), ("p", "o")])
        run = self.start(identity)
        self.assertEqual((run["state"], run["steps"]["p"]["result"], run["steps"]["o"]["state"]), ("approval", "Rascunho", "waiting"))
        self.assertFalse(self.workspace.has_pending())  # nothing to do until somebody answers
        self.assertEqual([n["text"] for n in self.call("activity")["workflows"]], ["Pode seguir?"])
        self.assertIn("já está em execução", self.refused("run", identity, run=uuid.uuid4().hex))
        for _ in range(2):  # a lost answer may be repeated
            page = self.flow("answer", identity, run=run["id"], node="p", approved=True)
        self.assertEqual((page["run"]["state"], page["run"]["steps"]["o"]["result"]), ("done", "Rascunho"))
        self.assertIn("já foi respondida", self.refused("answer", identity, run=run["id"], node="p", approved=False))
        run = self.start(identity)
        run = self.flow("answer", identity, run=run["id"], node="p", approved=False)["run"]
        self.assertEqual((run["state"], run["steps"]["o"]["state"]), ("rejected", "skipped"))

    def test_stop_and_run_one_block(self):
        identity = self.board({"t": {"kind": "trigger"}, "a": self.ask("wait por mim"), "b": self.ask("Depois"), "o": {"kind": "output"}},
                              [("t", "a"), ("a", "b"), ("b", "o")])
        self.assertIn("Execute antes o bloco", self.refused("run", identity, run=uuid.uuid4().hex, start="b", only=True))
        self.start(identity)
        self.assertTrue(self.workspace.has_pending())
        run = self.flow("stop", identity)["run"]
        self.assertEqual((run["state"], run["steps"]["a"]["state"], run["steps"]["b"]["state"]), ("stopped", "stopped", "skipped"))
        page = self.flow("open", identity)["workflow"]
        page["doc"]["nodes"][1]["prompt"] = "Agora vai"
        self.flow("save", identity, revision=page["revision"], doc=page["doc"])
        self.start(identity, start="a", only=True)
        run = self.settle(identity, "done")
        self.assertEqual(set(run["steps"]), {"t", "a"})
        self.start(identity, start="b", only=True)
        run = self.settle(identity, "done")
        self.assertEqual((set(run["steps"]), run["steps"]["a"]["reused"]), ({"a", "b"}, True))
        self.assertEqual(len(self.plans), 3)

    def test_the_board_refuses_what_it_cannot_run(self):
        identity = self.board({"t": {"kind": "trigger"}, "a": self.ask(), "b": self.ask(""), "o": {"kind": "output"}}, [("t", "a"), ("a", "b")])
        page = self.flow("open", identity)["workflow"]
        self.assertEqual(page["missing"], {"b": "Escreva o que o agente deve fazer.", "o": "Ligue este bloco a um anterior."})
        self.assertIn("Escreva o que o agente", self.refused("run", identity, run=uuid.uuid4().hex))
        doc, revision = page["doc"], page["revision"]

        def wrong(**change):
            return self.refused("save", identity, revision=revision, doc={**doc, **change})
        edge = {"branch": ""}
        self.assertIn("círculo", wrong(edges=doc["edges"] + [{"from": "b", "to": "a", **edge}]))
        self.assertIn("não se ligam", wrong(edges=[{"from": "a", "to": "t", **edge}]))
        self.assertIn("não se ligam", wrong(edges=[{"from": "o", "to": "a", **edge}]))
        self.assertIn("gatilho só", wrong(nodes=doc["nodes"] + [{"id": "t2", "kind": "trigger"}]))
        self.assertIn("inválido", wrong(nodes=[{"id": "../x", "kind": "text"}], edges=[]))
        self.assertIn("inválido", wrong(nodes=[{"id": "x", "kind": "shell"}], edges=[]))
        self.assertIn("tamanho", wrong(nodes=[{"id": "x", "kind": "text", "text": "a" * 20001}], edges=[]))
        # A change made on top of an older board is not lost in silence; the same one repeated is fine.
        doc["nodes"][2]["prompt"] = "Corrija"
        self.flow("save", identity, revision=revision, doc=doc)
        self.flow("save", identity, revision=revision, doc=doc)
        self.assertIn("mudou em outro lugar", self.refused("save", identity, revision=revision, doc={"nodes": [], "edges": []}))
        self.call("trash-agent", agent=self.agent)
        self.assertEqual(self.flow("open", identity)["workflow"]["missing"]["a"], "Este agente não está mais disponível.")

    def test_copies_removal_and_the_starting_models(self):
        for model in agent_workflows.MODELS:
            identity = uuid.uuid4().hex
            page = self.flow("create", identity, model=model, agent=self.agent)["workflow"]
            unready = {"blank": {}, "draft": {"b1": "Escreva o texto."}}.get(model, {})
            self.assertEqual(page["missing"], unready, model)
        listed = {flow["id"]: flow["agents"] for flow in self.call("workflows")["workflows"]}
        self.assertIn([self.agent], listed.values())
        self.flow("rename", identity, name="Meu rascunho")
        copy = uuid.uuid4().hex
        self.assertEqual(self.flow("duplicate", copy, source=identity)["workflow"]["name"], "Meu rascunho (cópia)")
        count = len(self.call("workflows")["workflows"])
        self.flow("remove", copy)
        self.assertEqual(len(self.call("workflows")["workflows"]), count - 1)
        self.assertIn("não está mais", self.refused("open", copy))
        self.flow("restore", copy)
        self.flow("remove", copy)
        with self.workspace.db() as db:
            db.execute("UPDATE workflows SET removed='2020-01-01' WHERE id=?", (copy,))
        self.call("workflows")
        self.assertIn("não está mais", self.refused("restore", copy))
        remote = self.workspace.action({"action": "workflows"}, remote=True)
        self.assertFalse(remote["ok"])

    def test_the_scheduler_starts_it_on_time_and_says_when_it_missed(self):
        linked = LinkedAgents(self.home, workspace=self.workspace)
        identity = self.board({"t": {"kind": "trigger", "when": "daily", "hour": 9}, "a": self.ask(), "o": {"kind": "output"}}, [("t", "a"), ("a", "o")])
        self.assertEqual(self.flow("open", identity)["workflow"]["schedule"], "Todo dia às 09:00")
        self.assertEqual(linked.scheduled_workflows(), 0)
        self.assertTrue(self.flow("enable", identity, enabled=True)["workflow"]["next_run"].endswith("T09:00"))
        self.assertEqual(linked.scheduled_workflows(), 1)

        def due(when):
            with self.workspace.db() as db:
                db.execute("UPDATE workflows SET next_run=? WHERE id=?", (when.isoformat(timespec="minutes"), identity))
        due(NINE)
        linked.advance_workflows(NINE - dt.timedelta(minutes=1))
        self.assertIsNone(self.flow("open", identity)["run"])
        linked.advance_workflows(NINE)
        linked.advance_workflows(NINE)
        deadline = time.monotonic() + 10
        while self.workspace.has_pending() and time.monotonic() < deadline:
            linked.advance_workflows(NINE)  # nobody has the app open
            time.sleep(.04)
        page = self.flow("open", identity)
        self.assertEqual((page["run"]["state"], page["run"]["origin"]), ("done", "schedule"))
        self.assertEqual(page["workflow"]["next_run"], "2026-11-24T09:00")
        self.assertEqual(len(self.flow("runs", identity)["runs"]), 1)
        linked.advance_workflows(NINE + dt.timedelta(days=1, hours=3))
        run = self.flow("runs", identity)["runs"][0]
        self.assertEqual((run["state"], run["detail"]), ("missed", "O agendador estava desligado em 24/11 às 09:00."))
        self.assertIn("missed", [n["state"] for n in self.call("activity")["workflows"]])
        # Without a time there is nothing to keep on.
        page = self.flow("open", identity)["workflow"]
        page["doc"]["nodes"][0]["when"] = "manual"
        self.assertFalse(self.flow("save", identity, revision=page["revision"], doc=page["doc"])["workflow"]["enabled"])
        self.assertIn("Escolha um horário", self.refused("enable", identity, enabled=True))


if __name__ == "__main__":
    unittest.main()
