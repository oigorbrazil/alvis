"""Library: the files people sent to the agents and the ones the agents made, in one place.

It is an index. The files stay where they are: folders, favourites and what was taken out live only in the database.
The folders of the agents can also be browsed, always inside a known root and never for writing.
"""
import datetime as dt
from hashlib import sha256
import json
import os
from pathlib import Path
import re

import orchestrate as runner
from agent_trash import KEPT
from remote_jobs import BUSY, RemoteError, now

KINDS = {
    "image": (".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".svg", ".ico", ".tif", ".tiff"),
    "document": (".md", ".txt", ".pdf", ".doc", ".docx", ".odt", ".rtf", ".ppt", ".pptx", ".odp", ".html", ".htm", ".epub"),
    "sheet": (".csv", ".tsv", ".xls", ".xlsx", ".ods"),
    "media": (".mp3", ".wav", ".m4a", ".ogg", ".flac", ".mp4", ".webm", ".mov", ".mkv", ".avi"),
    "code": (".py", ".js", ".jsx", ".ts", ".tsx", ".cs", ".css", ".scss", ".json", ".yaml", ".yml", ".toml", ".xml", ".sql", ".sh", ".ps1", ".bat",
             ".cmd", ".java", ".go", ".rs", ".c", ".h", ".cpp", ".hpp", ".rb", ".php", ".swift", ".kt", ".vue", ".svelte", ".ini", ".lua", ".dart",
             ".xaml", ".csproj", ".sln", ".lock", ".log", ".ipynb"),
}
KIND_OF = {ending: kind for kind, endings in KINDS.items() for ending in endings}
SKIPPED = {"node_modules", "__pycache__", "venv", "dist", "build", "obj", "bin", "target"}
SHOWN, SCANNED, BATCH, LISTED = 2000, 500, 20, 500  # files in the page, per personal folder, requests read per call and entries per folder
NAME, FOLDERS, DEEP = 60, 100, 4
MENTION = re.compile(r"\]\(<?([^)>\n]+)>?\)|`([^`\n]+)`")
BRAIN, MEMORY = "brain", "memory"


def identity_of(path):
    return sha256(os.path.normcase(str(path)).encode()).hexdigest()[:32]


def visible(name):
    return not name.startswith(".") and name.lower() not in SKIPPED and name.lower() not in ("thumbs.db", "desktop.ini")


def written(folder):
    """The paths a run reported as created or edited, in the events of either provider."""
    found = []
    try:
        with open(Path(folder) / "run/workers/remote/stdout.log", encoding="utf-8", errors="replace") as log:
            for line in log:
                if '"tool_use"' not in line and '"file_change"' not in line:
                    continue
                try:
                    event = json.loads(line)
                except ValueError:
                    continue
                if not isinstance(event, dict):
                    continue
                item = event.get("item")
                if isinstance(item, dict) and item.get("type") == "file_change":
                    found += [change.get("path") for change in item.get("changes") or [] if isinstance(change, dict) and change.get("kind") != "delete"]
                message = event.get("message")
                for block in message.get("content") or [] if isinstance(message, dict) and isinstance(message.get("content"), list) else []:
                    if isinstance(block, dict) and block.get("type") == "tool_use" and block.get("name") in ("Write", "Edit", "MultiEdit", "NotebookEdit"):
                        data = block.get("input") if isinstance(block.get("input"), dict) else {}
                        found.append(data.get("file_path") or data.get("notebook_path"))
    except OSError:
        pass
    return [path for path in found if isinstance(path, str) and path.strip()]


def mentioned(text):
    """Paths the answer points to. A file made by a command shows up only here."""
    return [(one or two).strip() for one, two in MENTION.findall(text or "") if "://" not in (one or two) and len(one or two) < 400]


class AgentLibrary:
    def initialize_library(self, db):
        db.execute("""CREATE TABLE IF NOT EXISTS library_files(id TEXT PRIMARY KEY, path TEXT NOT NULL, agent_id TEXT NOT NULL,
            chat_id TEXT NOT NULL, turn_id TEXT NOT NULL, added TEXT NOT NULL)""")
        db.execute("CREATE TABLE IF NOT EXISTS library_seen(turn_id TEXT PRIMARY KEY)")
        db.execute("""CREATE TABLE IF NOT EXISTS library_folders(id TEXT PRIMARY KEY, name TEXT NOT NULL, created TEXT NOT NULL,
            removed TEXT NOT NULL DEFAULT '')""")
        # Whose files it holds and the folder it is inside of. The ones without an owner, from before, are no longer shown.
        for column in {"agent", "parent"} - {row["name"] for row in db.execute("PRAGMA table_info(library_folders)")}:
            db.execute(f"ALTER TABLE library_folders ADD COLUMN {column} TEXT NOT NULL DEFAULT ''")
        db.execute("""CREATE TABLE IF NOT EXISTS library_marks(id TEXT PRIMARY KEY, folder TEXT NOT NULL DEFAULT '',
            favorite INTEGER NOT NULL DEFAULT 0, hidden INTEGER NOT NULL DEFAULT 0)""")

    def library_action(self, db, action, body):
        from agent_workspace import field
        if action == "files":
            return self.library_page(db)
        operation = field(body, "operation", 20)
        if operation == "browse":
            return self.browse(db, field(body, "root", 80, optional=True), field(body, "path", 1000, optional=True))
        if operation == "folder":
            self.shelf_make(db, field(body, "id", 40), field(body, "name", NAME).strip(), field(body, "agent", 40, optional=True),
                             field(body, "parent", 40, optional=True))
        elif operation == "rename":
            folder = self.shelf(db, field(body, "id", 40))
            self.shelf_free(db, folder["id"], field(body, "name", NAME).strip(), folder["agent"], folder["parent"])
            db.execute("UPDATE library_folders SET name=? WHERE id=?", (field(body, "name", NAME).strip(), folder["id"]))
        elif operation == "nest":
            self.shelf_nest(db, self.shelf(db, field(body, "id", 40)), field(body, "parent", 40, optional=True))
        elif operation in ("remove-folder", "restore-folder"):  # the files of a removed folder stay in the library
            db.execute("UPDATE library_folders SET removed=? WHERE id=?", (now() if operation == "remove-folder" else "", field(body, "id", 40)))
        elif operation in ("move", "favorite", "hide"):
            self.mark(db, operation, body)
        else:
            raise RemoteError("Ação desconhecida.")
        return self.library_page(db)

    @staticmethod
    def shelf(db, identity):
        row = db.execute("SELECT * FROM library_folders WHERE id=? AND removed='' AND agent<>''", (identity,)).fetchone()
        if not row:
            raise RemoteError("Esta pasta não está mais disponível.")
        return row

    @staticmethod
    def shelf_free(db, identity, name, agent, parent):
        if db.execute("SELECT 1 FROM library_folders WHERE removed='' AND id<>? AND name=? COLLATE NOCASE AND agent=? AND parent=?",
                      (identity, name, agent, parent)).fetchone():
            raise RemoteError("Já existe uma pasta com este nome.")

    @staticmethod
    def shelf_above(db, identity):
        """The folder and the ones it is inside of, removed or not, so that bringing one back never closes a circle."""
        parents, path = {row["id"]: row["parent"] for row in db.execute("SELECT id,parent FROM library_folders")}, []
        while identity in parents and identity not in path:
            path.append(identity)
            identity = parents[identity]
        return path

    def shelf_nest(self, db, folder, parent):
        """Put a folder, with what is in it, inside another one of the same owner."""
        path = self.shelf_above(db, parent)
        if parent and self.shelf(db, parent)["agent"] != folder["agent"]:
            raise RemoteError("Uma pasta só pode ir para dentro de outra do mesmo agente.")
        if folder["id"] in path:
            raise RemoteError("Uma pasta não pode ficar dentro dela mesma.")
        below = max(len(chain) - chain.index(folder["id"]) for chain in
                    (self.shelf_above(db, row["id"])[::-1] for row in db.execute("SELECT id FROM library_folders WHERE removed=''")) if folder["id"] in chain)
        if len(path) + below > DEEP:
            raise RemoteError(f"A Biblioteca aceita até {DEEP} pastas uma dentro da outra.")
        self.shelf_free(db, folder["id"], folder["name"], folder["agent"], parent)
        db.execute("UPDATE library_folders SET parent=? WHERE id=?", (parent, folder["id"]))

    def shelf_make(self, db, identity, name, agent, parent):
        if parent:
            agent = self.shelf(db, parent)["agent"]
            if len(self.shelf_above(db, parent)) >= DEEP:
                raise RemoteError(f"A Biblioteca aceita até {DEEP} pastas uma dentro da outra.")
        elif not db.execute("SELECT 1 FROM profiles WHERE id=?", (agent,)).fetchone():
            raise RemoteError("Este agente não está mais disponível.")
        self.shelf_free(db, identity, name, agent, parent)
        if db.execute("SELECT COUNT(*) FROM library_folders WHERE removed='' AND agent<>''").fetchone()[0] >= FOLDERS:
            raise RemoteError(f"A Biblioteca guarda até {FOLDERS} pastas.")
        db.execute("INSERT OR IGNORE INTO library_folders(id,name,created,agent,parent) VALUES(?,?,?,?,?)", (identity, name, now(), agent, parent))

    def mark(self, db, operation, body):
        ids = body.get("ids")
        if not isinstance(ids, list) or not 1 <= len(ids) <= SHOWN or not all(isinstance(one, str) and 1 <= len(one) <= 40 for one in ids):
            raise RemoteError("Escolha os arquivos.")
        if operation == "move":
            value = body.get("folder", "")
            owner = self.shelf(db, value)["agent"] if value else ""
            if value and {file["agent"] for file in self.library_page(db)["files"] if file["id"] in ids} - {owner}:
                raise RemoteError("Esta pasta guarda só os arquivos do agente dela.")
            column = "folder"
        else:
            if not isinstance(body.get("on"), bool):
                raise RemoteError("Campo inválido: on.")
            value, column = int(body["on"]), "favorite" if operation == "favorite" else "hidden"
        db.executemany(f"INSERT INTO library_marks(id,{column}) VALUES(?,?) ON CONFLICT(id) DO UPDATE SET {column}=excluded.{column}", [(one, value) for one in ids])

    # --- What is in it ---------------------------------------------------------------------------

    def harvest(self, db):
        """Read each finished request once. A private one is skipped, like everywhere else."""
        turns = db.execute("""SELECT t.id,t.chat_id,t.task_id,t.created,t.private,c.agent_id,c.project_id FROM turns t JOIN chats c ON c.id=t.chat_id
            WHERE t.id NOT IN (SELECT turn_id FROM library_seen) ORDER BY t.rowid DESC LIMIT ?""", (BATCH * 2,)).fetchall()
        if turns:
            self.jobs.refresh()  # what has just finished counts now
        roots, read = {}, 0
        with self.jobs.db() as jobs:
            for turn in turns:
                task = jobs.execute("SELECT state,result FROM tasks WHERE id=?", (turn["task_id"],)).fetchone()
                if task and task["state"] in BUSY:
                    continue
                if read >= BATCH:
                    return True
                read += 1
                db.execute("INSERT OR IGNORE INTO library_seen VALUES(?)", (turn["id"],))
                if turn["private"] or not task or not turn["agent_id"]:
                    continue
                project = turn["project_id"]
                if project not in roots:
                    roots[project] = [Path(row["path"]).resolve() for row in db.execute("SELECT path FROM folders WHERE project_id=?", (project,))]
                folder = self.jobs.task_folder(turn["task_id"])
                plan = runner.read_optional_json(folder / "plan.json") or {}
                cwd = Path(next(iter(plan.get("workers", [])), {}).get("cwd") or (roots[project] or [self.home])[0])
                outcome = runner.read_optional_json(folder / "run/workers/remote/outcome.json") or {}
                touched = written(folder) + [path for path in outcome.get("touchedFiles") or [] if isinstance(path, str)]
                for path in self.made(touched, mentioned(task["result"]), cwd, roots[project], turn["created"]):
                    db.execute("""INSERT INTO library_files VALUES(?,?,?,?,?,?) ON CONFLICT(id) DO UPDATE SET
                        agent_id=excluded.agent_id,chat_id=excluded.chat_id,turn_id=excluded.turn_id,added=excluded.added WHERE excluded.added>added""",
                               (identity_of(path), str(path), turn["agent_id"], turn["chat_id"], turn["id"], turn["created"]))
        return False

    @staticmethod
    def made(touched, mentions, cwd, roots, started):
        """Only files that exist inside the folders of the project. A mentioned one must have changed during the request."""
        try:
            since = dt.datetime.fromisoformat(started.replace("Z", "+00:00")).timestamp() - 2
        except ValueError:
            since = float("inf")
        found = {}
        for text, sure in [*((path, True) for path in touched), *((path, False) for path in mentions)]:
            try:
                path = (cwd / text).resolve()
                if path.is_file() and any(path.is_relative_to(root) and all(visible(part) for part in path.relative_to(root).parts) for root in roots) \
                        and (sure or path.stat().st_mtime >= since):
                    found[identity_of(path)] = path
            except (OSError, ValueError):
                continue
        return found.values()

    def library_page(self, db, chat=""):
        """Everything, or only what one conversation made."""
        more = self.harvest(db)
        db.execute("DELETE FROM library_files WHERE agent_id NOT IN (SELECT id FROM profiles)")
        owners = {row["id"]: dict(row) for row in db.execute(f"""SELECT a.id,a.name,a.provider,p.personal,p.id AS project,p.name AS project_name,w.id AS workspace,w.name AS profile
            FROM profiles a JOIN projects p ON p.id=a.project_id JOIN workspaces w ON w.id=p.workspace_id
            WHERE a.execution_only=0 AND a.id {KEPT} AND w.id {KEPT} ORDER BY w.rowid,p.name,a.rowid""")}
        chats = {row["id"]: row["title"] for row in db.execute(f"SELECT id,title FROM chats WHERE id {KEPT}")}
        private = {row["chat_id"] for row in db.execute("SELECT DISTINCT chat_id FROM turns WHERE private=1")}
        marks = {row["id"]: row for row in db.execute("SELECT * FROM library_marks")}
        shelves = {row["id"]: row for row in db.execute("SELECT * FROM library_folders ORDER BY name COLLATE NOCASE")}
        files, hidden = {}, 0

        def kept(identity):
            """What was in a folder that is gone is in the one that held it."""
            while identity in shelves and shelves[identity]["removed"]:
                identity = shelves[identity]["parent"]
            return identity if identity in shelves and shelves[identity]["agent"] in owners else ""

        folders = [{"id": row["id"], "name": row["name"], "agent": row["agent"], "parent": kept(row["parent"]),
                    "favorite": bool(row["id"] in marks and marks[row["id"]]["favorite"])} for row in shelves.values() if kept(row["id"]) == row["id"]]

        def add(identity, path, agent, source, chat="", turn=""):
            nonlocal hidden
            owner, mark = owners.get(agent), marks.get(identity)
            if not owner or identity in files:
                return
            try:
                state = os.stat(path)
            except OSError:
                return  # moved or deleted outside the app
            if mark and mark["hidden"]:
                hidden += 1
                return
            path = Path(path)
            folder = kept(mark["folder"]) if mark else ""
            kind = KIND_OF.get(path.suffix.lower(), "other")
            files[identity] = {
                "id": identity, "name": path.name, "path": str(path), "kind": kind, "size": state.st_size, "modified": state.st_mtime, "source": source,
                "agent": agent, "agent_name": owner["name"], "workspace": owner["workspace"], "project": owner["project"],
                "project_name": "" if owner["personal"] else owner["project_name"], "chat": chat if chat in chats else "", "turn": turn if chat in chats else "",
                "chat_title": chats.get(chat, ""), "folder": folder if folder and shelves[folder]["agent"] == agent else "", "favorite": bool(mark and mark["favorite"]),
                # The source code of a project would bury everything else, so it has a place of its own.
                "code": kind == "code" and not owner["personal"] and source == "made"}

        for row in db.execute("SELECT * FROM library_files WHERE ?='' OR chat_id=?", (chat, chat)):
            add(row["id"], row["path"], row["agent_id"], "made", row["chat_id"], row["turn_id"])
        for row in () if chat else db.execute("SELECT * FROM attachments"):
            if row["chat_id"] in chats and row["chat_id"] not in private:
                add(row["id"], row["path"], row["agent_id"], "sent", row["chat_id"])
        for identity, owner in owners.items():  # the folder of a personal agent holds only its own work
            if owner["personal"] and not chat:
                for path in self.personal_files(db, owner["project"]):
                    add(identity_of(path), str(path), identity, "made")
        ordered = sorted(files.values(), key=lambda file: file["modified"], reverse=True)
        return {"files": ordered[:SHOWN], "total": len(ordered), "folders": folders, "hidden": hidden, "reading": more,
                "agents": [{key: owner[key] for key in ("id", "name", "provider", "workspace", "profile")} for owner in owners.values()]}

    @staticmethod
    def personal_files(db, project):
        found = []
        for row in db.execute("SELECT path FROM folders WHERE project_id=?", (project,)):
            for place, names, files in os.walk(row["path"]):
                names[:] = sorted(name for name in names if visible(name))
                found += [Path(place, name).resolve() for name in sorted(files) if visible(name)]
                if len(found) >= SCANNED:
                    return found[:SCANNED]
        return found

    # --- Browsing --------------------------------------------------------------------------------

    def library_roots(self, db):
        roots = [{"id": "folder:" + row["id"], "name": row["label"], "path": row["path"]} for row in db.execute(f"""
            SELECT f.id,f.path,CASE WHEN p.personal=1 THEN p.name WHEN f.id=p.primary_folder THEN p.name ELSE p.name||' · '||f.label END AS label
            FROM folders f JOIN projects p ON p.id=f.project_id WHERE p.workspace_id {KEPT}
                AND (p.personal=0 OR EXISTS (SELECT 1 FROM profiles WHERE project_id=p.id AND execution_only=0 AND id {KEPT})) ORDER BY p.personal,p.name,f.rowid""")]
        if self.brain_folder():
            roots.append({"id": BRAIN, "name": "Cérebro", "path": self.brain_folder()})
        return roots + [{"id": MEMORY, "name": "Contexto dos agentes", "path": str(self.home / "agents")}]

    def browse(self, db, root, path):
        """One folder at a time, for reading. Links that lead out of the root are not followed."""
        roots = self.library_roots(db)
        if not root:
            return {"root": "", "path": "", "name": "", "entries": [{"name": one["name"], "root": one["id"], "path": "", "folder": True, "modified": os.stat(one["path"]).st_mtime} for one in roots if os.path.isdir(one["path"])],
                    "truncated": False}
        known = next((one for one in roots if one["id"] == root), None)
        if not known:
            raise RemoteError("Esta pasta não está mais disponível.")
        base = Path(known["path"]).resolve()
        place = (base / path).resolve()
        if not place.is_relative_to(base) or not all(visible(part) for part in place.relative_to(base).parts):
            raise RemoteError("Esta pasta não está disponível aqui.")
        names = {row["id"]: row["name"] for row in db.execute("SELECT id,name FROM profiles")} if root == MEMORY else {}
        entries = []
        try:
            with os.scandir(place) as found:
                for entry in found:
                    if not visible(entry.name) or entry.is_symlink() or not Path(entry.path).resolve().is_relative_to(base):
                        continue
                    inside = Path(entry.path).relative_to(base).as_posix()
                    state = entry.stat()
                    if entry.is_dir():
                        if root == MEMORY and place == base and entry.name not in names:
                            continue  # what was left by an agent that no longer exists
                        entries.append({"name": names.get(entry.name, entry.name), "root": root, "path": inside, "folder": True, "modified": state.st_mtime})
                    else:
                        entries.append({"name": entry.name, "root": root, "path": inside, "folder": False, "full": str(Path(entry.path)), "size": state.st_size,
                                        "modified": state.st_mtime, "kind": KIND_OF.get(Path(entry.name).suffix.lower(), "other")})
        except OSError as error:
            raise RemoteError("Não foi possível ler esta pasta.") from error
        entries.sort(key=lambda entry: (not entry["folder"], entry["name"].casefold()))
        parts = place.relative_to(base).parts
        return {"root": root, "path": "/".join(parts), "name": known["name"], "trail": [names.get(part, part) if not index else part for index, part in enumerate(parts)],
                "entries": entries[:LISTED], "truncated": len(entries) > LISTED}
