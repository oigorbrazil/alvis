"""Spaces: a website made by the AI that was chosen, open only on this computer, and never losing what the person typed."""
import http.client
import json
import os
from pathlib import Path
import sys
import time
import unittest
from unittest import mock
import uuid

import test_opus_agent as shared
import agent_spaces
import space_sites
import space_sources

PAGE = "<!doctype html><title>x</title><script src='/espaco.js'></script>"


class AgentSpacesTest(unittest.TestCase):
    call = shared.AgentWorkspaceTest.call

    def setUp(self):
        patch = mock.patch.dict(os.environ, {"OPUS_SPACE_PREVIEW": "0"})
        patch.start()
        self.addCleanup(patch.stop)
        shared.AgentWorkspaceTest.setUp(self)
        self.sites = self.workspace.sites
        self.addCleanup(self.sites.close)

    def space(self, operation, identity, **body):
        return self.call("space", operation=operation, id=identity, **body)

    def refused(self, operation, identity, **body):
        result = self.workspace.action({"action": "space", "operation": operation, "id": identity, **body})
        self.assertFalse(result["ok"], result)
        return result["error"]

    def settled(self, identity):
        deadline = time.monotonic() + 15
        while time.monotonic() < deadline:
            page = self.space("open", identity)
            if not page["space"]["state"]:
                return page["space"]
            time.sleep(.05)
        self.fail("The AI did not finish")

    def until(self, identity, state):
        deadline = time.monotonic() + 15
        while time.monotonic() < deadline:
            page = self.space("open", identity)["space"]
            if page["state"] == state:
                return page
            time.sleep(.05)
        self.fail(f"It never got to {state}: {page}")

    def text(self, files, about="Quero criar um espaço sobre plantas"):
        return about + "\nanswer with:" + json.dumps(files, ensure_ascii=False)

    def made(self, files=None, **body):
        identity = uuid.uuid4().hex
        files = files or {"index.html": PAGE, "dados.json": {"plantas": ["Jiboia"]}, "espaco.json": {"nome": "Minhas plantas", "icone": "star", "descricao": "Regas em dia."}}
        self.space("create", identity, request=uuid.uuid4().hex, text=self.text(files), **body)
        return identity, self.settled(identity)

    def ask(self, identity, files, **body):
        self.space("ask", identity, request=uuid.uuid4().hex, text=self.text(files, "Mude"), **body)
        return self.settled(identity)

    def web(self, address, method="GET", path="/", body=None, **headers):
        host = address.removeprefix("http://").rstrip("/")
        link = http.client.HTTPConnection("127.0.0.1", int(host.rsplit(":", 1)[1]), timeout=5)
        try:
            link.request(method, path, body, {"Host": host, **{key.replace("_", "-"): value for key, value in headers.items()}})
            answer = link.getresponse()
            return answer.status, answer.read().decode("utf-8"), answer.headers
        finally:
            link.close()

    def save(self, address, data, **headers):
        revision = json.loads(self.web(address, path="/_espaco")[1])["revisao"]
        return self.web(address, "PUT", "/dados.json", json.dumps(data), **{
            "Origin": address.rstrip("/"), "Content_Type": "application/json", "X_Espaco": revision, **headers})[0]

    def worker(self, place=-1):
        return self.plans[place]["workers"][0]

    def test_the_chosen_ai_makes_a_site_of_its_own(self):
        identity, space = self.made(ai={"provider": "claude", "model": "claude-opus-5-5", "effort": "high"})
        worker = self.worker()
        self.assertEqual([worker.get(key) for key in ("provider", "model", "effort", "mode")], ["claude", "claude-opus-5-5", "high", "write"])
        self.assertEqual(Path(worker["cwd"]).parent, self.sites.folder(identity).resolve())  # it can only write in a copy of this space
        self.assertEqual([space[key] for key in ("name", "icon", "about", "problem", "made", "undo")], ["Minhas plantas", "star", "Regas em dia.", "", True, False])
        self.assertRegex(space["address"], r"^http://plantas\.localhost:\d+/$")
        self.assertEqual(self.web(space["address"])[:2], (200, PAGE))
        self.assertEqual(json.loads(self.web(space["address"], path="/dados.json")[1]), {"plantas": ["Jiboia"]})
        self.assertEqual([one.name for one in self.sites.folder(identity).iterdir()], ["site"])  # no draft is left behind
        # The next one starts with the same choice, and each request may take another.
        self.assertEqual(self.call("spaces")["ai"], {"provider": "claude", "model": "claude-opus-5-5", "effort": "high"})
        self.ask(identity, {"a.css": "x"}, ai={"provider": "codex", "model": "gpt-6.2-sol", "effort": ""})
        self.assertEqual([self.worker().get(key) for key in ("provider", "model", "effort")], ["codex", "gpt-6.2-sol", None])
        for wrong in ({"provider": "outro"}, {"provider": "claude", "model": "--x"}, {"provider": "claude", "effort": "todo"}, "claude"):
            self.refused("ask", identity, request=uuid.uuid4().hex, text="Mude", ai=wrong)

    def test_the_menu_has_the_models_of_each_ai(self):
        ais = {one["provider"]: one["models"] for one in self.call("spaces")["ais"]}
        self.assertEqual([one["name"] for one in ais["claude"] if one["main"]], ["Opus 5.5", "Sonnet 5.5", "Fable 5.2", "Haiku 5.5"])
        self.assertEqual([agent_spaces.model_name(one) for one in ("gpt-6.2-sol", "claude-opus-5", "outro-1")], ["GPT-6.2 Sol", "Opus 5", "outro-1"])
        for name, _icon, _about, text in agent_spaces.MODELS.values():
            self.assertTrue(agent_spaces.OPENING.sub("", "Quero criar um espaço sobre " + text) in text, name)

    def test_only_the_site_itself_reaches_its_data(self):
        _, space = self.made()
        address = space["address"]
        port = address.rstrip("/").rsplit(":", 1)[1]
        self.assertEqual(self.save(address, {"plantas": ["Jiboia", "Hera"]}), 204)
        self.assertEqual(json.loads(self.web(address, path="/dados.json")[1]), {"plantas": ["Jiboia", "Hera"]})
        self.assertEqual(self.save(address, {}, Origin="http://exemplo.com"), 403)
        self.assertEqual(self.save(address, {}, Origin=f"http://outro.localhost:{port}"), 403)
        self.assertEqual(self.save(address, {}, Content_Type="text/plain"), 415)
        self.assertEqual(self.save(address, {}, X_Espaco="99"), 409)
        self.assertEqual(self.web(address, "PUT", "/index.html", "{}", Origin=address.rstrip("/"), Content_Type="application/json", X_Espaco="1")[0], 403)
        for host in (f"127.0.0.1:{port}", f"localhost:{port}", f"exemplo.com:{port}", f"outro.localhost:{port}", f"a.plantas.localhost:{port}"):
            self.assertEqual(self.web(address, Host=host)[0], 404, host)
        for path in ("/../../../policy.json", "/%2e%2e/%2e%2e/workspace.sqlite3", "/..%5c..%5cworkspace.sqlite3", "/C:/Windows/win.ini", "/nada.css", "/.git/config.json"):
            self.assertEqual(self.web(address, path=path)[0], 404, path)
        policy = self.web(address)[2]["Content-Security-Policy"]
        self.assertIn("default-src 'self'", policy)
        self.assertNotIn("http", policy)

    def test_what_the_person_types_meanwhile_stays(self):
        identity, space = self.made()
        self.space("ask", identity, request=uuid.uuid4().hex, text=self.text({"index.html": PAGE + "novo", "dados.json": {"plantas": []}, "wait": 1.2}, "Mude"))
        self.assertEqual(self.space("open", identity)["space"]["state"], "working")
        self.assertIn("ainda está trabalhando", self.refused("ask", identity, request=uuid.uuid4().hex, text="Outra"))
        self.assertEqual(self.save(space["address"], {"plantas": ["Jiboia", "Hera"]}), 204)  # it stays in use
        space = self.settled(identity)
        self.assertEqual(self.web(space["address"])[1], PAGE + "novo")
        self.assertEqual(json.loads(self.web(space["address"], path="/dados.json")[1]), {"plantas": ["Jiboia", "Hera"]})
        self.assertIn("Mantive o que você digitou", space["answer"])

    def test_the_last_change_is_undone_without_losing_lines(self):
        identity, _ = self.made()
        space = self.ask(identity, {"index.html": PAGE + "novo", "dados.json": {"plantas": [], "v": 2}, "espaco.json": {"nome": "Jardim"}, "say": "**Mudei** o título."})
        self.assertEqual([space[key] for key in ("name", "undo", "answer")], ["Jardim", True, "Mudei o título."])
        space = self.space("undo", identity)["space"]
        self.assertEqual([space[key] for key in ("name", "undo", "answer")], ["Minhas plantas", False, ""])
        self.assertEqual((self.web(space["address"])[1], json.loads(self.web(space["address"], path="/dados.json")[1])), (PAGE, {"plantas": ["Jiboia"]}))
        # With something typed after the change, those lines are the ones that stay.
        self.ask(identity, {"index.html": PAGE + "outro"})
        self.assertEqual(self.save(space["address"], {"plantas": ["Hera"]}), 204)
        self.space("undo", identity)
        self.assertEqual((self.web(space["address"])[1], json.loads(self.web(space["address"], path="/dados.json")[1])), (PAGE, {"plantas": ["Hera"]}))
        self.assertEqual(self.ask(identity, {"say": "Nada a fazer."})["undo"], False)

    def test_a_bad_answer_never_reaches_the_site(self):
        identity, space = self.made({"leia.txt": "oi"})
        self.assertEqual((space["made"], space["address"]), (False, ""))
        self.assertIn("sem criar a página", space["problem"])
        self.assertEqual(self.ask(identity, {"index.html": PAGE})["problem"], "")
        for files, reason in (({"index.html": ""}, "sem criar a página"), ({"dados.json": "{"}, "formato que não abre")):
            space = self.ask(identity, files)
            self.assertIn(reason, space["problem"])
            self.assertIn("continua como estava", space["problem"])
            self.assertEqual(self.web(space["address"])[1], PAGE)
        with mock.patch.object(space_sites, "SIZE", 10):
            self.assertIn("grande demais", self.ask(identity, {"index.html": PAGE + "!"})["problem"])

    def test_stopping_removing_and_bringing_back(self):
        identity = uuid.uuid4().hex
        self.space("create", identity, request=uuid.uuid4().hex, text=self.text({"index.html": PAGE, "wait": 20}))
        self.until(identity, "making")
        self.assertIn("Você parou", self.space("stop", identity)["space"]["problem"])
        identity, space = self.made()
        self.assertRegex(space["address"], r"//plantas-2\.")  # two about the same thing
        self.assertNotIn(identity, [one["id"] for one in self.space("remove", identity)["spaces"]])
        self.assertEqual(self.web(space["address"])[0], 404)
        self.space("restore", identity)
        self.assertEqual(self.web(space["address"])[0], 200)
        self.space("remove", identity)
        with self.workspace.db() as db:
            db.execute("UPDATE space_sites SET removed='2026-01-01T00:00:00+00:00' WHERE id=?", (identity,))
        self.call("spaces")
        self.assertFalse(self.sites.folder(identity).exists())

    def test_the_name_and_the_request_are_checked(self):
        identity, _ = self.made()
        space = self.space("rename", identity, name="Horta", icon="check", tone=3, about="")["space"]
        self.assertEqual([space[key] for key in ("name", "icon", "tone", "about")], ["Horta", "check", 3, ""])
        self.assertIn("sobre o que", self.refused("create", uuid.uuid4().hex, request="r", text="Quero criar um espaço sobre "))
        self.assertIn("Ação", self.refused("outra", identity))
        self.refused("open", uuid.uuid4().hex)
        self.assertFalse(self.workspace.action({"action": "spaces"}, remote=True)["ok"])

    def test_a_second_window_finds_the_same_address(self):
        _, space = self.made()
        other = space_sites.SpaceSites(self.sites.home, self.workspace.site_of)
        self.addCleanup(other.close)
        self.assertEqual(other.address("plantas"), space["address"])
        self.assertIsNone(other.server)
        self.assertTrue(self.workspace.has_pending() or not self.sites.in_use())
        self.web(space["address"])
        self.assertTrue(self.workspace.has_pending())  # the service waits for a page that is open

    def test_an_open_request_gets_one_question_first(self):
        identity, ask = uuid.uuid4().hex, {"nome": "Economia do Brasil", "pergunta": "Qual foco?", "opcoes": ["Painel", "Notícias", "Meu bolso"]}
        text = "Quero criar um espaço sobre economia\nask with:" + json.dumps(ask, ensure_ascii=False)
        self.assertEqual(self.space("create", identity, request="r1", text=text, ai={"provider": "claude", "model": "claude-opus-5-5", "effort": "max"})["space"]["state"], "asking")
        space = self.until(identity, "question")
        worker = self.worker()
        self.assertEqual([worker.get(key) for key in ("mode", "effort", "model")], ["read-only", "low", "claude-opus-5-5"])
        self.assertNotIn("Sobre a pessoa", worker["task"])
        self.assertEqual((space["name"], space["question"]), ("Economia do Brasil", {"text": "Qual foco?", "options": ["Painel", "Notícias", "Meu bolso"]}))
        self.space("answer", identity, request="r2", text="Painel")
        self.space("answer", identity, request="r2", text="Painel")  # a repeated click starts nothing else
        self.assertIn("Você perguntou: Qual foco?\nA pessoa respondeu: Painel", self.worker()["task"])
        self.assertEqual([self.worker().get(key) for key in ("mode", "effort")], ["write", "max"])
        self.space("stop", identity)
        turns = [(one["kind"], one["text"]) for one in self.space("open", identity)["space"]["turns"]]
        self.assertEqual([kind for kind, _text in turns], ["asked", "question", "answered", "starting", "stopped"])
        self.assertIn("Economia do Brasil", turns[3][1])
        self.assertEqual(len(self.plans), 2)
        # Asking again keeps what was answered.
        self.space("again", identity, request="r3")
        self.assertIn("A pessoa respondeu: Painel", self.worker()["task"])
        self.space("stop", identity)
        # A ready one and a long request already say it all.
        for said in ("Quero criar um espaço sobre " + agent_spaces.MODELS["gastos"][3], "Quero criar um espaço sobre " + "plantas e regas " * 12):
            other = uuid.uuid4().hex
            self.assertEqual(self.space("create", other, request=uuid.uuid4().hex, text=said)["space"]["state"], "making")
            self.space("stop", other)

    def live(self, **files):
        return {"index.html": PAGE, "fontes.json": {"atualizar": "dia", "fontes": {"ipca": "https://dados.exemplo.com.br/ipca?ate={hoje:dd/mm/aaaa}"}}, **files}

    def test_the_site_shows_data_that_the_service_fetched(self):
        asked = []

        def fetch(url):
            asked.append(url)
            return [{"valor": str(len(asked))}]

        with mock.patch.object(space_sources, "fetch", fetch):
            identity, space = self.made(self.live(say="Mostra a inflação.\n\n**Próximo passo:** Quer o dólar também?"))
            self.assertRegex(asked[0], r"^https://dados\.exemplo\.com\.br/ipca\?ate=\d\d/\d\d/\d{4}$")
            self.assertEqual((space["answer"], space["follow"]), ("Mostra a inflação.", "Quer o dólar também?"))
            self.assertEqual([(one["name"], one["site"], one["problem"]) for one in space["internet"]["sources"]], [("ipca", "dados.exemplo.com.br", "")])
            self.assertEqual(len(asked), 1)  # what was tried is what the site shows
            address = space["address"]
            seen = json.loads(self.web(address, path="/_internet")[1])
            self.assertEqual((seen["fontes"]["ipca"]["dados"], seen["fontes"]["ipca"]["erro"]), ([{"valor": "1"}], ""))
            self.assertNotIn("endereco", seen["fontes"]["ipca"])
            # The button of the page. It cannot say what to fetch, and another page cannot press it.
            def press(**headers):
                return self.web(address, "POST", "/_atualizar", "{}", **{"Origin": address.rstrip("/"), "X_Espaco": str(space["revision"]), **headers})[0]
            self.assertEqual((press(Origin="http://exemplo.com"), press(X_Espaco="99")), (403, 409))
            self.assertEqual((press(), len(asked)), (204, 1))  # seconds after the last one there is nothing new
            kept = self.sites.internet(identity)
            self.sites.keep(identity, {**kept, "tentado": "2026-01-01T00:00:00+00:00", "atualizado": "2026-01-01T00:00:00+00:00"})
            mark = json.loads(self.web(address, path="/_espaco")[1])["internet"]
            self.assertEqual(press(), 204)
            self.assertEqual(json.loads(self.web(address, path="/_internet")[1])["fontes"]["ipca"]["dados"], [{"valor": "2"}])
            self.assertNotEqual(json.loads(self.web(address, path="/_espaco")[1])["internet"], mark)
            # A day later it happens by itself.
            self.sites.keep(identity, {**kept, "tentado": "2026-01-01T00:00:00+00:00", "atualizado": "2026-01-01T00:00:00+00:00"})
            self.sites.looked.clear()
            self.workspace.tend_spaces()
            deadline = time.monotonic() + 5
            while time.monotonic() < deadline and len(asked) < 3:
                time.sleep(.02)
            self.assertEqual(len(asked), 3)
        self.assertIn("fontes.json", self.worker()["task"])

    def test_a_source_that_fails_goes_back_to_the_ai_once(self):
        def fetch(url):
            if "ruim" in url:
                raise space_sources.Unreachable("o site respondeu com o erro 404.")
            return {"valor": 4.5}

        both = {"fontes": {"bom": "https://bom.com.br/a", "ruim": "https://ruim.com.br/a"}}
        with mock.patch.object(space_sources, "fetch", fetch):
            _, space = self.made({"index.html": PAGE, "fontes.json": both, "conserto.json": {"fontes.json": {"fontes": {"bom": "https://bom.com.br/a"}}}, "say": "Um painel."})
            task = self.worker()["task"]
            self.assertIn("- ruim: o site respondeu com o erro 404.", task)
            self.assertIn('- bom: {"valor": 4.5}', task)
            self.assertEqual((space["answer"], space["problem"], [one["name"] for one in space["internet"]["sources"]]), ("Um painel.", "", ["bom"]))
            # Still failing: the site opens and says what is missing.
            before = len(self.plans)
            _, space = self.made({"index.html": PAGE, "fontes.json": both, "conserto.json": {}})
            self.assertEqual(len(self.plans) - before, 2 + (self.plans[before]["workers"][0]["mode"] == "read-only"))
            self.assertEqual((space["made"], space["turns"][-1]["kind"]), (True, "note"))
            self.assertIn("ruim", space["turns"][-1]["text"])
            # What it meant as an address never gets to be one.
            _, space = self.made({"index.html": PAGE, "fontes.json": {"fontes": {"casa": "http://192.168.0.1/"}}, "conserto.json": {}})
            self.assertEqual((space["made"], space["internet"]), (True, None))

    def test_only_public_addresses_are_fetched(self):
        for wrong in ("http://exemplo.com.br/a", "https://localhost/a", "https://127.0.0.1/a", "https://[::1]/a", "https://192.168.0.1/a", "https://servidor/a",
                      "https://eu:senha@exemplo.com.br/a", "https://exemplo.com.br:8443/a", "https://nas.local/a", "https://exemplo.com.br/a?api_key=1",
                      "file:///C:/Windows/win.ini", "https://exemplo.com.br/a b"):
            with self.assertRaises(ValueError, msg=wrong):
                space_sources.declared(json.dumps({"fontes": {"a": wrong}}))
        for place in ("127.0.0.1", "10.0.0.5", "169.254.169.254", "::1", "fd00::1"):
            family = space_sources.socket.AF_INET6 if ":" in place else space_sources.socket.AF_INET
            with mock.patch.object(space_sources.socket, "getaddrinfo", return_value=[(family, 1, 6, "", (place, 443))]), \
                    mock.patch.object(space_sources.socket, "socket", side_effect=AssertionError("It tried to connect")):
                with self.assertRaisesRegex(ValueError, "não é público"):
                    space_sources.fetch("https://exemplo.com.br/a")
        today = space_sources.dt.date(2026, 12, 14)
        self.assertEqual([space_sources.dated(one, today) for one in ("{hoje}", "{hoje-14}", "{hoje-365:dd/mm/aaaa}", "{hoje:mm-dd-aaaa}", "{hoje:aaaamm}", "{outro}")],
                         ["2026-12-14", "2026-11-30", "14/12/2025", "12-14-2026", "202612", "{outro}"])
        self.assertEqual(space_sources.understood("Índice;1".encode("cp1252"), "text/csv", None), "Índice;1")
        self.assertRaises(ValueError, space_sources.understood, b"<html>", "text/html", None)
        old = {"fontes": {"a": {"endereco": "https://a.com/x", "atualizado": "ontem", "dados": 1}}}
        with mock.patch.object(space_sources, "fetch", side_effect=space_sources.Unreachable("caiu")):
            found = space_sources.collect({"a": "https://a.com/x"}, old)
        self.assertEqual((found["fontes"]["a"]["dados"], found["fontes"]["a"]["erro"], found["atualizado"]), (1, "caiu", "ontem"))

    def test_preview_is_read_only_and_isolated_from_the_saved_site(self):
        identity, space = self.made()
        with space_sites.preview_server(self.sites, identity, "plantas") as (address, _, errors):
            normal = space["address"]
            self.assertNotEqual(address, normal)
            self.assertEqual(self.web(normal)[1], PAGE)
            self.assertIn("_preview_error", self.web(address)[1])
            self.assertEqual(self.web(address.replace("plantas.", "outro."))[0], 404)
            self.assertEqual(self.save(address, {"overwritten": True}), 403)
            self.assertEqual(json.loads(self.web(normal, path="/dados.json")[1]), {"plantas": ["Jiboia"]})
            def report(url, origin, message):
                return self.web(url, "POST", "/_preview_error", message, Origin=origin.rstrip("/"))[0]
            self.assertEqual(report(normal, normal, "unexpected"), 403)
            self.assertEqual(report(address, normal, "unexpected"), 403)
            self.assertEqual(report(address, address, "x"*1001), 413)
            self.assertEqual(errors, [])
            self.assertEqual(report(address, address, "TypeError: " + "a"*300), 204)
            self.assertEqual(report(address, address, "second"), 204)
            self.assertEqual(errors, [("TypeError: " + "a"*300)[:200]])

    @unittest.skipUnless(sys.platform == "win32" and space_sites.browser(), "Needs Edge or Chrome")
    def test_the_picture_shows_the_site_and_notices_an_error(self):
        identity, space = self.made({"index.html": PAGE + "<script>nada.funciona()</script>",
                                     "icone.svg": "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect width='64' height='64' rx='14' fill='green'/></svg>"})
        with mock.patch.dict(os.environ, {"OPUS_SPACE_PREVIEW": ""}):
            self.sites.shoot(identity, "plantas")
            deadline = time.monotonic() + 45
            while time.monotonic() < deadline and (identity in self.sites.shooting or not self.sites.tried):
                time.sleep(.1)
        self.assertTrue(self.sites.picture(identity)[0], "no picture")
        self.assertTrue(self.space("open", identity)["space"]["image"].endswith("icone.png"))
        self.assertEqual(self.space("rename", identity, name="Outro", drawn=False)["space"]["image"], "")
        self.assertIn("nada is not defined", self.space("open", identity)["space"]["fault"])


if __name__ == "__main__":
    unittest.main()
