import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'skills/coding/scripts'))
import agent_steps
from agent_codex import step_fields
from agent_steps import answer_after, current_step, turn_steps, turn_story


class AgentStepsTest(unittest.TestCase):
    def test_pet_uses_last_running_step_only(self):
        steps = [{"state": "running", "kind": "read"}, {"state": "running", "kind": "search"},
                 {"state": "done", "kind": "write"}]
        self.assertEqual(agent_steps.active_step(steps)["kind"], "search")
        self.assertIsNone(agent_steps.active_step(steps[-1:]))

    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix='opus-steps-'); self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.cwd = 'C:\\Users\\ana maria\\projeto'
        (self.folder / 'plan.json').write_text(json.dumps({'workers': [{'cwd': self.cwd}]}), encoding='utf-8')
        self.log = self.folder / 'run/workers/remote/stdout.log'; self.log.parent.mkdir(parents=True)

    def write(self, *events):
        with self.log.open('a', encoding='utf-8') as handle:
            handle.writelines(json.dumps(event, ensure_ascii=False) + '\n' for event in events)

    def claude(self, identity, name, data, **extra):
        return {'type': 'assistant', 'message': {'content': [{'type': 'tool_use', 'id': identity, 'name': name, 'input': data}]}, **extra}

    def result(self, identity, error=False, content='conteúdo secreto do arquivo'):
        return {'type': 'user', 'message': {'content': [{'type': 'tool_result', 'tool_use_id': identity, 'is_error': error, 'content': content}]}}

    def labels(self, state='succeeded'):
        return [' '.join(filter(None, (step['text'], step['detail']))) for step in turn_steps(self.folder, state)[0]]

    def test_claude_steps_follow_the_log_as_it_grows(self):
        self.write(self.claude('1', 'Read', {'file_path': self.cwd + '\\src\\app.py'}))
        steps, count = turn_steps(self.folder, 'running')
        self.assertEqual((current_step(steps), count), ('Lendo src/app.py', 1))
        self.write(self.result('1'), self.claude('2', 'Grep', {'pattern': 'def soma', 'path': self.cwd + '\\src'}), self.result('2'),
                   self.claude('3', 'Edit', {'file_path': 'C:/Users/ana maria/projeto/src/app.py', 'new_string': 'segredo'}),
                   self.result('3', error=True), self.claude('4', 'Bash', {'command': 'npm test'}),
                   {'type': 'system', 'subtype': 'permission_denied', 'tool_use_id': '4'}, self.result('4', error=True),
                   self.claude('0', 'Glob', {'pattern': '**/*'}), self.result('0'), self.claude('5', 'TodoWrite', {}), self.claude('6', 'Read', {'file_path': 'x.py'}, parent_tool_use_id='7'),
                   self.claude('8', 'mcp__opus__opus_ask_user', {'question': 'Qual?'}))
        with self.log.open('a', encoding='utf-8') as handle:
            handle.write('{"type": "assistant", "message": {"content": [{"type": "tool_use"')  # still being written
        expected = ['Leu src/app.py', 'Procurou “def soma” em src', 'Não conseguiu editar src/app.py', 'Sem permissão para executar npm test',
                    'Listou a pasta do projeto']
        self.assertEqual(self.labels('running'), [*expected, 'Perguntando a você'])
        self.assertEqual(self.labels('stopped'), [*expected, 'Interrompido: perguntando a você'])
        self.assertEqual(self.labels(), [*expected, 'Perguntou a você'])
        with self.log.open('a', encoding='utf-8') as handle:
            handle.write(', "id": "9", "name": "WebFetch", "input": {"url": "https://example.com/a?token=abcd1234"}}]}}\n')
        self.assertEqual(self.labels('running')[-1], 'Consultando example.com')
        self.assertNotIn('secreto', json.dumps(turn_steps(self.folder, 'running'), ensure_ascii=False))

    def test_codex_items_keep_only_what_names_the_step(self):
        shell = '"C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe" -Command '
        items = [
            {'type': 'commandExecution', 'id': '1', 'command': 'cat a.md', 'aggregatedOutput': 'saída', 'exitCode': 0, 'status': 'completed',
             'commandActions': [{'type': 'read', 'command': 'cat a.md', 'name': 'a.md', 'path': self.cwd + '\\a.md'}]},
            {'type': 'commandExecution', 'id': '2', 'command': shell + "'rg -n --fixed-strings -- ''return'' .'", 'exitCode': 1, 'status': 'failed',
             'commandActions': [{'type': 'unknown', 'command': "rg -n --fixed-strings -- 'return' ."}]},
            {'type': 'commandExecution', 'id': '3', 'command': shell + '"npm test"', 'exitCode': 1, 'status': 'failed', 'commandActions': []},
            {'type': 'fileChange', 'id': '4', 'status': 'completed', 'changes': [{'path': self.cwd + '\\novo.py', 'kind': {'type': 'add'}, 'diff': 'saída'}]},
            {'type': 'dynamicToolCall', 'id': '5', 'tool': 'opus_tool_call', 'arguments': {'x': 'saída'}, 'success': True, 'status': 'completed'},
            {'type': 'webSearch', 'id': '6', 'query': 'WPF Expander'}]
        kinds = {'commandExecution': 'command_execution', 'fileChange': 'file_change', 'dynamicToolCall': 'mcp_tool_call', 'webSearch': 'web_search'}
        self.write(*({'type': 'item.completed', 'item': {'id': item['id'], 'type': kinds[item['type']], **step_fields(item)}} for item in items))
        self.assertNotIn('saída', self.log.read_text(encoding='utf-8'))
        self.assertEqual(self.labels(), ['Leu a.md', 'Procurou “return”', 'Executou com erro npm test', 'Criou novo.py',
                                         'Consultou a memória', 'Consultou a web sobre “WPF Expander”'])

    def say(self, text):
        return {'type': 'assistant', 'message': {'content': [{'type': 'text', 'text': text}]}}

    def patch(self, identity, *lines):
        return {**self.result(identity), 'tool_use_result': {'structuredPatch': [{'lines': list(lines)}]}}

    def test_a_turn_is_told_in_the_order_it_happened(self):
        self.write(self.say('Vou corrigir a cor.'), self.claude('1', 'Edit', {'file_path': 'a.py'}), self.patch('1', ' x', '-y', '+z', '+w'),
                   self.claude('2', 'Edit', {'file_path': 'src/b.py'}), self.patch('2', '-y'), self.claude('3', 'Bash', {'command': 'npm test'}), self.result('3'),
                   self.say('Agora o teste.'), self.claude('4', 'Bash', {'command': 'npm test', 'description': 'Repetir o teste'}), self.result('4', error=True),
                   {'type': 'system', 'subtype': 'compact_boundary', 'compact_metadata': {'pre_tokens': 370700}},
                   self.claude('5', 'mcp__opus__opus_plan', {'steps': [{'text': 'Corrigir', 'state': 'done'}, {'text': 'Testar', 'state': 'doing'}, {'text': 'Instalar'}]}),
                   self.claude('6', 'Read', {'file_path': 'src/c.py'}))
        _, count, flow, plan = turn_story(self.folder, 'running')
        self.assertEqual([item.get('text') or item.get('group') or item['compacted'] for item in flow],
                         ['Vou corrigir a cor.', 'Editou 2 arquivos, executou 1 comando', 'Agora o teste.', 'Repetir o teste', 370700])
        self.assertEqual((count, flow[1]['added'], flow[1]['removed'], flow[1]['steps'], flow[3]['problems']), (5, 2, 2, ['1', '2', '3'], 1))
        self.assertEqual([step['state'] for step in plan], ['done', 'doing', 'pending'])
        self.assertFalse(any('live' in item for item in flow))  # only the running step is left, outside every group
        self.write(self.result('6'))
        self.assertEqual((lambda last: (last['group'], last['live']))(turn_story(self.folder, 'running')[2][-1]), ('Leu c.py', True))
        self.write(self.say('Pronto, a cor está certa.'))
        flow = turn_story(self.folder, 'succeeded')[2]
        self.assertEqual((flow[-1]['group'], 'live' in flow[-1]), ('Leu c.py', False))
        # Claude answers with the last text; Codex joins everything it said.
        for answer in ('Pronto, a cor está certa.', 'Vou corrigir a cor.\n\nAgora o teste.\n\nPronto, a cor está certa.'):
            self.assertEqual(answer_after(flow, answer), 'Pronto, a cor está certa.')
        self.assertEqual(answer_after(flow, 'or.\n\nAgora o teste.\n\nFim' + '.' * agent_steps.WRITTEN), 'Fim' + '.' * agent_steps.WRITTEN)

    def test_codex_tells_its_plan_and_how_many_lines_changed(self):
        change = {'type': 'fileChange', 'id': '1', 'status': 'completed', 'changes': [
            {'path': self.cwd + '\\a.py', 'kind': {'type': 'update'}, 'diff': '--- a\n+++ b\n-x\n+y\n+z'}, {'path': self.cwd + '\\b.py', 'kind': {'type': 'add'}, 'diff': 'um\ndois'}]}
        self.write({'type': 'item.completed', 'item': {'id': '1', 'type': 'file_change', **step_fields(change)}},
                   {'type': 'plan.updated', 'steps': [{'text': 'Ler', 'state': 'completed'}, {'text': 'Mudar', 'state': 'inProgress'}]},
                   {'type': 'context.compaction', 'state': 'completed', 'before': 9000})
        _, _, flow, plan = turn_story(self.folder, 'succeeded')
        self.assertEqual((flow[0]['group'], flow[0]['added'], flow[0]['removed'], flow[1]), ('Editou 2 arquivos', 4, 1, {'compacted': 9000}))
        self.assertEqual([step['state'] for step in plan], ['done', 'doing'])

    def test_commands_are_short_and_never_show_credentials_or_personal_paths(self):
        for command, expected in (
                ("Get-Content -Raw -Encoding UTF8 -LiteralPath 'notas.md'", ('read', 'notas.md')),
                ("Get-Content 'C:/Users/ana maria/.agents/skills/coding/SKILL.md'", ('read', 'a skill coding')),
                ('Get-ChildItem', ('list', 'a pasta do projeto')),
                ('cat a.md | wc -l', ('run', 'cat a.md | wc -l')),
                ("$env:PYTHONUTF8 = '1'\n& 'C:/Users/ana maria/Python/python.exe' -m unittest", ('run', 'python.exe -m unittest')),
                ('cd "C:\\Users\\ana maria\\projeto" && git status', ('run', 'cd . && git status')),
                ('curl -H "Authorization: Bearer abcdefghijkl" https://example.com/api', ('run', 'curl -H "Authorization: [oculto]" https://example.com/api')),
                ('deploy --token abcd1234 --password=hunter22', ('run', 'deploy --token [oculto] --password=[oculto]')),
                ('git clone https://ana:senha123@example.com/x.git', ('run', 'git clone https://[oculto]@example.com/x.git')),
                ('', ('run', 'um comando'))):
            with self.subTest(command=command):
                self.assertEqual(agent_steps.shell_step(command, self.cwd), expected)
        self.assertLessEqual(len(agent_steps.command_text('echo ' + 'a' * 5000, self.cwd)), agent_steps.DETAIL)

    def test_long_turns_stay_bounded_and_bad_lines_are_ignored(self):
        self.write({'type': 'assistant', 'message': None}, {'type': 'item.completed', 'item': 'tool_use'},
                   *(self.claude(str(n), 'Read', {'file_path': f'{n}.py'}) for n in range(200)))
        steps, count = turn_steps(self.folder, 'succeeded')
        self.assertEqual((len(steps), count, steps[-1]['detail']), (agent_steps.SHOWN, 200, '199.py'))
        self.assertEqual(turn_steps(self.folder / 'ausente', 'failed'), ([], 0))


if __name__ == '__main__': unittest.main()
