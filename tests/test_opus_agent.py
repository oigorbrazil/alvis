"""Regression coverage for a single conversation across two providers."""
from contextlib import suppress
import datetime as dt
from io import StringIO
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
from unittest.mock import patch
from types import SimpleNamespace
import unittest
import uuid

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
from agent_codex import AppServer
from agent_workspace import AgentWorkspace


class AgentWorkspaceTest(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.home = Path(directory.name)
        self.project = self.home / "project"
        self.project.mkdir()
        self.plans = []

        def launch(folder, _identity, extra=None):
            self.plans.append(json.loads((folder / "plan.json").read_text(encoding="utf-8")))
            child = subprocess.Popen([sys.executable, str(ROOT / "tests/fake_remote_runner.py"), str(folder)],
                                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env={**os.environ, **(extra or {})},
                                     creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)

            def reap():
                if child.poll() is None:
                    child.kill()
                with suppress(OSError):
                    child.wait(timeout=5)

            self.addCleanup(reap)
            return child

        self.launch = launch
        self.workspace = AgentWorkspace(self.home / "policy.json", launch=launch)

    def call(self, action, mobile=False, **body):
        result = self.workspace.action({"action": action, **body}, remote=mobile)
        self.assertTrue(result["ok"], result)
        return result

    def test_direct_migrates_latest_and_preserves_history(self):
        agent = self.call("add-agent", name="A", provider="codex", path=str(self.project))
        project, owner = agent["project"], agent["id"]
        def historical(text):
            chat = self.call("new-chat", project=project, agent=owner, request=uuid.uuid4().hex)["id"]
            self.call("send", project=project, chat=chat, profile=owner, request=uuid.uuid4().hex,
                      prompt=text, mode="read-only")
            self.finish_chat(project, chat)
            return chat
        old = historical("Primeiro pedido")
        newest = historical("Mais recente")
        def open_agent():
            return self.call("project", project=project, agent=owner, direct=True)["direct_chat"]
        self.assertEqual(open_agent(), newest)
        historical("Atividade separada de uma tarefa")
        self.assertEqual(open_agent(), newest)
        self.assertEqual(self.call("projects")["bots"][0]["latest_chat"], newest)
        self.assertEqual(self.call("chat", project=project, chat=old)["turns"][0]["prompt"], "Primeiro pedido")

    def test_direct_agent_chat(self):
        a = self.call("add-agent", path=str(self.project), name="Ana", provider="codex")
        params = dict(project=a["project"], agent=a["id"])
        first = self.call("new-chat", **params, direct=True, request=uuid.uuid4().hex)["id"]
        self.call("new-chat", **params, request=uuid.uuid4().hex)
        self.assertEqual(self.call("new-chat", **params, direct=True, request=uuid.uuid4().hex)["id"], first)
        self.assertEqual(self.call("project", **params, direct=True)["direct_chat"], first)

    def test_roster_item_actions(self):
        def group(op, **data):
            return self.call("group",op=op,**data)
        bot=self.call("add-agent",path=str(self.project),name="Ana",provider="codex")
        a=bot["id"]
        b=self.call("add-profile",project=bot["project"],name="Bia",provider="claude")["id"]
        team=group("save",members=[a,b],leader=b,name="Time")["id"]
        folder=group("folder",name="Produto")["id"]
        for item in (a,team):
            group("move",id=item,folder=folder)
        group("rename-agent",id=a,name="Ana 2",previous="Ana")
        group("rename",id=team,name="Design",previous="Time")
        self.assertFalse(self.workspace.action(dict(action="group",op="rename",id=team,previous="Time",name="Antigo"))["ok"])
        group("post",id=team,text="Só do original")
        copy=group("duplicate",id=team)
        self.assertEqual(group("duplicate",id=team)["name"],"Design (cópia 2)")
        agent=self.call("duplicate-agent",project=bot["project"],agent=a)
        data=self.call("projects")
        self.assertEqual(agent["name"],"Ana 2 (cópia)")
        for item in (copy,agent):
            self.assertIn(dict(item=item["id"],folder=folder),data["placements"])
        new=next(t for t in data["groups"] if t["id"]==copy["id"])
        self.assertEqual((new["members"],new["leader"]),([a,b],b))
        self.assertNotIn("latest_preview",new)
        group("archive",id=copy["id"])
        self.assertTrue(any(t["id"]==team for t in self.call("projects")["groups"]))

    def test_roster_menus(self):
        def group(op, **data):
            return self.call("group",op=op,**data)
        a=self.call("add-agent",path=str(self.project),name="Ana",provider="codex")["id"]
        outer=group("folder",name="Um")["id"]
        inner=group("folder",name="Dois",parent=outer)["id"]
        team=group("save",members=[a],leader=a,name="Time")["id"]
        group("move",id=team,folder=outer)
        group("move",id=a,folder=inner)
        self.assertFalse(self.workspace.action(dict(action="group",op="nest",id=outer,parent=inner))["ok"])
        copy=group("copy-folder",id=outer)["id"]
        data=self.call("projects")
        other=next(t for t in data["groups"] if t["id"]!=team)
        self.assertNotEqual(other["leader"],a)
        self.assertIn(other["leader"],other["members"])
        child=next(f for f in data["sections"] if f["parent"]==copy)
        self.assertIn(dict(item=other["leader"],folder=child["id"]),data["placements"])
        group("nest",id=inner,parent=copy)
        group("unfolder",id=inner)
        self.assertIn(dict(item=a,folder=copy),self.call("projects")["placements"])
        group("archive",id=team)
        self.assertEqual(self.call("projects")["deleted_groups"][0]["id"],team)
        group("restore",id=team)
        self.assertEqual(len(self.call("projects")["groups"]),2)

    def test_group_roster_and_round(self):
        first = self.call("add-agent", path=str(self.project), name="Ana", provider="codex")
        a = first["id"]
        b = self.call("add-profile", project=first["project"], name="Bia", provider="claude")["id"]
        def group(op, **body):
            return self.call("group", op=op, **body)
        folder = group("folder", name="Equipe")["id"]
        team = group("save", name="Design", members=[a,b], leader=b)["id"]
        for item in (team, a):
            group("move", id=item, folder=folder)
        roster = self.call("projects")
        self.assertEqual(roster["groups"][0]["leader"], b)
        self.assertEqual(len(roster["placements"]), 2)
        # Folders come back in the order they were dragged into; one left out keeps its place after them.
        other, last = group("folder", name="Pessoal")["id"], group("folder", name="Arquivo")["id"]
        self.assertEqual([s["name"] for s in self.call("projects")["sections"]], ["Equipe", "Pessoal", "Arquivo"])
        group("order", ids=[last, folder])
        self.assertEqual([s["name"] for s in self.call("projects")["sections"]], ["Arquivo", "Equipe", "Pessoal"])
        group("move", id=a, folder="")
        self.assertEqual([p["item"] for p in self.call("projects")["placements"]], [team])
        group("move", id=a, folder=folder)
        # Dropped between rows: the item changes folder and the folder keeps the order given.
        group("place", id=b, folder=folder, ids=[team, b, a])
        roster = self.call("projects")
        self.assertEqual({p["item"] for p in roster["placements"]}, {team, a, b})
        self.assertEqual(sorted(roster["positions"], key=roster["positions"].get), [team, b, a])
        group("place", id=b, folder="", ids=[b])
        self.assertEqual({p["item"] for p in self.call("projects")["placements"]}, {team, a})
        for body in [dict(op="order", ids=["missing"]), dict(op="order", ids="x"),
                     dict(op="place", id=b, folder="", ids=[a]), dict(op="place", id="missing", folder="", ids=["missing"]),
                     dict(op="place", id=b, folder="missing", ids=[b])]:
            self.assertFalse(self.workspace.action({"action": "group", **body}, remote=False)["ok"])
        group("unfolder", id=other)
        group("unfolder", id=last)
        self.assertNotIn("latest_preview", roster["groups"][0])
        for body in [dict(op="read", workspace="missing", id=team),
                     dict(op="save", name="Fake", members=[a,"missing"], leader=a),
                     dict(op="move", id=team, folder=team)]:
            self.assertFalse(self.workspace.action({"action":"group", **body}, remote=False)["ok"])
        self.assertFalse(self.workspace.action({"action":"group","op":"read","id":team}, remote=True)["ok"])
        turn = group("post", id=team, text="Teste da equipe")["turn"]
        for member in [b,a]:
            page = group("reply", id=team, member=member, turn=turn)
            for _ in range(100):
                if not page["busy"]:
                    break
                time.sleep(.05)
                page = group("read", id=team)
            self.assertFalse(page["busy"])
            self.assertFalse(page["messages"][-1]["failed"], page)
        self.assertEqual([m["name"] for m in page["messages"]], ["Você","Bia","Ana"])
        shown = self.call("projects")["groups"][0]
        self.assertTrue(shown["latest_preview"].startswith("Ana: "), shown)
        self.assertTrue(shown["latest_updated"])
        self.assertEqual(len(self.plans), 2)
        self.assertFalse(self.call("project", project=first["project"])["chats"])
        group("unfolder", id=folder)
        self.assertFalse(self.call("projects")["placements"])
        self.assertEqual(len(group("read", id=team)["messages"]), 3)
        self.assertEqual(len(group("read", id=team, before=page["messages"][-1]["rowid"])["messages"]), 2)
        other = self.call("add-workspace", name="Outro")["id"]
        self.assertFalse(self.workspace.action({"action":"group","op":"read","id":team,"workspace":other})["ok"])
        self.assertFalse(self.call("projects", workspace=other)["groups"])
        workers = [plan["workers"][0] for plan in self.plans]
        self.assertEqual([w["provider"] for w in workers], ["claude", "codex"])
        self.assertTrue(all(w["mode"]=="read-only" and "resume" not in w for w in workers))
        self.assertIn("Bia:", workers[-1]["task"])
        group("delete", id=team)
        self.assertFalse(self.call("projects")["groups"])
        with self.workspace.jobs.db() as jobs:
            self.assertFalse(jobs.execute("SELECT id FROM tasks").fetchall())

    def finish_chat(self, project, chat):
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            page = self.call("chat", project=project, chat=chat)
            if page["turns"][-1]["state"] == "succeeded":
                return
            time.sleep(.05)
        self.fail("Reply did not finish")

    def test_send_now_stops_the_agent_and_goes_first(self):
        added = self.call("add-agent", path=str(self.project), name="Dono", provider="codex")
        project, agent = added["project"], added["id"]
        other = self.call("add-profile", project=project, name="Vizinho", provider="claude")["id"]

        def ask(prompt, chat=None, owner=agent, mode="read-only"):
            chat = chat or self.call("new-chat", project=project, agent=owner, request=uuid.uuid4().hex)["id"]
            request = uuid.uuid4().hex
            self.call("send", project=project, chat=chat, profile=owner, request=request, prompt=prompt, mode=mode)
            return chat, request

        def settle(plans):
            deadline = time.monotonic() + 8
            while len(self.plans) < plans and time.monotonic() < deadline:
                self.workspace.sync_conversations()
                time.sleep(.03)
            self.assertEqual(len(self.plans), plans)

        chat, first = ask("simulate streaming first")
        deadline = time.monotonic() + 5
        while not self.call("chat", project=project, chat=chat)["turns"][-1]["partial"] and time.monotonic() < deadline:
            time.sleep(.03)
        _, waits = ask("espera a vez", chat)
        _, urgent = ask("simulate streaming corrija o rumo", chat)
        self.call("queue", project=project, chat=chat, operation="pause")
        page = self.call("queue", project=project, chat=chat, operation="now", delivery=urgent)
        self.assertEqual([item["id"] for item in page["queue"]["items"]][-1], waits)
        settle(2)
        page = self.call("chat", project=project, chat=chat)
        self.assertEqual([(turn["id"], turn["state"]) for turn in page["turns"]][0], (first, "stopped"))
        self.assertFalse(page["turns"][0]["error"])
        self.assertEqual((page["queue"]["paused"], [item["id"] for item in page["queue"]["items"]]), (True, [waits]))
        task = self.plans[-1]["workers"][0]["task"]
        self.assertIn("corrija o rumo", task)
        self.assertIn("Interrompido antes de terminar", task)
        self.assertIn("docs/arquitetura.md", task)
        # Another agent at work in the same project is never stopped from here.
        stranger, hold = ask("simulate streaming do vizinho", owner=other, mode="write")
        self.call("stop", project=project, chat=chat, request=urgent)
        settle(3)
        page = self.call("chat", project=project, chat=chat)
        self.assertEqual([row["name"] for row in page["queue"]["items"][0]["stops"]], ["Vizinho"])
        refused = self.workspace.action({"action": "queue", "project": project, "chat": chat, "operation": "now", "delivery": waits})
        self.assertIn("Vizinho está trabalhando neste projeto", refused["error"])
        self.assertFalse(self.call("chat", project=project, chat=chat)["queue"]["items"][0]["urgent"])
        remote = self.workspace.action({"action": "queue", "project": project, "chat": chat, "operation": "now",
                                        "delivery": waits}, remote=True)
        self.assertFalse(remote["ok"])
        # With nothing running it starts at once, even while the queue is paused.
        self.call("stop", project=project, chat=stranger, request=hold)
        deadline = time.monotonic() + 5
        while self.call("chat", project=project, chat=chat)["queue"]["items"][0]["stops"] and time.monotonic() < deadline:
            time.sleep(.03)
        self.call("queue", project=project, chat=chat, operation="now", delivery=waits)
        settle(4)
        self.finish_chat(project, chat)

    def test_reads_share_the_project_and_a_change_has_it_alone(self):
        added = self.call("add-agent", path=str(self.project), name="Leitor", provider="codex")
        project, agent = added["project"], added["id"]
        other = self.call("add-profile", project=project, name="Vizinho", provider="claude")["id"]

        def ask(prompt, owner=agent, mode="read-only", chat=None):
            chat = chat or self.call("new-chat", project=project, agent=owner, request=uuid.uuid4().hex)["id"]
            request = uuid.uuid4().hex
            self.call("send", project=project, chat=chat, profile=owner, request=request, prompt="simulate streaming " + prompt, mode=mode)
            return chat, request

        def started():
            return [plan["workers"][0]["task"].rsplit("simulate streaming ", 1)[1].split("\n")[0] for plan in self.plans]

        def settle(*expected):
            deadline = time.monotonic() + 8
            while len(self.plans) < len(expected) and time.monotonic() < deadline:
                self.workspace.sync_conversations()
                time.sleep(.03)
            self.assertEqual(started(), list(expected))

        def finish(chat, request):
            self.call("stop", project=project, chat=chat, request=request)
            deadline = time.monotonic() + 8
            while time.monotonic() < deadline:
                turn = next(t for t in self.call("chat", project=project, chat=chat)["turns"] if t["id"] == request)
                if turn["state"] == "stopped":
                    return
                time.sleep(.03)
            self.fail("O pedido não parou.")

        def waits(chat):
            return [item["waits"] for item in self.call("chat", project=project, chat=chat)["queue"]["items"]]

        one = ask("um")
        two = ask("dois")
        three = ask("três", other)
        self.assertEqual(started(), ["um", "dois", "três"])
        self.assertEqual(set(self.call("chat", project=project, chat=one[0])["working"]), {one[0], two[0]})
        # The same conversation answers in order, and there is a ceiling for the project.
        ask("um depois", chat=one[0])
        four = ask("quatro", other)
        self.assertEqual((waits(one[0]), waits(four[0])), (["chat"], ["full"]))
        # A change waits for every read, and later reads stay behind it.
        change = ask("mudar", mode="write")
        five = ask("cinco", other)
        self.assertEqual(waits(change[0]), ["chat", "reads"])
        self.assertEqual(waits(five[0]), ["full", "order"])
        item = self.call("chat", project=project, chat=change[0])["queue"]["items"][1]
        self.assertEqual({row["title"] for row in item["stops"]}, {"simulate streaming um", "simulate streaming dois", "simulate streaming três"})
        finish(*two)
        settle("um", "dois", "três", "quatro")
        # Sending a read now does not interrupt anyone when only its place in line held it.
        self.call("queue", project=project, chat=five[0], operation="now", delivery=five[1])
        settle("um", "dois", "três", "quatro", "cinco")
        self.assertEqual(self.call("chat", project=project, chat=three[0])["turns"][0]["state"], "running")
        for pair in (three, four, five, one):
            finish(*pair)
        settle("um", "dois", "três", "quatro", "cinco", "um depois")
        follow = self.call("chat", project=project, chat=one[0])["turns"][-1]["id"]
        finish(one[0], follow)
        settle("um", "dois", "três", "quatro", "cinco", "um depois", "mudar")
        # While files change, nobody else starts.
        late = ask("leitura tardia", other)
        self.assertEqual(waits(late[0]), ["change"])
        refused = self.workspace.action({"action": "queue", "project": project, "chat": late[0], "operation": "now", "delivery": late[1]})
        self.assertIn("Leitor está trabalhando neste projeto", refused["error"])
        active = {bot["id"]: bot["latest_active"] for bot in self.call("projects")["bots"]}
        self.assertEqual((active[agent], active[other]), (True, False))
        finish(*change)
        settle("um", "dois", "três", "quatro", "cinco", "um depois", "mudar", "leitura tardia")

    def test_agent_preview_does_not_create_chat(self):
        made = self.call("add-agent", path=str(self.project), name="Lia", provider="codex")
        ref = dict(project=made["project"], agent=made["id"], request=uuid.uuid4().hex)
        self.call("test-agent", **ref, op="start", prompt="Amostra", instructions="Sinal do teste")
        worker = self.plans[-1]["workers"][0]
        self.assertEqual(worker["mode"],"read-only")
        self.assertNotIn("opusRuntime",worker)
        self.assertIn("Sinal do teste",str(worker))
        for _ in range(100):
            r = self.call("test-agent",**ref,op="read")
            if r["state"] != "running":
                break
            time.sleep(.04)
        self.assertEqual(r["state"],"succeeded")
        project = self.call("project",project=made["project"])
        self.assertFalse(project["chats"])
        self.assertNotIn("Sinal do teste",str(project))
        self.assertFalse(self.workspace.action(dict(action="test-agent", **ref,op="read"),remote=True)["ok"])

    def test_split_chat(self):
        made = self.call("add-agent", path=str(self.project), name="Lia", provider="codex")
        project, owner = made["project"], made["id"]
        ref = dict(project=project, agent=owner, token=uuid.uuid4().hex)
        chat = self.call("new-chat", project=project, agent=owner, request=uuid.uuid4().hex)["id"]
        self.ask_in(project, owner, chat, "Conferir a agenda Sabiá")
        self.finish_chat(project, chat)

        def side(prompt):
            body = dict(**ref, chat=chat, request=uuid.uuid4().hex, prompt=prompt, mode="read-only")
            self.call("split", op="send", **body)
            deadline = time.monotonic() + 6
            while time.monotonic() < deadline:
                result = self.call("split", op="read", **body)
                if result["state"] == "succeeded":
                    return result["result"]
                time.sleep(.05)
            self.fail(str(result))

        self.assertIn("Resposta", side("Analisar orçamento Tucano"))
        self.assertIn("agenda Sabiá", self.plans[-1]["workers"][0]["task"])
        self.assertNotIn("resume", self.plans[-1]["workers"][0])
        from automation_task import managed_plan
        with patch.dict(os.environ):
            plan = json.loads(json.dumps(self.plans[-1]))
            path = managed_plan(plan, self.home, self.workspace.jobs.policy_path, "codex")
            self.assertNotIn("opusRuntime", json.loads(path.read_text(encoding="utf-8"))["workers"][0])
            self.assertEqual(os.environ["ALVIS_CODEX_TEMPORARY"], "1")
        side("Conferir datas")
        self.assertIn("orçamento Tucano", self.plans[-1]["workers"][0]["task"])
        self.ask_in(project, owner, chat, "Verificar calendário")
        self.assertIn("orçamento Tucano", self.plans[-1]["workers"][0]["task"])
        self.finish_chat(project, chat)
        side("Não salve este pedido privado Jacarandá")
        self.assertFalse(self.workspace.action(dict(action="split", op="close", **ref), remote=True)["ok"])
        self.assertTrue(self.call("split", op="close", **ref)["saved"])
        self.call("split", op="close", **ref)
        with self.workspace.db() as db:
            self.assertEqual(db.execute("SELECT count(*) FROM chats WHERE agent_id=?", (owner,)).fetchone()[0], 1)
            self.assertEqual(db.execute("SELECT count(*) FROM turns WHERE chat_id=?", (chat,)).fetchone()[0], 2)
            self.assertFalse(db.execute("SELECT * FROM split_work").fetchall())
            memories = db.execute("SELECT text FROM agent_memories WHERE agent_id=? AND origin='split'", (owner,)).fetchall()
            self.assertEqual(len(memories), 1)
            self.assertIn("Tucano", memories[0][0])
            self.assertNotIn("Jacarandá", memories[0][0])
        with self.workspace.jobs.db() as jobs:
            self.assertFalse(jobs.execute("SELECT id FROM tasks WHERE request_id LIKE 'split:%'").fetchall())
        self.ask_in(project, owner, chat, "Onde paramos?")
        self.assertIn("Tucano", self.plans[-1]["workers"][0]["task"])
        self.finish_chat(project, chat)

    def test_agent_approval(self):
        a=self.call("add-agent",path=str(self.project),name="Lia",provider="codex")
        agent,project=a["id"],a["project"]
        chat=self.call("new-chat",agent=agent,project=project,request=uuid.uuid4().hex)["id"]
        body=dict(action="permissions",agent=agent,approval="full")
        self.assertFalse(self.workspace.action(body)["ok"])
        self.assertFalse(self.workspace.action(dict(body,confirmed=True),remote=True)["ok"])
        def choose(level):
            self.call("permissions",agent=agent,approval=level,confirmed=True)
        for level in ("auto","full","ask"):
            choose(level)
            config=self.call("project",project=project)
            saved=next(row for row in config["profiles"] if row["id"]==agent)
            self.assertEqual(json.loads(saved["preferences"])["approval"],level)
            request=dict(chat=chat,project=project,profile=agent,request=uuid.uuid4().hex,prompt="revisar",
                         mode="read-only" if level=="ask" else "write",approval=level)
            self.call("send",**request)
            self.finish_chat(project,chat)
            self.assertEqual(self.plans[-1]["workers"][0]["opusRuntime"]["approval"],level)
            if level=="full":
                part=dict(agent=agent,project=project,token=uuid.uuid4().hex,request=uuid.uuid4().hex)
                self.call("split",op="send",prompt="valide",mode="write",approval=level,**part)
                self.assertEqual(self.plans[-1]["workers"][0]["opusRuntime"]["approval"],level)
                while self.call("split",op="close",**part)["state"]!="closed":
                    time.sleep(.05)
        self.assertFalse(self.workspace.action(dict(request,action="send",approval="full",request=uuid.uuid4().hex))["ok"])
        choose("full")
        self.assertFalse(self.workspace.action(dict(request,action="send",request=uuid.uuid4().hex))["ok"])
        self.ask_in(project,agent,chat,"pedido sem autorização explícita")
        self.finish_chat(project,chat)
        self.assertNotIn("approval",self.plans[-1]["workers"][0]["opusRuntime"])

    def test_approval_never_upgrades_queued_messages_or_copies(self):
        agent=self.call("add-agent",path=str(self.project),name="Lia",provider="codex")
        ref=dict(project=agent["project"],agent=agent["id"])
        chat=self.call("new-chat",request=uuid.uuid4().hex,**ref)["id"]
        turn=dict(project=agent["project"],chat=chat)
        self.call("queue",operation="pause",**turn)
        key=uuid.uuid4().hex
        self.call("send",profile=agent["id"],request=key,prompt="Pedido anterior",mode="read-only",approval="ask",**turn)
        self.call("permissions",approval="full",confirmed=True,agent=agent["id"])
        self.call("queue",operation="resume",**turn)
        self.call("chat",**turn)
        self.assertFalse(self.plans)
        with self.workspace.db() as db:
            self.assertEqual(db.execute("SELECT state FROM deliveries WHERE id=?",(key,)).fetchone()[0],"failed")
        copy=self.call("duplicate-agent",**ref)
        with self.workspace.db() as db:
            self.assertEqual(self.workspace.agent_options(db,copy["id"])["approval"],"ask")
            self.assertEqual(self.workspace.agent_options(db,agent["id"])["approval"],"full")
        self.workspace.settle_backup(self.workspace.base)
        with self.workspace.db() as db:
            self.assertEqual(self.workspace.agent_options(db,agent["id"])["approval"],"ask")

    def test_split_multiple(self):
        owner = self.call("add-agent", path=str(self.project), name="Lia", provider="codex")
        def part():
            return dict(project=owner["project"], agent=owner["id"], token=uuid.uuid4().hex, request=uuid.uuid4().hex)
        def finish(place):
            end = time.monotonic()+8
            while time.monotonic()<end:
                row = self.call("split", op="read", **place)
                if row.get("questions") and row["questions"][0]["state"]=="pending":
                    self.call("split", op="answer", **place, interaction=row["questions"][0]["id"], answers={"choice":"SQLite"})
                if row["state"]!="running":
                    self.assertEqual(row["state"],"succeeded",row)
                    return row["result"]
                time.sleep(.04)
            self.fail("O chat não respondeu")
        parts=[part() for _ in range(5)]
        for i, place in enumerate(parts):
            self.call("split",op="send",mode="read-only",prompt=f"Arquivo Girassol-{i}", **place)
            finish(place)
            if i:
                self.assertIn("Girassol-0",self.plans[-1]["workers"][0]["task"])
        path=self.home/"alfa.txt"
        path.write_text("material de referência",encoding="utf-8")
        added=self.call("split",op="attach",path=str(path),**parts[2])["attachment"]["id"]
        req=dict(op="send",attachments=[added],mode="read-only",prompt=":ask-native: escolha")
        self.assertFalse(self.workspace.action(dict(parts[1],action="split",**req,request=uuid.uuid4().hex))["ok"])
        more=dict(parts[2],request=uuid.uuid4().hex)
        self.call("split",**more,**req)
        self.assertIn("SQLite",finish(more))
        runtime=self.plans[-1]["workers"][0]["opusRuntime"]
        self.assertTrue(runtime["private"] and runtime["temporary"])
        self.assertEqual(runtime["agent"],owner["id"])
        copy=Path(runtime["attachments"][0]["path"])
        self.assertEqual(copy.read_bytes(),path.read_bytes())
        self.assertTrue(self.call("split",op="close",**parts[2])["saved"])
        self.assertFalse(copy.exists())
        self.assertTrue(path.exists())
        self.assertIn("Resposta",finish(parts[0]))
        for index in (1,4,0,3):
            self.assertTrue(self.call("split",op="close",**parts[index])["saved"])
        with self.workspace.db() as db:
            self.assertEqual(db.execute("SELECT count(*) FROM agent_memories WHERE origin='split'").fetchone()[0],5)
            self.assertFalse(db.execute("SELECT * FROM chats WHERE agent_id=?",(owner["id"],)).fetchall())

    def test_split_chat_parallel_and_cleanup(self):
        import zipfile
        made = self.call("add-agent", path=str(self.project), name="Lia", provider="codex")
        project, owner = made["project"], made["id"]
        ref = dict(project=project, agent=owner, token=uuid.uuid4().hex)
        chat = self.call("new-chat", project=project, agent=owner, request=uuid.uuid4().hex)["id"]
        main = uuid.uuid4().hex
        self.call("send", project=project, chat=chat, profile=owner, request=main,
                  prompt="simulate streaming Principal", mode="read-only")
        body = dict(**ref, request=uuid.uuid4().hex, chat=chat, prompt="simulate streaming Temp98765")
        self.assertEqual(self.call("split", op="send", mode="write", **body)["state"], "waiting")
        self.assertEqual(self.call("split", op="send", mode="read-only", **body)["state"], "running")
        self.assertEqual(self.call("split", op="send", mode="read-only", **body)["state"], "running")
        self.assertEqual(len(self.plans), 2)
        other = self.call("add-profile", project=project, name="Vizinho", provider="codex")["id"]
        wrong = dict(body, agent=other, action="split", op="read")
        self.assertFalse(self.workspace.action(wrong)["ok"])
        with self.workspace.db() as db:
            self.assertNotIn("Temp98765", self.workspace.split_context(db, other))
            self.assertEqual(self.workspace.turns_today(db, owner), 2)
        package = self.home / "backup.zip"
        self.call("backup", path=str(package))
        with zipfile.ZipFile(package) as saved:
            self.assertFalse(any(b"Temp98765" in saved.read(name) for name in saved.namelist()))
        deadline = time.monotonic() + 7
        while self.call("split", op="close", **ref)["state"] == "stopping":
            self.assertLess(time.monotonic(), deadline)
            time.sleep(.05)
        self.assertIn(self.call("chat", project=project, chat=chat)["turns"][-1]["state"], ("running", "starting"))
        self.call("stop", project=project, chat=chat, request=main)
        with self.workspace.db() as db:
            self.assertFalse(db.execute("SELECT * FROM agent_memories WHERE origin='split'").fetchall())

    def test_split_chat_orphan_summary(self):
        made = self.call("add-agent", path=str(self.project), name="Lia", provider="codex")
        ref = dict(project=made["project"], agent=made["id"], token=uuid.uuid4().hex, request=uuid.uuid4().hex)
        self.call("split", op="send", mode="read-only", prompt="Trecho bruto 98765", **ref)
        deadline = time.monotonic() + 6
        while self.call("split", op="read", **ref)["state"] == "running":
            self.assertLess(time.monotonic(), deadline)
            time.sleep(.05)
        with self.workspace.jobs.db() as jobs:
            jobs.execute("UPDATE tasks SET result=?", ('Resposta 98765\n<opus-checkpoint>{"decisions":"Usar o calendário de julho"}</opus-checkpoint>',))
        with patch("agent_split.runner.pid_alive", return_value=False):
            self.call("projects")
        with self.workspace.db() as db:
            self.assertFalse(db.execute("SELECT * FROM split_work").fetchall())
            self.assertNotIn("98765", self.workspace.split_context(db, made["id"]))
            self.assertIn("calendário de julho", self.workspace.split_context(db, made["id"]))
            self.assertFalse(db.execute("SELECT * FROM chats WHERE agent_id=?", (made["id"],)).fetchall())

    def test_agent_window(self):
        made = self.call("add-agent", path=str(self.project), name="Lia", provider="codex")
        ref = dict(project=made["project"], agent=made["id"])
        options = dict(role="Revisora", tone="Direto", skills=["coding"], learn=False, daily=1,
                       web="off", allowPc=False, autonomy="suggest", muted=["failed"])
        result = self.call("edit-agent", **ref, name="Lia", revision=1, preferences=options)
        self.assertEqual(json.loads(result["profile"]["preferences"]), options)
        for invalid in ({"daily":-4},{"skills":["../x"]},{"learn":1},{"unknown":"test"}):
            self.assertFalse(self.workspace.action(dict(action="edit-agent", **ref, name="Lia", revision=2, preferences=invalid))["ok"])
        chat = self.call("new-chat", **ref, request=uuid.uuid4().hex)["id"]
        self.call("memory", **ref, chat=chat, operation="save", text="Original", inclusion="essential")
        copy = self.call("duplicate-agent", **ref, memories=True)
        self.assertEqual(self.call("memory", project=made["project"], agent=copy["id"])["memories"][0]["text"],"Original")
        self.assertEqual(self.call("agent-options", project=made["project"],agent=copy["id"])["preferences"],options)
        attempt = dict(action="send",project=made["project"],chat=chat,profile=made["id"],request=uuid.uuid4().hex,mode="write",prompt="confira")
        self.assertFalse(self.workspace.action(attempt)["ok"])
        self.assertTrue(self.workspace.action(dict(attempt,mode="read-only"))["ok"])
        self.finish_chat(made["project"], chat)
        worker = self.plans[-1]["workers"][0]
        self.assertIn("Revisora", str(worker))
        self.assertEqual(worker["opusRuntime"]["web"],"off")
        denied = self.workspace.action(dict(action="send",project=made["project"],chat=chat,profile=made["id"],
                                             request=uuid.uuid4().hex,mode="read-only",prompt="de novo"))
        self.assertIn("limite diário",denied.get("error","").lower())
        self.assertFalse(self.workspace.action(dict(action="agent-options",**ref),remote=True)["ok"])

    def test_agent_preferences_reach_the_next_request_and_the_copy(self):
        added = self.call("add-agent", path=str(self.project), name="Dono", provider="codex", instructions="Fale como o Dono.")
        project, agent = added["project"], added["id"]

        def owner(identity=agent):
            return next(item for item in self.call("project", project=project)["profiles"] if item["id"] == identity)

        def edit(**values):
            current = owner()
            return self.workspace.action({"action": "edit-agent", "project": project, "agent": agent, "name": current["name"],
                                          "revision": current["revision"], "instructions": current["instructions"], **values})

        self.assertEqual([owner()[key] for key in ("default_mode", "effort", "notify")], ["read-only", "", 1])
        for wrong in ({"default_mode": "tudo"}, {"effort": "ultra"}, {"effort": None}):
            self.assertFalse(edit(**wrong)["ok"], wrong)
        self.assertTrue(edit(default_mode="write", effort="high", notify=False)["ok"])
        self.assertTrue(edit(name="Dona")["ok"])  # an older window does not send the preferences
        self.assertEqual([owner()[key] for key in ("name", "default_mode", "effort", "notify")], ["Dona", "write", "high", 0])
        chat = self.call("new-chat", project=project, agent=agent, request=uuid.uuid4().hex)["id"]
        self.ask_in(project, agent, chat, "confira")
        self.finish_chat(project, chat)
        self.assertEqual(self.plans[-1]["workers"][0]["effort"], "high")
        self.assertFalse(self.call("activity")["activities"][0]["notify"])
        # The provider alone keeps the agent's effort too.
        claude = next(item["id"] for item in self.call("project", project=project)["profiles"] if item["provider"] == "claude")
        self.ask_in(project, claude, chat, "confira no outro")
        self.finish_chat(project, chat)
        self.assertEqual((self.plans[-1]["workers"][0]["provider"], self.plans[-1]["workers"][0]["effort"]), ("claude", "high"))
        # An effort chosen in the chat is for that request only, and an unknown one is refused.
        self.ask_in(project, agent, chat, "só desta vez", effort="low")
        self.finish_chat(project, chat)
        self.assertEqual((self.plans[-1]["workers"][0]["effort"], owner()["effort"]), ("low", "high"))
        with self.assertRaisesRegex(AssertionError, "esforço"):
            self.ask_in(project, agent, chat, "demais", effort="ultra")
        copies = [self.call("duplicate-agent", project=project, agent=agent) for _ in range(2)]
        self.assertEqual([copy["name"] for copy in copies], ["Dona (cópia)", "Dona (cópia 2)"])
        kept = ("provider", "model", "instructions", "default_mode", "effort", "notify", "execution_only")
        self.assertEqual([owner(copies[0]["id"])[key] for key in kept], [owner()[key] for key in kept])
        self.assertFalse(any(item["agent_id"] == copies[0]["id"] for item in self.call("project", project=project)["chats"]))
        self.assertFalse(self.workspace.action({"action": "duplicate-agent", "project": project, "agent": claude})["ok"])
        self.assertFalse(self.workspace.action({"action": "duplicate-agent", "project": project, "agent": agent}, remote=True)["ok"])

    def limited_chat(self, prompt, **agent):
        added = self.call("add-agent", path=str(self.project), name="Dono", provider="codex", instructions="Fale como o Dono.", **agent)
        project, owner = added["project"], added["id"]
        chat = self.call("new-chat", project=project, agent=owner, request=uuid.uuid4().hex)["id"]
        self.ask_in(project, owner, chat, prompt)
        return project, owner, chat

    def ask_in(self, project, owner, chat, prompt, **extra):
        request = uuid.uuid4().hex
        self.call("send", project=project, chat=chat, profile=owner, request=request, prompt=prompt, mode="write", model="", **extra)
        return request

    def until(self, project, chat, ready):
        deadline = time.monotonic() + 8
        while time.monotonic() < deadline:
            self.workspace.sync_conversations()
            page = self.call("chat", project=project, chat=chat)
            if ready(page):
                return page
            time.sleep(.03)
        self.fail([(turn["prompt"], turn["state"]) for turn in page["turns"]])

    def quota_reading(self, provider, windows, observed=None):
        from orchestrate import save_usage
        save_usage(self.home / "policy.json", {
            "provider": provider, "observedAt": (observed or dt.datetime.now(dt.timezone.utc)).isoformat(),
            "windows": {key: {"usedPercent": used, "resetsAt": end.isoformat()}
                        for key, (used, end) in windows.items()}})

    def test_quota_new_messages_wait_through_restart_then_send_once_in_order(self):
        start = dt.datetime.now(dt.timezone.utc)
        later = start + dt.timedelta(hours=5)
        self.quota_reading("codex", {"5h": (20, later)}, start)
        project, owner, chat = self.limited_chat(":limit-codex: :limit-once: interrompido")
        original = self.until(project, chat, lambda page: page["turns"][-1]["limit"])["turns"][-1]
        first = self.ask_in(project, owner, chat, "primeiro da fila")
        second = self.ask_in(project, owner, chat, "segundo da fila")
        self.call("send", project=project, chat=chat, profile=owner, request=first,
                  prompt="primeiro da fila", mode="write", model="")
        page = self.call("chat", project=project, chat=chat)
        self.assertEqual([(i["id"], i["limit"]) for i in page["queue"]["items"]],
                         [(first, "codex"), (second, "codex")])
        self.assertEqual(len(self.plans), 1)
        self.assertFalse(self.workspace.has_pending())
        self.workspace = AgentWorkspace(self.home / "policy.json", launch=self.launch)
        self.workspace.sync_conversations()
        self.assertEqual(len(self.plans), 1)
        self.call("queue", project=project, chat=chat, operation="edit", delivery=first, prompt="primeiro editado")
        self.quota_reading("codex", {"5h": (10, later)})
        page = self.until(project, chat, lambda p: p["turns"][-1]["id"] == second and p["turns"][-1]["state"] == "succeeded")
        resumed = page["turns"][1]
        self.assertEqual(resumed["continued"], original["id"])
        for key in ("provider", "mode", "model", "prompt", "profile_id"):
            self.assertEqual(resumed[key], original[key])
        self.assertIn("Encontrei o cálculo do frete", self.plans[1]["workers"][0]["task"])
        self.assertEqual([(t["id"], t["prompt"]) for t in page["turns"][2:]],
                         [(first, "primeiro editado"), (second, "segundo da fila")])
        self.assertEqual(len(self.plans), 4)
        self.assertFalse(page["queue"]["items"])

    def test_quota_resume_without_new_messages_respects_pause_and_reset_time(self):
        project, owner, chat = self.limited_chat(":limit-codex: :limit-once: terminar o trabalho")
        original = self.until(project, chat, lambda p: p["turns"][-1]["limit"])["turns"][-1]
        self.call("queue", project=project, chat=chat, operation="pause")
        reset = dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=3)
        self.quota_reading("codex", {"5h": (100, reset)})
        with patch("agent_limits.now", return_value=reset.isoformat()):
            self.workspace.sync_conversations()
            self.assertEqual(len(self.plans), 1)
            self.call("queue", project=project, chat=chat, operation="resume")
            self.assertEqual(len(self.plans), 2)
            page = self.until(project, chat, lambda p: p["turns"][-1]["state"] == "succeeded")
            self.assertEqual(page["turns"][-1]["continued"], original["id"])
            self.workspace.sync_conversations()
            self.assertEqual(len(self.plans), 2)

    def test_quota_another_limit_holds_queue_until_another_renewal(self):
        project, owner, chat = self.limited_chat(":limit-codex: novo limite")
        self.until(project, chat, lambda p: p["turns"][-1]["limit"])
        queued = self.ask_in(project, owner, chat, "depois")
        self.quota_reading("codex", {"5h": (10, dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=2))})
        page = self.until(project, chat, lambda p: len(p["turns"]) >= 2 and p["turns"][1]["limit"])
        for _ in range(3):
            self.workspace.sync_conversations()
        self.assertEqual(len(self.plans), 2)
        self.assertEqual(page["queue"]["items"][0]["id"], queued)

    def test_quota_resume_preserves_attachments_and_model(self):
        project, owner, chat = self.limited_chat("primeiro")
        self.until(project, chat, lambda p: p["turns"][-1]["state"] == "succeeded")
        source = self.home / "original.md"
        source.write_text("arquivo original", encoding="utf-8")
        attached = self.call("attach", project=project, chat=chat, path=str(source))["attachment"]
        self.call("send", project=project, chat=chat, profile="claude", request=uuid.uuid4().hex,
                  prompt=":limit-claude: :limit-once: ler arquivo", mode="read-only",
                  model="claude-opus-4-6", attachments=[attached["id"]])
        stopped = self.until(project, chat, lambda p: p["turns"][-1]["limit"])["turns"][-1]
        self.quota_reading("claude", {"opus": (5, dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=1))})
        resumed = self.until(project, chat, lambda p: p["turns"][-1]["state"] == "succeeded")["turns"][-1]
        self.assertEqual(resumed["continued"], stopped["id"])
        for key in ("attachments", "mode", "model", "profile_id"):
            self.assertEqual(resumed[key], stopped[key])

    def test_quota_resume_only_once_with_two_services(self):
        from concurrent.futures import ThreadPoolExecutor
        project, owner, chat = self.limited_chat(":limit-codex: :limit-once: continuar")
        stopped = self.until(project, chat, lambda p: p["turns"][-1]["limit"])["turns"][-1]
        queued = self.ask_in(project, owner, chat, "depois")
        other = AgentWorkspace(self.home / "policy.json", launch=self.launch)
        self.quota_reading("codex", {"5h": (5, dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=1))})
        with ThreadPoolExecutor(max_workers=2) as workers:
            list(workers.map(lambda app: app.sync_conversations(), [self.workspace, other]))
        page = self.until(project, chat, lambda p: p["turns"][-1]["id"] == queued and p["turns"][-1]["state"] == "succeeded")
        self.assertEqual([t["continued"] for t in page["turns"]], ["", stopped["id"], ""])
        self.assertEqual(len(self.plans), 3)

    def test_quota_upgrade_does_not_restart_historical_requests(self):
        project, owner, chat = self.limited_chat(":limit-codex: tarefa histórica")
        self.until(project, chat, lambda p: p["turns"][-1]["limit"])
        with self.workspace.db() as db:
            db.execute("DROP INDEX turns_quota_resume")
            db.execute("ALTER TABLE turns DROP COLUMN quota_resume")
        self.workspace = AgentWorkspace(self.home / "policy.json", launch=self.launch)
        self.quota_reading("codex", {"5h": (10, dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=1))})
        self.workspace.sync_conversations()
        self.assertEqual(len(self.plans), 1)
        self.assertFalse(self.call("chat", project=project, chat=chat)["turns"][-1]["quota_resume"])

    def test_quota_cancel_resume_still_releases_messages(self):
        project, owner, chat = self.limited_chat(":limit-codex: não repetir")
        original = self.until(project, chat, lambda p: p["turns"][-1]["limit"])["turns"][-1]
        queued = self.ask_in(project, owner, chat, "próximo")
        self.call("queue", project=project, chat=chat, operation="skip-resume", turn=original["id"])
        self.quota_reading("codex", {"5h": (10, dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=1))})
        page = self.until(project, chat, lambda p: p["turns"][-1]["state"] == "succeeded")
        self.assertEqual([t["id"] for t in page["turns"]], [original["id"], queued])

    def test_quota_windows_hold_new_chat_until_last_reset_and_respect_pause(self):
        start = dt.datetime.now(dt.timezone.utc)
        first = start + dt.timedelta(hours=1)
        last = start + dt.timedelta(days=2)
        self.quota_reading("codex", {"5h": (100, first), "week": (100, last)})
        project, owner, chat = self.limited_chat("só depois de renovar")
        page = self.call("chat", project=project, chat=chat)
        self.assertFalse(page["turns"])
        item, = page["queue"]["items"]
        self.assertEqual(item["limitResetsAt"], last.isoformat())
        self.assertEqual(item["waits"], "limit")
        self.call("queue", project=project, chat=chat, operation="pause")
        with patch("agent_limits.now", return_value=(last + dt.timedelta(seconds=2)).isoformat()):
            self.workspace.sync_conversations()
            self.assertFalse(self.plans)
        self.call("queue", project=project, chat=chat, operation="resume")
        with patch("agent_limits.now", return_value=first.isoformat()):
            self.workspace.sync_conversations()
            self.assertFalse(self.plans)
        with patch("agent_limits.now", return_value=last.isoformat()):
            self.workspace.sync_conversations()
            self.assertEqual(len(self.plans), 1)

    def test_quota_other_provider_can_answer_without_releasing_held_messages(self):
        project, owner, chat = self.limited_chat(":limit-codex: interrompido")
        self.until(project, chat, lambda p: p["turns"][-1]["limit"])
        held = self.ask_in(project, owner, chat, "esperar pelo Codex")
        other = self.ask_in(project, "claude", chat, "outro pedido para Claude")
        page = self.until(project, chat, lambda p: any(
            t["id"] == other and t["state"] == "succeeded" for t in p["turns"]))
        self.assertEqual([(i["id"], i["limit"], i["limitResetsAt"]) for i in page["queue"]["items"]],
                         [(held, "codex", "")])
        self.assertEqual(len(self.plans), 2)
        self.call("queue", project=project, chat=chat, operation="now", delivery=held)
        page = self.until(project, chat, lambda p: p["turns"][-1]["id"] == held and p["turns"][-1]["state"] == "succeeded")
        self.assertEqual(page["turns"][-1]["provider"], "codex")
        self.assertEqual(len(self.plans), 3)

    def test_quota_opus_only_does_not_block_other_models_or_providers(self):
        later = dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=1)
        self.quota_reading("claude", {"opus": (100, later), "5h": (20, later)})
        project, owner, chat = self.limited_chat("olá")
        self.until(project, chat, lambda p: p["turns"][-1]["state"] == "succeeded")
        hold = uuid.uuid4().hex
        self.call("send", project=project, chat=chat, profile="claude", request=hold, prompt="mensagem",
                  mode="read-only", model="claude-opus-4-6")
        queued = self.call("chat", project=project, chat=chat)["queue"]["items"]
        self.assertEqual([i["id"] for i in queued], [hold])
        self.call("queue", project=project, chat=chat, operation="cancel", delivery=hold)
        self.ask_in(project, "claude", chat, "outro modelo")
        self.until(project, chat, lambda p: len(p["turns"]) == 2 and p["turns"][-1]["state"] == "succeeded")
        self.assertEqual(len(self.plans), 2)

    def test_quota_end_offers_the_other_provider_and_continues_there(self):
        self.call("add-agent", path=str(self.project), name="Vizinho", provider="claude", instructions="Fale como o Vizinho.")
        project, owner, chat = self.limited_chat(":limit-codex: :limit-later: calcule o frete")
        first = self.call("chat", project=project, chat=chat)["turns"][-1]["id"]
        waits = self.ask_in(project, owner, chat, "depois confira os testes")
        with self.workspace.jobs.db() as jobs:
            (self.workspace.jobs.task_folder(jobs.execute("SELECT id FROM tasks").fetchone()[0]) / "release").touch()
        page = self.until(project, chat, lambda page: page["turns"][-1]["limit"])
        turn = page["turns"][-1]
        self.assertEqual((turn["limit"], turn["error"]), ({"provider": "codex", "next": "claude"}, None))
        self.assertIn("Encontrei o cálculo do frete", turn["partial"])
        # Waiting requests are not spent one by one against the same limit, nor keep the service awake.
        self.workspace.sync_conversations()
        self.assertEqual([(item["id"], item["limit"]) for item in page["queue"]["items"]], [(waits, "codex")])
        self.assertEqual(len(self.plans), 1)
        self.assertFalse(self.workspace.has_pending())
        self.assertEqual(self.call("activity")["activities"][0]["limit"], "Codex")
        for values in ({"provider": "outro"}, {"turn": waits, "provider": "claude"}):
            refused = self.workspace.action({"action": "continue", "project": project, "chat": chat, "turn": first,
                                             "request": uuid.uuid4().hex, **values})
            self.assertFalse(refused["ok"])
        self.assertFalse(self.workspace.action({"action": "continue", "project": project, "chat": chat, "turn": first,
                                                "request": uuid.uuid4().hex, "provider": "claude"}, remote=True)["ok"])
        self.call("continue", project=project, chat=chat, turn=first, request=uuid.uuid4().hex, provider="claude")
        page = self.until(project, chat, lambda page: len(page["turns"]) == 3 and page["turns"][-1]["state"] == "succeeded")
        self.assertEqual([(turn["provider"], turn["profile"], turn["continued"], turn["mode"]) for turn in page["turns"][1:]],
                         [("claude", "Claude", first, "write"), ("claude", "Claude", "", "write")])
        self.assertFalse(page["queue"]["items"])
        task = self.plans[1]["workers"][0]["task"]
        for text in ("Fale como o Dono.", "O limite do Codex acabou", "Encontrei o cálculo do frete", "docs/arquitetura.md",
                     "calcule o frete"):
            self.assertIn(text, task)
        self.assertNotIn("Vizinho.", task)
        repeated = self.workspace.action({"action": "continue", "project": project, "chat": chat, "turn": first,
                                          "request": uuid.uuid4().hex, "provider": "claude"})
        self.assertIn("já foi retomado", repeated["error"])

    def test_another_provider_answers_for_the_same_agent(self):
        project, owner, chat = self.limited_chat("primeiro pedido")
        self.until(project, chat, lambda page: page["turns"][-1]["state"] == "succeeded")
        with self.workspace.db() as db:
            db.execute("DELETE FROM profiles WHERE project_id=? AND provider='claude'", (project,))
        request = self.ask_in(project, "claude", chat, "segundo pedido")
        turn = self.until(project, chat, lambda page: len(page["turns"]) == 2 and page["turns"][-1]["state"] == "succeeded")["turns"][-1]
        self.assertEqual((turn["id"], turn["provider"]), (request, "claude"))
        self.assertIn("Fale como o Dono.", self.plans[1]["workers"][0]["task"])
        page = self.call("project", project=project)
        self.assertEqual([item["id"] for item in page["profiles"] if item["provider"] == "claude"], [turn["profile_id"]])
        # The optional local Antigravity CLI must not change what this fixture expects.
        for models, expected in [(None, {"claude", "codex"}), ([("demo", "Demo")], {"claude", "codex", "agy"})]:
            with patch.object(self.workspace, "agy_ais", return_value=models):
                choices = self.call("project", project=project)["ais"]
                self.assertEqual({item["provider"] for item in choices}, expected)
        refused = self.workspace.action({"action": "send", "project": project, "chat": chat, "profile": "outro", "request": uuid.uuid4().hex,
                                         "prompt": "oi", "mode": "read-only", "model": ""})
        self.assertFalse(refused["ok"])

    def test_quota_end_on_both_providers_only_allows_trying_again(self):
        project, owner, chat = self.limited_chat(":limit-codex: :limit-claude: calcule o frete")
        turn = self.until(project, chat, lambda page: page["turns"][-1]["limit"])["turns"][-1]
        self.call("continue", project=project, chat=chat, turn=turn["id"], request=uuid.uuid4().hex, provider="claude")
        turn = self.until(project, chat, lambda page: len(page["turns"]) == 2 and page["turns"][-1]["limit"])["turns"][-1]
        self.assertEqual(turn["limit"], {"provider": "claude", "next": ""})
        self.assertFalse(turn["result"])
        self.assertNotIn("hit your limit", turn["partial"])
        self.assertIn("Encontrei o cálculo do frete", turn["partial"])
        body = {"action": "continue", "project": project, "chat": chat, "turn": turn["id"], "request": uuid.uuid4().hex}
        self.assertFalse(self.workspace.action({**body, "provider": "codex"})["ok"])
        self.assertTrue(self.workspace.action({**body, "provider": "claude"})["ok"])
        self.until(project, chat, lambda page: len(page["turns"]) == 3 and page["turns"][-1]["limit"])
        # Both providers stopped. Only a renewal on Codex frees its next request.
        queued = self.ask_in(project, owner, chat, "e agora?")
        self.assertEqual(len(self.plans), 3)
        later = dt.datetime.now(dt.timezone.utc) + dt.timedelta(hours=1)
        self.quota_reading("claude", {"5h": (10, later)})
        self.workspace.sync_conversations()
        self.assertEqual(self.call("chat", project=project, chat=chat)["queue"]["items"][0]["id"], queued)
        self.quota_reading("codex", {"5h": (10, later)})
        self.until(project, chat, lambda page: page["turns"][-1]["state"] == "succeeded")

    def test_permissions_of_every_agent_are_changed_in_one_place(self):
        first = self.call("add-agent", path=str(self.project), name="Leitora", provider="codex")
        other = self.call("add-workspace", name="Outro perfil")["id"]
        self.assertEqual(self.call("permissions", new_agents="write")["new_agents"], "write")
        second = self.call("add-agent", workspace=other, path="", name="Editora", provider="claude")
        seen = {item["id"]: item for item in self.call("permissions")["agents"]}
        self.assertEqual([(seen[item["id"]]["mode"], seen[item["id"]]["workspace_name"], seen[item["id"]]["project_name"])
                          for item in (first, second)],
                         [("read-only", "Principal", self.project.name), ("write", "Outro perfil", "")])
        profile = lambda: next(item for item in self.call("project", project=first["project"])["profiles"] if item["id"] == first["id"])
        before = profile()
        self.call("permissions", agent=first["id"], mode="write")
        self.assertEqual((profile()["default_mode"], profile()["revision"]), ("write", before["revision"] + 1))
        # Settings left open before the change cannot bring the old permission back.
        self.assertIn("mudaram", self.workspace.action({"action": "edit-agent", "project": first["project"], "agent": first["id"],
                                                        "revision": before["revision"], "name": "Leitora", "model": "",
                                                        "instructions": "", "default_mode": "read-only"})["error"])
        for wrong in ({"agent": first["id"], "mode": "tudo"}, {"agent": "ninguem", "mode": "write"}, {"new_agents": "tudo"}):
            self.assertFalse(self.workspace.action({"action": "permissions", **wrong})["ok"])
        self.assertFalse(self.workspace.action({"action": "permissions", "agent": first["id"], "mode": "write"}, remote=True)["ok"])
        self.call("trash-agent", project=first["project"], agent=first["id"])
        self.assertNotIn(first["id"], [item["id"] for item in self.call("permissions")["agents"]])

    def test_pratiques_memory_is_relevant_and_scoped(self):
        def agent_chat(name):
            result = self.call("add-agent", path=str(self.project), name=name, provider="codex")
            project, agent = result["project"], result["id"]
            chat = self.call("new-chat", project=project, agent=agent, request=uuid.uuid4().hex)["id"]
            return dict(project=project, profile=agent, chat=chat)

        owner = agent_chat("Equipe Atlas")
        other = agent_chat("Outro")
        secret = "Em Atlas use a convenção violeta-951"
        self.call("memory", project=owner["project"], agent=owner["profile"], chat=owner["chat"],
                  operation="save", text=secret, inclusion="searchable")
        for scope, prompt, expected in ((other, "Revise Atlas", False),
                                         (owner, "Revise custos", False),
                                         (owner, "Não registre esta conversa. Revise Atlas", False),
                                         (owner, "Revise Atlas", True)):
            self.call("send", **scope, request=uuid.uuid4().hex, prompt=prompt, mode="read-only")
            self.assertEqual(secret in self.plans[-1]["workers"][0]["task"], expected)
            self.finish_chat(scope["project"], scope["chat"])

    def test_pratiques_modes(self):
        from agent_pratiques import select, guidance
        self.assertEqual(self.call("limits")["pratiques"], "smart")
        self.assertFalse(self.workspace.action({"action": "limits", "pratiques": "invalid"})["ok"])
        self.assertFalse(self.workspace.action({"action": "limits", "pratiques": "fast"}, remote=True)["ok"])
        self.assertEqual(select("smart", "Resuma este texto"), "fast")
        self.assertEqual(select("smart", "Migre o banco de dados"), "rigorous")
        self.assertEqual(select("smart", "Corrija a falha na tela"), "standard")
        self.assertIn("captura", guidance("smart", "Corrija a falha na tela"))
        self.assertIn("reproduza", guidance("smart", "Corrija a falha na tela"))
        self.assertNotIn("decisions", guidance("rigorous", "Crie um app", private=True))
        self.assertLess(len(guidance("fast", "Crie um app")), len(guidance("rigorous", "Crie um app")))
        for provider, mode, label in (("codex","fast","Rápido"),("claude","rigorous","Rigoroso")):
            self.call("limits", pratiques=mode)
            self.assertEqual(AgentWorkspace(self.home / "policy.json", launch=self.launch).action({"action":"limits"})["pratiques"], mode)
            added = self.call("add-agent", path=str(self.project), name=provider, provider=provider)
            project, agent = added["project"], added["id"]
            chat = self.call("new-chat", project=project, agent=agent, request=uuid.uuid4().hex)["id"]
            self.call("send", project=project, chat=chat, profile=agent, request=uuid.uuid4().hex,
                      prompt="Revise o formulário", mode="read-only")
            task = self.plans[-1]["workers"][0]["task"]
            self.assertIn("Alvis Pratiques · " + label, task)
            self.assertIn("Pedido atual\nRevise o formulário", task)

    def test_limits_are_chosen_on_this_computer(self):
        self.assertEqual(self.call("limits")["parallel_reads"], "3")
        for wrong in ({"parallel_reads": 0}, {"parallel_reads": 7}, {"on_limit": "sempre"}):
            self.assertFalse(self.workspace.action({"action": "limits", **wrong})["ok"])
        self.assertFalse(self.workspace.action({"action": "limits", "parallel_reads": 2}, remote=True)["ok"])
        self.assertEqual(self.call("limits", parallel_reads=1)["parallel_reads"], "1")
        added = self.call("add-agent", path=str(self.project), name="Dono", provider="codex")
        project, agent = added["project"], added["id"]
        chats = [self.call("new-chat", project=project, agent=agent, request=uuid.uuid4().hex)["id"] for _ in range(3)]
        for chat in chats:
            self.call("send", project=project, chat=chat, profile=agent, request=uuid.uuid4().hex, prompt="simulate streaming", mode="read-only")
        waits = lambda: [item["waits"] for item in self.call("chat", project=project, chat=chats[0])["queue"]["items"]]
        self.assertEqual(waits(), ["full", "full"])
        self.call("limits", parallel_reads=2)
        self.assertEqual(waits(), ["full"])
        for chat in chats:
            turns = self.call("chat", project=project, chat=chat)["turns"]
            if turns:
                self.call("stop", project=project, chat=chat, request=turns[-1]["id"])

    def test_quota_end_switches_by_itself_once_and_only_when_chosen(self):
        project, owner, chat = self.limited_chat(":limit-codex: :limit-claude: calcule o frete")
        self.until(project, chat, lambda page: page["turns"][-1]["limit"])
        # A request that stopped before the choice is left to the user.
        self.assertEqual(self.call("limits", on_limit="switch")["on_limit"], "switch")
        self.workspace.sync_conversations()
        self.assertEqual(len(self.plans), 1)
        # Both providers run out: one switch, then the user decides.
        first = self.ask_in(project, owner, chat, ":limit-codex: :limit-claude: calcule de novo")
        # The old limit still holds the new message until an explicit retry.
        self.assertEqual(len(self.plans), 1)
        self.call("queue", project=project, chat=chat, operation="now", delivery=first)
        page = self.until(project, chat, lambda page: len(page["turns"]) == 3 and page["turns"][-1]["limit"])
        self.assertEqual([(turn["provider"], turn["continued"]) for turn in page["turns"]], [("codex", ""), ("codex", ""), ("claude", first)])
        self.workspace.sync_conversations()
        self.assertEqual(len(self.plans), 3)
        # A paused queue stays still.
        self.call("queue", project=project, chat=chat, operation="pause")
        stopped = uuid.uuid4().hex
        self.call("send", project=project, chat=chat, profile=owner, request=stopped, prompt=":limit-codex: confira", mode="read-only", model="")
        delivery = self.call("chat", project=project, chat=chat)["queue"]["items"][-1]["id"]
        self.call("queue", project=project, chat=chat, operation="now", delivery=delivery)
        self.until(project, chat, lambda page: page["turns"][-1]["id"] == stopped and page["turns"][-1]["limit"])
        self.workspace.sync_conversations()
        self.assertEqual(len(self.plans), 4)
        self.call("queue", project=project, chat=chat, operation="resume")
        page = self.until(project, chat, lambda page: page["turns"][-1]["state"] == "succeeded")
        self.assertEqual((page["turns"][-1]["provider"], page["turns"][-1]["continued"]), ("claude", stopped))

    def test_stop_on_request_is_an_interruption_with_its_partial_text(self):
        added = self.call("add-agent", path=str(self.project), name="Dono", provider="codex")
        project, agent = added["project"], added["id"]
        chat = self.call("new-chat", project=project, agent=agent, request=uuid.uuid4().hex)["id"]
        request = uuid.uuid4().hex
        self.call("send", project=project, chat=chat, profile=agent, request=request, prompt="simulate streaming", mode="read-only")
        deadline = time.monotonic() + 5
        while not self.call("chat", project=project, chat=chat)["turns"][-1]["partial"] and time.monotonic() < deadline:
            time.sleep(.03)
        self.call("stop", project=project, chat=chat, request=request)
        while self.call("chat", project=project, chat=chat)["turns"][-1]["state"] != "stopped" and time.monotonic() < deadline:
            time.sleep(.03)
        # What the real runner records for a stop: an English reason and no final answer.
        with self.workspace.jobs.db() as jobs:
            jobs.execute("UPDATE tasks SET state='skipped',error='stopped on request',failure_kind='stopped',result=''")
        turn = self.call("chat", project=project, chat=chat)["turns"][-1]
        self.assertEqual((turn["state"], turn["error"], turn["partial"].endswith("Working")), ("stopped", None, True))

    def test_durable_queue_edit_reorder_cancel_and_idempotent_receipts(self):
        added = self.call("add-agent", path=str(self.project), name="Fila", provider="codex")
        project, agent = added['project'], added['id']
        chat = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        first = uuid.uuid4().hex
        self.call('send', project=project, chat=chat, profile=agent, request=first,
                  prompt='simulate streaming first', mode='read-only')
        requests = [dict(project=project, chat=chat, profile=agent, request=uuid.uuid4().hex,
                         prompt=text, mode='read-only') for text in ('second', 'third', 'cancel me')]
        for request in requests:
            self.call('send', **request)
        self.call('send', **requests[0])
        self.assertEqual(len(self.plans), 1)
        queue = self.call('chat', project=project, chat=chat)['queue']['items']
        self.assertEqual(len(queue), 3)
        self.call('queue', project=project, chat=chat, operation='edit', delivery=requests[1]['request'], prompt='third edited')
        self.call('queue', project=project, chat=chat, operation='cancel', delivery=requests[2]['request'])
        self.call('queue', project=project, chat=chat, operation='reorder', ids=[requests[1]['request'], requests[0]['request']])
        self.call('queue', project=project, chat=chat, operation='pause')
        restarted = AgentWorkspace(self.home / 'policy.json', launch=self.workspace.jobs.launch)
        self.assertTrue(restarted.action({'action': 'chat', 'project': project, 'chat': chat})['queue']['paused'])
        with self.workspace.jobs.db() as jobs:
            task = jobs.execute('SELECT id FROM tasks WHERE request_id=?', (first,)).fetchone()[0]
        (self.workspace.jobs.task_folder(task) / 'release').touch()
        self.finish_chat(project, chat)
        self.assertEqual(len(self.plans), 1)
        self.call('queue', project=project, chat=chat, operation='resume')
        self.assertEqual(len(self.plans), 2)
        self.assertIn('third edited', self.plans[-1]['workers'][0]['task'])
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            self.workspace.sync_conversations()
            if len(self.plans) == 3:
                break
            time.sleep(.03)
        self.assertEqual(len(self.plans), 3)
        self.assertNotIn('cancel me', self.plans[-1]['workers'][0]['task'])
        collision = self.workspace.action({'action': 'send', **{**requests[0], 'prompt': 'changed'}})
        self.assertFalse(collision['ok'])

    def test_agent_memory_budget_revisions_search_and_private_history(self):
        added = self.call('add-agent', path=str(self.project), name='Knowledge', provider='codex')
        project, agent = added['project'], added['id']
        chat = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        self.call('send', project=project, chat=chat, profile=agent, request=uuid.uuid4().hex,
                  prompt='Decisão Atlas: usar SQLite para dados locais', mode='read-only')
        self.finish_chat(project, chat)
        saved = self.call('memory', project=project, agent=agent, chat=chat, operation='save',
                          text='Usar SQLite; manter migrações compatíveis.', inclusion='essential')['memories'][0]
        self.assertEqual(self.call('memory', project=project, agent=agent, operation='search', query='migrações')['memories'][0]['id'], saved['id'])
        stale = self.workspace.action(dict(action='memory', project=project, agent=agent, operation='save',
                                          id=saved['id'], text='Lost edit', revision=0))
        self.assertFalse(stale['ok'])
        for n in range(4):
            self.call('memory', project=project, agent=agent, operation='save', text=str(n) + 'x' * 1700, inclusion='essential')
        over = self.workspace.action(dict(action='memory', project=project, agent=agent, operation='save', text='z' * 1700, inclusion='essential'))
        self.assertFalse(over['ok'])
        hits = self.call('history', project=project, agent=agent, query='SQLite')['results']
        self.assertEqual(len(hits), 1)
        self.assertIn('SQLite', self.call('history', project=project, agent=agent, operation='read', turn=hits[0]['id'])['text'])
        self.call('send', project=project, chat=chat, profile=agent, request=uuid.uuid4().hex,
                  prompt='Não registre esta conversa. private-marker-935', mode='read-only')
        self.finish_chat(project, chat)
        self.assertEqual(self.call('history', project=project, agent=agent, query='private-marker-935')['results'], [])
        other = self.call('add-agent', name='Other', provider='codex')
        collision = self.workspace.action(dict(action='memory', project=other['project'], agent=other['id'],
                                              operation='save', id=saved['id'], text='Replace foreign decision'))
        self.assertFalse(collision['ok'])
        self.assertEqual(self.call('memory', project=project, agent=agent, operation='search',
                                   query='migrações')['memories'][0]['text'], saved['text'])
        self.assertFalse(self.workspace.action(dict(action='history', project=other['project'], agent=other['id'],
                                                   operation='read', turn=hits[0]['id']))['ok'])

    def test_agent_settings_preserve_chats_and_isolate_edits(self):
        added = self.call('add-agent', name='Original', provider='codex', path=str(self.project))
        project, agent = added['project'], added['id']
        chat = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        profile = next(item for item in self.call('project', project=project)['profiles'] if item['id'] == agent)
        edit = dict(project=project, agent=agent, revision=profile['revision'], name='Renamed', model='chosen-model', instructions='Use SQLite')
        saved = self.call('edit-agent', **edit)['profile']
        self.assertEqual(saved['provider'], 'codex')
        self.assertEqual(saved['instructions'], 'Use SQLite')
        self.assertGreater(saved['revision'], profile['revision'])
        self.assertFalse(self.workspace.action({'action': 'edit-agent', **edit})['ok'])
        self.assertFalse(self.workspace.action({'action': 'edit-agent', **edit}, remote=True)['ok'])
        other = self.call('add-agent', name='Other', provider='claude')
        self.assertFalse(self.workspace.action({'action': 'edit-agent', **{**edit, 'project': other['project']}})['ok'])
        self.assertEqual(self.call('project', project=project)['chats'][0]['id'], chat)
        self.call('send', project=project, chat=chat, profile=agent, request=uuid.uuid4().hex, prompt='Check saved settings', mode='read-only')
        self.finish_chat(project, chat)
        self.assertEqual(self.plans[-1]['workers'][0]['model'], 'chosen-model')
        self.assertIn('Use SQLite', self.plans[-1]['workers'][0]['task'])

    def test_new_agent_keeps_its_choices_and_speaks_first_once(self):
        self.assertIn("esforço", self.workspace.action({"action": "add-agent", "name": "Errado", "provider": "codex", "effort": "enorme"})["error"])
        added = self.call("add-agent", name="Revisor", provider="claude", model="opus", effort="high", instructions="Revise código.")
        project, agent = added["project"], added["id"]
        saved = next(p for p in self.call("project", project=project)["profiles"] if p["id"] == agent)
        self.assertEqual((saved["model"], saved["effort"]), ("opus", "high"))
        chat = self.call("new-chat", project=project, agent=agent, direct=True, request=uuid.uuid4().hex)["id"]
        hello = dict(project=project, chat=chat, profile=agent, hello=True, mode="write")
        self.call("send", request=uuid.uuid4().hex, **hello)
        self.finish_chat(project, chat)
        worker = self.plans[-1]["workers"][0]
        self.assertIn("Revise código.", worker["task"])
        self.assertIn("Não use ferramentas", worker["task"])
        self.assertEqual((worker["effort"], worker["opusRuntime"]["mode"]), ("low", "read-only"))
        turn = self.call("chat", project=project, chat=chat)["turns"][-1]
        self.assertTrue(turn["hello"])
        self.assertEqual((turn["mode"], len(turn["starts"])), ("read-only", 3))
        self.assertNotIn("opus-checkpoint", turn["result"])
        self.call("send", request=uuid.uuid4().hex, **hello)
        self.assertEqual(len(self.call("chat", project=project, chat=chat)["turns"]), 1)
        self.call("send", project=project, chat=chat, profile=agent, request=uuid.uuid4().hex, prompt="Revise a última mudança", mode="read-only")
        self.finish_chat(project, chat)
        turns = self.call("chat", project=project, chat=chat)["turns"]
        self.assertEqual([t["hello"] for t in turns], [True, False])
        self.assertIsNone(turns[1]["starts"])
        chats = self.call("project", project=project)["chats"]
        self.assertEqual(next(c for c in chats if c["id"] == chat)["title"], "Revise a última mudança")

    def test_interactive_question_answers_once_and_never_crosses_chats(self):
        added = self.call('add-agent', name='Question', provider='codex')
        project, agent = added['project'], added['id']
        chat = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        request = uuid.uuid4().hex
        self.call('send', project=project, chat=chat, profile=agent, request=request, prompt=':ask-native:', mode='read-only')
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            turn = self.call('chat', project=project, chat=chat)['turns'][-1]
            if turn.get('questions'):
                break
            time.sleep(.025)
        self.assertEqual(turn['state'], 'needs_input')
        waiting = self.call('activity')['activities'][0]
        self.assertEqual((waiting['state'], waiting['text'], waiting['ended']), ('needs_input', turn['questions'][0]['questions'][0]['question'], ''))
        identity = turn['questions'][0]['id']
        other = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        self.assertFalse(self.workspace.action(dict(action='answer', project=project, chat=other, request=request,
                                                    interaction=identity, answers={'choice': 'SQLite'}))['ok'])
        body = dict(project=project, chat=chat, request=request, interaction=identity, answers={'choice': 'SQLite'})
        self.call('answer', **body)
        self.finish_chat(project, chat)
        self.call('answer', **body)
        self.assertIn('SQLite', self.call('chat', project=project, chat=chat)['turns'][-1]['result'])
        self.assertFalse(self.workspace.action({'action': 'answer', **{**body, 'answers': {'choice': 'Other'}}})['ok'])

    def test_deferred_tools_are_agent_scoped_and_protect_human_memories(self):
        from agent_tools import AgentTools, TOOLS
        added = self.call('add-agent', name='Tools', provider='claude')
        project, agent = added['project'], added['id']
        chat = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        pinned = self.call('memory', project=project, agent=agent, chat=chat, operation='save', text='Keep this decision', inclusion='essential')['memories'][0]
        runtime = self.home / 'runtime.json'
        runtime.write_text(json.dumps({'home': str(self.workspace.home), 'policy': str(self.home / 'policy.json'),
                                      'agent': agent, 'chat': chat, 'project': project}), encoding='utf-8')
        tools = AgentTools(runtime)
        self.assertEqual(len(TOOLS), 4)
        self.assertIn('memory.search', [r['name'] for r in tools.call('opus_tool_search', {'query': 'memory'})['tools']])
        with self.assertRaises(Exception):
            tools.call('opus_tool_call', {'name': 'memory.delete', 'arguments': {'id': pinned['id'], 'revision': pinned['revision']}})
        with self.assertRaises(ValueError):
            tools.call('opus_tool_call', {'name': 'history.search', 'arguments': {'query': 'a', 'agent': 'another'}})
        frames = [{'jsonrpc': '2.0', 'id': 1, 'method': 'initialize', 'params': {'protocolVersion': '2025-03-26'}},
                  {'jsonrpc': '2.0', 'id': 2, 'method': 'tools/list'}]
        result = subprocess.run([sys.executable, str(ROOT / 'skills/coding/scripts/agent_tools.py'), str(runtime)],
                                input='\n'.join(json.dumps(f) for f in frames)+'\n', capture_output=True, text=True, timeout=10)
        self.assertEqual(result.returncode, 0, result.stderr)
        responses = [json.loads(line) for line in result.stdout.splitlines()]
        self.assertEqual(len(responses[1]['result']['tools']), 4)

    def test_attachments_are_snapshots_and_never_cross_conversations(self):
        added = self.call('add-agent', name='Files', provider='codex')
        project, agent = added['project'], added['id']
        chat = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        source = self.home / 'document.md';source.write_text('Original attachment', encoding='utf-8')
        attachment = self.call('attach', project=project, chat=chat, path=str(source))['attachment']
        source.write_text('Changed original', encoding='utf-8')
        with self.workspace.db() as db:
            cached = db.execute('SELECT path FROM attachments WHERE id=?', (attachment['id'],)).fetchone()[0]
        self.assertEqual(Path(cached).read_text(encoding='utf-8'), 'Original attachment')
        other = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        wrong = dict(action='send', project=project, chat=other, profile=agent, request=uuid.uuid4().hex,
                     prompt='Read this', mode='read-only', attachments=[attachment['id']])
        self.assertFalse(self.workspace.action(wrong)['ok'])
        self.call('send', project=project, chat=chat, profile=agent, request=uuid.uuid4().hex,
                  prompt='Read this', mode='read-only', attachments=[attachment['id']])
        self.finish_chat(project, chat)
        self.assertIn(json.dumps(cached, ensure_ascii=False), self.plans[-1]['workers'][0]['task'])
        self.assertEqual(self.call('chat', project=project, chat=chat)['turns'][0]['attachments'][0]['name'], 'document.md')
        activity = self.call('activity')['activities'][0]
        self.assertEqual(activity['state'], 'succeeded')
        self.assertNotIn('prompt', activity)
        self.assertTrue(activity['workspace'])
        # A notice says what ended and how, unless the request was private.
        self.assertTrue(activity['text'] and activity['ended'])
        self.assertEqual(activity['title'], next(c['title'] for c in self.call('project', project=project)['chats'] if c['id'] == chat))
        private = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
        self.call('send', project=project, chat=private, profile=agent, request=uuid.uuid4().hex, prompt='Não registre: senha do cofre', mode='read-only')
        self.finish_chat(project, private)
        told = self.call('activity')['activities'][0]
        self.assertEqual((told['chat'], told['title'], told['text']), (private, 'Conversa privada', ''))
        self.call('trash-chat', project=project, chat=private)
        self.assertIn(private, self.call('activity')['trash'])

    def test_search_reaches_every_profile_and_leaves_out_private_and_trash(self):
        self.call('add-workspace', name='Trabalho')
        space = self.call('projects')['workspaces'][-1]['id']
        added = self.call('add-agent', workspace=space, path=str(self.project), name='Orçamentista', provider='codex')
        project, agent = added['project'], added['id']

        def ask(prompt):
            chat = self.call('new-chat', project=project, agent=agent, request=uuid.uuid4().hex)['id']
            self.call('send', project=project, chat=chat, profile=agent, request=uuid.uuid4().hex, prompt=prompt, mode='read-only')
            self.finish_chat(project, chat)
            return chat

        plan = ask('Revise o orçamento de março e a **planilha** de custos')
        private = ask('Não registre: orçamento sigiloso')
        self.call('rename-chat', project=project, chat=private, title='Assunto reservado')
        gone = ask('Orçamento antigo de março')
        self.call('trash-chat', project=project, chat=gone)

        found = self.call('search', query='ORCAMENTO marco')
        self.assertEqual([c['id'] for c in found['chats']], [plan])
        hit = found['chats'][0]
        self.assertIn('orçamento de março e a planilha', ' '.join(hit['snippet'].split()))
        self.assertEqual((hit['agent'], hit['workspace'], hit['workspace_name']), (agent, space, 'Trabalho'))
        self.assertEqual([a['id'] for a in self.call('search', query='orcamentista')['agents']], [agent])
        self.assertEqual([a['id'] for a in self.call('search', query='c')['agents']], [agent])  # no helper profile
        self.assertEqual([p['id'] for p in self.call('search', query=self.call('project', project=project)['project']['name'])['projects']], [project])
        self.assertEqual(self.call('search', query='sigiloso')['chats'], [])
        self.assertEqual([c['id'] for c in self.call('search', query='reservado')['chats']], [private])
        self.assertEqual({c['id'] for c in self.call('search')['chats']}, {plan, private})
        self.assertEqual(self.call('search', query='inexistente')['total'], 0)
        self.assertFalse(self.workspace.action({'action': 'search', 'query': 'orçamento'}, remote=True)['ok'])
        # Decomposed accents, as typed on other systems, and positions after characters that expand.
        from agent_search import excerpt, fold
        self.assertEqual(fold('ﬁm de Março'), 'fim de marco'.replace('fi', 'f'))
        self.assertTrue(excerpt('palavra ' * 60 + 'alvo final', ['alvo']).startswith('…'))
        self.assertIn('alvo final', excerpt('palavra ' * 60 + 'alvo final', ['alvo']))

    def test_standalone_agent_shares_markdown_and_history_across_its_chats(self):
        workspace = self.call("add-workspace", name="Skills")["id"]
        creation = dict(workspace=workspace, name="Skill", provider="codex", request=uuid.uuid4().hex)
        agent = self.call("add-agent", **creation)
        self.assertEqual(self.call("add-agent", **creation), agent)
        project, owner = agent["project"], agent["id"]
        catalog = self.call("projects", workspace=workspace)
        self.assertEqual([bot["id"] for bot in catalog["bots"]], [owner])
        self.assertTrue(catalog["projects"][0]["personal"])
        self.assertFalse(self.call("projects", workspace="principal")["bots"])
        providers = self.call("project", project=project)["profiles"]
        alternate = next(profile["id"] for profile in providers if profile["provider"] == "claude")
        first, second, private = (self.call("new-chat", project=project, agent=owner, request=uuid.uuid4().hex)["id"]
                                  for _ in range(3))
        requests = ((first, owner, "Use o guia Atlas"),
                    (private, owner, "Não registre esta conversa. Marcador privado."),
                    (second, alternate, "Retome o guia no outro chat"))
        for chat, profile, prompt in requests:
            self.call("send", project=project, chat=chat, profile=profile, request=uuid.uuid4().hex,
                      prompt=prompt, mode="read-only")
            self.finish_chat(project, chat)
        self.call("checkpoint", project=project, chat=first, fields={"decisions": "Manter o padrão Atlas."})
        last_request = self.plans[-1]["workers"][0]["task"]
        self.assertIn("Use o guia Atlas", last_request)
        self.assertNotIn("Marcador privado", last_request)
        markdown_path = self.workspace.agent_context_path(owner)
        self.assertIn(str(markdown_path), last_request)
        generated = markdown_path.read_text(encoding="utf-8")
        self.assertIn("Retome o guia no outro chat", generated)
        self.assertIn("Manter o padrão Atlas.", generated)
        self.assertIn("Resposta de teste", generated)
        self.assertNotIn("Marcador privado", generated)
        self.assertEqual(self.call("projects", workspace=workspace)["bots"][0]["latest_preview"],
                         "Resposta de teste · ação concluída")
        self.assertEqual(self.call("agent-context", project=project, agent=owner)["markdown"], generated)
        self.assertFalse(self.workspace.action({"action": "agent-context", "project": project, "agent": owner},
                                               remote=True)["ok"])

    def test_linked_agent_context_excludes_other_agents_and_remote_private_folders(self):
        agent = self.call("add-agent", path=str(self.project), name="Skill", provider="claude")
        project, owner = agent["project"], agent["id"]
        other = self.call("add-profile", project=project, name="Outra", provider="codex")["id"]
        extra = self.home / "local-only"
        extra.mkdir()
        self.call("add-folder", project=project, path=str(extra))
        private_folder = self.call("project", project=project)["folders"][-1]["id"]
        self.call("sharing", project=project, remote=True)
        self.call("folder-sharing", project=project, folder=private_folder, remote=False)
        for profile, folder, prompt in ((owner, project, "Contexto compartilhado"),
                                        (owner, private_folder, "Contexto local"),
                                        (other, project, "Outro agente")):
            chat = self.call("new-chat", project=project, folder=folder, agent=profile, request=uuid.uuid4().hex)["id"]
            self.call("send", project=project, chat=chat, profile=profile, request=uuid.uuid4().hex,
                      prompt=prompt, mode="read-only")
            self.finish_chat(project, chat)
        local = self.call("agent-context", project=project, agent=owner)
        mobile = self.call("agent-context", project=project, agent=owner, mobile=True)
        remote_bots = {bot["id"]: bot for bot in self.call("projects", mobile=True)["bots"]}
        self.assertEqual(remote_bots[owner]["latest_title"], "Contexto compartilhado")
        self.assertIn("Contexto local", local["markdown"])
        self.assertIn("Contexto compartilhado", mobile["markdown"])
        self.assertNotIn("Contexto local", mobile["markdown"])
        self.assertNotIn("Outro agente", local["markdown"])
        self.assertNotIn("path", mobile)

    def test_agent_tabs_keep_the_owner_when_a_different_provider_replies(self):
        project = self.call("add-project", path=str(self.project))["id"]
        profiles = {item["provider"]: item["id"] for item in self.call("project", project=project)["profiles"]}
        first = self.call("new-chat", project=project, agent=profiles["codex"], request=uuid.uuid4().hex)["id"]
        parallel = self.call("new-chat", project=project, agent=profiles["codex"], request=uuid.uuid4().hex)["id"]
        other = self.call("new-chat", project=project, agent=profiles["claude"], request=uuid.uuid4().hex)["id"]
        self.call("send", project=project, chat=first, profile=profiles["claude"], request=uuid.uuid4().hex,
                  prompt="Use Claude from the Codex conversation", mode="read-only")
        chats = {item["id"]: item for item in self.call("project", project=project)["chats"]}
        self.assertEqual(chats[first]["agent_id"], profiles["codex"])
        self.assertTrue(chats[first]["is_agent_primary"])
        self.assertFalse(chats[parallel]["is_agent_primary"])
        self.assertTrue(chats[other]["is_agent_primary"])
        bots = {item["provider"]: item for item in self.call("projects")["bots"]}
        self.assertEqual(bots["codex"]["latest_chat"], first)
        self.assertIsNone(bots["claude"]["latest_chat"])

    def test_recent_conversation_ignores_drafts_and_unshared_workspaces(self):
        workspace = self.call("add-workspace", name="Trabalho")["id"]
        project = self.call("add-project", path=str(self.project), workspace=workspace)["id"]
        profile = self.call("project", project=project)["profiles"][0]["id"]
        chat = self.call("new-chat", project=project, request=uuid.uuid4().hex)["id"]
        self.call("send", project=project, chat=chat, profile=profile, request=uuid.uuid4().hex,
                  prompt="Check the workspace", mode="read-only")
        draft = self.call("new-chat", project=project, request=uuid.uuid4().hex)["id"]
        with self.workspace.db() as db:
            db.execute("UPDATE chats SET updated='2099-01-01T00:00:00+00:00' WHERE id=?", (draft,))
        expected = {"project": project, "chat": chat}
        self.assertEqual(self.call("projects", workspace=workspace)["recent"], expected)
        self.assertIsNone(self.call("projects", workspace="principal")["recent"])
        self.assertIsNone(self.call("projects", mobile=True)["recent"])
        self.call("sharing", project=project, remote=True)
        self.assertEqual(self.call("projects", mobile=True)["recent"], expected)

    def test_main_chat_is_stable_after_parallel_activity_and_respects_shared_folders(self):
        project = self.call("add-project", path=str(self.project))["id"]
        public = self.home / "shared"
        public.mkdir()
        self.call("add-folder", project=project, path=str(public))
        folders = self.call("project", project=project)["folders"]
        shared_folder = next(item["id"] for item in folders if item["id"] != project)
        main = self.call("new-chat", project=project, request=uuid.uuid4().hex)["id"]
        parallel = self.call("new-chat", project=project, folder=shared_folder, request=uuid.uuid4().hex)["id"]
        with self.workspace.db() as db:
            db.execute("UPDATE chats SET updated='2099-01-01T00:00:00+00:00' WHERE id=?", (parallel,))
        chats = self.call("project", project=project)["chats"]
        self.assertEqual([(chat["id"], chat["is_primary"]) for chat in chats], [(parallel, False), (main, True)])
        self.call("sharing", project=project, remote=True)
        self.call("folder-sharing", project=project, folder=shared_folder, remote=True)
        self.call("folder-sharing", project=project, folder=project, remote=False)
        visible = self.call("project", mobile=True, project=project)["chats"]
        self.assertEqual([(chat["id"], chat["is_primary"]) for chat in visible], [(parallel, True)])

    def test_workspace_switch_and_project_move_preserve_bots_chats_and_sharing(self):
        legacy = self.call("add-project", path=str(self.project))["id"]
        n1 = self.call("add-workspace", name="Trabalho")["id"]
        igor = self.call("add-workspace", name="Pessoal")["id"]
        self.assertFalse(self.workspace.action({"action": "add-workspace", "name": "trabalho"})["ok"])
        other = self.home / "personal"
        other.mkdir()
        personal = self.call("add-project", path=str(other), workspace=igor)["id"]

        self.assertEqual([p["id"] for p in self.call("projects", workspace="principal")["projects"]], [legacy])
        self.assertEqual(self.call("projects", workspace=n1)["projects"], [])
        self.assertEqual({b["project_id"] for b in self.call("projects", workspace=igor)["bots"]}, {personal})
        self.assertEqual(self.call("projects", mobile=True, catalog=True)["workspaces"], [])

        self.call("add-profile", project=legacy, workspace="principal", name="Revisor N1", provider="codex")
        self.call("sharing", project=legacy, remote=True, write=False)
        chat = self.call("new-chat", project=legacy, request=uuid.uuid4().hex)["id"]
        old_view = self.call("project", project=legacy)
        self.call("move-project", project=legacy, workspace="principal", destination=n1)
        self.assertFalse(self.workspace.action({"action": "project", "project": legacy, "workspace": "principal"})["ok"])
        self.assertFalse(self.workspace.action({"action": "move-project", "project": legacy, "destination": igor},
                                               remote=True)["ok"])
        self.assertFalse(self.workspace.action({"action": "add-project", "path": str(self.project),
                                                "workspace": igor})["ok"])
        self.assertEqual(self.call("projects", workspace="principal")["bots"], [])
        self.assertIn("Revisor N1", [b["name"] for b in self.call("projects", workspace=n1)["bots"]])
        self.assertEqual([w["id"] for w in self.call("projects", mobile=True, catalog=True)["workspaces"]], [n1])
        self.assertEqual(self.call("projects", mobile=True, workspace=igor)["projects"], [])
        self.assertEqual(self.call("project", project=legacy, workspace=n1)["profiles"], old_view["profiles"])
        self.assertEqual(self.call("project", project=legacy, workspace=n1)["chats"][0]["id"], chat)
        self.call("chat", mobile=True, project=legacy, chat=chat, workspace=n1)
        self.call("rename-workspace", workspace=igor, name="Pessoal")
        self.assertEqual(self.call("projects", catalog=True)["workspaces"][-1]["name"], "Pessoal")

    def test_resume_native_claude_but_keep_one_opus_chat(self):
        project = self.call("add-project", path=str(self.project.resolve()))["id"]
        profiles = self.call("project", project=project)["profiles"]
        by_agent = {item["provider"]: item["id"] for item in profiles}
        chat = self.call("new-chat", project=project, request=uuid.uuid4().hex)["id"]
        for provider, prompt in (("claude", "First task"), ("codex", "Second task"), ("claude", "Third task")):
            key = uuid.uuid4().hex
            params = dict(project=project, chat=chat, request=key, mode="read-only",
                          profile=by_agent[provider], prompt=prompt)
            self.call("send", **params)
            self.call("send", **params)
            deadline = time.monotonic() + 5
            while time.monotonic() < deadline:
                turns = self.call("chat", project=project, chat=chat)["turns"]
                if turns[-1]["state"] == "succeeded":
                    break
                time.sleep(.05)
            else:
                self.fail(f"Task did not finish: {turns[-1]}")
        self.assertEqual(len(self.plans), 3)
        first, second, third = (plan["workers"][0] for plan in self.plans)
        self.assertEqual(first["tier"], "standard")
        self.assertNotIn("resume", second)
        self.assertIn("First task", second["task"])
        self.assertEqual(third["resume"], "fake-native")
        self.assertIn("Second task", third["task"])
        self.assertNotIn("Pedido: First task", third["task"])
        self.assertEqual(len(self.call("project", project=project)["chats"]), 1)
        context = self.call("agent-context", project=project, agent=by_agent["claude"])["markdown"]
        self.assertIn("First task", context)
        self.assertIn("Second task", context)
        self.assertIn("Third task", context)
        self.assertEqual(context.count("**Resposta**"), 3)

    def test_mobile_access_is_per_project_and_editing_is_separate(self):
        project = self.call("add-project", path=str(self.project.resolve()))["id"]
        self.assertEqual(self.call("projects", mobile=True)["projects"], [])
        self.call("sharing", project=project, remote=True)
        remote_project = self.call("project", mobile=True, project=project)
        self.assertNotIn("path", remote_project["project"])
        self.assertFalse(remote_project["project"]["remote_write"])
        chat = self.call("new-chat", mobile=True, project=project, request=uuid.uuid4().hex)["id"]
        blocked = self.workspace.action({"action": "send", "project": project, "chat": chat,
                                         "request": uuid.uuid4().hex, "mode": "write",
                                         "profile": remote_project["profiles"][0]["id"], "prompt": "Edit"}, remote=True)
        self.assertFalse(blocked["ok"])
        self.assertEqual(self.plans, [])

    def test_resume_after_disconnect_replays_stream_and_reuses_receipt(self):
        project = self.call("add-project", path=str(self.project.resolve()))["id"]
        profile = self.call("project", project=project)["profiles"][0]["id"]
        chat = self.call("new-chat", project=project, request=uuid.uuid4().hex)["id"]
        cursor = self.call("chat", project=project, chat=chat)["cursor"]
        command = dict(project=project, chat=chat, request=uuid.uuid4().hex, profile=profile,
                       prompt="simulate streaming", mode="read-only")
        initial = self.call("send", **command)
        self.assertFalse(initial["turns"][-1]["result"])
        restarted = AgentWorkspace(self.home / "policy.json")
        until = time.monotonic() + 5
        while time.monotonic() < until:
            page = restarted.action({"action": "chat", "project": project, "chat": chat, "since": cursor})
            if page["turns"] and page["turns"][-1]["partial"].endswith("Working"):
                break
            time.sleep(.025)
        else:
            self.fail("No partial response after reconnect")
        with self.workspace.jobs.db() as db:
            task_id = db.execute("SELECT id FROM tasks WHERE request_id=?", (command["request"],)).fetchone()["id"]
        (self.workspace.jobs.task_folder(task_id) / "release").touch()
        self.assertTrue(restarted.action({"action": "send", **command})["ok"])
        self.assertEqual(len(self.plans), 1)
        until = time.monotonic() + 5
        while time.monotonic() < until:
            completed = self.call("chat", project=project, chat=chat, since=page["cursor"])
            if completed["turns"] and completed["turns"][-1]["state"] == "succeeded":
                break
            time.sleep(.025)
        else:
            self.fail("Missing final update")
        self.assertFalse(completed["reset"])
        self.assertEqual(self.call("chat", project=project, chat=chat, since=completed["cursor"])["turns"], [])

    def test_session_fallback_same_chat_and_explicit_checkpoint(self):
        project = self.call("add-project", path=str(self.project.resolve()))["id"]
        profile = self.call("project", project=project)["profiles"][0]["id"]
        chat = self.call("new-chat", project=project, request=uuid.uuid4().hex)["id"]
        self.call("checkpoint", project=project, chat=chat, fields={"decisions": "Keep old clients compatible."})
        for prompt, model in (("Initialize", None), ("simulate missing native session", "model-b")):
            self.call("send", project=project, chat=chat, request=uuid.uuid4().hex, profile=profile,
                      prompt=prompt, mode="read-only", model=model)
            deadline = time.monotonic() + 5
            while time.monotonic() < deadline:
                page = self.call("chat", project=project, chat=chat)
                if page["turns"][-1]["state"] == "succeeded":
                    break
                time.sleep(.04)
            else:
                self.fail("Turn did not succeed")
        self.assertEqual(len(self.plans), 3)
        workers = [plan["workers"][0] for plan in self.plans]
        self.assertEqual(workers[1]["resume"], "fake-native")
        self.assertEqual(workers[1]["model"], "model-b")
        self.assertNotIn("resume", workers[2])
        self.assertIn("Keep old clients compatible.", workers[2]["task"])
        self.assertTrue(page["turns"][-1]["recovered"])
        context = self.call("agent-context", project=project, agent=profile)["markdown"]
        self.assertEqual(context.count("**Resposta**"), 2)
        self.assertEqual(len(self.call("project", project=project)["chats"]), 1)

    def test_folders_and_board_honor_remote_scope(self):
        project = self.call("add-project", path=str(self.project.resolve()))["id"]
        other = self.home / "private"
        other.mkdir()
        self.call("add-folder", project=project, path=str(other.resolve()), label="Private")
        folders = self.call("project", project=project)["folders"]
        folder = next(item["id"] for item in folders if item["label"] == "Private")
        self.call("primary-folder", project=project, folder=folder)
        local = self.call("new-chat", project=project, request=uuid.uuid4().hex)["id"]
        self.call("sharing", project=project, remote=True)
        visible = self.call("project", project=project, mobile=True)
        self.assertEqual([item["id"] for item in visible["folders"]], [project])
        self.assertFalse(visible["chats"])
        self.assertFalse(self.workspace.action({"action":"chat","project":project,"chat":local}, remote=True)["ok"])
        self.call("folder-sharing", project=project, folder=folder, remote=True, write=False)
        self.call("task-status", project=project, chat=local, closed=True, mobile=True)
        self.assertEqual(self.call("project", project=project, mobile=True)["chats"][0]["state"], "completed")


