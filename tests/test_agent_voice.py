"""Alvis, the main agent: one for every profile, that talks and hands tasks over to the agent the person chooses."""
import json
import time
import unittest
import uuid

import test_opus_agent as shared
from agent_voice import AgentVoice, named_agents, split_need, split_task


class AgentVoiceTest(unittest.TestCase):
    setUp, call, finish_chat = (getattr(shared.AgentWorkspaceTest, name) for name in ("setUp", "call", "finish_chat"))

    def test_rename_legacy_assistant_without_touching_custom_names(self):
        before = self.call("voice")["assistant"]
        with self.workspace.db() as db:
            db.execute("UPDATE profiles SET name='Opus' WHERE id=?", (before["id"],))
            db.execute("UPDATE projects SET name='Opus' WHERE id=?", (before["project_id"],))
        after = self.call("voice")["assistant"]
        self.assertEqual((after["name"], after["id"]), ("Alvis", before["id"]))
        with self.workspace.db() as db:
            self.assertEqual(db.execute("SELECT name FROM projects WHERE id=?", (before["project_id"],)).fetchone()[0], "Alvis")
            db.execute("UPDATE profiles SET name='Aurora' WHERE id=?", (before["id"],))
        self.assertEqual(self.call("voice")["assistant"]["name"], "Aurora")

    def sent(self):
        with self.workspace.jobs.db() as db:
            return dict(db.execute("SELECT t.prompt,s.agent,s.mode FROM tasks t JOIN sessions s ON s.id=t.session_id ORDER BY t.rowid DESC LIMIT 1").fetchone())

    def answer(self, request, text):
        """What the provider would have written."""
        with self.workspace.db() as db:
            task = db.execute("SELECT task_id FROM turns WHERE id=?", (request,)).fetchone()["task_id"]
        with self.workspace.jobs.db() as db:
            db.execute("UPDATE tasks SET result=? WHERE id=?", (text, task))

    def say(self, text, home="", reply=None):
        chat, request = uuid.uuid4().hex, uuid.uuid4().hex
        place = self.call("voice-send", workspace=home, chat=chat, request=request, prompt=text)
        sent = self.sent()
        self.finish_chat(place["project"], chat)
        if reply:
            self.answer(request, reply)
        turn = self.call("chat", workspace=home, project=place["project"], chat=chat)["turns"][-1]
        return place, turn, sent

    def test_opus_is_made_once_for_every_profile_and_stays_out_of_the_agent_lists(self):
        home = self.call("projects")["workspaces"][0]["id"]
        other = self.call("add-workspace", name="Trabalho")["id"]
        agent = self.call("add-agent", workspace=home, name="Revisor", provider="codex", path="")
        mine = self.call("voice", workspace=home, provider="codex")
        self.assertEqual((mine["assistant"]["name"], mine["assistant"]["provider"]), ("Alvis", "codex"))
        self.assertEqual(self.call("voice", workspace=home, provider="claude")["assistant"], mine["assistant"])
        far = self.call("add-agent", workspace=other, name="Redator", provider="claude", path="")
        both = self.call("voice", workspace=other)
        self.assertEqual(both["assistant"]["id"], mine["assistant"]["id"])
        self.assertEqual(self.say("Oi", other)[1]["state"], "succeeded")  # its conversations open from any profile
        self.assertEqual([(row["id"], row["workspace"], row["profile"]) for row in both["agents"]],
                         [(agent["id"], home, both["agents"][0]["profile"]), (far["id"], other, "Trabalho")])
        listed = self.call("projects", workspace=home)
        self.assertEqual([row["id"] for row in listed["bots"]], [agent["id"]])
        self.assertNotIn(mine["assistant"]["project_id"], [row["id"] for row in listed["projects"]])
        self.assertEqual({row["id"] for row in self.call("permissions")["agents"]}, {agent["id"], far["id"]})
        self.assertEqual(self.call("about", workspace=home)["agents"], 1)
        self.assertEqual(self.call("search", query="opus")["agents"], [])
        refused = self.workspace.action({"action": "trash-agent", "project": mine["assistant"]["project_id"], "agent": mine["assistant"]["id"]})
        self.assertIn("aba Seu Alvis", refused["error"])

    def test_the_way_it_talks_goes_with_the_next_request_and_only_to_it(self):
        home = self.call("projects")["workspaces"][0]["id"]
        agent = self.call("add-agent", workspace=home, name="Revisor", provider="codex", path="")
        saved = self.call("voice", workspace=home, fields={"name": "Jarvis", "call": "Capitã", "tone": "formal", "length": "long",
                                                           "instructions": "Torça pelo Bahia.", "provider": "claude", "model": "menor"})["assistant"]
        self.assertEqual((saved["name"], saved["call"], saved["model"]), ("Jarvis", "Capitã", "menor"))
        place, turn, sent = self.say("Oi, tudo bem?", home)
        for text in ("Você é Jarvis", "Chame a pessoa de Capitã", "tom formal", "Torça pelo Bahia", "- Revisor", "TAREFA:"):
            self.assertIn(text, sent["prompt"])
        self.assertNotIn("<opus-checkpoint>", sent["prompt"])
        self.assertEqual((sent["agent"], sent["mode"], turn["model"]), ("claude", "read-only", "menor"))
        self.assertEqual(place["agent"], saved["id"])
        chat, request = uuid.uuid4().hex, uuid.uuid4().hex
        self.call("new-chat", project=agent["project"], agent=agent["id"], request=chat)
        self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=request, prompt="Olá", mode="read-only", model="")
        self.assertNotIn("Jarvis", self.sent()["prompt"])
        self.assertIn("<opus-checkpoint>", self.sent()["prompt"])
        changed = self.call("voice", workspace=home, fields={"provider": "codex"})["assistant"]
        self.assertEqual((changed["provider"], changed["model"], changed["id"]), ("codex", "", saved["id"]))
        place, turn, sent = self.say("E agora?", home)
        self.assertEqual((sent["agent"], place["agent"]), ("codex", saved["id"]))
        self.assertIn("Você é Jarvis", sent["prompt"])
        for wrong in ({"tone": "rude"}, {"provider": "other"}, {"name": ""}, {"instructions": "a" * 2001}):
            self.assertFalse(self.workspace.action({"action": "voice", "workspace": home, "fields": wrong})["ok"], wrong)

    def web(self):
        """What the provider is told about searching the internet."""
        with self.workspace.jobs.db() as db:
            task = db.execute("SELECT id FROM tasks ORDER BY rowid DESC LIMIT 1").fetchone()[0]
        plan = json.loads((self.workspace.jobs.task_folder(task) / "plan.json").read_text(encoding="utf-8"))
        return plan["workers"][0]["opusRuntime"].get("web")

    def test_opus_searches_by_itself_unless_the_person_turned_it_off(self):
        agent = self.call("add-agent", name="Revisor", provider="codex", path="")
        prompt = self.say("Quem ganhou o jogo de ontem?")[2]["prompt"]
        self.assertIn("Você pesquisa na internet", prompt)
        self.assertNotIn("não tem internet", prompt)
        self.assertEqual(self.web(), "live")
        self.call("voice", fields={"web": "off"})
        self.assertIn("desligou a internet", self.say("E o de hoje?")[2]["prompt"])
        self.assertEqual(self.web(), "off")
        chat = uuid.uuid4().hex
        self.call("new-chat", project=agent["project"], agent=agent["id"], request=chat)
        self.call("send", project=agent["project"], chat=chat, profile=agent["id"], request=uuid.uuid4().hex, prompt="Olá", mode="read-only")
        self.assertIsNone(self.web())
        self.finish_chat(agent["project"], chat)

    def test_what_needs_the_computer_asks_for_the_permission(self):
        _, turn, sent = self.say("Clica em salvar :voice-pc:")
        self.assertIn("PRECISA: controle do PC", sent["prompt"])
        self.assertEqual((turn["result"], turn["needs"]), ("Preciso do Controle do PC para clicar nisso.", "pc"))
        self.assertEqual(self.say("Oi")[1]["needs"], "")
        self.assertEqual(split_need("Certo.\n\n**PRECISA:** contr"), ("Certo.", ""))
        self.assertEqual(split_need("O projeto PRECISA: de testes"), ("O projeto PRECISA: de testes", ""))

    def test_a_request_about_itself_is_read_by_the_provider_and_only_known_choices_come_back(self):
        request = uuid.uuid4().hex
        ask = lambda: self.call("voice-tune", request=request, prompt="Fale como o Jarvis e mais devagar", now={"name": "Alvis", "tone": "friendly"})
        self.assertEqual(ask()["state"], "running")
        self.assertIn('"tone": "friendly"', self.sent()["prompt"])
        for _ in range(200):
            answer = ask()
            if answer["state"] != "running":
                break
            time.sleep(.05)
        self.assertEqual(answer["changes"], {"call": "senhor", "tone": "formal", "rate": "-2", "instructions": "Fale como o Jarvis."})
        self.assertEqual(self.call("voice")["chats"], [])  # it is not a conversation
        self.assertEqual(AgentVoice.tune_answer("nada")["changes"], {})
        self.assertEqual(AgentVoice.tune_answer('{"mudancas":{"petCoat":"sky","orbColor":"blue"}}')["changes"], {"petCoat": "sky"})
        self.assertEqual(AgentVoice.tune_answer('{"mudancas":{"petCoat":"blue"}}')["changes"], {})
        self.assertEqual(AgentVoice.tune_answer('{"mudancas":{"name":" ","call":"' + "a" * 99 + '","web":"talvez"},"resposta":5}'), {"changes": {}, "said": ""})
        self.assertFalse(self.workspace.action({"action": "voice-tune", "request": request, "prompt": "Oi"}, remote=True)["ok"])

    def test_a_task_goes_to_the_chosen_agent_with_its_own_permission(self):
        home = self.call("projects")["workspaces"][0]["id"]
        agent = self.call("add-agent", workspace=home, name="Revisor", provider="codex", path=str(self.project))
        self.call("permissions", agent=agent["id"], mode="write")
        _, turn, _ = self.say("Arruma o título do site", home, "Entendi, vou passar isso adiante.\n\nTAREFA: Corrija o título da página inicial.")
        self.assertEqual((turn["result"], turn["task"], turn["handed"]),
                         ("Entendi, vou passar isso adiante.", "Corrija o título da página inicial.", None))
        order = dict(workspace=home, agent=agent["id"], prompt=turn["task"], turn=turn["id"], chat=uuid.uuid4().hex, request=uuid.uuid4().hex)
        sent = self.call("delegate", **order)
        self.assertEqual((sent["name"], sent["mode"], sent["project"]), ("Revisor", "write", agent["project"]))
        self.assertEqual((self.sent()["mode"], self.sent()["agent"]), ("write", "codex"))
        self.assertEqual(self.call("delegate", **order), sent)
        again = self.workspace.action({"action": "delegate", **order, "request": uuid.uuid4().hex, "chat": uuid.uuid4().hex})
        self.assertIn("já foi enviada", again["error"])
        self.finish_chat(agent["project"], order["chat"])
        self.answer(order["request"], "Título corrigido.")
        page = self.call("voice", workspace=home)
        self.assertEqual([(task["name"], task["state"], task["result"]) for task in page["tasks"]], [("Revisor", "succeeded", "Título corrigido.")])
        handed = self.call("chat", project=page["assistant"]["project_id"], chat=page["chats"][0]["id"])["turns"][-1]["handed"]
        self.assertEqual((handed["name"], handed["chat"]), ("Revisor", order["chat"]))
        # The assistant can tell how the task ended.
        self.assertIn("Título corrigido.", self.say("Como ficou?", home)[2]["prompt"])

    def test_a_named_agent_or_profile_is_where_the_task_goes(self):
        home = self.call("projects")["workspaces"][0]["id"]
        other = self.call("add-workspace", name="Trabalho")["id"]
        mine = self.call("add-agent", workspace=home, name="Revisor", provider="codex", path="")["id"]
        theirs = self.call("add-agent", workspace=other, name="Revisor", provider="codex", path="")["id"]
        writer = self.call("add-agent", workspace=other, name="Redator", provider="claude", path="")["id"]
        for said, found in (("Redator", [writer]), ("Revisor (Trabalho)", [theirs]), ("**Revisor**", [mine, theirs]),
                            ("trabalho", [theirs, writer]), ("perfil Trabalho", [theirs, writer]), ("Ninguém", []), ("", [])):
            place, turn, _ = self.say("Confere o texto", home, f"Certo.\n\nPARA: {said}\nTAREFA: Confira o texto.")
            self.assertEqual((turn["result"], turn["task"], set(turn["to"])), ("Certo.", "Confira o texto.", set(found)), said)
        # The agent belongs to another profile and still receives it there.
        chat = uuid.uuid4().hex
        sent = self.call("delegate", workspace=home, agent=writer, prompt="Confira o texto.", turn=turn["id"], chat=chat, request=uuid.uuid4().hex)
        self.assertEqual(sent["workspace"], other)
        self.assertEqual(self.call("chat", project=sent["project"], chat=chat)["turns"][0]["prompt"], "Confira o texto.")
        self.finish_chat(sent["project"], chat)
        self.assertEqual(self.call("chat", project=place["project"], chat=place["chat"])["turns"][-1]["handed"]["workspace"], other)

    def test_opus_reads_what_the_person_wrote_in_every_profile(self):
        home = self.call("projects")["workspaces"][0]["id"]
        other = self.call("add-workspace", name="Trabalho")["id"]
        self.call("about", workspace=home, about="Gosta de mar.")
        self.call("about", workspace=other, about="Cuida do site.")
        prompt = self.say("Oi", home)[2]["prompt"]
        for text in ("Gosta de mar.", "no perfil Trabalho\nCuida do site."):
            self.assertIn(text, prompt)

    def test_the_dashboard_tells_what_is_going_on_in_every_profile(self):
        home = self.call("projects")["workspaces"][0]["id"]
        other = self.call("add-workspace", name="Trabalho")["id"]
        agent = self.call("add-agent", workspace=other, name="Redator", provider="claude", path="")
        self.assertEqual([(p["name"], len(p["agents"])) for p in self.call("dashboard", workspace=home)["profiles"]][1], ("Trabalho", 1))
        chat = uuid.uuid4().hex
        order = dict(agent=agent["id"], prompt="wait pelo sinal", turn="", chat=chat, request=uuid.uuid4().hex)
        self.call("delegate", workspace=home, **order)
        page = self.call("dashboard", workspace=home)
        self.assertEqual([(line["name"], line["profile"], line["by_opus"]) for line in page["running"]], [("Redator", "Trabalho", True)])
        self.assertTrue(page["profiles"][1]["agents"][0]["working"])
        self.assertNotIn("instructions", page["profiles"][1]["agents"][0])
        self.call("stop", project=agent["project"], chat=chat, request=order["request"])
        for _ in range(100):
            if self.call("chat", project=agent["project"], chat=chat)["turns"][-1]["state"] == "stopped":
                break
            time.sleep(.05)
        self.say("Oi", home)
        page = self.call("dashboard", workspace=home)
        self.assertEqual((page["running"], page["waiting"], [line["chat"] for line in page["recent"]]), ([], [], [chat]))
        self.assertEqual((len(page["days"]), page["days"][-1]["claude"], sum(day["codex"] for day in page["days"])), (14, 1, 1))
        self.assertEqual([talk["title"] for talk in page["assistant"]["talks"]], ["Oi"])
        # The next request goes on in it, unless it is old or still answering.
        talk = page["assistant"]["talks"][0]["id"]
        self.assertEqual(page["assistant"]["continues"], talk)
        with self.workspace.db() as db:
            db.execute("UPDATE chats SET updated='2020-01-01T00:00:00+00:00' WHERE id=?", (talk,))
        self.assertEqual(self.call("dashboard", workspace=home)["assistant"]["continues"], "")
        self.call("voice-send", workspace=home, chat=talk, request=uuid.uuid4().hex, prompt="wait pelo sinal")
        self.assertEqual(self.call("dashboard", workspace=home)["assistant"]["continues"], "")

    def test_a_written_request_takes_its_files_and_effort(self):
        home = self.call("projects")["workspaces"][0]["id"]
        note = self.home / "pauta.txt"
        note.write_text("Pauta", encoding="utf-8")
        chat, request = uuid.uuid4().hex, uuid.uuid4().hex
        place = self.call("voice-send", workspace=home, chat=chat, request=request, prompt="Resuma", files=[str(note)], effort="high")
        self.finish_chat(place["project"], chat)
        turn = self.call("chat", workspace=home, project=place["project"], chat=chat)["turns"][-1]
        self.assertEqual(([file["name"] for file in turn["attachments"]], turn["effort"]), (["pauta.txt"], "high"))
        refused = self.workspace.action({"action": "voice-send", "workspace": home, "chat": uuid.uuid4().hex, "request": uuid.uuid4().hex,
                                         "prompt": "Resuma", "files": "pauta.txt"})
        self.assertIn("anexos", refused["error"])

    def test_deleting_a_profile_never_takes_opus_along(self):
        home = self.call("projects")["workspaces"][0]["id"]
        other = self.call("add-workspace", name="Trabalho")["id"]
        moved = self.call("add-agent", workspace=other, name="Vizinho", provider="codex", path="")
        mine = self.call("voice", workspace=home)["assistant"]["id"]
        self.say("Oi", home)
        self.call("trash-workspace", workspace=other, destination=home)
        # Now the one where its folder lives.
        third = self.call("add-workspace", name="Estudos")["id"]
        self.assertEqual([row["id"] for row in self.call("projects", workspace=home)["bots"]], [moved["id"]])
        self.assertEqual(self.call("voice", workspace=home)["assistant"]["id"], mine)
        self.call("purge", id=other)
        self.call("trash-workspace", workspace=home)
        self.assertEqual(self.call("voice", workspace=third)["assistant"]["id"], mine)
        self.call("purge", id=home)
        self.assertEqual(len(self.call("voice", workspace=third)["chats"]), 1)
        with self.workspace.db() as db:
            self.assertEqual([row["agent_id"] for row in db.execute("SELECT agent_id FROM voice_agents")], [mine])

    def test_the_task_line_is_never_read_aloud(self):
        self.assertEqual(split_task("Certo.\n**TAREFA:** Faça isto\ne aquilo."), ("Certo.", "Faça isto\ne aquilo.", ""))
        self.assertEqual(split_task("A TAREFA: continua aqui no meio"), ("A TAREFA: continua aqui no meio", "", ""))
        self.assertEqual(split_task("Sem trabalho nenhum"), ("Sem trabalho nenhum", "", ""))
        self.assertEqual(split_task("Certo.\n\nPARA: Revisor (Casa)\nTAREFA: Leia."), ("Certo.", "Leia.", "Revisor (Casa)"))
        self.assertEqual(named_agents([], "Revisor"), [])


if __name__ == "__main__":
    unittest.main()
