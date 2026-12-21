"""What can be done with one message: go on from it in another conversation, take the conversation back to it, or pin it.

Nothing is deleted. Going back moves the later messages to an archived conversation, from where they can return.
A turn whose provider session holds more than its conversation shows is `severed`: the next request starts a new
session with a summary, so the agent does not remember what was taken out.
"""
import json
import uuid

from remote_jobs import RemoteError

MESSAGE_ACTIONS = ("fork-chat", "rewind-chat", "rejoin-chat", "pin-message")


class AgentMessages:
    @staticmethod
    def initialize_messages(db):
        existing = {column["name"] for column in db.execute("PRAGMA table_info(turns)")}
        for name in ("severed", "pinned"):
            if name not in existing:
                db.execute(f"ALTER TABLE turns ADD COLUMN {name} INTEGER NOT NULL DEFAULT 0")

    def message_action(self, db, chat, action, body):
        from agent_workspace import field
        if action == "rejoin-chat":
            return self.rejoin_chat(db, chat, body)
        row = db.execute("SELECT rowid AS place,* FROM turns WHERE id=? AND chat_id=?", (field(body, "turn", 64), chat["id"])).fetchone()
        if not row:
            raise RemoteError("Esta mensagem não está mais na conversa.")
        if action == "pin-message":
            db.execute("UPDATE turns SET pinned=? WHERE id=?", (body.get("pinned") is True, row["id"]))
            return {}
        return self.fork_chat(db, chat, row, body.get("before") is True) if action == "fork-chat" else self.rewind_chat(db, chat, row)

    def pins(self, db, chat):
        """The pinned answers of the conversation, including the ones too old to be on the page."""
        from agent_workspace import HELLO, split_result, without_handoff
        rows = db.execute("SELECT id,task_id,prompt FROM turns WHERE chat_id=? AND pinned=1 ORDER BY rowid", (chat["id"],)).fetchall()
        if not rows:
            return []
        with self.jobs.db() as jobs:
            said = {row["id"]: jobs.execute("SELECT result FROM tasks WHERE id=?", (row["task_id"],)).fetchone() for row in rows}
        return [{"id": row["id"], "text": (without_handoff(split_result(said[row["id"]]["result"])[0] or "") if said[row["id"]] else "")[:400]
                 or ("" if row["prompt"] == HELLO else row["prompt"][:400])} for row in rows]

    def fork_chat(self, db, chat, row, before):
        """A new conversation with what was said up to this message. `before` leaves the message itself out, to write it again."""
        from agent_workspace import now
        if not before and self.working([row]):
            raise RemoteError("Espere a resposta terminar para continuar a partir dela.")
        rows = db.execute(f"SELECT * FROM turns WHERE chat_id=? AND rowid{'<' if before else '<='}? ORDER BY rowid", (chat["id"], row["place"])).fetchall()
        identity, stamp = uuid.uuid4().hex, now()
        db.execute("INSERT INTO chats(id,project_id,title,updated,folder_id,agent_id) VALUES(?,?,?,?,?,?)",
                   (identity, chat["project_id"], chat["title"], stamp, chat["folder_id"], chat["agent_id"]))
        names = {turn["id"]: uuid.uuid4().hex for turn in rows}
        for turn in rows:
            copy = {**dict(turn), "id": names[turn["id"]], "chat_id": identity, "severed": 1, "pinned": 0, "recovered": 1, "quota_resume": 0,
                    "indexed": 1, "continued": names.get(turn["continued"], ""),
                    "attachments": json.dumps([file["id"] for file in self.copy_files(db, turn, chat["id"], identity)])}
            db.execute(f"INSERT INTO turns({','.join(copy)}) VALUES({','.join('?' * len(copy))})", tuple(copy.values()))
            db.execute("INSERT OR IGNORE INTO library_seen VALUES(?)", (copy["id"],))  # its files are there already
        if db.execute("SELECT 1 FROM direct_agents WHERE chat=?", (chat["id"],)).fetchone():  # the agent goes on from the new one
            db.execute("UPDATE direct_agents SET chat=? WHERE chat=?", (identity, chat["id"]))
        self.summarize_again(db, db.execute("SELECT * FROM chats WHERE id=?", (identity,)).fetchone(), self.checkpoint(db, chat))
        return {"id": identity, "draft": row["prompt"] if before else "",
                "attachments": self.copy_files(db, row, chat["id"], identity) if before else []}

    def rewind_chat(self, db, chat, row):
        """Take this message and the ones after it out of the conversation."""
        from agent_workspace import now
        rows = db.execute("SELECT id,task_id FROM turns WHERE chat_id=? AND rowid>=? ORDER BY rowid", (chat["id"], row["place"])).fetchall()
        if self.working(rows):
            raise RemoteError("O agente está trabalhando nesta conversa. Interrompa ou aguarde antes de voltar.")
        if db.execute("SELECT 1 FROM deliveries WHERE state='queued' AND chat_id=?", (chat["id"],)).fetchone():
            raise RemoteError("Há pedidos na fila desta conversa. Cancele ou aguarde antes de voltar.")
        aside = uuid.uuid4().hex
        db.execute("INSERT INTO chats(id,project_id,title,updated,folder_id,agent_id,archived) VALUES(?,?,?,?,?,?,1)",
                   (aside, chat["project_id"], chat["title"][:60] + " (antes de voltar)", now(), chat["folder_id"], chat["agent_id"]))
        self.save_checkpoint(db, {"id": aside}, self.checkpoint(db, chat))
        files = self.copy_files(db, row, chat["id"], chat["id"])  # the message goes back to the field with what it had
        self.move_turns(db, [turn["id"] for turn in rows], chat["id"], aside)
        mark = db.execute("SELECT COALESCE(MAX(severed),0)+1 FROM turns WHERE chat_id=?", (chat["id"],)).fetchone()[0]
        db.execute("UPDATE turns SET severed=? WHERE chat_id=? AND severed=0", (mark, chat["id"]))
        self.summarize_again(db, chat, self.checkpoint(db, chat))
        return {"aside": aside, "mark": mark, "turns": [turn["id"] for turn in rows], "draft": row["prompt"], "attachments": files}

    def rejoin_chat(self, db, chat, body):
        """Undo of going back, while nothing else was said."""
        from agent_workspace import field
        aside = db.execute("SELECT * FROM chats WHERE id=? AND project_id=? AND agent_id IS ?",
                           (field(body, "aside", 40), chat["project_id"], chat["agent_id"])).fetchone()
        rows = db.execute("SELECT rowid AS place,id FROM turns WHERE chat_id=? ORDER BY rowid", (aside["id"],)).fetchall() if aside else []
        last = db.execute("SELECT COALESCE(MAX(rowid),0) FROM turns WHERE chat_id=?", (chat["id"],)).fetchone()[0]
        if not rows or aside["id"] == chat["id"] or self.trashed(db, aside["id"]):
            raise RemoteError("As mensagens não estão mais guardadas.")
        if last > rows[0]["place"] or db.execute("SELECT 1 FROM deliveries WHERE state='queued' AND chat_id=?", (chat["id"],)).fetchone():
            raise RemoteError("A conversa já continuou. As mensagens tiradas estão em Arquivadas.")
        self.move_turns(db, [turn["id"] for turn in rows], aside["id"], chat["id"])
        db.execute("UPDATE turns SET severed=0 WHERE chat_id=? AND severed=?", (chat["id"], body.get("mark") if type(body.get("mark")) is int else -1))
        self.save_checkpoint(db, chat, self.checkpoint(db, aside))
        for table in ("checkpoints", "chat_events"):
            db.execute(f"DELETE FROM {table} WHERE chat_id=?", (aside["id"],))
        db.execute("UPDATE agent_memories SET source_chat=? WHERE source_chat=?", (chat["id"], aside["id"]))
        db.execute("DELETE FROM chats WHERE id=?", (aside["id"],))
        self.refresh_agent_context(db, chat["agent_id"])
        return {}

    @staticmethod
    def move_turns(db, turns, source, target):
        for identity in turns:
            for file in json.loads(db.execute("SELECT attachments FROM turns WHERE id=?", (identity,)).fetchone()[0] or "[]"):
                db.execute("UPDATE attachments SET chat_id=? WHERE id=? AND chat_id=?", (target, file, source))
            db.execute("UPDATE turns SET chat_id=? WHERE id=?", (target, identity))
            db.execute("UPDATE deliveries SET chat_id=? WHERE id=? AND chat_id=?", (target, identity, source))
            db.execute("DELETE FROM chat_events WHERE chat_id=? AND turn_id=?", (source, identity))

    @staticmethod
    def copy_files(db, turn, source, target):
        """The files stay where they are; the other message only points to them too."""
        result = []
        for identity in json.loads(turn["attachments"] or "[]"):
            file = db.execute("SELECT * FROM attachments WHERE id=? AND chat_id=?", (identity, source)).fetchone()
            if file:
                copy = {**dict(file), "id": uuid.uuid4().hex, "chat_id": target}
                db.execute(f"INSERT INTO attachments({','.join(copy)}) VALUES({','.join('?' * len(copy))})", tuple(copy.values()))
                result.append({key: copy[key] for key in ("id", "name", "path", "size")})
        return result

    def summarize_again(self, db, chat, previous):
        """The checkpoint of what is left. What the person wrote there by hand stays."""
        manual = previous.get("_manual", [])
        self.save_checkpoint(db, chat, {"objective": previous.get("objective", ""), **{key: previous[key] for key in manual if key in previous},
                                        **({"_manual": manual} if manual else {})})
        turns = list(self.turns(db, chat))
        self.index(db, chat, [{**turn, "indexed": 0} for turn in turns])
        self.refresh_agent_context(db, chat["agent_id"])
