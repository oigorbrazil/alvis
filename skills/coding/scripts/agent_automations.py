"""Automations that belong to an agent: the request enters that agent's queue and the answer stays in its conversations.

Both databases are only read here. Requests go through AgentWorkspace, which the scheduler shares with the app.
"""
from contextlib import closing, contextmanager
from pathlib import Path
import sqlite3

from agent_limits import LIMITED
from agent_trash import NOT_VOICE
from remote_jobs import BUSY, RemoteError


class LinkedAgents:
    def __init__(self, base, policy=None, workspace=None):
        self.home = Path(base).resolve() / "agent-workspace"
        self.policy, self.workspace = policy, workspace
        self.pending = True  # a restarted scheduler may find requests of an earlier one

    @contextmanager
    def read(self):
        """The app's database with the job history attached as `jobs`, or None before the first agent exists."""
        path, jobs = self.home / "workspace.sqlite3", self.home / "runner/jobs.sqlite3"
        if not path.is_file() or not jobs.is_file():
            yield None
            return
        with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True, timeout=10)) as db:
            db.row_factory = sqlite3.Row
            db.execute("ATTACH ? AS jobs", (jobs.as_uri() + "?mode=ro",))
            # Created together with the last tables: without it, the first start is still preparing this file.
            yield db if self.has(db, "trash") else None

    @staticmethod
    def has(db, table):
        return db.execute("SELECT 1 FROM main.sqlite_master WHERE name=?", (table,)).fetchone() is not None

    def listed(self):
        """Every agent of every profile, with the folder it works in now."""
        with self.read() as db:
            # After an update, the scheduler may read the file before the app adds this table.
            spoken = f"AND a.id {NOT_VOICE}" if db and self.has(db, "voice_agents") else ""
            rows = db.execute(f"""SELECT a.id,a.name,a.provider,a.model,p.id AS project,f.path,
                    w.id AS workspace,w.name AS workspace_name,
                    a.id IN (SELECT id FROM trash) OR w.id IN (SELECT id FROM trash) AS trashed
                FROM profiles a JOIN projects p ON p.id=a.project_id JOIN folders f ON f.id=p.primary_folder
                JOIN workspaces w ON w.id=p.workspace_id WHERE a.execution_only=0 {spoken}
                ORDER BY w.rowid,a.name COLLATE NOCASE""").fetchall() if db else []
        return [{**dict(row), "trashed": bool(row["trashed"])} for row in rows]

    def find(self, identity):
        return next((agent for agent in self.listed() if agent["id"] == identity), None)

    def states(self, requests):
        """Where each automated request is: waiting in the queue, running or finished."""
        requests = list(dict.fromkeys(requests))
        if not requests:
            return {}
        found = """SELECT d.id,d.state,d.error AS refused,t.task_id,k.state AS task,k.failure_kind,k.error,k.result
            FROM deliveries d LEFT JOIN turns t ON t.id=d.id LEFT JOIN jobs.tasks k ON k.id=t.task_id
            WHERE d.chat_id NOT IN (SELECT id FROM trash) AND """
        states = {}
        with self.read() as db:
            for row in db.execute(f"{found} d.id IN ({','.join('?' * len(requests))})", requests).fetchall() if db else []:
                first = row["id"]
                # When the quota ends, the answer may go on in another request, with the other provider.
                while row["failure_kind"] in LIMITED and (following := db.execute(
                        found + "json_extract(d.payload,'$.continues')=? ORDER BY d.rowid DESC LIMIT 1", (row["id"],)).fetchone()):
                    row = following
                states[first] = {**self.state(row), "turn": row["id"]}
        return states

    def state(self, row):
        from agent_interactions import cards
        from agent_workspace import split_result
        if row["state"] != "started":
            status = {"queued": "waiting", "cancelled": "cancelled"}.get(row["state"], "failed")
            return {"status": status, "error": row["refused"], "result": ""}
        if row["task"] in BUSY:
            asking = any(card["state"] == "pending" for card in cards(self.home / "runner/tasks" / row["task_id"]))
            return {"status": "needs_input" if asking or row["task"] == "needs_input" else "running", "error": None, "result": ""}
        stopped = row["failure_kind"] == "stopped"
        status = "stopped" if stopped else "completed" if row["task"] == "succeeded" else "failed"
        return {"status": status, "error": None if stopped else row["error"], "result": split_result(row["result"])[0][-1500:]}

    def service(self):
        if self.workspace is None:
            from agent_workspace import AgentWorkspace
            self.workspace = AgentWorkspace(self.policy)
        return self.workspace

    def send(self, agent, item, request):
        """Queue the request in the automation's conversation, or in a new one. Returns the conversation."""
        try:
            chat = self.deliver(self.service(), agent, item, request)
        except (OSError, ValueError, sqlite3.Error) as error:
            raise RemoteError(str(error)) from error
        self.pending = True
        return chat

    @staticmethod
    def deliver(workspace, agent, item, request):
        with workspace.db() as db:
            db.execute("BEGIN IMMEDIATE")
            workspace.configure_runner(db)
            chat = item["last_session"] if item["reuse_session"] else None
            if not chat or workspace.trashed(db, chat) or not db.execute(
                    "SELECT 1 FROM chats WHERE id=? AND agent_id=? AND project_id=?",
                    (chat, agent["id"], agent["project"])).fetchone():
                chat = workspace.dispatch(db, "new-chat", {"project": agent["project"], "agent": agent["id"],
                                                           "request": request}, False)["id"]
                db.execute("UPDATE chats SET title=? WHERE id=?", (item["name"][:80], chat))
            workspace.dispatch(db, "send", {"project": agent["project"], "chat": chat, "profile": agent["id"], "request": request,
                                            "prompt": item["prompt"], "mode": item["mode"], "model": item["model"] or ""}, False)
        return chat

    def scheduled_workflows(self):
        """How many workflows wait for a time, which is what keeps the scheduler useful besides the automations."""
        with self.read() as db:
            return db.execute("SELECT COUNT(*) FROM workflows WHERE enabled=1 AND removed=''").fetchone()[0] if db and self.has(db, "workflows") else 0

    def advance_workflows(self, when):
        """Start the workflows that are due and take the open ones further while the app is closed."""
        with self.read() as db:
            if not db or not self.has(db, "workflow_runs") or not db.execute("""SELECT 1 FROM workflows WHERE enabled=1 AND next_run<=?
                    UNION ALL SELECT 1 FROM workflow_runs WHERE state='running' LIMIT 1""", (when.isoformat(timespec="minutes"),)).fetchone():
                return
        self.service().tick_workflows(when)
        self.service().sync_conversations()

    def advance(self, requests):
        """Keep the queue moving while the app is closed, for as long as an automated request is unfinished."""
        if not self.pending:
            return
        self.service().sync_conversations()
        self.pending = any(state["status"] in ("waiting", "running", "needs_input")
                           for state in self.states(requests()).values())
