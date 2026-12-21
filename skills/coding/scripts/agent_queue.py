"""Durable, idempotent deliveries; workspace transactions serialize all dispatchers."""
import json
from hashlib import sha256

from agent_conversation import HELLO
import agent_steer
from agent_steps import turn_story
from remote_jobs import BUSY, ProjectBusy, RemoteError, now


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
        # The one request the user asked to send now: first in line, even with the queue paused.
        if "urgent" not in {column["name"] for column in db.execute("PRAGMA table_info(deliveries)")}:
            db.execute("ALTER TABLE deliveries ADD COLUMN urgent INTEGER NOT NULL DEFAULT 0")
        # The task that received this message while it worked.
        if "task" not in {column["name"] for column in db.execute("PRAGMA table_info(deliveries)")}:
            db.execute("ALTER TABLE deliveries ADD COLUMN task TEXT")

    def enqueue(self, db, chat, body, remote, *, managed=False):
        if managed and chat["agent_id"] and body.get("profile")==chat["agent_id"]:
            provider = self.agent_options(db,chat["agent_id"]).get("provider")
            if provider:
                owner = db.execute("SELECT provider,model FROM profiles WHERE id=?",(chat["agent_id"],)).fetchone()
                if owner["provider"]!=provider:
                    body = {**body,"profile":provider,"model":body.get("model") or owner["model"] or ""}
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
        if managed:  # Scheduled and workflow requests already have their own lifecycle.
            payload["managed"] = True
        self.store_delivery(db, chat['id'], owner, payload, remote, position, digest)
        db.execute("UPDATE chats SET agent_id=COALESCE(agent_id,?),updated=?,archived=0,title=CASE WHEN title='Nova conversa' AND ?<>? THEN ? ELSE title END WHERE id=?",
                   (owner, now(), payload['prompt'], HELLO, payload['prompt'][:80], chat['id']))

    @staticmethod
    def store_delivery(db, chat, owner, payload, remote, position, digest=None):
        encoded = json.dumps(payload, sort_keys=True, ensure_ascii=False)
        db.execute("INSERT INTO deliveries(id,chat_id,agent_id,payload,original_digest,remote,position,created) VALUES(?,?,?,?,?,?,?,?)",
                   (payload['request'], chat, owner, encoded, digest or sha256(encoded.encode()).hexdigest(),
                    int(remote), position, now()))

    def active(self, db, project):
        """What is working in this project now, with the conversation each one came from."""
        paths = {row['path'] for row in db.execute("SELECT path FROM folders WHERE project_id=?", (project,))}
        with self.jobs.db() as jobs:
            tasks = [row for row in jobs.execute(f"""SELECT t.id,s.mode,s.project_path FROM tasks t
                JOIN sessions s ON s.id=t.session_id WHERE t.state IN ({','.join('?' * len(BUSY))})""", BUSY)
                     if row['project_path'] in paths]
        result = []
        for task in tasks:
            turn = db.execute("""SELECT t.chat_id,c.title,c.agent_id,p.name FROM turns t JOIN chats c ON c.id=t.chat_id
                LEFT JOIN profiles p ON p.id=c.agent_id WHERE t.task_id=?""", (task['id'],)).fetchone()
            result.append({'task': task['id'], 'mode': task['mode'], 'chat': turn['chat_id'] if turn else '',
                           'title': turn['title'] if turn else '', 'agent': turn['agent_id'] if turn else '',
                           'name': (turn['name'] if turn else None) or 'Outra tarefa'})
        return result

    @staticmethod
    def blockers(active, chat, mode):
        """Reads share the project; a change waits for everyone, and everyone waits for a change.
        A conversation always answers one request at a time."""
        return [row for row in active if mode != 'read-only' or row['mode'] != 'read-only' or row['chat'] == chat]

    def send_now(self, db, project, owner, delivery, chat, mode):
        blockers = self.blockers(self.active(db, project), chat, mode)
        stranger = next((row for row in blockers if row['agent'] != owner), None)
        if stranger:
            raise RemoteError(f"O agente {stranger['name']} está trabalhando neste projeto. Interrompa a conversa dele ou aguarde.")
        db.execute("UPDATE deliveries SET urgent=(id=?) WHERE agent_id=? AND state='queued'", (delivery, owner))
        for row in blockers:
            self.jobs.stop(row['task'])

    def guided_turn(self, db, chat):
        """The turn that takes new messages while it works, if there is one."""
        turn = db.execute("SELECT * FROM turns WHERE chat_id=? ORDER BY rowid DESC LIMIT 1", (chat,)).fetchone()
        owner = db.execute("SELECT agent_id FROM chats WHERE id=?", (chat,)).fetchone()["agent_id"]
        if not turn or self.is_voice(db, owner):
            return None
        with self.jobs.db() as jobs:
            task = jobs.execute("SELECT state FROM tasks WHERE id=?", (turn["task_id"],)).fetchone()
        if task and task["state"] == "running" and agent_steer.inbox(self.jobs.task_folder(turn["task_id"])).is_dir():
            start = db.execute("SELECT payload FROM deliveries WHERE id=?", (turn["id"],)).fetchone()
            return {**dict(turn),"approval": json.loads(start["payload"]).get("approval") if start else None}
        return None

    @staticmethod
    def fits(payload, turn):
        """Only words go along. Another agent, model or permission, or a file, is a request of its own."""
        from agent_workspace import exclude_from_context
        return bool(turn and payload.get("approval")==turn["approval"] and payload["profile"] == turn["profile_id"] and payload["mode"] == turn["mode"]
                    and (payload.get("model") or "") == (turn["model"] or "")
                    and not any(payload.get(key) for key in ("attachments", "reset", "continues", "managed"))
                    and (turn["private"] or not exclude_from_context(payload["prompt"])))

    def steer(self, db, delivery):
        """Hand a waiting message to the agent that is already working in this conversation."""
        payload, turn = json.loads(delivery["payload"]), self.guided_turn(db, delivery["chat_id"])
        if not self.fits(payload, turn) or not agent_steer.offer(
                self.jobs.task_folder(turn["task_id"]), delivery["id"], payload["prompt"]):
            return False
        db.execute("UPDATE deliveries SET state='steering',task=?,urgent=0,error=NULL WHERE id=?", (turn["task_id"], delivery["id"]))
        return True

    def settle_steers(self, db):
        """What the agent read is part of that answer. What it did not read before ending waits in the queue again."""
        for row in db.execute("SELECT id,task FROM deliveries WHERE state='steering'").fetchall():
            with self.jobs.db() as jobs:
                task = jobs.execute("SELECT state FROM tasks WHERE id=?", (row["task"],)).fetchone()
            flow = turn_story(self.jobs.task_folder(row["task"]), task["state"])[2] if task else []
            if any(item.get("id") == row["id"] for item in flow):
                db.execute("UPDATE deliveries SET state='steered' WHERE id=?", (row["id"],))
            elif not task or task["state"] not in BUSY:
                db.execute("UPDATE deliveries SET state='queued',task=NULL WHERE id=?", (row["id"],))

    def waiting(self, db):
        return db.execute("""SELECT d.*,c.project_id FROM deliveries d JOIN chats c ON c.id=d.chat_id
            LEFT JOIN queue_settings s ON s.agent_id=d.agent_id
            WHERE d.state='queued' AND (d.urgent=1 OR COALESCE(s.paused,0)=0)
            ORDER BY d.urgent DESC,d.position,d.rowid""").fetchall()

    def line(self, db, check_limit):
        """Every waiting request with the reason it cannot start yet; '' means it is its turn.
        The caller may start one before asking for the next: the project is read again each time."""
        ahead, behind = set(), set()
        together = int(self.limit_settings(db)['parallel_reads'])
        for delivery in self.waiting(db):
            project, chat = delivery['project_id'], delivery['chat_id']
            if check_limit(delivery)[0]:
                yield delivery, 'limit', ''
                continue
            if project in ahead:
                yield delivery, 'order', ''
                continue
            if chat in behind:
                yield delivery, 'chat', ''
                continue
            mode = json.loads(delivery['payload'])['mode']
            active = self.active(db, project)
            blockers = self.blockers(active, chat, mode)
            if blockers:
                # Later requests stay behind a waiting change, or a stream of reads would never let it in.
                if mode != 'read-only' or delivery['urgent']:
                    ahead.add(project)
                behind.add(chat)
                own = next((row for row in blockers if row['chat'] == chat), None)
                change = next((row for row in blockers if row['mode'] != 'read-only'), None)
                yield delivery, 'chat' if own else 'change' if change else 'reads', (own or change or blockers[0])['name']
            elif len(active) >= together and not delivery['urgent']:
                behind.add(chat)
                yield delivery, 'full', ''
            else:
                yield delivery, '', ''

    def drain_queue(self, db):
        self.jobs.refresh()
        self.settle_steers(db)
        self.switch_on_limit(db)
        check = self.queue_limits(db)
        self.resume_on_renewal(db, check)
        for delivery, reason, _ in self.line(db, check):
            if reason:
                continue
            chat = db.execute("SELECT * FROM chats WHERE id=?", (delivery['chat_id'],)).fetchone()
            try:
                self._start_turn(db, chat, json.loads(delivery['payload']), bool(delivery['remote']))
            except ProjectBusy:
                continue  # another process claimed the folder first; the delivery keeps its place
            except (RemoteError, OSError, ValueError) as error:
                db.execute("UPDATE deliveries SET state='failed',urgent=0,error=? WHERE id=?", (str(error)[:500], delivery['id']))
            else:
                db.execute("UPDATE deliveries SET state='started',error=NULL WHERE id=?", (delivery['id'],))

    def queue_snapshot(self, db, chat, remote):
        owner = chat['agent_id']
        paused = db.execute("SELECT paused FROM queue_settings WHERE agent_id=?", (owner,)).fetchone()
        rows = db.execute("""SELECT d.*,c.title FROM deliveries d JOIN chats c ON c.id=d.chat_id
            JOIN folders f ON f.id=c.folder_id WHERE d.agent_id=? AND d.state IN ('queued','failed','steering')
            AND (?=0 OR (d.remote=1 AND f.remote=1)) ORDER BY d.urgent DESC,d.position,d.rowid LIMIT 60""", (owner, remote))
        items = []
        check = self.queue_limits(db)
        reasons = {delivery['id']: (reason, name) for delivery, reason, name in self.line(db, check)} if rows else {}
        active = self.active(db, chat['project_id']) if rows and not remote else []
        guided = {}
        for row in rows:
            payload = json.loads(row['payload'])
            if row['state'] == 'queued' and not remote and row['chat_id'] not in guided:
                guided[row['chat_id']] = self.guided_turn(db, row['chat_id'])
            limit, renewal = check(row)
            reason, name = reasons.get(row['id'], ('', ''))
            items.append({**{key: row[key] for key in ('id', 'chat_id', 'state', 'error', 'title')},
                          'prompt': payload['prompt'], 'profile': payload['profile'], 'mode': payload['mode'],
                          'model': payload['model'], 'created': row['created'], 'urgent': bool(row['urgent']),
                          'limit': limit, 'limitResetsAt': renewal,
                          'guides': self.fits(payload, guided.get(row['chat_id'])) if row['state'] == 'queued' else False,
                          'waits': reason, 'waitsFor': '' if remote else name,
                          # What sending it now would interrupt.
                          'stops': [{key: other[key] for key in ('chat', 'title', 'agent', 'name')} for other in
                                    self.blockers(active, row['chat_id'], payload['mode'])] if row['state'] == 'queued' else []})
        return {'paused': bool(paused and paused[0]), 'items': items}

    def working_chats(self, db, chat):
        return sorted({row['chat'] for row in self.active(db, chat['project_id']) if row['agent'] == chat['agent_id']})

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
        elif operation == 'skip-resume' and not remote:
            turn = field(body, 'turn', 64)
            last = next(iter(self.turns(db, chat, limit=1)), None)
            if not last or last["id"] != turn or not last.get("limit"):
                raise RemoteError("A resposta já foi retomada.")
            db.execute("UPDATE turns SET quota_resume=0 WHERE id=?", (turn,))
        elif operation == 'reorder':
            if remote:
                raise RemoteError("Organize a fila no computador.")
            ids = body.get('ids')
            rows = db.execute("SELECT id,position FROM deliveries WHERE agent_id=? AND state='queued' ORDER BY position", (owner,)).fetchall()
            if not isinstance(ids, list) or len(ids) != len(rows) or len(set(ids)) != len(ids) or set(ids) != {r['id'] for r in rows}:
                raise RemoteError("A fila mudou. Atualize antes de reorganizar.")
            for identity, row in zip(ids, rows):
                db.execute("UPDATE deliveries SET position=? WHERE id=?", (row['position'], identity))
        elif operation in ('cancel', 'edit', 'retry', 'now', 'steer'):
            row = db.execute("SELECT * FROM deliveries WHERE id=? AND agent_id=? AND state IN ('queued','failed')",
                             (field(body, 'delivery', 64), owner)).fetchone()
            if not row or (remote and (not row['remote'] or row['chat_id'] != chat['id'])):
                raise RemoteError("Esse pedido já iniciou ou não está disponível.")
            payload = json.loads(row['payload'])
            if operation == 'now':
                if remote:
                    raise RemoteError("Interrompa o agente pelo computador.")
                if row['state'] != 'queued':
                    raise RemoteError("Somente pedidos na fila podem ser enviados agora.")
                self.send_now(db, chat['project_id'], owner, row['id'], row['chat_id'], payload['mode'])
            elif operation == 'steer':
                if remote:
                    raise RemoteError("Oriente o agente pelo computador.")
                if row['state'] != 'queued' or not self.steer(db, row):
                    raise RemoteError("O agente não pode receber esta mensagem agora. Ela continua na fila.")
            elif operation == 'edit':
                if row['state'] != 'queued':
                    raise RemoteError("Somente pedidos na fila podem ser editados.")
                payload['prompt'] = field(body, 'prompt', 24000)
                db.execute("UPDATE deliveries SET payload=? WHERE id=?", (json.dumps(payload), row['id']))
            else:
                db.execute("UPDATE deliveries SET state=?,error=NULL WHERE id=?",
                           ('queued' if operation == 'retry' else 'cancelled', row['id']))
        else:
            raise RemoteError("Ação de fila inválida.")