class AppServerTest(unittest.TestCase):
    def test_approval_protocol_per_turn(self):
        self.approval_protocol(False)

    def test_hosted_protocol_per_turn(self):
        self.approval_protocol(True)

    def approval_protocol(self, hosted):
        for level, policy, reviewer, sandbox in (
            ("ask", "on-request", "user", "readOnly"),
            ("auto", "on-request", "auto_review", "workspaceWrite"),
            ("full", "never", None, "dangerFullAccess")):
            frames = [{"id":1, "result":{}}, {"id":2, "result":{"thread":{"id":"t"}}},
                      {"id":3, "result":{"turn":{"id":"r"}}},
                      {"method":"item/completed","params":{"threadId":"t","turnId":"r",
                        "item":{"type":"agentMessage","id":"a","text":"Teste"}}},
                      {"method":"turn/completed","params":{"threadId":"t","turn":{"id":"r","status":"completed"}}}]
            process=SimpleNamespace(stdin=StringIO(),stdout=StringIO("\n".join(json.dumps(f) for f in frames)))
            with tempfile.TemporaryDirectory() as directory, patch.object(AppServer,"emit"):
                runtime=Path(directory)/"runtime.json"
                runtime.write_text(json.dumps(dict(remote=True,hostedReview=level) if hosted else dict(remote=False,approval=level)),encoding="utf-8")
                args=SimpleNamespace(resume=None,mode="read-only" if level=="ask" and not hosted else "write",
                                     model=None,effort=None,cwd=directory,output=Path(directory)/"result.md",runtime=runtime)
                AppServer(process).run(args,"Teste")
            sent=[json.loads(row) for row in process.stdin.getvalue().splitlines()]
            for method in ("thread/start","turn/start"):
                params=next(row["params"] for row in sent if row["method"]==method)
                self.assertEqual((params["approvalPolicy"],params.get("approvalsReviewer")),(policy,reviewer))
                if method=="turn/start":
                    self.assertEqual(params["sandboxPolicy"]["type"],sandbox)

    def test_approval_consent_is_scoped_and_revocable(self):
        process=SimpleNamespace(stdin=StringIO(),stdout=StringIO(""))
        app=AppServer(process)
        app.thread_id, app.turn_id, app.review="t","r","ask"
        app.tools=SimpleNamespace(runtime={"approval":"ask","remote":False})
        def call(method, **kwargs):
            app.server_request(dict(id=99,method="item/"+method+"/requestApproval",params={"threadId":"t","turnId":"r",**kwargs}))
            return json.loads(process.stdin.getvalue().splitlines()[-1])
        with patch("agent_interactions.ask",return_value={"cancelled":True}) as ask:
            self.assertEqual(call("commandExecution",command="echo teste")["result"],{"decision":"decline"})
            self.assertEqual(call("permissions",permissions={"network":{"enabled":True}})["result"],{"permissions":{},"scope":"turn"})
            ask.return_value={"answers":{"choice":"Permitir uma vez"}}
            self.assertEqual(call("fileChange",grantRoot="C:/demo")["result"]["decision"],"accept")
            self.assertIn("error",call("fileChange",grantRoot="C:/demo",turnId="other"))
            self.assertIn("error",call("commandExecution"))
            ask.return_value={"answers":{"choice":"Permitir neste pedido"}}
            self.assertEqual(call("permissions",permissions={"network":{"enabled":True}})["result"],
                             {"permissions":{"network":{"enabled":True}},"scope":"turn"})

    def test_native_questions_do_not_grant_permissions_and_compaction_waits_for_confirmation(self):
        frames = [
            {'id': 1, 'result': {}}, {'id': 2, 'result': {'thread': {'id': 'thread'}}},
            {'id': 3, 'result': {'turn': {'id': 'turn'}}},
            {'id': 99, 'method': 'item/tool/requestUserInput', 'params': {'threadId': 'thread', 'turnId': 'turn',
                'questions': [{'id': 'database', 'question': 'Qual banco?', 'options': [{'label': 'SQLite'}]}]}},
            {'id': 100, 'method': 'item/permissions/requestApproval', 'params': {'threadId': 'thread', 'turnId': 'turn'}},
            {'method': 'thread/tokenUsage/updated', 'params': {'threadId': 'thread', 'turnId': 'turn',
                'tokenUsage': {'last': {'totalTokens': 170, 'inputTokens': 160, 'outputTokens': 10}, 'modelContextWindow': 200}}},
            {'method': 'item/completed', 'params': {'threadId': 'thread', 'turnId': 'turn',
                'item': {'type': 'agentMessage', 'id': 'answer', 'text': 'Recebido'}}},
            {'method': 'turn/completed', 'params': {'threadId': 'thread', 'turn': {'id': 'turn', 'status': 'completed'}}},
            {'method': 'item/completed', 'params': {'threadId': 'thread', 'item': {'type': 'contextCompaction'}}},
            {'id': 4, 'result': {}},
        ]
        process = SimpleNamespace(stdin=StringIO(), stdout=StringIO('\n'.join(json.dumps(f) for f in frames)))
        with tempfile.TemporaryDirectory() as directory, patch('agent_tools.AgentTools', return_value=SimpleNamespace(runtime={})), \
                patch('agent_interactions.ask', return_value={'answers': {'database': 'SQLite'}, 'cancelled': False}), \
                patch.object(AppServer, 'emit') as emit:
            args = SimpleNamespace(resume=None, mode='read-only', model=None, effort=None, cwd=directory,
                                   output=Path(directory) / 'result.md', runtime=Path(directory) / 'runtime.json')
            AppServer(process).run(args, 'Test')
            sent = [json.loads(row) for row in process.stdin.getvalue().splitlines()]
            answer = next(row for row in sent if row.get('id') == 99)
            self.assertEqual(answer['result']['answers']['database']['answers'], ['SQLite'])
            self.assertIn('error', next(row for row in sent if row.get('id') == 100))
            self.assertIn('thread/compact/start', [row.get('method') for row in sent])
            emit.assert_any_call('context.compaction', state='completed', before=unittest.mock.ANY)

    def test_streamed_item_and_final_result_with_restricted_workspace(self):
        frames = [
            {"id": 1, "result": {}},
            {"id": 2, "result": {"thread": {"id": "prior"}}},
            {"method": "item/agentMessage/delta", "params": {"threadId": "prior", "turnId": "turn",
                                                          "itemId": "answer", "delta": "Hello"}},
            {"id": 3, "result": {"turn": {"id": "turn"}}},
            {"method": "item/completed", "params": {"threadId": "prior", "turnId": "turn",
                       "item": {"type": "agentMessage", "id": "answer", "text": "Hello world"}}},
            {"method": "turn/completed", "params": {"threadId": "prior",
                                                   "turn": {"id": "turn", "status": "completed"}}},
        ]
        process = SimpleNamespace(stdin=StringIO(), stdout=StringIO(
            "\n".join(json.dumps(frame) for frame in frames) + "\n"))
        with tempfile.TemporaryDirectory() as directory, patch.object(AppServer, "emit") as emit:
            result = Path(directory) / "result.md"
            args = SimpleNamespace(resume="prior", mode="write", model="chosen", effort=None,
                                   cwd=directory, output=result)
            AppServer(process).run(args, "Test")
            self.assertEqual(result.read_text(encoding="utf-8"), "Hello world")
            emit.assert_any_call("agent.delta", id="answer", text="Hello")
            sent = [json.loads(line) for line in process.stdin.getvalue().splitlines()]
            self.assertTrue(next(item for item in sent if item["method"] == "thread/resume")["params"]["excludeTurns"])
            params = next(item for item in sent if item["method"] == "turn/start")["params"]
            self.assertEqual(params["approvalPolicy"], "never")
            self.assertEqual(params["sandboxPolicy"]["writableRoots"], [directory])
            self.assertEqual(params["model"], "chosen")

    REFUSAL = "The 'configured' model is not supported when using Codex with a ChatGPT account."

    def refused_model(self, model, rest):
        frames = [{"id": 1, "result": {}}, {"id": 2, "result": {"thread": {"id": "thread"}, "model": "configured"}},
                  {"id": 3, "result": {"turn": {"id": "first"}}},
                  {"method": "turn/completed", "params": {"threadId": "thread", "turn": {
                      "id": "first", "status": "failed", "error": {"message": self.REFUSAL}}}}, *rest]
        process = SimpleNamespace(stdin=StringIO(), stdout=StringIO("\n".join(json.dumps(frame) for frame in frames) + "\n"))
        with tempfile.TemporaryDirectory() as directory, patch.object(AppServer, "emit") as emit:
            result = Path(directory) / "result.md"
            args = SimpleNamespace(resume=None, mode="read-only", model=model, effort=None, cwd=directory, output=result)
            try:
                AppServer(process).run(args, "Test")
                outcome = result.read_text(encoding="utf-8")
            except RuntimeError as error:
                outcome = error
        return outcome, [json.loads(line) for line in process.stdin.getvalue().splitlines()], emit

    def test_model_from_the_codex_settings_refused_by_the_account_gives_way_to_the_default(self):
        outcome, sent, emit = self.refused_model(None, [
            {"id": 4, "result": {"data": [{"model": "other"}, {"model": "default", "isDefault": True}]}},
            {"id": 5, "result": {"turn": {"id": "second"}}},
            {"method": "item/completed", "params": {"threadId": "thread", "turnId": "second",
                "item": {"type": "agentMessage", "id": "answer", "text": "Oi"}}},
            {"method": "turn/completed", "params": {"threadId": "thread", "turn": {"id": "second", "status": "completed"}}}])
        self.assertEqual(outcome, "Oi")
        turns = [item["params"] for item in sent if item["method"] == "turn/start"]
        self.assertEqual([turn.get("model") for turn in turns], [None, "default"])
        self.assertEqual(turns[0]["sandboxPolicy"], turns[1]["sandboxPolicy"])
        emit.assert_any_call("item.completed", item={"id": "model-change", "type": "model_change", "model": "default", "refused": "configured"})

    def test_model_chosen_in_the_agent_is_never_replaced(self):
        outcome, sent, _ = self.refused_model("configured", [])
        self.assertIn("não aceita o modelo configured", str(outcome))
        self.assertEqual(sum(item["method"] == "turn/start" for item in sent), 1)


class ProviderErrorTest(unittest.TestCase):
    def test_exit_code_is_replaced_by_the_reason_the_provider_wrote(self):
        from remote_jobs import provider_error
        with tempfile.TemporaryDirectory() as directory:
            log = Path(directory) / "stderr.log"
            code = "worker exited with status 1"
            self.assertIn("sem explicar", provider_error(code, log))
            log.write_text("\x1b[2m2026-12-13T00:11:16.04Z\x1b[0m ERROR ignored setting\nConta sem acesso. token=abcdef123456\n", encoding="utf-8")
            self.assertEqual(provider_error(code, log), "Conta sem acesso. token=[oculto]")
            self.assertEqual(provider_error("permission denied: Bash", log), "permission denied: Bash")
            self.assertIsNone(provider_error(None, log))


if __name__ == "__main__":
    unittest.main()

