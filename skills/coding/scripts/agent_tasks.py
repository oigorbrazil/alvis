"""Tasks: requests handed to an agent in a conversation of their own, followed together in one page.

A task is a normal conversation, so the queue, the permissions, the archive and the trash already know it.
Here is only which conversations are tasks and the last answer the person saw in each one.
"""
import json

from agent_conversation import split_result
from agent_interactions import cards
from agent_limits import out_of_quota, without_notice
from agent_trash import KEPT
from remote_jobs import BUSY, RemoteError, now

LINES = 200
SECTIONS = ("needs_you", "working", "waiting", "done", "archived")


def section_of(state, seen, archived):
    """Where a task shows. A question and an ended quota wait for the person even after being seen."""
    if archived:
        return "archived"
    if state in ("needs_input", "limit"):
        return "needs_you"
    if state == "queued":
        return "waiting"
    if state in BUSY:
        return "working"
    return "done" if seen or state == "stopped" else "needs_you"


def chosen_files(body):
    files = body.get("files", [])
    if not isinstance(files, list) or not all(isinstance(path, str) for path in files):
        raise RemoteError("Escolha até cinco anexos distintos.")
    return files


class AgentTasks:
    def initialize_tasks(self, db):
        db.execute("""CREATE TABLE IF NOT EXISTS agent_tasks(
            chat_id TEXT PRIMARY KEY, created TEXT NOT NULL, seen TEXT NOT NULL DEFAULT '')""")
        # What Alvis handed over before this page existed was already told on its own page.
        db.execute("""INSERT OR IGNORE INTO agent_tasks SELECT chat_id,created,
            COALESCE((SELECT id FROM turns WHERE chat_id=v.chat_id ORDER BY rowid DESC LIMIT 1),'') FROM voice_tasks v""")

    def hand_over(self, db, agent, chat, request, prompt, mode, files=(), effort=""):
        """Open a conversation with the agent and send the request to it."""
        self.dispatch(db, "new-chat", {"project": agent["project_id"], "agent": agent["id"], "request": chat}, False)
        row = db.execute("SELECT * FROM chats WHERE id=?", (chat,)).fetchone()
        attached = [self.attach(db, row, {"path": path}, False)["attachment"]["id"] for path in files]
        self.dispatch(db, "send", {"project": agent["project_id"], "chat": chat, "profile": agent["id"], "request": request,
                                   "prompt": prompt, "mode": mode, "model": "", "attachments": attached, "effort": effort}, False)
        db.execute("INSERT OR IGNORE INTO agent_tasks(chat_id,created) VALUES(?,?)", (chat, now()))

    def task_action(self, db, action, body):
        from agent_workspace import field
        if action == "tasks":
            self.drain_queue(db)
            agents = self.colleagues(db)
            for agent in agents:
                agent.pop("instructions")
            return {"agents": agents, "tasks": self.task_lines(db)}
        chat = field(body, "chat", 40)
        identity, prompt, mode = field(body, "request", 64), field(body, "prompt", 24000), body.get("mode")
        agent = next((agent for agent in self.colleagues(db) if agent["id"] == field(body, "agent", 40)), None)
        if not agent:
            raise RemoteError("Este agente não está mais disponível.")
        files = chosen_files(body)
        known = db.execute("SELECT chat_id,payload FROM deliveries WHERE id=?", (identity,)).fetchone()
        if known:  # asked again after a lost answer: the files were copied the first time
            payload = json.loads(known["payload"])
            if (known["chat_id"], payload["profile"], payload["prompt"], payload["mode"]) != (chat, agent["id"], prompt, mode):
                raise RemoteError("O identificador já pertence a outro pedido.")
        else:
            self.hand_over(db, agent, chat, identity, prompt, mode, files, body.get("effort") or "")
        return {"chat": chat, "project": agent["project_id"], "workspace": agent["workspace"]}

    def task_lines(self, db):
        rows = db.execute(f"""SELECT k.seen,k.created,c.id AS chat,c.title,c.updated,c.archived,c.project_id AS project,
                a.id AS agent,a.name,a.provider,w.id AS workspace,w.name AS profile,
                EXISTS (SELECT 1 FROM voice_tasks WHERE chat_id=c.id) AS by_opus,
                t.id AS turn,t.task_id,t.mode,t.private,t.created AS asked
            FROM agent_tasks k JOIN chats c ON c.id=k.chat_id JOIN profiles a ON a.id=c.agent_id
            JOIN projects p ON p.id=c.project_id JOIN workspaces w ON w.id=p.workspace_id
            LEFT JOIN turns t ON t.rowid=(SELECT MAX(rowid) FROM turns WHERE chat_id=c.id)
            WHERE c.id {KEPT} AND a.id {KEPT} AND w.id {KEPT} ORDER BY c.updated DESC,c.rowid DESC LIMIT ?""", (LINES,)).fetchall()
        lines = []
        with self.jobs.db() as jobs:
            for row in rows:
                # A request that has not started yet says more than the answer before it.
                next_up = db.execute("""SELECT state,error,payload FROM deliveries WHERE chat_id=?
                    AND (state='queued' OR state='failed' AND created>?) ORDER BY position DESC LIMIT 1""", (row["chat"], row["asked"] or "")).fetchone()
                state, preview, when, mode = "interrupted", "", row["updated"], row["mode"]
                task = jobs.execute("SELECT state,result,error,failure_kind,updated FROM tasks WHERE id=?", (row["task_id"],)).fetchone() if row["task_id"] else None
                if task:
                    state, when = task["state"], task["updated"]
                    if state in BUSY:
                        if any(card["state"] == "pending" for card in cards(self.jobs.task_folder(row["task_id"]))):
                            state = "needs_input"
                    elif out_of_quota(task):
                        state = "limit"
                        preview = without_notice(split_result(task["result"])[0])
                    else:
                        state = "stopped" if task["failure_kind"] == "stopped" else state
                        preview = split_result(task["result"])[0] or task["error"] or ""
                seen = row["turn"] is not None and row["seen"] == row["turn"]
                if next_up and state not in BUSY and state != "needs_input":
                    state, preview, seen = next_up["state"], next_up["error"] or "", False
                    mode = mode or json.loads(next_up["payload"])["mode"]
                lines.append({**{key: row[key] for key in ("chat", "title", "project", "agent", "name", "provider", "workspace", "profile", "created")},
                              "turn": row["turn"] or "", "state": state, "section": section_of(state, seen, row["archived"]),
                              "mode": mode or "read-only", "when": when, "by_opus": bool(row["by_opus"]), "archived": bool(row["archived"]),
                              "preview": "" if row["private"] else " ".join(preview.split())[:160]})
                if row["private"]:
                    lines[-1]["title"] = "Conversa privada"
        return lines
