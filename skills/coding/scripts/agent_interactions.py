"""Task-local, single-use question cards shared by provider bridges and the UI."""
import json
from pathlib import Path
import re
import time
import uuid

import orchestrate as runner
from remote_jobs import BUSY, RemoteError, now


def normalize_questions(questions):
    if not isinstance(questions, list) or not 1 <= len(questions) <= 3:
        raise RemoteError('Envie entre uma e três perguntas.')
    result = []
    for n, item in enumerate(questions):
        if not isinstance(item, dict):
            raise RemoteError('Pergunta inválida.')
        title, identity = item.get('question'), item.get('id', 'question-' + str(n))
        if not isinstance(title, str) or not 1 <= len(title) <= 2000 or not isinstance(identity, str) or not re.fullmatch(r'[\w-]{1,80}', identity):
            raise RemoteError('Pergunta inválida.')
        options = item.get('options', [])
        if not isinstance(options, list) or len(options) > 8:
            raise RemoteError('Opções inválidas.')
        labels = [o.get('label') if isinstance(o, dict) else o for o in options]
        if not all(isinstance(label, str) and 1 <= len(label) <= 300 for label in labels):
            raise RemoteError('Opções inválidas.')
        result.append({'id': identity, 'question': title, 'options': labels})
    if len({q['id'] for q in result}) != len(result):
        raise RemoteError('Identificadores de pergunta repetidos.')
    return result


def ask(runtime, questions, timeout=1100, kind=''):
    root = Path(runtime['interactionDir']);root.mkdir(parents=True, exist_ok=True)
    identity = uuid.uuid4().hex
    path, response = root / ('request-' + identity + '.json'), root / ('answer-' + identity + '.json')
    request = {'id': identity, 'questions': normalize_questions(questions), 'state': 'pending', 'created': now(), **({'kind': kind} if kind else {})}
    runner.atomic_write_json(path, request)
    deadline = time.monotonic() + timeout
    try:
        while time.monotonic() < deadline:
            if (root.parent / 'run/stop').exists():
                return {'cancelled': True, 'answers': {}}
            if response.is_file():
                if response.stat().st_size > 24000:
                    raise RemoteError('Resposta grande demais.')
                return json.loads(response.read_text(encoding='utf-8'))
            time.sleep(.1)
        return {'cancelled': True, 'answers': {}, 'reason': 'A pergunta expirou.'}
    finally:
        runner.atomic_write_json(path, {**request, 'state': 'resolved'})


def cards(folder):
    root, result = folder / 'interactions', []
    for path in sorted(root.glob('request-*.json'))[:400]:
        try:
            if path.stat().st_size > 20000:
                continue
            item = json.loads(path.read_text(encoding='utf-8'))
            if not re.fullmatch('[a-f0-9]{32}', item.get('id', '')):
                continue
            target = root / ('answer-' + item['id'] + '.json')
            if target.exists() and target.stat().st_size <= 24000:
                item.update(json.loads(target.read_text(encoding='utf-8')), state='resolved')
            result.append(item)
        except (OSError, ValueError, KeyError, TypeError):
            continue
    result.sort(key=lambda item: item['state'] == 'pending')  # the one that waits is never left out
    return sorted(result[-20:], key=lambda item: str(item.get('created')))


class AgentInteractions:
    def answer_question(self, db, chat, body, remote=False):
        from agent_workspace import field
        turn = db.execute('SELECT task_id FROM turns WHERE id=? AND chat_id=?', (field(body, 'request', 64), chat['id'])).fetchone()
        if not turn:
            raise RemoteError('Execução indisponível.')
        self.answer_task(turn["task_id"], body, remote)

    def answer_task(self, task_id, body, remote=False):
        from agent_workspace import field
        identity = field(body, 'interaction', 40)
        if not re.fullmatch('[a-f0-9]{32}', identity):
            raise RemoteError('Pergunta inválida.')
        root = self.jobs.task_folder(task_id) / 'interactions'
        path = root / ('request-' + identity + '.json')
        if not path.is_file() or path.stat().st_size > 20000:
            raise RemoteError('Pergunta indisponível.')
        request = json.loads(path.read_text(encoding='utf-8'))
        if remote and request.get("kind")=="approval":
            raise RemoteError("Aprove esta ação no computador de origem.")
        answers, cancelled = body.get('answers', {}), body.get('cancelled') is True
        ids = {item['id'] for item in request['questions']}
        if not isinstance(answers, dict) or (not cancelled and set(answers) != ids):
            raise RemoteError('Responda todas as perguntas.')
        if any(not isinstance(value, str) or len(value) > 4000 or not value.strip() for value in answers.values()):
            raise RemoteError('Cada resposta deve conter entre 1 e 4000 caracteres.')
        response, target = {'answers': {} if cancelled else answers, 'cancelled': cancelled}, root / ('answer-' + identity + '.json')
        if target.exists():
            if json.loads(target.read_text(encoding='utf-8')) != response:
                raise RemoteError('Esta pergunta já foi respondida.')
            return
        if self.jobs.get_task(task_id, local=True)['state'] not in BUSY:
            raise RemoteError('A execução já terminou. Esta pergunta não aceita mais respostas.')
        if request.get('state') != 'pending':
            raise RemoteError('Esta pergunta expirou.')
        runner.atomic_write_json(target, response)
