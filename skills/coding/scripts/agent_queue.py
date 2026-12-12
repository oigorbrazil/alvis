"""Durable, idempotent deliveries; workspace transactions serialize all dispatchers."""
import json
from hashlib import sha256

from remote_jobs import BUSY, RemoteError, now


class AgentQueue:
    def initialize_queue(self, db):
        db.execute("""CREATE TABLE IF NOT EXISTS deliveries(
            id TEXT PRIMARY KEY, chat_id TEXT NOT NULL REFERENCES chats(id),
            agent_id TEXT NOT NULL REFERENCES profiles(id), payload TEXT NOT NULL,
            original_digest TEXT NOT NULL, remote INTEGER NOT NULL, position INTEGER NOT NULL,
            state TEXT NOT NULL DEFAULT 'queued', error TEXT, created TEXT NOT NULL)""")
        db.execute("CREATE INDEX IF NOT EXISTS delivery_order ON deliveries(state,position)")
        db.execute("""CREATE TABLE IF NOT EXISTS queue_settings(
            agent_id TEXT PRIMARY KEY REFERENCES profiles(id), paused INTEGER NOT NULL DEFAULT 0)""")

    def enqueue(self, db, chat, body, remote):
        payload = self._start_turn(db, chat, body, remote, validate_only=True)
        encoded = json.dumps(payload, sort_keys=True, ensure_ascii=False)
        digest = sha256(encoded.encode()).hexdigest()
        existing = db.execute("SELECT * FROM deliveries WHERE id=?", (payload['request'],)).fetchone()
        if existing:
            if existing['chat_id'] != chat['id'] or existing['original_digest'] != digest:
                raise RemoteError("O identificador já pertence a outro pedido.")
            return
        if db.execute("SELECT 1 FROM turns WHERE id=? AND chat_id=?", (payload['request'], chat['id'])).fetchone():
            self._start_turn(db, chat, body, remote)  # legacy receipt validation
            return
        owner = chat['agent_id'] or payload['profile']
        count = db.execute("SELECT COUNT(*) FROM deliveries WHERE agent_id=? AND state='queued'", (owner,)).fetchone()[0]
        if count >= 50:
            raise RemoteError("A fila deste agente já tem 50 pedidos. Cancele ou conclua alguns.")
        position = db.execute("SELECT COALESCE(MAX(position),0)+1 FROM deliveries").fetchone()[0]
        db.execute("INSERT INTO deliveries(id,chat_id,agent_id,payload,original_digest,remote,position,created) VALUES(?,?,?,?,?,?,?,?)",
                   (payload['request'], chat['id'], owner, encoded, digest, int(remote), position, now()))
        db.execute("UPDATE chats SET agent_id=COALESCE(agent_id,?),updated=?,title=CASE WHEN title='Nova conversa' THEN ? ELSE title END WHERE id=?",
                   (owner, now(), payload['prompt'][:80], chat['id']))

    def project_busy(self, db, project):
        paths = [row['path'] for row in db.execute("SELECT path FROM folders WHERE project_id=?", (project,))]
        with self.jobs.db() as jobs:
            for row in jobs.execute("SELECT t.state,s.project_path FROM tasks t JOIN sessions s ON s.id=t.session_id"):
                if row['state'] in BUSY and row['project_path'] in paths:
                    return True
        return False

    def drain_queue(self, db):
        self.jobs.refresh()
        rows = db.execute("""SELECT d.*,c.project_id FROM deliveries d JOIN chats c ON c.id=d.chat_id
            LEFT JOIN queue_settings s ON s.agent_id=d.agent_id
            WHERE d.state='queued' AND COALESCE(s.paused,0)=0 ORDER BY d.position,d.rowid""").fetchall()
        held = set()
        for delivery in rows:
            project = delivery['project_id']
            if project in held or self.project_busy(db, project):
                held.add(project)
                continue
            chat = db.execute("SELECT * FROM chats WHERE id=?", (delivery['chat_id'],)).fetchone()
            try:
                self._start_turn(db, chat, json.loads(delivery['payload']), bool(delivery['remote']))
            except (RemoteError, OSError, ValueError) as error:
                # If another runner claimed the folder, keep the delivery for its next idle slot.
                if self.project_busy(db, project):
                    held.add(project)
                    continue
                db.execute("UPDATE deliveries SET state='failed',error=? WHERE id=?", (str(error)[:500], delivery['id']))
            else:
                db.execute("UPDATE deliveries SET state='started',error=NULL WHERE id=?", (delivery['id'],))
                held.add(project)

    def queue_snapshot(self, db, chat, remote):
        owner = chat['agent_id']
        paused = db.execute("SELECT paused FROM queue_settings WHERE agent_id=?", (owner,)).fetchone()
        rows = db.execute("""SELECT d.*,c.title FROM deliveries d JOIN chats c ON c.id=d.chat_id
            JOIN folders f ON f.id=c.folder_id WHERE d.agent_id=? AND d.state IN ('queued','failed')
            AND (?=0 OR (d.remote=1 AND f.remote=1)) ORDER BY d.position,d.rowid LIMIT 60""", (owner, remote))
        items = []
        for row in rows:
            payload = json.loads(row['payload'])
            items.append({**{key: row[key] for key in ('id', 'chat_id', 'state', 'error', 'title')},
                          'prompt': payload['prompt'], 'profile': payload['profile'], 'mode': payload['mode'],
                          'model': payload['model'], 'created': row['created']})
        return {'paused': bool(paused and paused[0]), 'items': items}

    def queue_action(self, db, chat, body, remote):
        from agent_workspace import field
        operation = body.get('operation')
        owner = chat['agent_id']
        if not owner:
            raise RemoteError("Envie o primeiro pedido antes de administrar a fila.")
        if operation in ('pause', 'resume'):
            if remote:
                raise RemoteError("Pause ou retome a fila no computador.")
            db.execute("INSERT INTO queue_settings VALUES(?,?) ON CONFLICT(agent_id) DO UPDATE SET paused=excluded.paused",
                       (owner, int(operation == 'pause')))
        elif operation == 'reorder':
            if remote:
                raise RemoteError("Organize a fila no computador.")
            ids = body.get('ids')
            rows = db.execute("SELECT id,position FROM deliveries WHERE agent_id=? AND state='queued' ORDER BY position", (owner,)).fetchall()
            if not isinstance(ids, list) or len(ids) != len(rows) or len(set(ids)) != len(ids) or set(ids) != {r['id'] for r in rows}:
                raise RemoteError("A fila mudou. Atualize antes de reorganizar.")
            for identity, row in zip(ids, rows):
                db.execute("UPDATE deliveries SET position=? WHERE id=?", (row['position'], identity))
        elif operation in ('cancel', 'edit', 'retry'):
            row = db.execute("SELECT * FROM deliveries WHERE id=? AND agent_id=? AND state IN ('queued','failed')",
                             (field(body, 'delivery', 64), owner)).fetchone()
            if not row or (remote and (not row['remote'] or row['chat_id'] != chat['id'])):
                raise RemoteError("Esse pedido já iniciou ou não está disponível.")
            payload = json.loads(row['payload'])
            if operation == 'edit':
                if row['state'] != 'queued':
                    raise RemoteError("Somente pedidos na fila podem ser editados.")
                payload['prompt'] = field(body, 'prompt', 24000)
                db.execute("UPDATE deliveries SET payload=? WHERE id=?", (json.dumps(payload), row['id']))
            else:
                db.execute("UPDATE deliveries SET state=?,error=NULL WHERE id=?",
                           ('queued' if operation == 'retry' else 'cancelled', row['id']))
        else:
            raise RemoteError("Ação de fila inválida.")
