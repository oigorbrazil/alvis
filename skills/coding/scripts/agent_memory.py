"""Bounded, agent-scoped knowledge and local transcript recall; no model calls."""
from hashlib import sha256
import json
import re
import unicodedata
import uuid

from remote_jobs import RemoteError, now

ESSENTIAL_BYTES = 8192


def words(text):
    normalized = unicodedata.normalize('NFKD', text.casefold())
    return set(re.findall(r'[a-z0-9]{2,}', ''.join(c for c in normalized if not unicodedata.combining(c))))


class AgentMemory:
    def initialize_memory(self, db):
        db.execute("""CREATE TABLE IF NOT EXISTS agent_memories(
            id TEXT PRIMARY KEY, agent_id TEXT NOT NULL REFERENCES profiles(id),
            text TEXT NOT NULL, inclusion TEXT NOT NULL, origin TEXT NOT NULL,
            source_chat TEXT REFERENCES chats(id), updated TEXT NOT NULL,
            revision INTEGER NOT NULL DEFAULT 1, user_controlled INTEGER NOT NULL DEFAULT 0)""")
        db.execute("CREATE INDEX IF NOT EXISTS memory_agent ON agent_memories(agent_id,updated)")

    def memories(self, db, agent, remote=False, query=''):
        rows = [dict(r) for r in db.execute("""SELECT m.* FROM agent_memories m
            LEFT JOIN chats c ON c.id=m.source_chat LEFT JOIN folders f ON f.id=c.folder_id
            WHERE m.agent_id=? AND (?=0 OR f.remote=1) ORDER BY m.user_controlled DESC,m.updated DESC,m.id""", (agent, remote))]
        tokens = words(query)
        if tokens:
            rows = [r for r in rows if words(r['text']) & tokens]
            rows.sort(key=lambda r: len(words(r['text']) & tokens), reverse=True)
        return rows

    def remember_decisions(self, db, chat, decisions):
        if not chat['agent_id'] or not self.agent_options(db, chat['agent_id']).get('learn',True):
            return
        from agent_workspace import scrub_handoff
        for text in scrub_handoff(decisions).splitlines()[:20]:
            text = text.strip(' -\t')[:1800]
            if not text:
                continue
            identity = sha256((chat['agent_id'] + '\0' + text).encode()).hexdigest()[:32]
            db.execute("""INSERT OR IGNORE INTO agent_memories(id,agent_id,text,inclusion,origin,source_chat,updated)
                VALUES(?,?,?,'searchable','automatic',?,?)""", (identity, chat['agent_id'], text, chat['id'], now()))

    def memory_action(self, db, project, body, remote=False, actor='user'):
        from agent_workspace import field, scrub_handoff
        agent = field(body, 'agent', 40)
        if not db.execute('SELECT 1 FROM profiles WHERE id=? AND project_id=?', (agent, project['id'])).fetchone():
            raise RemoteError('Agente indisponível.')
        operation = body.get('operation', 'list')
        if remote and operation not in ('list', 'search'):
            raise RemoteError('Edite as memórias no computador.')
        if actor=='agent' and operation=='save' and not self.agent_options(db,agent).get('learn',True):
            raise RemoteError('O aprendizado automático deste agente está desligado.')
        if operation in ('save', 'delete'):
            identity = field(body, 'id', 64, optional=True) or uuid.uuid4().hex
            old = db.execute('SELECT * FROM agent_memories WHERE id=? AND agent_id=?', (identity, agent)).fetchone()
            if not old and db.execute('SELECT 1 FROM agent_memories WHERE id=?', (identity,)).fetchone():
                raise RemoteError('Memória indisponível neste agente.')
            if old and actor == 'agent' and old['user_controlled']:
                raise RemoteError('Uma memória fixada ou editada por você só pode ser alterada por você.')
            if old and body.get('revision') != old['revision']:
                raise RemoteError('Esta memória mudou. Atualize antes de salvar.')
            if operation == 'delete':
                if not old:
                    raise RemoteError('Memória indisponível.')
                db.execute('DELETE FROM agent_memories WHERE id=?', (identity,))
            else:
                text = scrub_handoff(field(body, 'text', 1800))
                inclusion = body.get('inclusion', 'searchable')
                if inclusion not in ('essential', 'searchable'):
                    raise RemoteError('Escolha Essencial ou Consultar quando necessário.')
                used = sum(len(r['text'].encode('utf-8')) for r in self.memories(db, agent)
                           if r['inclusion'] == 'essential' and r['id'] != identity)
                if inclusion == 'essential' and used + len(text.encode('utf-8')) > ESSENTIAL_BYTES:
                    raise RemoteError('O contexto essencial chegou a 8 KB. Desafixe uma memória ou salve como pesquisável.')
                source = field(body, 'chat', 40, optional=True) or None
                if source and not db.execute('SELECT 1 FROM chats WHERE id=? AND agent_id=?', (source, agent)).fetchone():
                    raise RemoteError('Conversa indisponível neste agente.')
                db.execute("""INSERT INTO agent_memories(id,agent_id,text,inclusion,origin,source_chat,updated,user_controlled)
                    VALUES(?,?,?,?,?,?,?,?) ON CONFLICT(id) DO UPDATE SET text=excluded.text,
                    inclusion=excluded.inclusion,updated=excluded.updated,revision=agent_memories.revision+1,
                    user_controlled=excluded.user_controlled""",
                           (identity, agent, text, inclusion, 'manual' if actor == 'user' else 'automatic', source, now(), int(actor == 'user')))
            self.refresh_agent_context(db, agent)
        elif operation not in ('list', 'search'):
            raise RemoteError('Ação de memória inválida.')
        query = field(body, 'query', 160, optional=True)
        rows = self.memories(db, agent, remote, query)
        return {'memories': rows[:50], 'hasMore': len(rows) > 50, 'budgetBytes': ESSENTIAL_BYTES,
                'usedBytes': sum(len(r['text'].encode('utf-8')) for r in self.memories(db, agent, remote) if r['inclusion'] == 'essential')}

    def recall(self, db, agent, query, remote=False, limit=5):
        from agent_workspace import scrub_handoff
        tokens = words(query)
        candidates = self.context_rows(db, agent, remote)
        hits = []
        with self.jobs.db() as jobs:
            for row in candidates:
                response = self.context_result(jobs, row['task_id'])
                text = self.whole_request(db, row) + '\n' + response
                score = len(tokens & words(text)) if tokens else 1
                if score:
                    positions = [text.casefold().find(term) for term in tokens if term in text.casefold()]
                    start = max(0, min(positions) - 250) if positions else 0
                    hits.append((score, {'id': row['id'], 'chat': row['chat'], 'provider': row['provider'],
                                         'created': row['created'], 'text': text[start:start + 1200]}))
                    hits.sort(key=lambda item: item[0], reverse=True)
                    del hits[limit:]
        return [hit for _, hit in hits[:limit]]

    def history_action(self, db, project, body, remote=False):
        from agent_workspace import field, scrub_handoff
        agent = field(body, 'agent', 40)
        if not db.execute('SELECT 1 FROM profiles WHERE id=? AND project_id=?', (agent, project['id'])).fetchone():
            raise RemoteError('Agente indisponível.')
        if body.get('operation', 'search') == 'search':
            return {'results': self.recall(db, agent, field(body, 'query', 160), remote)}
        turn = field(body, 'turn', 64)
        row = db.execute("""SELECT t.*,p.provider FROM turns t JOIN chats c ON c.id=t.chat_id
            JOIN profiles p ON p.id=t.profile_id JOIN folders f ON f.id=c.folder_id
            WHERE t.id=? AND c.agent_id=? AND t.private=0 AND (?=0 OR f.remote=1)
                AND c.id NOT IN (SELECT id FROM trash)""", (turn, agent, remote)).fetchone()
        if not row:
            raise RemoteError('Mensagem indisponível neste agente.')
        offset = body.get('offset', 0)
        if type(offset) is not int or not 0 <= offset <= 1000000:
            raise RemoteError('Página inválida.')
        with self.jobs.db() as jobs:
            text = self.whole_request(db, row) + '\n\n' + self.context_result(jobs, row['task_id'])
        return {'id': turn, 'text': text[offset:offset + 12000],
                'nextOffset': offset + 12000 if len(text) > offset + 12000 else None}

    @staticmethod
    def whole_request(db, row, limit=None):
        """What the person asked, and what they added while the agent worked."""
        from agent_workspace import scrub_handoff
        added = db.execute("SELECT payload FROM deliveries WHERE task=? AND state='steered' ORDER BY position", (row['task_id'],))
        return scrub_handoff(row['prompt'])[:limit] + ''.join(
            '\n\nDurante o trabalho: ' + scrub_handoff(json.loads(item['payload'])['prompt'])[:limit] for item in added)

    def context_summary(self, db, agent, remote=False):
        from agent_workspace import scrub_handoff
        owner = db.execute('SELECT name FROM profiles WHERE id=?', (agent,)).fetchone()
        parts = ['# Contexto de ' + scrub_handoff(owner['name']),
                 'Resumo de trabalho compartilhado. O histórico completo permanece nas conversas pesquisáveis.',
                 '## Memórias essenciais']
        essentials = [r['text'] for r in self.memories(db, agent, remote) if r['inclusion'] == 'essential']
        parts.extend(essentials or ['Nenhuma memória fixada.'])
        rows = list(self.context_rows(db, agent, remote).fetchmany(3))
        with self.jobs.db() as jobs:
            for row in rows:
                parts.append('## Pedido recente\n' + self.whole_request(db, row, 650))
                checkpoint = db.execute('SELECT data FROM checkpoints WHERE chat_id=?', (row['chat'],)).fetchone()
                if checkpoint:
                    values = json.loads(checkpoint['data'])
                    parts.append('\n'.join(label + ': ' + scrub_handoff(values.get(key, ''))[:700]
                                           for key, label in (('decisions', 'Decisões'), ('files', 'Arquivos'),
                                                              ('checks', 'Verificações'), ('pending', 'Pendências')) if values.get(key)))
                result = self.context_result(jobs, row['task_id'])
                if result:
                    parts.append('**Resposta**\n\n' + result[-850:])
        return '\n\n'.join(parts)[:16000] + '\n'
