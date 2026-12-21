"""Chat -> real task entry point -> strict runner, with only the provider CLI faked."""
import contextlib
import copy
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
import uuid
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = ROOT / 'skills/coding/scripts'
sys.path.insert(0, str(SCRIPTS))
import automation_task
import orchestrate as runner
from agent_workspace import AgentWorkspace


class ManagedRunnerTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix='opus-managed-runner-')
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.project = self.root / 'project'
        self.project.mkdir()
        self.policy = self.root / 'policy.json'
        policy = copy.deepcopy(runner.DEFAULT_POLICY)
        policy['trust']['cwdRoots'] = [str(self.project)]
        self.policy.write_text(json.dumps(policy), encoding='utf-8')
        environment = mock.patch.dict(os.environ, {
            'CODING_OPUS_HOME': str(self.root / 'home'), 'CODING_OPUS_POLICY': str(self.policy),
            'CODING_OPUS_AUTO_SETUP': '0', 'CODING_OPUS_TERMINALS': '0',
            'CODEX_HOME': str(self.root / 'codex'), 'CLAUDE_CONFIG_DIR': str(self.root / 'claude'),
        })
        environment.start(); self.addCleanup(environment.stop)

    def envelope(self, provider='codex'):
        return {'version': 1, 'strategy': 'economy', 'maxConcurrent': 1, 'budget': {'maxCalls': 1},
                'workers': [{'id': 'remote', 'provider': provider, 'mode': 'read-only', 'tier': 'standard',
                             'cwd': str(self.project), 'task': 'Teste do chat',
                             'opusRuntime': {'home': str(self.root / 'agent-workspace'), 'policy': str(self.policy),
                                             'project': 'project', 'agent': 'owner', 'chat': 'chat',
                                             'mode': 'read-only', 'remote': False, 'private': True, 'attachments': []}}]}

    def test_internal_envelope_is_separated_without_loosening_public_plan_validation(self):
        original = self.envelope()
        path = self.root / 'plan.json'; path.write_text(json.dumps(original), encoding='utf-8')
        with self.assertRaisesRegex(runner.PlanError, 'unknown fields: opusRuntime'):
            runner.validate_plan(original, path, runner.load_policy(self.policy), policy_path=self.policy)
        def validate(execution_path, *args, **kwargs):
            clean = runner.read_json(execution_path)
            normalized = runner.validate_plan(clean, execution_path, runner.load_policy(self.policy), policy_path=self.policy)
            self.assertEqual(normalized['workers'][0]['provider'], 'codex')
            self.assertNotIn('opusRuntime', clean['workers'][0])
            runtime = runner.read_json(Path(os.environ['OPUS_AGENT_RUNTIME']))
            self.assertTrue(runtime['private'])
            self.assertEqual(runtime['interactionDir'], str(self.root / 'interactions'))
            return 0
        with mock.patch.object(sys, 'argv', ['automation_task.py', str(self.root), str(self.policy), '--provider', 'codex']), \
                mock.patch.dict(os.environ, {'OPUS_AGENT_RUNTIME': 'unrelated-runtime'}), \
                mock.patch.object(runner, 'run_batch', side_effect=validate):
            self.assertEqual(automation_task.main(), 0)
            self.assertEqual(os.environ['OPUS_AGENT_RUNTIME'], 'unrelated-runtime')
        self.assertEqual(runner.read_json(path), original)

    def test_invalid_or_cross_workspace_metadata_never_starts_a_worker(self):
        for invalid in [None, [], {}, {**self.envelope()['workers'][0]['opusRuntime'], 'policy': str(self.root / 'other.json')},
                        {**self.envelope()['workers'][0]['opusRuntime'], 'mode': 'write'},
                        {**self.envelope()['workers'][0]['opusRuntime'], 'remote': 'false'}]:
            plan = self.envelope(); plan['workers'][0]['opusRuntime'] = invalid
            (self.root / 'plan.json').write_text(json.dumps(plan), encoding='utf-8')
            with self.subTest(runtime=invalid), mock.patch.object(sys, 'argv', ['automation_task.py', str(self.root), str(self.policy), '--provider', 'codex']), \
                    mock.patch.object(runner, 'run_batch') as run, contextlib.redirect_stderr(io.StringIO()):
                self.assertEqual(automation_task.main(), 2)
                run.assert_not_called()

    def test_chat_reaches_the_real_runner_for_codex_and_claude(self):
        # Preserve the production launcher and run_batch. Substitute only the CLI
        # command in its child process, so a schema rejection cannot be bypassed.
        fixture = self.root / 'provider_fixture.py'
        fixture.write_text('''import json,os,sys\nfrom pathlib import Path\nsys.path.insert(0, ''' + repr(str(SCRIPTS)) + ''')
from automation_task import main,runner
def command(worker,cwd,worker_dir,*args,**kwargs):
 runtime=json.loads(Path(os.environ['OPUS_AGENT_RUNTIME']).read_text(encoding='utf-8'))
 assert runtime['mode']==worker['mode']=='read-only'
 assert runtime['interactionDir'].endswith('interactions')
 return [sys.executable,''' + repr(str(ROOT / 'tests/fake_cli.py')) + ''','say','Resposta de '+worker['provider']],True,'text',worker_dir/'result.md'
runner.build_invocation=command
runner.refuse_low_quota_for_plan=lambda *args:None
runner.codex_quota=lambda *args,**kwargs:{}
raise SystemExit(main())
''', encoding='utf-8')
        real_popen = subprocess.Popen
        children = []
        def launch(command, *args, **kwargs):
            if len(command) > 1 and Path(command[1]).name == 'automation_task.py':
                command = [command[0], str(fixture), *command[2:]]
            child = real_popen(command, *args, **kwargs); children.append(child)
            return child
        def reap():
            for child in children:
                if child.poll() is None: child.kill()
                child.wait(timeout=5)
        self.addCleanup(reap)
        workspace = AgentWorkspace(self.policy)
        added = workspace.action({'action': 'add-agent', 'name': 'Revisão', 'provider': 'codex', 'path': str(self.project)})
        self.assertTrue(added['ok'], added)
        project = added['project']
        chat = workspace.action({'action': 'new-chat', 'project': project, 'agent': added['id'], 'request': uuid.uuid4().hex})['id']
        profiles = workspace.action({'action': 'project', 'project': project})['profiles']
        with mock.patch('remote_jobs.subprocess.Popen', side_effect=launch):
            for provider in ('codex', 'claude'):
                profile = next(p for p in profiles if p['provider'] == provider)
                page = workspace.action({'action': 'send', 'project': project, 'chat': chat, 'profile': profile['id'],
                                         'prompt': 'Teste de '+provider, 'mode': 'read-only', 'request': uuid.uuid4().hex})
                self.assertTrue(page['ok'], page)
                deadline = time.monotonic() + 25
                while time.monotonic() < deadline:
                    page = workspace.action({'action': 'chat', 'project': project, 'chat': chat})
                    self.assertTrue(page['ok'], page)
                    turn = page['turns'][-1]
                    if turn['state'] not in ('starting', 'running', 'stopping', 'needs_input'): break
                    time.sleep(.05)
                self.assertEqual(turn['state'], 'succeeded', turn)
                self.assertIn('Resposta de '+provider, turn['result'])
                folder = next(f for f in (self.root / 'agent-workspace/runner/tasks').iterdir()
                              if 'Teste de '+provider in runner.read_json(f / 'plan.json')['workers'][0]['task'].rsplit('Pedido atual', 1)[1])
                sent = runner.load_task(runner.read_json(folder / 'execution-plan.json')['workers'][0], folder)
                prompt = (folder / 'run/workers/remote/prompt.txt').read_text(encoding='utf-8')
                self.assertIn(runner.WORKER_CONTRACT, sent)
                self.assertNotIn(runner.WORKER_CONTRACT, prompt)
                self.assertIn(runner.CHAT_CONTRACT, prompt)
                if provider == 'codex':
                    # A first message arrives alone, without an objective or a Git report about itself.
                    self.assertNotIn('Objetivo:', prompt)
                    self.assertNotIn('Git status', prompt)
        self.assertEqual(len(page['turns']), 2)
        for path in workspace.jobs.home.rglob('execution-plan.json'):
            self.assertNotIn('opusRuntime', runner.read_json(path)['workers'][0])
            self.assertIn('opusRuntime', runner.read_json(path.with_name('plan.json'))['workers'][0])

    def test_replies_lose_only_a_trailing_worker_handoff(self):
        from agent_conversation import split_result
        marker = '\n<opus-checkpoint>{"pending": "Revisar"}</opus-checkpoint>'
        handoff = '\n\n**STATUS:** NEEDS_CONTEXT\nSUMMARY: Falta a tarefa.'
        for text, visible, report in (
                ('Oi! Como posso ajudar?' + handoff, 'Oi! Como posso ajudar?', {}),
                ('Feito.' + handoff + marker, 'Feito.', {'pending': 'Revisar'}),
                ('Feito.' + marker + handoff, 'Feito.', {'pending': 'Revisar'}),
                ('STATUS: DONE\nSUMMARY: Tudo pronto.', 'Tudo pronto.', {}),
                ('STATUS: DONE é a última linha do relatório.', 'STATUS: DONE é a última linha do relatório.', {}),
                ('STATUS: BLOCKED\nSUMMARY: exemplo\n\nEsse é o formato.', 'STATUS: BLOCKED\nSUMMARY: exemplo\n\nEsse é o formato.', {}),
                ('', '', {}), (None, None, {})):
            with self.subTest(text=text):
                self.assertEqual(split_result(text), (visible, report))
                if text:  # Replies saved on Windows keep its line endings.
                    self.assertEqual(split_result(text.replace('\n', '\r\n')), (visible.replace('\n', '\r\n'), report))

    @unittest.skipUnless(os.name == 'nt', 'Windows consoles')
    def test_background_programs_share_one_hidden_console(self):
        probe = ("import ctypes;k=ctypes.windll.kernel32;h=k.GetConsoleWindow();"
                 "print(bool(k.GetConsoleCP()), bool(ctypes.windll.user32.IsWindowVisible(h)))")
        parent = 'import subprocess,sys;sys.stdout.write(subprocess.run([sys.executable,"-c",sys.argv[1]],capture_output=True,text=True).stdout)'
        result = subprocess.run([sys.executable, '-c', parent, probe], capture_output=True, text=True,
                                creationflags=runner.BACKGROUND_FLAGS)
        self.assertEqual(result.stdout.split(), ['True', 'False'])


if __name__ == '__main__': unittest.main()
