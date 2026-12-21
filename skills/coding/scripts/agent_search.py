"""One local search across the agents, projects and conversations of every profile."""
import re
import unicodedata

from agent_conversation import split_result
from remote_jobs import BUSY

MAX_TERMS = 8
MAX_TURNS = 5000  # newest first; older requests stay reachable by the conversation title
SNIPPET = 170


class _Fold(dict):
    """Maps every character to exactly one, so positions stay valid in the original text."""
    def __missing__(self, code):
        base = unicodedata.normalize('NFKD', chr(code))[:1].casefold()[:1]
        self[code] = base or ' '
        return self[code]


_FOLD = _Fold()


def fold(text):
    return text.translate(_FOLD)


def excerpt(text, terms):
    """The line around the first term found, cut at word limits."""
    folded = fold(text)
    found = min((at for at in (folded.find(term) for term in terms) if at >= 0), default=0)
    start = max(0, found - 50)
    if start:
        space = text.find(' ', start, found)
        start = space + 1 if space >= 0 else start
    piece = ' '.join(re.sub(r'[*#`|]+', ' ', text[start:start + SNIPPET * 2]).split())
    return ('…' if start else '') + piece[:SNIPPET] + ('…' if len(piece) > SNIPPET or len(text) > start + SNIPPET * 2 else '')


class AgentSearch:
    def search(self, db, query, limit=12):
        terms = list(dict.fromkeys(fold(unicodedata.normalize('NFC', query)).split()))[:MAX_TERMS]

        plain = [term.encode() for term in terms if term.isascii()]

        def found(text):
            # Plain letters rule out most of the history much faster than the exact comparison.
            letters = unicodedata.normalize('NFKD', text).encode('ascii', 'ignore').lower()
            if not all(term in letters for term in plain):
                return False
            folded = fold(text)
            return all(term in folded for term in terms)

        owners = [dict(row) for row in db.execute("""SELECT p.id,p.name,p.provider,p.project_id AS project,j.name AS project_name,
                j.personal,w.id AS workspace,w.name AS workspace_name
            FROM profiles p JOIN projects j ON j.id=p.project_id JOIN workspaces w ON w.id=j.workspace_id
            WHERE p.execution_only=0 AND p.id NOT IN (SELECT id FROM trash) AND w.id NOT IN (SELECT id FROM trash) ORDER BY p.rowid""")]
        by_agent = {row['id']: row for row in owners}
        chats = {row['id']: dict(row) for row in db.execute("""SELECT id,title,agent_id,updated,archived FROM chats
            WHERE id NOT IN (SELECT id FROM trash) AND EXISTS (SELECT 1 FROM turns t WHERE t.chat_id=chats.id)
            ORDER BY updated DESC,rowid DESC""") if row['agent_id'] in by_agent}

        def shown(chat, turn=None, text=''):
            owner = by_agent[chat['agent_id']]
            return {'id': chat['id'], 'title': chat['title'], 'updated': turn['created'] if turn else chat['updated'],
                    'archived': bool(chat['archived']), 'turn': turn['id'] if turn else '', 'snippet': text,
                    'agent': owner['id'], 'agent_name': owner['name'],
                    **{key: owner[key] for key in ('project', 'project_name', 'personal', 'workspace', 'workspace_name')}}

        if not terms:
            recent = [chat for chat in chats.values() if not chat['archived']]
            return {'agents': [], 'projects': [], 'chats': [shown(chat) for chat in recent[:limit]], 'total': len(recent)}

        titled, spoken = {}, {}
        for chat in chats.values():
            if found(chat['title']):
                titled[chat['id']] = shown(chat)
        with self.jobs.db() as jobs:
            # A private request stays out of the search, as it stays out of the agent's context.
            for turn in db.execute("""SELECT id,chat_id,prompt,task_id,created FROM turns WHERE private=0
                    ORDER BY rowid DESC LIMIT ?""", (MAX_TURNS,)):
                if turn['chat_id'] not in chats or turn['chat_id'] in spoken:
                    continue
                task = jobs.execute('SELECT state,result FROM tasks WHERE id=?', (turn['task_id'],)).fetchone()
                answer = split_result(task['result'])[0] if task and task['state'] not in BUSY else ''
                if not found(turn['prompt'] + '\n' + (answer or '')):
                    continue
                # Show the side of the exchange that carries the words; the request wins a tie.
                side = max((turn['prompt'], answer or ''), key=lambda text: sum(term in fold(text) for term in terms))
                spoken[turn['chat_id']] = shown(chats[turn['chat_id']], turn, excerpt(side, terms))
        # A title match opens the conversation where it stopped, with the passage when there is one.
        hits = [{**row, 'snippet': spoken.get(chat, row)['snippet']} for chat, row in titled.items()]
        for row in hits:  # the first request names the conversation; do not repeat it
            if row['snippet'].startswith(row['title'].rstrip('…. ')):
                row['snippet'] = ''
        hits += [row for chat, row in spoken.items() if chat not in titled]
        projects = [dict(row) for row in db.execute("""SELECT j.id,j.name,j.path,w.id AS workspace,w.name AS workspace_name
            FROM projects j JOIN workspaces w ON w.id=j.workspace_id
            WHERE j.personal=0 AND w.id NOT IN (SELECT id FROM trash) ORDER BY j.name""") if found(row['name'])]
        spoken = {row['agent_id'] for row in db.execute('SELECT agent_id FROM voice_agents')}
        agents = [row for row in owners if row['id'] not in spoken and found(row['name'])]
        return {'agents': agents[:6], 'projects': projects[:6], 'chats': hits[:limit], 'total': len(hits)}
