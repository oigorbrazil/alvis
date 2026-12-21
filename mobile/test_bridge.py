import http.client
import json
import secrets
import ssl
import sys
import unittest
import time
from unittest.mock import patch
from bridge import ROOT, Companion, Server, RemoteError

sys.path.insert(0, str(ROOT / 'tests'))
import test_opus_agent


class MobileTest(unittest.TestCase):
    setUp = test_opus_agent.AgentWorkspaceTest.setUp
    call = test_opus_agent.AgentWorkspaceTest.call
    finish_chat = test_opus_agent.AgentWorkspaceTest.finish_chat

    def setup_mobile(self):
        added = self.call("add-agent", path=str(self.project), provider="codex", name="Teste")
        self.key = added["project"]
        self.agent = added["id"]
        self.call("sharing", project=self.key, remote=True)
        self.api = Companion(self.workspace, self.key)

    def test_computer_task_uses_selected_project_and_own_turn(self):
        from pc_relay import RemoteTask, project_token
        self.setup_mobile()
        data = self.call("projects")
        project = next(p for p in data["projects"] if p["id"] == self.key)
        with self.assertRaises(PermissionError):
            RemoteTask(self.workspace, project_token({**project, "path": "other"}))
        task = RemoteTask(self.workspace, project_token(project))
        task.start("responda teste")
        self.addCleanup(task.stop)
        for _ in range(100):
            turn = task.poll()
            if turn["state"] == "succeeded":
                break
            time.sleep(.05)
        self.assertEqual(turn["mode"], "read-only")
        self.assertEqual(turn["state"], "succeeded")
        self.assertEqual(turn["id"], task.request_id)

    def test_hosted_write(self):
        from pc_relay import RemoteTask,project_token
        self.setup_mobile()
        project=next(p for p in self.call("projects")["projects"] if p["id"]==self.key)
        for provider in ("codex","claude"):
            spec=dict(op="create",key=secrets.token_hex(16),name="Novo "+provider,provider=provider)
            for level in ("ask","auto","full"):
                task=RemoteTask(self.workspace,project_token(project))
                task.bind("A",spec)
                with self.assertRaises(PermissionError):
                    task.start("teste",access=level)
                if level=="full":
                    with self.assertRaises(PermissionError):
                        task.start("teste",access="full",ceiling="full")
                task.start("teste",access=level,ceiling=level,confirmed=True)
                self.addCleanup(task.stop)
                for _ in range(120):
                    turn=task.poll()
                    if not task.running:
                        break
                    time.sleep(.05)
                self.assertEqual(turn["state"],"succeeded")
                self.assertEqual(turn["mode"],"write")
                worker=self.plans[-1]["workers"][0]
                self.assertEqual(worker["provider"],provider)
                self.assertEqual(worker["opusRuntime"]["hostedReview"],level)
                self.assertTrue(worker["opusRuntime"]["remote"])

    def test_hosted_agent(self):
        from pc_relay import RemoteTask,project_token
        self.setup_mobile()
        project=next(p for p in self.call("projects")["projects"] if p["id"]==self.key)
        def connect():
            return RemoteTask(self.workspace,project_token(project))
        spec=dict(op="create",key=secrets.token_hex(16),name="Notebook",instructions="Leia.")
        first=connect()
        self.assertEqual(first.bind("A",spec),"Notebook")
        self.assertNotEqual(first.bound,self.agent)
        again=connect()
        again.bind("A",spec)
        self.assertEqual(first.bound,again.bound)
        spec["op"]="send"
        with self.assertRaises(PermissionError):
            connect().bind("B",spec)
        for text in ["Um","Dois"]:
            task=connect()
            task.bind("A",spec)
            self.assertEqual(first.chat,task.chat)
            task.start(text)
            self.addCleanup(task.stop)
            for _ in range(150):
                turn=task.poll()
                if not task.running:
                    break
                time.sleep(.05)
            self.assertEqual(turn["state"],"succeeded")
            self.assertEqual(turn["mode"],"read-only")
        self.assertIn("Um",task.history())
        self.assertIn("Dois",task.history())
        data=self.call("machine-export",agent=first.bound,project=self.key)
        self.assertIn("Dois",data["history"])
        self.assertEqual(len(first.directory("A")),1)
        self.assertEqual(first.directory("B"),[])
        transfer=connect()
        spec=dict(op="create",key=secrets.token_hex(16),name="Novo",instructions="teste",history=data["history"],
                  memories=[dict(inclusion="essential",text="Memória")],pet=dict(mode="pet",coat="sky"))
        transfer.bind("A",spec)
        received=self.call("machine-export",agent=transfer.bound,project=self.key)
        self.assertEqual(received["history"],spec["history"])
        self.assertEqual(received["memories"],spec["memories"])
        self.assertTrue(next(b for b in self.call("projects")["bots"] if b["id"]==transfer.bound)["transferred"])

    def test_hosted_channel_round_trip(self):
        from concurrent.futures import ThreadPoolExecutor
        from types import SimpleNamespace
        import os,queue,pc_relay
        self.setup_mobile()
        p=next(p for p in self.call("projects")["projects"] if p["id"]==self.key)
        def exchange(spec,ceiling="read",consent=False):
            key=secrets.token_bytes(64)
            wires=[queue.Queue(),queue.Queue()]
            def message(host,topic,payload):
                wires[not host].put(payload)
            def receive(host,topic):
                try:
                    return wires[host].get(timeout=.15)
                except queue.Empty:
                    return {}
            def side(host):
                session=SimpleNamespace(host=host,topic="fake",owner="own",agent_access=ceiling,here="a" if host else "b",
                    project_token=pc_relay.project_token(p),verify=lambda *args:None)
                commands=queue.Queue()
                if host:
                    commands.put("visible")
                out=[]
                def receive_output(event):
                    out.append(event)
                    if host and event["tipo"]=="host-approval":
                        commands.put(("yes:" if consent else "no:")+event["id"])
                pc_relay.agent_channel(session,host,key,dict(hosted=spec),commands,receive_output)
                return out
            with patch("bridge.AgentWorkspace",return_value=self.workspace),patch.dict(os.environ,OPUS_MOBILE_POLICY="fake"), \
                    patch.object(pc_relay,"message",message),patch.object(pc_relay,"receive",receive), \
                    patch.object(pc_relay,"publish"), ThreadPoolExecutor(2) as pool:
                origin=pool.submit(side,True)
                answer=pool.submit(side,False).result(15)
                origin.result(15)
                self.assertTrue(answer[-1]["done"])
                return answer[-1]
        key=secrets.token_hex(16)
        text="uma conversa antiga " * 1800
        self.assertEqual(exchange(dict(op="create",key=key,name="Estudo",history=text))["state"],"Pronto")
        self.assertEqual(exchange(dict(op="list"))["agents"][0]["key"],key)
        self.assertEqual(exchange(dict(op="archive",key=key))["text"],text)
        self.assertEqual(exchange(dict(op="send",key=key,prompt="Teste remoto"))["state"],"Concluída")
        self.assertIn("Teste remoto",exchange(dict(op="history",key=key))["text"])
        run=dict(op="run",key=key,access="auto",provider="claude",prompt="Outro provedor")
        self.assertEqual(exchange(run)["state"],"Indisponível")
        self.assertEqual(exchange(run,"auto")["state"],"Concluída")
        self.assertEqual(self.plans[-1]["workers"][0]["provider"],"claude")
        run.update(access="full",provider="codex")
        self.assertEqual(exchange(run,"full")["state"],"Recusado")
        self.assertEqual(exchange(run,"full",True)["state"],"Concluída")
        self.assertEqual(self.plans[-1]["workers"][0]["opusRuntime"]["hostedReview"],"full")

    def test_stop_hosted_write(self):
        from pc_relay import RemoteTask, project_token
        self.setup_mobile()
        project=next(p for p in self.call("projects")["projects"] if p["id"]==self.key)
        task=RemoteTask(self.workspace,project_token(project))
        task.bind("A",dict(op="create",key=secrets.token_hex(16),name="Teste remoto"))
        task.start("wait for stop",access="auto",ceiling="auto")
        self.assertTrue(task.running)
        task.stop()
        for _ in range(100):
            turn=task.poll()
            if turn["state"] not in ("running","stopping","starting"):
                break
            time.sleep(.05)
        self.assertIn(turn["state"],("stopped","cancelled","canceled","interrupted","failed"))

    def test_computer_task_stop(self):
        from pc_relay import RemoteTask, project_token
        self.setup_mobile()
        project = next(p for p in self.call("projects")["projects"] if p["id"] == self.key)
        task = RemoteTask(self.workspace, project_token(project))
        task.start("wait for stop")
        self.assertTrue(task.running)
        task.stop()
        for _ in range(100):
            turn = task.poll()
            if turn["state"] not in ("running", "stopping", "starting"):
                break
            time.sleep(.05)
        self.assertIn(turn["state"], ("stopped", "cancelled", "canceled", "interrupted", "failed"))

    def test_pairing(self):
        self.setup_mobile()
        server = Server("127.0.0.1", self.api)
        server.start()
        self.addCleanup(server.end)
        invite = server.invite
        ctx = ssl.create_default_context(cadata=ssl.get_server_certificate(("127.0.0.1", server.server_port)))
        def post(token, action):
            client = http.client.HTTPSConnection("127.0.0.1", server.server_port, context=ctx, timeout=5)
            client.request("POST", "/opus", json.dumps({"action": action}), {
                "Content-Type": "application/json", "Authorization": "Bearer " + token})
            response = client.getresponse()
            data = json.loads(response.read())
            client.close()
            return response.status, data
        self.assertEqual(post("", "catalog")[0], 401)
        self.assertEqual(post(invite, "catalog")[0], 401)
        token = post(invite, "pair")[1]["token"]
        self.assertEqual(post(invite, "pair")[0], 401)
        self.assertEqual(post(token, "catalog")[0], 200)
        self.assertEqual(post(token, "disconnect")[0], 200)
        self.assertEqual(post(token, "catalog")[0], 410)

    def test_scope(self):
        self.setup_mobile()
        catalog = self.api.request({"action":"catalog"})
        self.assertIn(self.agent, [a["id"] for a in catalog["agents"]])
        self.assertNotIn(str(self.home), str(catalog))
        for action in ["connector","sharing","data","edit-agent","backup","review","attach"]:
            with self.assertRaises(RemoteError):
                self.api.request({"action":action})
        with self.assertRaises(RemoteError):
            self.api.request({"action":"chat","chat":"unknown"})
        self.call("sharing", project=self.key, remote=False)
        with self.assertRaises(RemoteError):
            self.api.request({"action":"catalog"})

    def test_project_permissions(self):
        self.setup_mobile()
        for action in ("files", "agent-save", "agent-settings", "notes", "routines", "review"):
            with self.assertRaises(RemoteError):
                self.api.request(dict(action=action, agent=self.agent, name="Test", op="list"))
        self.api.permissions={"manage"}
        call=self.api.request
        (self.project / "Example.md").write_text("hello")
        (self.project / ".env").write_text("private")
        self.assertEqual(call(dict(action="files"))["entries"],[dict(name="Example.md",dir=False)])
        self.assertEqual(call(dict(action="files",path="Example.md"))["text"],"hello")
        for path in ("../outside", "..", ".env", "a/b", "C:/Test", "Example.md:secret", "Example.md/.."):
            with self.assertRaises(RemoteError):
                call(dict(action="files",path=path))
        agent=call(dict(action="agent-save",name="Novo",provider="claude"))["id"]
        a=call(dict(action="agent-settings",agent=agent))
        update=dict(action="agent-save",agent=agent,revision=a["revision"],name="Revisão",instructions="Revise")
        call(update)
        with self.assertRaises(RemoteError):
            call(update)
        self.assertEqual(call(dict(action="agent-settings",agent=agent))["instructions"],"Revise")
        self.assertIn("Revisão",call(dict(action="context",agent=agent))["markdown"])

    def test_switch_and_questions(self):
        self.setup_mobile()
        self.api.permissions={"manage"}
        call=self.api.request
        chat=secrets.token_hex(16)
        request=secrets.token_hex(16)
        claude=next(ai for ai in call(dict(action="catalog"))["ais"] if ai["provider"]=="claude")
        model=claude["models"][0]["id"]
        body=dict(action="task",agent=self.agent,chat=chat,request=request,prompt=":ask-native:",provider="claude",model=model)
        for invalid in [dict(edit=True), dict(provider="invalid"),dict(model="invalid")]:
            with self.assertRaises(RemoteError):
                call({**body,**invalid})
        call(body)
        deadline=time.monotonic()+5
        while time.monotonic()<deadline:
            turn=call(dict(action="chat",chat=chat))["turns"][-1]
            if turn["questions"]:
                break
            time.sleep(.05)
        self.assertEqual((turn["provider"],turn["model"]),("claude", model))
        entry=call(dict(action="catalog"))["chats"][0]
        self.assertEqual((entry["agent_id"],entry["state"]),(self.agent,"needs_input"))
        answer=dict(action="answer",chat=chat,request=request,interaction=turn["questions"][0]["id"])
        with self.assertRaises(RemoteError):
            call(dict(answer,answers={"choice":"Permitir sempre"}))
        call(dict(answer,answers={"choice":"SQLite"}))
        self.finish_chat(self.key,chat)
        call(dict(action="send",chat=chat,request=secrets.token_hex(16),provider="codex",prompt="Continue"))
        self.finish_chat(self.key,chat)
        history=call(dict(action="chat",chat=chat))
        self.assertEqual([t["provider"] for t in history["turns"]],["claude","codex"])
        self.assertEqual(len(call(dict(action="catalog"))["chats"]),1)
        call(dict(action="rename-chat",chat=chat,title="Consulta"))
        call(dict(action="pin-chat",chat=chat,pinned=True))
        call(dict(action="task-status",chat=chat,closed=True))
        entry=call(dict(action="catalog"))["chats"][0]
        self.assertEqual((entry["title"],entry["pinned"],entry["state"]),("Consulta",True,"completed"))

    def test_a_message_joins_the_work_only_with_the_right_to_it(self):
        self.setup_mobile()
        self.call("sharing", project=self.key, remote=True, write=True)
        call, chat = self.api.request, secrets.token_hex(16)
        def until(ready):
            deadline = time.monotonic() + 20
            while time.monotonic() < deadline:
                page = call(dict(action="chat", chat=chat))
                if ready(page):
                    return page
                time.sleep(.03)
            self.fail(page)
        def say(prompt, **body):
            return call(dict(action="send", chat=chat, request=secrets.token_hex(16), prompt=prompt, **body))
        def release():
            with self.workspace.db() as db:
                for row in db.execute("SELECT task_id FROM turns").fetchall():
                    (self.workspace.jobs.task_folder(row[0]) / "release").touch()
        def ended(turns):
            return until(lambda page: len(page["turns"]) == turns and all(t["state"] == "succeeded" for t in page["turns"]) and not page["queued"])
        call(dict(action="new", agent=self.agent, chat=chat))
        # Its own request: the message joins it. Without asking to join, it waits.
        say(":guided: ajuste")
        until(lambda page: page["guides"])
        say("use o prazo novo", steer=True)
        page = until(lambda page: page["turns"][0]["steers"])
        self.assertEqual((page["turns"][0]["steers"], page["turns"][0]["state"], page["queued"], page["steering"]), (["use o prazo novo"], "running", 0, []))
        self.assertEqual(say("depois")["queued"], 1)
        release()
        ended(2)
        # One made on the computer, with a model of its own: only with management.
        model = next(ai for ai in call(dict(action="catalog"))["ais"] if ai["provider"] == "codex")["models"][0]["id"]
        def desktop(**body):
            self.call("send", project=self.key, chat=chat, profile=self.agent, request=secrets.token_hex(16), prompt=":guided: ajuste", **body)
            deadline = time.monotonic() + 20
            while not self.call("chat", project=self.key, chat=chat)["guides"]:
                self.assertLess(time.monotonic(), deadline)
                time.sleep(.03)
        desktop(mode="read-only", model=model)
        self.assertFalse(call(dict(action="chat", chat=chat))["guides"])
        self.assertEqual(say("sem acesso", steer=True)["queued"], 1)
        self.api.permissions = {"manage"}
        say("com acesso", steer=True)
        self.assertEqual(until(lambda page: page["turns"][-1]["steers"])["turns"][-1]["steers"], ["com acesso"])
        release()
        ended(4)
        # An edit under way takes words only from a phone that may edit, and only when it says so.
        desktop(mode="write")
        self.assertFalse(call(dict(action="chat", chat=chat))["guides"])
        self.api.permissions = {"manage", "write"}
        self.assertTrue(call(dict(action="chat", chat=chat))["guides"])
        self.assertEqual(say("só leitura", steer=True)["queued"], 1)
        say("na edição", steer=True, edit=True)
        self.assertEqual(until(lambda page: page["turns"][-1]["steers"])["turns"][-1]["steers"], ["na edição"])
        release()
        ended(6)

    def test_edit_per_request_and_scope(self):
        self.setup_mobile()
        self.call("sharing",project=self.key,remote=True,write=True)
        call=self.api.request
        chat=secrets.token_hex(16)
        call(dict(action="new",agent=self.agent,chat=chat))
        send=dict(action="send",chat=chat,request=secrets.token_hex(16),edit=True,prompt="Teste")
        with self.assertRaises(RemoteError):
            call(send)
        self.api.permissions={"write"}
        call(send)
        self.finish_chat(self.key,chat)
        self.assertEqual(call(dict(action="chat",chat=chat))["turns"][-1]["mode"],"write")
        self.call("sharing",project=self.key,remote=True,write=False)
        with self.assertRaises(RemoteError):
            call(dict(send,request=secrets.token_hex(16)))
        with self.workspace.db() as db:
            db.execute("UPDATE turns SET private=1 WHERE chat_id=?",(chat,))
        self.api.permissions={"manage"}
        self.assertEqual(call(dict(action="catalog"))["chats"],[])
        with self.assertRaises(RemoteError):
            call(dict(action="context",agent=self.agent))

    def test_personal_notebook(self):
        import knowledge_library as k
        root = self.home / "vault"
        root.mkdir()
        def phone(op, **kw):
            return self.api.request(dict(action="notebook", op=op, **kw))
        def desktop(op, **kw):
            return self.call("notebook", op=op, **kw)
        with patch.object(k.brain, "brain_path", return_value=root):
            # No project or agent exists yet.
            self.assertEqual(desktop("list")["total"], 0)
            self.setup_mobile()
            for grants in (set(), {"notebooks"}, {"manage","write"}):
                self.api.permissions=grants
                with self.assertRaises(RemoteError):
                    phone("list")
            self.api.permissions={"notebook"}
            with self.assertRaises(RemoteError):
                self.api.request(dict(action="notes",op="list"))
            args=dict(title="Reunião", text="- [ ] Revisão\n", id="a"*32+".md", pinned=True)
            note = desktop("record", **args)
            self.assertEqual(phone("record", **args)["id"], note["id"])
            self.assertEqual(phone("read", id=note["id"])["text"], args["text"])
            self.assertTrue(phone("list", query="revisao")["entries"][0]["pinned"])
            for name in ("../../perfil.md", "a"*24+"/../../perfil.md", "other/note.md"):
                with self.assertRaises(RemoteError):
                    phone("read", id=name)
            change = dict(id=note["id"], revision=note["revision"], title="Entregas", text="- [x] Revisão", archived=True)
            edited = phone("update", **change)
            self.assertEqual(desktop("list")["total"], 0)
            self.assertEqual(desktop("list", archived=True)["entries"][0]["title"], "Entregas")
            with self.assertRaises(RemoteError):
                phone("update", **change)
            phone("update", **{**change,"archived":False,"revision":edited["revision"]})
            self.assertEqual(desktop("list")["total"], 1)
            brain = k.KnowledgeLibrary(self.workspace.jobs.policy_path)
            rows = brain.action(dict(kind="notes",action="list"))["value"]["entries"]
            self.assertEqual(len(rows),1)
            self.assertEqual(rows[0]["title"], "Entregas")
            read = brain.action(dict(kind="notes",action="read",id=rows[0]["id"]))["value"]
            brain.action(dict(kind="notes",action="update",id=rows[0]["id"],revision=read["revision"],text="Manual"))
            self.assertEqual(phone("read", id=note["id"])["text"], "Manual")

    def test_notebook_folders_keep_markdown_paths_and_mobile_edits(self):
        import knowledge_library as k
        root = self.home / "vault"
        root.mkdir()
        self.setup_mobile()
        self.api.permissions = {"notebook"}
        def notes(op, **fields):
            return self.call("notebook", op=op, **fields)
        def reject(op, **fields):
            self.assertFalse(self.workspace.action({"action":"notebook", "op":op, **fields})["ok"])
        with patch.object(k.brain, "brain_path", return_value=root):
            parent = notes("create-folder", name="Projetos")["id"]
            child = notes("create-folder", name="Ações", parent=parent)["id"]
            reject("create-folder", name="ações", parent=parent)
            reject("create-folder", name="C:/Windows")
            reject("move-folder", folder=parent, parent=child)
            reject("remove-folder", folder=parent)
            a = notes("record", id="4"*32+".md", title="Viagem", text="- [ ] Passagens", folder=child)
            self.assertEqual(notes("list", folder=parent)["total"], 0)
            self.assertEqual(notes("list", folder=child, catalog=True)["total"], 1)
            self.assertEqual(notes("list", checklists=True)["total"], 1)
            self.assertFalse(notes("list", catalog=True)["hasArchived"])
            self.assertEqual(notes("list", folder="", query="passagens")["total"], 0)
            self.assertEqual(notes("list", query="passagens")["total"], 1)
            reject("remove-folder", folder=child)
            notes("rename-folder", folder=child, name="Tarefas")
            notes("move-folder", folder=child, parent="")
            self.assertEqual(notes("list", catalog=True)["folders"][child]["name"], "Tarefas")
            fresh = self.api.request(dict(action="notebook", op="update", id=a["id"], revision=a["revision"],
                                          title="Viagem", text="Passagens compradas"))
            self.assertEqual(fresh["folder"], child)
            reject("update", id=a["id"], revision=a["revision"], title="Desatualizada", folder=parent)
            reject("update", id=a["id"], revision=fresh["revision"], title="Inválida", folder="../")
            moved = notes("update", id=a["id"], revision=fresh["revision"], title=fresh["title"],
                          text=fresh["text"], folder=parent)
            self.assertEqual(moved["id"], a["id"])
            self.assertEqual(notes("read", id=a["id"])["folder"], parent)
            self.assertEqual(notes("list", checklists=True)["total"], 0)
            notes("update", id=a["id"], revision=moved["revision"], title="Viagem", text=moved["text"], archived=True)
            self.assertTrue(notes("list", catalog=True)["hasArchived"])
            reject("remove-folder", folder=parent)
            notes("remove-folder", folder=child)
            self.assertEqual(len(list(root.rglob("*.md"))), 1)

    def test_notebook_legacy_notes_and_duplicate_titles(self):
        import knowledge_library as k
        self.setup_mobile()
        self.api.permissions = {"notes"}
        root = self.home / "notebook-vault"
        root.mkdir()
        def call(op, **fields):
            return self.api.request(dict(action="notebook", op=op, **fields))
        with patch.object(k.brain, "brain_path", return_value=root):
            first = call("record", id="1"*32+".md", title='Ideia "A"', text="Teste")
            second = call("record", id="2"*32+".md", title='Ideia "A"', text="Outra")
            self.assertNotEqual(first["id"], second["id"])
            self.assertEqual(first["title"], 'Ideia "A"')
            with self.assertRaises(RemoteError):
                call("record", id="2"*32+".md", title="Diferente", text="Não sobrescrever")
            folder=root/"10-Projetos"/"alvis"
            old=folder/"agentes"/("a"*24)
            old.mkdir(parents=True)
            (folder/"anotacoes"/first["id"]).rename(old/first["id"])
            legacy="a"*24+"/"+first["id"]
            self.assertEqual(call("list")["total"], 2)
            self.assertEqual(call("read", id=legacy)["text"], "Teste")
            result=call("update", id=legacy, revision=first["revision"], title="Anterior", text="Novo")
            self.assertEqual(result["id"],legacy)
            self.assertEqual(call("read",id=legacy)["text"],"Novo")
            self.assertEqual(call("read", id=second["id"])["text"], "Outra")
            with self.assertRaises(RemoteError):
                call("update", id=first["id"], revision=first["revision"], text="a"*40001)
            with self.assertRaises(RemoteError):
                call("record", id="../outside.md", title="Não gravar", text="Teste")
            self.assertEqual(len(list(root.rglob("*.md"))), 2)

    def test_notes_and_routines(self):
        import knowledge_library
        self.setup_mobile()
        self.api.permissions={"manage","notes"}
        call=self.api.request
        root=self.home/"vault"
        (root/"00-Inbox").mkdir(parents=True)
        with patch.object(knowledge_library.brain,"brain_path",return_value=root):
            note=call(dict(action="notes",op="record",title="Teste",text="Antes"))
            self.assertEqual(call(dict(action="notes",op="list"))["entries"][0]["id"],note["id"])
            old=call(dict(action="notes",op="read",id=note["id"]))
            update=dict(action="notes",op="update",id=note["id"],revision=old["revision"],text="Depois")
            call(update)
            with self.assertRaises(RemoteError):
                call(update)
            with self.assertRaises(RemoteError):
                call(dict(action="notes",op="read",id="../other.md"))
        routine=call(dict(action="routines",op="create",name="Teste",prompt="Relatório",agent=self.agent,
                          preset="weekdays",hour=11,minute=15))["id"]
        for op in ("pause","resume"):
            call(dict(action="routines",op=op,id=routine))
            self.assertEqual(call(dict(action="routines",op="list"))["entries"][0]["enabled"],op=="resume")

    def test_conversation(self):
        self.setup_mobile()
        for task in (False,True):
            chat = secrets.token_hex(16)
            if not task:
                self.api.request(dict(action="new", chat=chat, agent=self.agent))
            body = dict(action="task" if task else "send", chat=chat, agent=self.agent,
                        request=secrets.token_hex(16), prompt="test", mode="write")
            self.api.request(body)
            self.finish_chat(self.key, chat)
            self.api.request(body)
            page = self.api.request(dict(action="chat",chat=chat))
            self.assertEqual(len(page["turns"]),1)
            self.assertTrue(page["turns"][0]["mobile"])
            self.assertTrue(page["turns"][0]["result"])
            self.assertEqual(self.api.request({"action":"catalog"})["chats"][0]["task"],task)
            with self.workspace.db() as db:
                self.assertEqual(db.execute("select mode from turns where chat_id=?", (chat,)).fetchone()[0], "read-only")
                db.execute("update turns set private=1 where chat_id=?", (chat,))
            with self.assertRaises(RemoteError):
                self.api.request(dict(action="chat",chat=chat))


if __name__ == "__main__":
    unittest.main()
