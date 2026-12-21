"""Trash for agents, profiles and conversations: hidden at once, restorable for the days the user chose, then removed for good.

The marks live in their own table, so an older app version still opens the same database.
"""
from datetime import datetime, timedelta, timezone
import os
import shutil
import sqlite3
import stat
import sys

from remote_jobs import BUSY, RemoteError, now

KEPT = "NOT IN (SELECT id FROM trash)"
# Alvis, the main agent, belongs to every profile and has its own page, so the lists of agents leave it out.
NOT_VOICE = "NOT IN (SELECT agent_id FROM voice_agents)"


def remove_folder(path):
    def writable(function, target, _error):
        # Git marks its objects read-only, which stops a plain removal on Windows.
        os.chmod(target, stat.S_IWRITE)
        function(target)

    if path.is_dir():
        shutil.rmtree(path, onerror=writable)


class AgentTrash:
    def initialize_trash(self, db):
        # 'purged' keeps only the name of an agent that answered in a conversation of another one.
        db.execute("""CREATE TABLE IF NOT EXISTS trash(
            id TEXT PRIMARY KEY, kind TEXT NOT NULL, deleted TEXT NOT NULL)""")

    @staticmethod
    def trashed(db, identity):
        return db.execute("SELECT 1 FROM trash WHERE id=?", (identity,)).fetchone() is not None

    def working(self, tasks):
        self.jobs.refresh()
        with self.jobs.db() as jobs:
            return any((row := jobs.execute("SELECT state FROM tasks WHERE id=?", (task["task_id"],)).fetchone())
                       and row["state"] in BUSY for task in tasks)

    def require_idle(self, db, agents):
        marks = ",".join("?" * len(agents))
        if self.working(db.execute(f"""SELECT t.task_id FROM turns t JOIN chats c ON c.id=t.chat_id
                WHERE c.agent_id IN ({marks}) OR t.profile_id IN ({marks})
                UNION ALL SELECT task FROM group_messages WHERE finished=0 AND member IN ({marks})""",
                (*agents, *agents, *agents)).fetchall()):
            raise RemoteError("O agente está trabalhando. Interrompa ou aguarde a resposta antes de excluir.")
        if db.execute(f"SELECT 1 FROM deliveries WHERE state='queued' AND agent_id IN ({marks})", agents).fetchone():
            raise RemoteError("Há pedidos na fila deste agente. Cancele ou aguarde antes de excluir.")

    def organize_chat(self, db, chat, action, body):
        """Rename, pin, archive or delete. None of them changes when the conversation was last used."""
        from agent_workspace import field
        identity = chat["id"]
        if action == "rename-chat":
            title = " ".join(field(body, "title", 80).split())
            db.execute("UPDATE chats SET title=? WHERE id=?", (title, identity))
            return {"title": title}
        if action == "pin-chat":
            # Pinning an archived conversation brings it back to the list.
            db.execute("UPDATE chats SET pinned=?,archived=0 WHERE id=?", (body.get("pinned") is True, identity))
            return {}
        archived = body.get("archived") is True
        if action == "trash-chat" or archived:
            verb = "excluir" if action == "trash-chat" else "arquivar"
            if self.working(db.execute("SELECT task_id FROM turns WHERE chat_id=?", (identity,)).fetchall()):
                raise RemoteError(f"O agente está trabalhando nesta conversa. Interrompa ou aguarde antes de {verb}.")
            if db.execute("SELECT 1 FROM deliveries WHERE state='queued' AND chat_id=?", (identity,)).fetchone():
                raise RemoteError(f"Há pedidos na fila desta conversa. Cancele ou aguarde antes de {verb}.")
        if action == "archive-chat":
            db.execute("UPDATE chats SET archived=?,pinned=CASE WHEN ? THEN 0 ELSE pinned END WHERE id=?",
                       (archived, archived, identity))
            return {}
        db.execute("INSERT INTO trash VALUES(?,'chat',?)", (identity, now()))
        # What was said there leaves the summary the other conversations receive.
        self.refresh_agent_context(db, chat["agent_id"])
        return {}

    def trash_days(self, db):
        return int(self.limit_settings(db)["trash_days"])

    def trash_action(self, db, action, body):
        from agent_workspace import field
        if action == "trash":
            return {"items": self.trash_items(db), "days": self.trash_days(db)}
        if action == "trash-agent":
            agent = field(body, "agent", 40)
            row = db.execute(f"SELECT * FROM profiles WHERE id=? AND execution_only=0 AND id {KEPT}", (agent,)).fetchone()
            if not row:
                raise RemoteError("Agente indisponível.")
            if self.is_voice(db, agent):
                raise RemoteError("O Alvis é o agente principal e não pode ser excluído. Para não usar a voz, desligue-a na aba Seu Alvis.")
            self.require_idle(db, [agent])
            db.execute("INSERT INTO trash VALUES(?,'agent',?)", (agent, now()))
            # The other agents of this project keep both providers available.
            self.ensure_providers(db, row["project_id"])
            return {"name": row["name"]}
        if action == "trash-workspace":
            return self.trash_workspace(db, field(body, "workspace", 40), field(body, "destination", 40, optional=True))
        item = db.execute("SELECT * FROM trash WHERE id=? AND kind<>'purged'", (field(body, "id", 40),)).fetchone()
        if not item:
            raise RemoteError("Este item não está mais na Lixeira.")
        if action == "purge":
            self.purge(db, item)
            return {}
        return self.restore(db, item, body)

    def trash_workspace(self, db, workspace, destination):
        row = db.execute(f"SELECT * FROM workspaces WHERE id=? AND id {KEPT}", (workspace,)).fetchone()
        if not row:
            raise RemoteError("Perfil indisponível.")
        if db.execute(f"SELECT COUNT(*) FROM workspaces WHERE id {KEPT}").fetchone()[0] < 2:
            raise RemoteError("Mantenha pelo menos um perfil. Crie outro antes de excluir este.")
        moved = []
        # Alvis serves every profile, so its folder never goes away with one of them.
        db.execute(f"""UPDATE projects SET workspace_id=(SELECT id FROM workspaces WHERE id<>? AND id {KEPT} ORDER BY rowid LIMIT 1)
            WHERE workspace_id=? AND id IN (SELECT project_id FROM profiles WHERE id IN (SELECT agent_id FROM voice_agents))""",
                   (workspace, workspace))
        if destination:
            if destination == workspace or not db.execute(
                    f"SELECT 1 FROM workspaces WHERE id=? AND id {KEPT}", (destination,)).fetchone():
                raise RemoteError("Escolha outro perfil para receber os agentes.")
            moved = [r["id"] for r in db.execute(f"SELECT id FROM projects WHERE workspace_id=?", (workspace,))]
            db.execute("UPDATE projects SET workspace_id=? WHERE workspace_id=?", (destination, workspace))
        else:
            agents = [r["id"] for r in db.execute("""SELECT a.id FROM profiles a JOIN projects p ON p.id=a.project_id
                WHERE p.workspace_id=?""", (workspace,))]
            if agents:
                self.require_idle(db, agents)
        db.execute("INSERT INTO trash VALUES(?,'workspace',?)", (workspace, now()))
        # Frees the name for a new profile.
        db.execute("UPDATE workspaces SET name_key=? WHERE id=?", ("trash:" + workspace, workspace))
        return {"name": row["name"], "moved": moved}

    def trash_items(self, db):
        items, days = [], self.trash_days(db)
        for row in db.execute("SELECT * FROM trash WHERE kind<>'purged' ORDER BY deleted DESC,rowid DESC").fetchall():
            elapsed = datetime.now(timezone.utc) - self.moment(row["deleted"])
            item = {"id": row["id"], "kind": row["kind"], "deleted": row["deleted"],
                    "daysLeft": max(1, days - elapsed.days) if days else None}
            if row["kind"] == "agent":
                item.update(db.execute("""SELECT a.name,a.provider,w.name AS workspace_name,
                        (SELECT COUNT(*) FROM chats WHERE agent_id=a.id AND id NOT IN (SELECT id FROM trash)) AS chats
                    FROM profiles a JOIN projects p ON p.id=a.project_id JOIN workspaces w ON w.id=p.workspace_id
                    WHERE a.id=?""", (row["id"],)).fetchone())
            elif row["kind"] == "chat":
                item.update(db.execute("""SELECT c.title AS name,c.agent_id,a.name AS agent_name,w.name AS workspace_name,
                        (SELECT COUNT(*) FROM turns WHERE chat_id=c.id) AS requests
                    FROM chats c JOIN projects p ON p.id=c.project_id JOIN workspaces w ON w.id=p.workspace_id
                    LEFT JOIN profiles a ON a.id=c.agent_id WHERE c.id=?""", (row["id"],)).fetchone())
            else:
                item.update(db.execute(f"""SELECT w.name,(SELECT COUNT(*) FROM profiles a JOIN projects p ON p.id=a.project_id
                        WHERE p.workspace_id=w.id AND a.execution_only=0
                            AND a.id {NOT_VOICE}) AS agents,
                        (SELECT COUNT(*) FROM chats c JOIN projects p ON p.id=c.project_id WHERE p.workspace_id=w.id
                            AND c.id NOT IN (SELECT id FROM trash)) AS chats
                    FROM workspaces w WHERE w.id=?""", (row["id"],)).fetchone())
            items.append(item)
        return items

    def restore(self, db, item, body):
        identity = item["id"]
        if item["kind"] == "chat":
            owner = db.execute("""SELECT w.id,w.name,c.agent_id,a.name AS agent FROM chats c JOIN projects p ON p.id=c.project_id
                JOIN workspaces w ON w.id=p.workspace_id LEFT JOIN profiles a ON a.id=c.agent_id WHERE c.id=?""",
                               (identity,)).fetchone()
            if self.trashed(db, owner["id"]):
                raise RemoteError(f"Restaure primeiro o perfil {owner['name']}, que também está na Lixeira.")
            if self.trashed(db, owner["agent_id"]):
                raise RemoteError(f"Restaure primeiro o agente {owner['agent']}, que também está na Lixeira.")
            db.execute("DELETE FROM trash WHERE id=?", (identity,))
            self.refresh_agent_context(db, owner["agent_id"])
            return {"workspace": owner["id"]}
        if item["kind"] == "agent":
            owner = db.execute("""SELECT w.id,w.name FROM profiles a JOIN projects p ON p.id=a.project_id
                JOIN workspaces w ON w.id=p.workspace_id WHERE a.id=?""", (identity,)).fetchone()
            if self.trashed(db, owner["id"]):
                raise RemoteError(f"Restaure primeiro o perfil {owner['name']}, que também está na Lixeira.")
            db.execute("DELETE FROM trash WHERE id=?", (identity,))
            return {"workspace": owner["id"]}
        base = name = db.execute("SELECT name FROM workspaces WHERE id=?", (identity,)).fetchone()["name"]
        copy = 2
        while db.execute("SELECT 1 FROM workspaces WHERE name_key=?", (name.casefold(),)).fetchone():
            name, copy = f"{base[:58]} ({copy})", copy + 1
        db.execute("UPDATE workspaces SET name=?,name_key=? WHERE id=?", (name, name.casefold(), identity))
        # Undo of a deletion that moved the agents elsewhere.
        moved = body.get("moved") or []
        if not isinstance(moved, list) or not all(isinstance(project, str) for project in moved):
            raise RemoteError("Campo inválido: moved.")
        db.executemany("UPDATE projects SET workspace_id=? WHERE id=?", [(identity, project) for project in moved])
        db.execute("DELETE FROM trash WHERE id=?", (identity,))
        return {"workspace": identity}

    def purge(self, db, item):
        if item["kind"] == "agent":
            self.purge_agent(db, item["id"])
            return
        if item["kind"] == "chat":
            self.purge_chats(db, [item["id"]])
            return
        projects = [row["id"] for row in db.execute("SELECT id FROM projects WHERE workspace_id=?", (item["id"],))]
        for project in projects:
            for row in db.execute("SELECT id FROM profiles WHERE project_id=? AND execution_only=0", (project,)).fetchall():
                self.purge_agent(db, row["id"])
            self.purge_project(db, project)
        for team in db.execute("SELECT id FROM agent_groups WHERE workspace=?", (item["id"],)).fetchall():
            self.purge_group_runs(db, team["id"])
        db.execute("DELETE FROM agent_groups WHERE workspace=?", (item["id"],))
        db.execute("DELETE FROM roster_sections WHERE workspace=?", (item["id"],))
        db.execute("DELETE FROM workspaces WHERE id=?", (item["id"],))
        db.execute("DELETE FROM trash WHERE id=?", (item["id"],))

    def purge_agent(self, db, agent):
        project = db.execute("""SELECT p.id,p.personal FROM projects p JOIN profiles a ON a.project_id=p.id
            WHERE a.id=?""", (agent,)).fetchone()
        self.purge_chats(db, [row["id"] for row in db.execute("SELECT id FROM chats WHERE agent_id=?", (agent,))])
        # Files first: if one is in use, everything rolls back and the item stays in the trash.
        remove_folder(self.home / "agents" / agent)
        db.execute("DELETE FROM roster_items WHERE item=?", (agent,))
        db.execute("DELETE FROM direct_agents WHERE agent=?", (agent,))
        db.execute("DELETE FROM deliveries WHERE agent_id=?", (agent,))
        for row in db.execute("SELECT token FROM split_work WHERE agent=? UNION SELECT chat_id FROM split_files WHERE agent_id=?", (agent,agent)).fetchall():
            if self.finish_split(db, agent, row["token"], discard=True)["state"] != "closed":
                raise RemoteError("Aguarde o fim da execução temporária.")
        db.execute("DELETE FROM split_usage WHERE agent=?", (agent,))
        db.execute("DELETE FROM agent_memories WHERE agent_id=?", (agent,))
        db.execute("DELETE FROM queue_settings WHERE agent_id=?", (agent,))
        db.execute("DELETE FROM voice_tasks WHERE agent_id=? OR assistant=?", (agent, agent))
        db.execute("DELETE FROM voice_agents WHERE agent_id=?", (agent,))
        db.execute("DELETE FROM trash WHERE id=?", (agent,))
        if db.execute("SELECT 1 FROM turns WHERE profile_id=?", (agent,)).fetchone():
            db.execute("UPDATE profiles SET execution_only=1,instructions='',model=NULL WHERE id=?", (agent,))
            db.execute("INSERT INTO trash VALUES(?,'purged',?)", (agent, now()))
        else:
            db.execute("DELETE FROM profiles WHERE id=?", (agent,))
        if project["personal"] and not db.execute(
                "SELECT 1 FROM profiles WHERE project_id=? AND execution_only=0", (project["id"],)).fetchone():
            self.purge_project(db, project["id"])

    def purge_project(self, db, project):
        """Forget the project. Only the private folder the app made is removed, never a folder the user linked."""
        row = db.execute("SELECT personal FROM projects WHERE id=?", (project,)).fetchone()
        if not row:
            return
        self.purge_chats(db, [r["id"] for r in db.execute("SELECT id FROM chats WHERE project_id=?", (project,))])
        if row["personal"]:
            remove_folder(self.home / "standalone" / project)
        db.execute("DELETE FROM trash WHERE id IN (SELECT id FROM profiles WHERE project_id=?)", (project,))
        for table in ("profiles", "folders"):
            db.execute(f"DELETE FROM {table} WHERE project_id=?", (project,))
        db.execute("DELETE FROM projects WHERE id=?", (project,))

    def purge_chats(self, db, chats):
        for chat in chats:
            # A conversation that went on from this one shows the same answers.
            turns = db.execute("""SELECT id,task_id FROM turns WHERE chat_id=?
                AND task_id NOT IN (SELECT task_id FROM turns WHERE chat_id<>?)""", (chat, chat)).fetchall()
            self.purge_tasks(turns)
            db.execute("UPDATE agent_memories SET source_chat=NULL WHERE source_chat=?", (chat,))
            for table in ("agent_tasks", "voice_tasks", "deliveries", "attachments", "chat_events", "checkpoints", "turns"):
                db.execute(f"DELETE FROM {table} WHERE chat_id=?", (chat,))
            db.execute("DELETE FROM trash WHERE id=?", (chat,))
            db.execute("DELETE FROM direct_agents WHERE chat=?", (chat,))
            db.execute("DELETE FROM chats WHERE id=?", (chat,))
        # A deleted agent that only answered here has nothing left to name.
        db.execute("""DELETE FROM profiles WHERE id IN (SELECT id FROM trash WHERE kind='purged')
            AND id NOT IN (SELECT profile_id FROM turns) AND id NOT IN (SELECT agent_id FROM chats WHERE agent_id IS NOT NULL)""")
        db.execute("DELETE FROM trash WHERE kind='purged' AND id NOT IN (SELECT id FROM profiles)")

    def purge_tasks(self, turns):
        with self.jobs.db() as jobs:
            for turn in turns:
                # A refused resume leaves a first attempt besides the task the turn points to.
                for task in jobs.execute("SELECT id,session_id FROM tasks WHERE id=? OR request_id IN (?,?)",
                                         (turn["task_id"], turn["id"], turn["id"] + ":renewed")).fetchall():
                    remove_folder(self.jobs.task_folder(task["id"]))
                    jobs.execute("DELETE FROM tasks WHERE id=?", (task["id"],))
                    jobs.execute("DELETE FROM sessions WHERE id=? AND NOT EXISTS (SELECT 1 FROM tasks WHERE session_id=?)",
                                 (task["session_id"], task["session_id"]))

    @staticmethod
    def moment(value):
        return datetime.fromisoformat(value.replace("Z", "+00:00"))

    def purge_expired(self):
        """Each item on its own, so a file in use only postpones that one."""
        with self.db() as db:
            days = self.trash_days(db)
            changed = db.execute("SELECT updated FROM limit_settings WHERE name='trash_days'").fetchone()
            # After a shorter time is chosen there is still one day to take something back.
            if not days or changed and datetime.now(timezone.utc) - self.moment(changed["updated"]) < timedelta(days=1):
                return
            limit = datetime.now(timezone.utc) - timedelta(days=days)
            due = [row["id"] for row in db.execute("SELECT id,deleted FROM trash WHERE kind<>'purged'")
                   if self.moment(row["deleted"]) <= limit]
        for identity in due:
            try:
                with self.db() as db:
                    db.execute("BEGIN IMMEDIATE")
                    item = db.execute("SELECT * FROM trash WHERE id=?", (identity,)).fetchone()
                    if item and self.moment(item["deleted"]) <= limit:
                        self.purge(db, item)
            except (OSError, RemoteError, sqlite3.Error) as error:
                print(f"Lixeira: {error}", file=sys.stderr, flush=True)
