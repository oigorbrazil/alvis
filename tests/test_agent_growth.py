"""Suggested follow-ups are drafts. Only the normal send action can start another turn."""
import json
import unittest
import uuid

import test_opus_agent as shared
from agent_conversation import split_result


class AgentGrowthTest(unittest.TestCase):
    call = shared.AgentWorkspaceTest.call
    finish_chat = shared.AgentWorkspaceTest.finish_chat

    def setUp(self):
        shared.AgentWorkspaceTest.setUp(self)
        added = self.call("add-agent", name="Planejador", provider="codex", path=str(self.project))
        self.key, self.agent = added["project"], added["id"]
        chat = self.call("new-chat", project=self.key, agent=self.agent, request=uuid.uuid4().hex)["id"]
        self.where = dict(project=self.key, agent=self.agent, chat=chat)

    def send(self, text, profile=None):
        self.call("send", project=self.key, chat=self.where["chat"], profile=profile or self.agent,
                  request=uuid.uuid4().hex, prompt=text, mode="read-only")
        self.finish_chat(self.key, self.where["chat"])
        return self.call("chat", project=self.key, chat=self.where["chat"])["turns"][-1]

    def test_suggestions_share_the_answer_but_not_its_visible_text(self):
        turn = self.send("Monte o plano do frete :make-files:")
        self.assertNotIn("suggestions", turn["result"])
        self.assertIn("suggestions", self.plans[-1]["workers"][0]["task"])
        data = self.call("growth", **self.where)
        self.assertEqual(data["turn"], turn["id"])
        self.assertEqual(len(data["suggestions"]), 3)
        self.assertEqual(data["suggestions"][0]["title"], "Simular entregas por região")
        self.assertIn("Sul", data["suggestions"][0]["prompt"])
        self.assertEqual(len(self.plans), 1)
        self.assertFalse(self.call("chat", project=self.key, chat=self.where["chat"])["queue"]["items"])

    def test_local_starters_and_older_answers_need_no_extra_request(self):
        empty = self.call("growth", project=self.key, agent=self.agent)
        self.assertEqual(len(empty["suggestions"]), 3)
        self.assertEqual([group["name"] for group in empty["groups"]], ["Criar", "Aprender", "Organizar"])
        self.assertFalse(self.plans)
        last = self.send("Revise os testes do aplicativo", "claude")
        data = self.call("growth", **self.where)
        self.assertEqual(data["turn"], last["id"])
        self.assertEqual([g["name"] for g in data["groups"]], ["Explorar", "Revisar", "Aplicar"])
        prompts = data["suggestions"] + [i for group in data["groups"] for i in group["items"]]
        self.assertEqual(len({item["id"] for item in prompts}), 9)
        self.assertIn("teste", str(data["suggestions"]).lower())
        self.assertNotEqual(data["suggestions"], empty["suggestions"])
        self.assertEqual(len(self.plans), 1)

    def test_saving_is_agent_scoped_and_idempotent(self):
        self.send("Monte o plano do frete :make-files:")
        item = self.call("growth", **self.where)["suggestions"][0]
        for _ in range(2):
            self.assertEqual(self.call("growth", **self.where, operation="save", id=item["id"])["saved"], [item])
        self.send("Escreva um texto sobre férias")
        self.workspace = shared.AgentWorkspace(self.home / "policy.json", launch=self.launch)
        other = self.call("add-agent", path=str(self.project), name="Outro", provider="claude")
        self.assertFalse(self.call("growth", agent=other["id"], project=self.key)["saved"])
        self.assertEqual(self.call("growth", **self.where)["saved"], [item])
        for bad in [dict(self.where, agent=other["id"]), dict(self.where, operation="save", id="fake")]:
            self.assertFalse(self.workspace.action(dict(action="growth", **bad))["ok"])
        self.assertFalse(self.workspace.action(dict(action="growth", **self.where), remote=True)["ok"])
        self.assertFalse(self.call("growth", **self.where, operation="remove", id=item["id"])["saved"])
        self.assertEqual(len(self.plans), 2)

    def test_private_or_incomplete_answers_do_not_supply_prompts(self):
        self.send("Não registre esta conversa. :make-files: frete sigiloso")
        self.assertNotIn("suggestions", self.plans[-1]["workers"][0]["task"])
        data = self.call("growth", **self.where)
        self.assertFalse(data["turn"])
        self.assertNotIn("frete", str(data).lower())
        self.assertNotIn("sigiloso", str(data))

    def test_growth_refreshes_after_another_answer_and_wont_save_stale_prompts(self):
        waiting = self.send("Monte o plano do frete :make-files:")
        original = self.call("growth", **self.where)["suggestions"][0]
        current = self.send("Escreva uma mensagem")
        changed = self.call("growth", **self.where)
        self.assertNotEqual(changed["turn"], waiting["id"])
        self.assertEqual(changed["turn"], current["id"])
        self.assertNotIn(original, changed["suggestions"])
        self.assertFalse(self.workspace.action(dict(self.where, action="growth", operation="save", id=original["id"]))["ok"])
        self.assertFalse(self.call("growth", **self.where)["saved"])

    def test_invalid_and_duplicate_suggestions_are_ignored(self):
        item = {"title": "Comparar", "prompt": "Compare os prazos de entrega."}
        raw = [42, None, {}, item, item, {"title": "Muito longo", "prompt": "a" * 900},
               {"title": "Sem prompt", "prompt": {}}, {"title": "Vazio", "prompt": " "}]
        text, report = split_result("Feito.\n<opus-checkpoint>" + json.dumps({
            "pending": "Conferir", "suggestions": raw}) + "</opus-checkpoint>")
        self.assertEqual(text, "Feito.")
        self.assertEqual(report, {"pending": "Conferir", "suggestions": [item]})
