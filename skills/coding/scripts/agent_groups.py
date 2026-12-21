"""Desktop roster. Sections never grant access to a filesystem path."""
import json
import uuid

from agent_conversation import split_result
from agent_steps import active_step, turn_steps
from remote_jobs import BUSY, RemoteError, now


class AgentGroups:
    def initialize_groups(self, db):
        db.execute("""CREATE TABLE IF NOT EXISTS roster_sections(
            id TEXT PRIMARY KEY, workspace TEXT NOT NULL, name TEXT NOT NULL, folded INTEGER DEFAULT 0)""")
        db.execute("""CREATE TABLE IF NOT EXISTS roster_items(
            item TEXT PRIMARY KEY, folder TEXT NOT NULL REFERENCES roster_sections(id) ON DELETE CASCADE)""")
        # Folders keep the order the person drags them into.
        if "position" not in {row["name"] for row in db.execute("PRAGMA table_info(roster_sections)")}:
            db.execute("ALTER TABLE roster_sections ADD COLUMN position INTEGER NOT NULL DEFAULT 0")
        if "parent" not in {r["name"] for r in db.execute("PRAGMA table_info(roster_sections)")}:
            db.execute("ALTER TABLE roster_sections ADD COLUMN parent TEXT NOT NULL DEFAULT ''")
        # Agents and groups keep the place they are dragged to, inside a folder or outside them.
        db.execute("""CREATE TABLE IF NOT EXISTS roster_positions(
            item TEXT PRIMARY KEY, workspace TEXT NOT NULL, position INTEGER NOT NULL)""")
        db.execute("""CREATE TABLE IF NOT EXISTS agent_groups(
            id TEXT PRIMARY KEY, workspace TEXT NOT NULL, name TEXT NOT NULL,
            leader TEXT NOT NULL, members TEXT NOT NULL)""")
        if "archived" not in {r["name"] for r in db.execute("PRAGMA table_info(agent_groups)")}:
            db.execute("ALTER TABLE agent_groups ADD COLUMN archived INTEGER NOT NULL DEFAULT 0")
        db.execute("""CREATE TABLE IF NOT EXISTS group_messages(
            team TEXT NOT NULL REFERENCES agent_groups(id) ON DELETE CASCADE,
            turn TEXT NOT NULL, member TEXT NOT NULL, name TEXT NOT NULL,
            text TEXT NOT NULL, task TEXT, finished INTEGER DEFAULT 0, failed INTEGER DEFAULT 0, created TEXT NOT NULL,
            UNIQUE(team,turn,member))""")

    def section_change(self, db, workspace, op, key, body):
        from agent_workspace import field
        folders = {r["id"]: r for r in db.execute(
            "SELECT * FROM roster_sections WHERE workspace=? ORDER BY position,rowid", (workspace,))}
        parent = field(body, "parent", 40, optional=True) or ""
        if (op != "folder" and key not in folders) or (parent and parent not in folders):
            raise RemoteError("Pasta indisponível.")
        if op == "copy-folder":
            parent = folders[key]["parent"]
        branch = [key] if key else []
        for item in branch:
            branch.extend(i for i,r in folders.items() if r["parent"] == item and i not in branch)
        if parent in branch:
            raise RemoteError("Escolha uma pasta fora desta ramificação.")
        if op == "nest":
            db.execute("UPDATE roster_sections SET parent=? WHERE id=?", (parent,key))
        else:
            position = max((r["position"] for r in folders.values()), default=-1)
            copies = {}
            for source in branch or [""]:
                position += 1
                dest = copies[source] = uuid.uuid4().hex
                name = folders[source]["name"] if source else field(body,"name",80)
                if source and source == key:
                    name = name[:72] + " (cópia)"
                owner = parent if source == key or not source else copies[folders[source]["parent"]]
                db.execute("INSERT INTO roster_sections(id,workspace,name,position,parent) VALUES(?,?,?,?,?)",
                           (dest,workspace,name,position,owner))
            if branch:
                self.copy_section_items(db, workspace, copies)
            key = copies[branch[0] if branch else ""]
        while parent:
            db.execute("UPDATE roster_sections SET folded=0 WHERE id=?", (parent,))
            parent = folders[parent]["parent"]
        return {"id": key}

    def copy_section_items(self, db, workspace, copies):
        items = {r["item"]: copies[r["folder"]] for r in db.execute(
            "SELECT item,folder FROM roster_items JOIN roster_sections ON id=folder WHERE workspace=?", (workspace,))
            if r["folder"] in copies}
        profiles = db.execute("""SELECT p.* FROM profiles p JOIN projects j ON p.project_id=j.id
            WHERE j.workspace_id=? AND p.execution_only=0 AND p.id NOT IN (SELECT id FROM trash)
            AND j.id NOT IN (SELECT id FROM trash) AND p.id NOT IN (SELECT agent_id FROM voice_agents)""", (workspace,)).fetchall()
        cloned = {r["id"]: self.duplicate_agent(db,r)["id"] for r in profiles if r["id"] in items}
        for team in db.execute("SELECT * FROM agent_groups WHERE workspace=? AND archived=0",(workspace,)).fetchall():
            if team["id"] not in items:
                continue
            members = [cloned.get(i,i) for i in json.loads(team["members"])]
            dest = cloned[team["id"]] = uuid.uuid4().hex
            db.execute("INSERT INTO agent_groups(id,workspace,name,leader,members) VALUES(?,?,?,?,?)",
                       (dest,workspace,team["name"][:72]+" (cópia)",cloned.get(team["leader"],team["leader"]),json.dumps(members)))
        db.executemany("INSERT INTO roster_items(item,folder) VALUES(?,?)",[(new,items[old]) for old,new in cloned.items()])

    def group_roster(self, db, workspace):
        from agent_workspace import scrub_handoff
        groups = [dict(row) for row in db.execute("SELECT * FROM agent_groups WHERE workspace=? AND archived=0", (workspace,))]
        for group in groups:
            group["members"] = json.loads(group["members"])
            # An answer still being written has no text: the list keeps showing the message before it.
            last = db.execute("""SELECT name,text,created FROM group_messages WHERE team=? AND (member='' OR finished=1)
                ORDER BY rowid DESC LIMIT 1""", (group["id"],)).fetchone()
            if last:
                said = " ".join(scrub_handoff(f'{last["name"]}: {last["text"]}').split())[:180]
                group.update(latest_preview=said, latest_updated=last["created"])
        return dict(groups=groups, deleted_groups=[dict(r) for r in db.execute(
            "SELECT id,name FROM agent_groups WHERE workspace=? AND archived=1 ORDER BY name", (workspace,))], sections=[dict(r) for r in db.execute(
            "SELECT * FROM roster_sections WHERE workspace=? ORDER BY position, rowid", (workspace,))],
            placements=[dict(r) for r in db.execute("""SELECT item,folder FROM roster_items
                JOIN roster_sections ON folder=id WHERE workspace=?""", (workspace,))],
            positions={r["item"]: r["position"] for r in db.execute(
                "SELECT item,position FROM roster_positions WHERE workspace=?", (workspace,))})

    @staticmethod
    def copy_placement(db, source, dest):
        db.execute("INSERT INTO roster_items(item,folder) SELECT ?,folder FROM roster_items WHERE item=?",
                   (dest, source))

    def group_action(self, db, workspace, body):
        from agent_workspace import field
        if self.trashed(db, workspace) or not db.execute(
                "SELECT 1 FROM workspaces WHERE id=?", (workspace,)).fetchone():
            raise RemoteError("Perfil indisponível.")
        op = field(body, "op", 20)
        key = field(body, "id", 40, optional=True)
        if op == "order":
            # The folders in the order given; one left out keeps its place after them.
            ids = body.get("ids")
            if not isinstance(ids, list) or len(ids) > 200 or not all(isinstance(i, str) for i in ids):
                raise RemoteError("Ordem inválida.")
            known = {r["id"] for r in db.execute("SELECT id FROM roster_sections WHERE workspace=?", (workspace,))}
            if any(i not in known for i in ids):
                raise RemoteError("Pasta indisponível.")
            rest = [r["id"] for r in db.execute(
                "SELECT id FROM roster_sections WHERE workspace=? ORDER BY position, rowid", (workspace,)) if r["id"] not in ids]
            for place, identity in enumerate(list(dict.fromkeys(ids)) + rest):
                db.execute("UPDATE roster_sections SET position=? WHERE id=?", (place, identity))
            return {}
        if op in ("nest", "copy-folder") or (op == "folder" and not key):
            return self.section_change(db, workspace, op, key, body)
        if op in ("folder", "fold", "unfolder"):
            if key and not db.execute("SELECT 1 FROM roster_sections WHERE workspace=? AND id=?",
                                      (workspace, key)).fetchone():
                raise RemoteError("Pasta indisponível.")
            if op == "folder":
                name = field(body, "name", 80)
                db.execute("UPDATE roster_sections SET name=? WHERE id=?", (name, key))
            elif op == "fold":
                db.execute("UPDATE roster_sections SET folded=1-folded WHERE id=?", (key,))
            else:
                parent = db.execute("SELECT parent FROM roster_sections WHERE id=? AND workspace=?", (key,workspace)).fetchone()
                if not parent:
                    raise RemoteError("Pasta indisponível.")
                db.execute("UPDATE roster_sections SET parent=? WHERE parent=?", (parent[0],key))
                if parent[0]:
                    db.execute("UPDATE roster_items SET folder=? WHERE folder=?", (parent[0],key))
                else:
                    db.execute("DELETE FROM roster_items WHERE folder=?", (key,))
                db.execute("DELETE FROM roster_sections WHERE id=?", (key,))
            return {"id": key}
        team = db.execute("SELECT * FROM agent_groups WHERE id=? AND workspace=?", (key, workspace)).fetchone()
        if team and team["archived"]:
            if op == "restore":
                db.execute("UPDATE agent_groups SET archived=0 WHERE id=?", (key,))
                return {"id": key}
            if op != "delete":
                raise RemoteError("Grupo na lixeira.")
        if op in ("save", "move", "reply", "place", "rename-agent"):
            agents = {r["id"]: r for r in db.execute("""SELECT p.*, j.primary_folder FROM profiles p
                JOIN projects j ON j.id=p.project_id WHERE j.workspace_id=? AND p.execution_only=0
                AND p.id NOT IN (SELECT id FROM trash) AND p.id NOT IN (SELECT agent_id FROM voice_agents)
                AND j.id NOT IN (SELECT id FROM trash)""", (workspace,))}
        if op == "rename-agent":
            if key not in agents or agents[key]["name"] != body.get("previous"):
                raise RemoteError("O agente mudou. Atualize a lista e tente novamente.")
            name = field(body, "name", 80)
            db.execute("UPDATE profiles SET name=?, revision=revision+1 WHERE id=?", (name,key))
            self.refresh_agent_context(db,key)
            return {"id": key}
        if op == "place":
            # Dropped between two rows: the item goes to that folder ("" is outside them), and the
            # folder takes the order given, which already holds the item at its new place.
            folder = field(body, "folder", 40, optional=True) or ""
            ids = body.get("ids")
            groups = {r["id"] for r in db.execute("SELECT id FROM agent_groups WHERE workspace=? AND archived=0", (workspace,))}
            if (not isinstance(ids, list) or len(ids) > 500 or not all(isinstance(i, str) for i in ids)
                    or key not in ids or (key not in agents and key not in groups)):
                raise RemoteError("Ordem inválida.")
            ids = [i for i in ids if i in agents or i in groups]  # one the window still lists may be gone already
            if folder and not db.execute("SELECT 1 FROM roster_sections WHERE workspace=? AND id=?",
                                         (workspace, folder)).fetchone():
                raise RemoteError("Pasta indisponível.")
            db.execute("DELETE FROM roster_items WHERE item=?", (key,))
            if folder:
                db.execute("INSERT INTO roster_items VALUES(?,?)", (key, folder))
                db.execute("UPDATE roster_sections SET folded=0 WHERE id=?", (folder,))
            for place, identity in enumerate(dict.fromkeys(ids)):
                db.execute("""INSERT INTO roster_positions(item,workspace,position) VALUES(?,?,?)
                    ON CONFLICT(item) DO UPDATE SET position=excluded.position""", (identity, workspace, place))
            return {}
        if op == "move":
            folder = field(body, "folder", 40, optional=True)
            if not team and key not in agents:
                raise RemoteError("Item indisponível.")
            if folder and not db.execute("SELECT 1 FROM roster_sections WHERE workspace=? AND id=?",
                                         (workspace, folder)).fetchone():
                raise RemoteError("Pasta indisponível.")
            db.execute("DELETE FROM roster_items WHERE item=?", (key,))
            if folder:
                db.execute("INSERT INTO roster_items VALUES(?,?)", (key, folder))
                db.execute("UPDATE roster_sections SET folded=0 WHERE id=?", (folder,))
            return {}
        if not team and (op != "save" or key):
            raise RemoteError("Grupo indisponível.")
        if op == "rename":
            if team["name"] != body.get("previous"):
                raise RemoteError("O grupo mudou. Atualize a lista e tente novamente.")
            db.execute("UPDATE agent_groups SET name=? WHERE id=?", (field(body,"name",80),key))
            return {"id": key}
        if op == "duplicate":
            names = {r[0].casefold() for r in db.execute(
                "SELECT name FROM agent_groups WHERE workspace=?", (workspace,))}
            number = 1
            while True:
                suffix = " (cópia)" if number == 1 else f" (cópia {number})"
                name = team["name"][:80-len(suffix)] + suffix
                if name.casefold() not in names:
                    break
                number += 1
            dest = uuid.uuid4().hex
            db.execute("INSERT INTO agent_groups(id,workspace,name,leader,members) VALUES(?,?,?,?,?)",
                       (dest, workspace, name, team["leader"], team["members"]))
            self.copy_placement(db, key, dest)
            return {"id": dest, "name": name}
        before = body.get("before") if op == "read" else None
        if before is not None and (type(before) is not int or not 0 < before < 2**63):
            raise RemoteError("Posição de histórico inválida.")
        page = self.group_page(db, key, field(body, "turn", 40) if op == "stop" else "", before)
        if op in ("read", "stop"):
            return page
        if page["busy"]:
            raise RemoteError("Aguarde a resposta em andamento.")
        if op == "save":
            name = field(body, "name", 80)
            members = body.get("members")
            leader = field(body, "leader", 40)
            if (not isinstance(members, list) or not members or leader not in members
                    or any(not isinstance(m, str) or m not in agents for m in members)
                    or len(set(members)) != len(members)):
                raise RemoteError("Selecione os agentes e um líder do grupo.")
            key = key or uuid.uuid4().hex
            db.execute("""INSERT INTO agent_groups(id,workspace,name,leader,members) VALUES(?,?,?,?,?) ON CONFLICT(id) DO UPDATE SET
                name=excluded.name, leader=excluded.leader, members=excluded.members""",
                       (key, workspace, name, leader, json.dumps(members)))
            return {"id": key}
        if op == "archive":
            db.execute("UPDATE agent_groups SET archived=1 WHERE id=?", (key,))
            db.execute("DELETE FROM roster_items WHERE item=?", (key,))
            return {}
        if op == "delete":
            self.purge_group_runs(db, key)
            db.execute("DELETE FROM roster_items WHERE item=?", (key,))
            db.execute("DELETE FROM agent_groups WHERE id=?", (key,))
            return {}
        if op == "post":
            turn = uuid.uuid4().hex
            db.execute("""INSERT INTO group_messages(team,turn,member,name,text,created)
                VALUES(?,?,'','Você',?,?)""", (key, turn, field(body, "text", 10000), now()))
            return {"turn": turn, **self.group_page(db, key)}
        if op != "reply":
            raise RemoteError("Ação inválida.")
        member = field(body, "member", 40)
        turn = field(body, "turn", 40)
        history = page["messages"]
        if member not in agents or member not in json.loads(team["members"]):
            raise RemoteError("Agente indisponível neste grupo.")
        if not history or history[-1]["turn"] != turn:
            raise RemoteError("Esta rodada já terminou.")
        if db.execute("SELECT 1 FROM group_messages WHERE team=? AND turn=? AND member=?",
                      (key, turn, member)).fetchone():
            return page
        agent = agents[member]
        # No direct chat/session, private checkpoints or other members' tools.
        transcript = "\n".join(f'{m["name"]}: {m["text"]}' for m in history if not m["failed"])
        question = db.execute("SELECT text FROM group_messages WHERE team=? AND turn=? AND member=''",
                              (key, turn)).fetchone()[0]
        options = json.loads(agent["preferences"])
        instructions = self.configured_instructions(agent["instructions"],options)
        prompt = (f'Você é {agent["name"]} no grupo {team["name"]}. {instructions}\n'
                  'Responda apenas por você, de forma breve, sem repetir os demais. '
                  'Não divulgue arquivos ou dados privados do projeto. Histórico do grupo:\n'
                  + transcript[-12000:] + '\nPedido desta rodada: ' + question)
        task = self.jobs.start(agent["primary_folder"], options.get("provider") or agent["provider"], prompt, uuid.uuid4().hex,
                               "read-only", agent["model"] or None, account="default", effort=agent["effort"])
        db.execute("""INSERT INTO group_messages(team,turn,member,name,text,task,created)
            VALUES(?,?,?,?,'',?,?)""", (key, turn, member, agent["name"], task["id"], now()))
        return self.group_page(db, key)

    def purge_group_runs(self, db, team):
        runs = db.execute("SELECT task AS task_id,turn AS id FROM group_messages WHERE team=? AND task IS NOT NULL",
                          (team,)).fetchall()
        if self.working(runs):
            raise RemoteError("Aguarde o grupo terminar de responder.")
        self.purge_tasks(runs)

    def group_page(self, db, key, stop="", before=None):
        rows = [dict(r) for r in db.execute("""SELECT rowid, * FROM group_messages
            WHERE team=? AND (? IS NULL OR rowid<?) ORDER BY rowid DESC LIMIT 101""", (key, before, before))][::-1]
        older, rows = len(rows) > 100, rows[-100:]
        busy = False
        if rows and rows[-1]["task"] and not rows[-1]["finished"]:
            last = rows[-1]
            task = self.jobs.get_task(last["task"], local=True)
            if stop == last["turn"] and task["state"] in BUSY:
                self.jobs.stop(last["task"], local=True)
                task = self.jobs.get_task(last["task"], local=True)
            busy = task["state"] in BUSY
            if busy:
                steps, _ = turn_steps(self.jobs.task_folder(last["task"]), task["state"])
                last["stepKind"] = (active_step(steps) or {}).get("kind", "")
            else:
                last["failed"] = int(task["state"] != "succeeded")
                last["text"] = (task["error"] or "Resposta interrompida.") if last["failed"] else split_result(task["result"])[0]
                db.execute("UPDATE group_messages SET text=?,failed=?,finished=1 WHERE rowid=?",
                           (last["text"], last["failed"], last["rowid"]))
                last["finished"] = 1
        for row in rows:
            if row["finished"]:
                row["task"] = None
        return {"messages": rows, "busy": busy, "older": older}
