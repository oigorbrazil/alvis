"""Regression coverage for a single conversation across two providers and devices."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import suppress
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
from agent_relay import OpusRelay, RelayError
from agent_device import AgentDevice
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

        def launch(folder, _identity):
            self.plans.append(json.loads((folder / "plan.json").read_text(encoding="utf-8")))
            child = subprocess.Popen([sys.executable, str(ROOT / "tests/fake_remote_runner.py"), str(folder)],
                                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                     creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)

            def reap():
                if child.poll() is None:
                    child.kill()
                with suppress(OSError):
                    child.wait(timeout=5)

            self.addCleanup(reap)
            return child

        self.workspace = AgentWorkspace(self.home / "policy.json", launch=launch)

    def call(self, action, mobile=False, **body):
        result = self.workspace.action({"action": action, **body}, remote=mobile)
        self.assertTrue(result["ok"], result)
        return result

    def finish_chat(self, project, chat):
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            page = self.call("chat", project=project, chat=chat)
            if page["turns"][-1]["state"] == "succeeded":
                return
            time.sleep(.05)
        self.fail("Reply did not finish")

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
        self.assertEqual(len(TOOLS), 3)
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
        self.assertEqual(len(responses[1]['result']['tools']), 3)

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
            if page["turns"] and page["turns"][-1]["partial"] == "Working":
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

    def test_windows_autostart_controls_only_its_own_shortcut(self):
        path = self.home / "Startup" / "Opus Agent.vbs"
        device = AgentDevice(self.home / "policy.json", self.workspace, startup_path=path)
        self.assertTrue(device.action({"action":"autostart", "enabled":True})["autostart"])
        self.assertIn("Wscript.Shell", path.read_text(encoding="utf-16"))
        self.assertFalse(device.action({"action":"autostart", "enabled":False})["autostart"])
        path.write_text("Unrelated", encoding="utf-16")
        self.assertFalse(device.action({"action":"autostart", "enabled":True})["ok"])
        self.assertEqual(path.read_text(encoding="utf-16"), "Unrelated")


class OpusRelayTest(unittest.TestCase):
    def test_verified_account_pairs_once_and_owns_remote_requests(self):
        with tempfile.TemporaryDirectory() as directory:
            email = "owner@example.org"
            sent = []
            relay = OpusRelay(Path(directory), lambda address, code: sent.append((address, code)))
            relay.request_code(email, "local")
            self.assertEqual(sent[0][0], email)
            code = sent[0][1]
            token = relay.verify(email, code, "local")
            with self.assertRaises(RelayError):
                relay.verify(email, code, "local")
            code = relay.pairing(relay.account(token))
            host = relay.pair(code, "PC", "local")
            with self.assertRaises(RelayError):
                relay.pair(code, "Other PC", "local")
            relay.host(host["token"], seen=True)
            self.assertTrue(relay.devices(email)[0]["online"])
            self.assertEqual(relay.devices("other@example.org"), [])
            with self.assertRaises(RelayError):
                relay.forward("other@example.org", host["id"], {"action": "projects"}, token)
            with ThreadPoolExecutor(max_workers=1) as executor:
                request = executor.submit(relay.forward, email, host["id"], {"action": "projects"}, token)
                job = relay.poll(host["token"])
                self.assertEqual(job["command"], {"action": "projects"})
                relay.complete(host["token"], job["id"], {"ok": True, "projects": []})
                self.assertEqual(request.result(timeout=2), {"ok": True, "projects": []})
            relay.revoke(email, host["id"])
            with self.assertRaises(RelayError):
                relay.host(host["token"])


class AppServerTest(unittest.TestCase):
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
            emit.assert_any_call('context.compaction', state='completed')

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


if __name__ == "__main__":
    unittest.main()

