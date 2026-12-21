"""The standalone editor's local Second Brain and shared conversation browser."""

import argparse
from collections import Counter
from contextlib import closing
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import sqlite3
import subprocess
import sys
import threading

import brain
from brain_map import NoteMap
from orchestrate import atomic_write_text
from reminder_store import reminders
from second_brain_review import review_transaction, snapshot


PAGE_SIZE = 24
MESSAGE_PAGE = 24
NOTE_TYPES = ("nota", "decisao", "estudo", "ideia", "meeting")
SKIP_DIRS = {"memory", *(name.casefold() for name in brain.SKIP_DIRS)}


def headline(path):
    return re.sub(r"^\d+[-_ ]*", "", path) or path


def redirected(path):
    return path.is_symlink() or getattr(path, "is_junction", lambda: False)()


def disallowed(name):
    return name.startswith(".") or name.casefold() in SKIP_DIRS


def folder_names(root):
    return [name for name in brain.top_folders(root)
            if not disallowed(name) and not redirected(root / name)]


def relative_note(root, relative):
    parts = relative.split("/")
    if any(not part or part == ".." or disallowed(part) or ":" in part or "\\" in part for part in parts):
        raise brain.BrainError("Nota fora do Second Brain.")
    candidate = root
    for part in parts:
        candidate = candidate / part
        if redirected(candidate):
            raise brain.BrainError("A nota usa um caminho redirecionado.")
    if candidate.suffix.lower() != ".md" or not brain.inside(candidate, root) or not candidate.is_file():
        raise brain.BrainError("Nota não encontrada.")
    return candidate


def note_summary(root, path):
    try:
        with path.open(encoding="utf-8-sig") as handle:
            meta = read_metadata(handle)
        modified = path.stat().st_mtime
    except (OSError, UnicodeError):
        return None
    tags = meta.get("tags")
    summary = {
        "id": path.relative_to(root).as_posix(),
        "title": str(meta.get("title") or path.stem),
        "type": str(meta.get("type") or ""),
        "updated": str(meta.get("updated") or datetime.fromtimestamp(modified, timezone.utc).isoformat()),
        "tags": tags if isinstance(tags, list) else [],
    }
    return summary, meta


def read_metadata(handle):
    opening = handle.readline(16384)
    if opening.strip() != "---":
        return {}
    lines = [opening]
    size = len(opening)
    while size < 16384:
        line = handle.readline(16384 - size)
        if not line:
            break
        lines.append(line)
        if line.strip() == "---":
            return brain.split_frontmatter("".join(lines))[0]
        size += len(line)
    return {}


def note_paths(root, folders):
    for folder in folders:
        for current, children, names in os.walk(root / folder, followlinks=False):
            directory = Path(current)
            children[:] = [name for name in children if not disallowed(name) and not redirected(directory / name)]
            for name in names:
                path = directory / name
                if path.suffix.lower() == ".md" and not disallowed(name) and name not in brain.SKIP_FILES and not redirected(path):
                    yield folder, path
    for path in root.iterdir():
        if path.suffix.lower() == ".md" and path.is_file() and not disallowed(path.name) and path.name not in brain.SKIP_FILES and not redirected(path):
            yield "", path


def review_notes(root):
    for section, path in note_paths(root, folder_names(root)):
        value = note_summary(root, path)
        if value is not None:
            yield section, *value


def note_detail(path, identity):
    original = path.read_bytes()
    meta, text = brain.split_frontmatter(original.decode("utf-8-sig"))
    source = re.search(r"\[\[memory/sessions/([a-f0-9]{24})/context\|Conversa de origem\]\]", text)
    return {"id": identity, "title": str(meta.get("title") or path.stem), "text": text,
            "sourceConversation": source[1] if source else None,
            "revision": hashlib.sha256(original).hexdigest()}


def update_note(path, identity, request):
    if path.name in brain.SKIP_FILES:
        raise brain.BrainError("Este arquivo não faz parte das notas para revisão.")
    original = path.read_bytes()
    if request.get("revision") != hashlib.sha256(original).hexdigest():
        raise brain.BrainError("A nota mudou fora do editor. Abra a versão atual para revisar.")
    source = original.decode("utf-8-sig")
    frontmatter = re.match(r"\A(---[ \t]*\r?\n)(.*?)(^---[ \t]*(?:\r?\n|\Z))", source, re.M | re.S)
    text = request.get("text")
    if text is not None and (not isinstance(text, str) or len(text) > 40000):
        raise brain.BrainError("Use até 40.000 caracteres no conteúdo da nota.")
    newline = "\r\n" if "\r\n" in source else "\n"
    body = source[frontmatter.end():] if frontmatter else source
    if text is not None:
        body = text.replace("\r\n", "\n").replace("\r", "\n").replace("\n", newline)
        if body and not body.endswith(newline):
            body += newline
    prefix = ""
    if frontmatter:
        updated = f"updated: {datetime.now(timezone.utc).date().isoformat()}"
        header, replaced = re.subn(r"^updated:[^\r\n]*", updated, frontmatter[2], flags=re.M | re.I)
        if not replaced:
            header += updated + newline
        prefix = frontmatter[1] + header + frontmatter[3]
        if body and not prefix.endswith(newline):
            prefix += newline
    bom = "\ufeff" if original.startswith(b"\xef\xbb\xbf") else ""
    if path.read_bytes() != original:
        raise brain.BrainError("A nota mudou durante a revisão. Abra a versão atual antes de salvar.")
    atomic_write_text(path, bom + prefix + body)
    return note_detail(path, identity)


def note_index(root, group, query, page):
    groups = folder_names(root)
    counts = Counter()
    entries = []
    words = [brain.fold(word) for word in query.split()][:12]
    for section, path in note_paths(root, groups):
        counts[section] += 1
        if group and section != group:
            continue
        value = note_summary(root, path)
        if value is None:
            continue
        row, meta = value
        if words and not brain.score_meta(path, meta, words):
            continue
        entries.append({**row, "group": section})
    entries.sort(key=lambda entry: (entry["updated"], entry["title"]), reverse=True)
    start = page * PAGE_SIZE
    return {
        "groups": [{"id": folder, "label": headline(folder), "count": counts[folder]} for folder in groups],
        "count": sum(counts.values()), "total": len(entries), "entries": entries[start:start + PAGE_SIZE],
        "found": [entry["id"] for entry in entries] if words else None,
    }


def memory_switch(memory, exists, on):
    """Allow or stop writes to the conversation archive, like `chat_memory.py enable|disable`.

    On: allow checkpoints and imports, and install the SessionStart hook and the rules in Claude Code and Codex.
    Off: the archive becomes read-only; the history, the hook and the rules stay. Chats are never recorded by the hook.
    """
    if not isinstance(on, bool):
        raise brain.BrainError("Informe se a memória fica ligada ou desligada.")
    if on:
        if not exists:
            raise brain.BrainError("Pasta Second Brain ausente.")
        from chat_memory_setup import install

        memory.enable()
        report = install(memory, hooks=True, rules=True)
        return {"enabled": True, "hooks": report.get("hooks", []), "rules": report.get("rules", [])}
    if memory.root.is_dir():
        atomic_write_text(memory.root / "config.json", '{"enabled": false, "version": 1}\n')
    return {"enabled": False}


def active_memory_projects(settings):
    """Read optional local display preferences without changing captured project paths."""
    from chat_memory import project_key

    if settings is None:
        return {}
    try:
        items = json.loads(settings.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}
    projects = {}
    for item in items if isinstance(items, list) else ():
        if not isinstance(item, dict):
            continue
        path, label = item.get("path"), item.get("label")
        if isinstance(path, str) and Path(path).is_absolute():
            scope = project_key(os.path.normpath(path))
            if scope:
                aliases = item.get("aliases")
                chats = item.get("chats")
                projects[scope] = {
                    "path": path,
                    "label": (label.strip() if isinstance(label, str) else "") or Path(path).name or path,
                    "aliases": [project_key(os.path.normpath(alias)) for alias in aliases
                                if isinstance(alias, str) and Path(alias).is_absolute()]
                    if isinstance(aliases, list) else [],
                    "chats": [tuple(chat) for chat in chats if isinstance(chat, list) and len(chat) == 2
                              and all(isinstance(part, str) and part for part in chat)]
                    if isinstance(chats, list) else [],
                }
    return projects


def conversation_index(memory, group, query, page, provider="", projects_only=False, active_projects=None):
    from chat_memory import AUTOMATIC_TITLE, DISPLAY_TITLE, project_key
    active_projects = active_projects or {}
    scopes_by_root = {alias: scope for scope, project in active_projects.items()
                      for alias in project.get("aliases", ()) if alias}
    scopes_by_root.update({scope: scope for scope in active_projects})
    roots = sorted(scopes_by_root, key=len, reverse=True)
    scopes_by_chat = {chat: scope for scope, project in active_projects.items() for chat in project.get("chats", ())}

    def scope_for(path, agent, source_session):
        key = project_key(path)
        if key:
            normalized = os.path.normpath(key)
            for root in roots:
                if normalized == root or normalized.startswith(root + os.sep):
                    return scopes_by_root[root]
        return scopes_by_chat.get((agent, source_session), key)

    def label_for(path, scope):
        active = active_projects.get(scope)
        return active["label"] if active else Path(path).name or "Geral"

    with memory.connect() as db:
        db.create_function("memory_scope", 3, scope_for, deterministic=True)
        db.execute("BEGIN")
        scope = "memory_scope(s.project, s.agent, s.source_session)"
        where = f"""(? = '' OR {scope} = ?) AND (? = '' OR s.agent = ?) AND
            (? = '' OR instr(lower(({DISPLAY_TITLE}) || ' ' || ({AUTOMATIC_TITLE}) || ' ' || s.summary || ' ' || s.agent), lower(?)) > 0
             OR EXISTS (SELECT 1 FROM messages m WHERE m.session_id=s.id AND instr(lower(m.content), lower(?)) > 0))"""
        params = (group, "" if group == "@general" else group, provider, provider, query, query, query)
        rows = db.execute(f"""SELECT s.id,s.agent,s.source_session,s.created,s.updated,s.parent,s.project,
            {scope} AS scope, CASE WHEN {where} THEN 1 ELSE 0 END AS matches
            FROM sessions s ORDER BY s.updated DESC,s.id""", params).fetchall()
        origins = {}
        session_keys = {}
        for row in rows:
            key = (row["agent"], row["source_session"])
            session_keys[row["id"]] = key
            origin = origins.get(key)
            if origin is None or (row["created"], row["id"]) < (origin["created"], origin["id"]):
                origins[key] = row

        # Explore explicit handoff links between native chats. The canonical session ids still
        # address each chat independently for reading, renaming and deletion.
        neighbors = {key: set() for key in origins}
        predecessors = {}
        successors = {}
        for row in rows:
            previous = session_keys.get(row["parent"])
            current = session_keys[row["id"]]
            if previous is not None and previous != current:
                neighbors[previous].add(current)
                neighbors[current].add(previous)
                if previous[0] != current[0]:
                    predecessors.setdefault(current, {})[previous] = None
                    successors.setdefault(previous, {})[current] = None
        threads = {}
        for key, origin in sorted(origins.items(), key=lambda item: (item[1]["created"], item[1]["id"])):
            pending = [key] if key not in threads else []
            while pending:
                connected = pending.pop()
                if connected not in threads:
                    threads[connected] = origin["id"]
                    pending.extend(neighbors[connected])

        matching = {}
        in_scope = {}
        scopes = {}
        projects = {}
        providers = set()
        for row in rows:
            key = session_keys[row["id"]]
            thread = threads[key]
            scope = row["scope"]
            scopes.setdefault(scope, set()).add(thread)
            projects.setdefault(scope, row)
            if not group or (scope or "@general") == group:
                in_scope.setdefault(thread, {}).setdefault(key, row)
                providers.add(row["agent"])
            if row["matches"]:
                matching.setdefault(key if provider else thread, row)

        def entry(row):
            key = session_keys[row["id"]]
            identity = origins[key]["id"]
            title, messages = db.execute(f"""SELECT {DISPLAY_TITLE},
                (SELECT count(DISTINCT m.event_id) FROM messages m JOIN sessions part ON m.session_id=part.id
                 WHERE part.agent=s.agent AND part.source_session=s.source_session)
                FROM sessions s WHERE s.id=?""", (identity,)).fetchone()
            return {"id": identity, "title": title, "agent": row["agent"], "updated": row["updated"],
                    "path": row["project"], "scope": row["scope"], "group": label_for(row["project"], row["scope"]),
                    "messages": messages}

        entries = []
        if not projects_only:
            for row in list(matching.values())[page * PAGE_SIZE:(page + 1) * PAGE_SIZE]:
                primary = entry(row)
                key = session_keys[row["id"]]
                if provider:
                    primary["links"] = [
                        {**entry(origins[related]), "direction": direction}
                        for direction, lookup in (("next", successors), ("previous", predecessors))
                        for related in lookup.get(key, ())
                    ]
                else:
                    thread = threads[key]
                    primary["threadId"] = thread
                    primary["related"] = [entry(other) for other_key, other in in_scope[thread].items()
                                          if other_key != key]
                entries.append(primary)
    groups = [{"id": scope, "path": project["path"], "label": project["label"], "active": True,
               "count": len(scopes.get(scope, ())),
               "updated": projects[scope]["updated"] if scope in projects else None}
              for scope, project in active_projects.items()]
    groups.extend({"id": scope or "@general", "label": label_for(row["project"], scope),
                   "count": len(scopes[scope]), "path": row["project"], "updated": row["updated"]}
                  for scope, row in projects.items() if scope not in active_projects)
    return {
        "groups": groups,
        "count": len(set(threads.values())), "total": len(matching), "entries": entries,
        "providers": sorted(providers, key=str.casefold),
    }


def conversation_links(db, parts):
    from chat_memory import conversation_parts
    agent, source = parts[0]["agent"], parts[0]["source_session"]
    children = db.execute("""SELECT s.id FROM sessions s JOIN sessions origin ON origin.id=s.parent
        WHERE origin.agent=? AND origin.source_session=? ORDER BY s.updated DESC""", (agent, source))
    result = {}
    for key, ids in (("previous", [row["parent"] for row in parts if row["parent"]]),
                     ("continuations", [row["id"] for row in children])):
        refs = {}
        for identity in dict.fromkeys(ids):
            linked = conversation_parts(db, identity)
            if not linked or (linked[0]["agent"], linked[0]["source_session"]) == (agent, source):
                continue
            ref = linked[0]
            refs[ref["id"]] = {"id": ref["id"], "title": ref["display_title"], "agent": ref["agent"]}
        result[key] = list(refs.values())
    return result


def conversation(memory, identity, page):
    from chat_memory import CONVERSATION_POSITIONS, conversation_parts, saved_checkpoints
    with memory.connect() as db:
        parts = conversation_parts(db, identity)
        if not parts:
            raise brain.BrainError("Conversa não encontrada.")
        first = parts[0]
        latest = max(parts, key=lambda row: (row["updated"], row["id"]))
        scope = (first["agent"], first["source_session"])
        count, newest = db.execute(
            f"SELECT count(*),coalesce(max(position),0) FROM ({CONVERSATION_POSITIONS})", scope
        ).fetchone()
        messages = db.execute(f"""SELECT * FROM (
            SELECT m.position,m.role,m.content,m.timestamp,s.project FROM messages m JOIN sessions s ON s.id=m.session_id
            WHERE m.position IN ({CONVERSATION_POSITIONS}) ORDER BY m.position DESC LIMIT ? OFFSET ?) ORDER BY position""",
            (*scope, MESSAGE_PAGE, page * MESSAGE_PAGE)).fetchall()
        history = saved_checkpoints(db, identity)
        summary = max((row for row in parts if row["summary"] or row["next_step"]),
                      key=lambda row: row["updated"], default=latest)
        checkpoint = history[0] if history else None
        links = conversation_links(db, parts)
    return {"id": first["id"], "title": first["display_title"], "customTitle": first["custom_title"],
            "agent": first["agent"], "project": latest["project"],
            "projects": list(dict.fromkeys(row["project"] for row in parts if row["project"])),
            "updated": latest["updated"], "state": latest["state"],
            "summary": checkpoint["summary"] if checkpoint else summary["summary"],
            "next_step": checkpoint["next_step"] if checkpoint else summary["next_step"],
            "checkpoint": checkpoint, "checkpointHistory": history[1:],
            "checkpointStale": newest > (checkpoint["through_position"] if checkpoint else 0)
                and (checkpoint is not None or bool(summary["summary"] or summary["next_step"])),
            **links, "count": count, "messages": [dict(row) for row in messages],
            "hasOlder": (page + 1) * MESSAGE_PAGE < count}


def reveal(folder):
    if not folder.is_dir():
        raise brain.BrainError("Pasta não encontrada.")
    if os.name == "nt":
        os.startfile(folder)
    else:
        opener = "open" if sys.platform == "darwin" else "xdg-open"
        subprocess.Popen([opener, str(folder)], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                         stderr=subprocess.DEVNULL, start_new_session=True)


class KnowledgeLibrary:
    def __init__(self, policy_path=None):
        self.write_lock = threading.Lock()
        self.map_lock, self.note_map = threading.Lock(), NoteMap()
        self.review_database = policy_path.parent / "second-brain-review.sqlite3" if policy_path else None
        self.memory_projects = policy_path.parent / "memory-projects.json" if policy_path else None
        self.workspace_database = policy_path.parent / "agent-workspace/workspace.sqlite3" if policy_path else None

    def active_projects(self):
        from chat_memory import project_key

        projects = active_memory_projects(self.memory_projects)
        if self.workspace_database and self.workspace_database.is_file():
            with closing(sqlite3.connect(self.workspace_database.resolve().as_uri() + "?mode=ro", uri=True)) as db:
                entries = {}
                for identity, path, label in db.execute("SELECT id,path,name FROM projects"):
                    item = projects.setdefault(project_key(path), {"path": path, "label": label, "aliases": []})
                    entries[identity] = item
                if db.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name='folders'").fetchone():
                    explicit = set(projects)
                    for identity, path in db.execute("SELECT project_id,path FROM folders ORDER BY rowid"):
                        key = project_key(path)
                        item = entries.get(identity)
                        if item and key not in explicit:
                            item.setdefault("aliases", []).append(key)
                            explicit.add(key)
        return projects

    def action(self, request):
        try:
            return {"ok": True, "value": self._action(request)}
        except (brain.BrainError, OSError, UnicodeError, sqlite3.Error, TypeError, ValueError) as error:
            return {"ok": False, "error": str(error)}

    def _action(self, request):
        kind, action = request.get("kind"), request.get("action")
        if kind == "reminders" and self.review_database is not None:
            return reminders(self.review_database, request)
        if kind not in ("notes", "memory", "review"):
            raise brain.BrainError("Área desconhecida.")
        page = request.get("page", 0)
        if type(page) is not int or not 0 <= page <= 1000:
            raise brain.BrainError("Página inválida.")
        root = brain.brain_path()
        if redirected(root):
            raise brain.BrainError("O Second Brain usa um caminho redirecionado.")
        root = root.resolve()
        exists = root.is_dir()
        if kind == "review" and self.review_database is not None and action in ("status", "run"):
            return snapshot(self.review_database, root, review_notes(root), force=action == "run")
        if kind == "review":
            raise brain.BrainError("A revisão não está disponível.")
        directory = root
        enabled = True
        if kind == "memory":
            from chat_memory import ChatMemory

            memory = ChatMemory(root)
            directory = memory.root
            database = directory / "memory.sqlite3"
            enabled = (exists and not redirected(directory) and memory.enabled() and
                       database.is_file() and not redirected(database))
        if action == "list":
            group, query = str(request.get("group", ""))[:4096], str(request.get("query", ""))[:300].strip()
            result = {"entries": [], "groups": [], "total": 0, "count": 0}
            if exists and enabled:
                if kind == "notes":
                    result = note_index(root, group, query, page)
                else:
                    provider = str(request.get("provider", ""))[:150] if group else ""
                    projects_only = request.get("projectsOnly") is True and not (group or query)
                    result = conversation_index(memory, group, query, page, provider, projects_only,
                                                active_projects=self.active_projects())
            return {**result, "path": str(directory), "exists": exists, "enabled": enabled, "pageSize": PAGE_SIZE}
        if kind == "notes" and action == "map":
            with self.map_lock:
                return self.note_map.build(root) if exists else {"notes": [], "links": [], "topics": [], "total": 0}
        if kind == "memory" and action == "switch":
            return memory_switch(memory, exists, request.get("enabled"))
        if action == "reveal":
            if redirected(directory):
                raise brain.BrainError("A pasta usa um caminho redirecionado.")
            reveal(directory)
            return None
        if not exists or not enabled:
            raise brain.BrainError("Esta área não está disponível.")
        identity = str(request.get("id", ""))
        if action == "read":
            if kind == "memory":
                return conversation(memory, identity, page)
            return note_detail(relative_note(root, identity), identity)
        if kind == "memory" and action == "rename" and "title" in request:
            memory.rename(identity, request["title"])
            return conversation(memory, identity, 0)
        if kind == "memory" and action == "delete":
            if request.get("confirm") is not True or not re.fullmatch(r"[0-9a-f]{24}", identity):
                raise brain.BrainError("Confirme a exclusão da conversa na Memória.")
            memory.delete_conversation(identity)
            return None
        if kind == "memory" and action == "checkpoint":
            summary, next_step = request.get("summary", ""), request.get("next_step", "")
            expected = request.get("through_position")
            if (not isinstance(summary, str) or not isinstance(next_step, str)
                    or len(summary) > 8000 or len(next_step) > 4000 or type(expected) is not int or expected < 0):
                raise brain.BrainError("Resumo ou próximo passo inválido.")
            current = conversation(memory, identity, 0)
            memory.checkpoint(identity, summary.strip(), next_step.strip(), current["state"],
                              details=request.get("details"), expected_position=expected)
            return conversation(memory, identity, 0)
        if kind == "notes" and action == "record":
            return self._record(root, request)
        if kind == "notes" and action == "update" and self.review_database is not None:
            with review_transaction(self.review_database):
                return update_note(relative_note(root, identity), identity, request)
        raise brain.BrainError("Ação desconhecida.")

    def _record(self, root, request):
        title = str(request.get("title", "")).strip()
        section = str(request.get("group", "")) or "00-Inbox"
        kind = request.get("type")
        text = str(request.get("text", "")).strip()
        tags = str(request.get("tags", "")).split(",")
        if not title or len(title) > 180 or "\n" in title or "\r" in title or not brain.slugify(title) or kind not in NOTE_TYPES:
            raise brain.BrainError("Informe um título e tipo válidos.")
        if section not in folder_names(root) or len(text) > 40000:
            raise brain.BrainError("Escolha uma seção válida e use até 40.000 caracteres.")
        related = []
        origin = request.get("sourceConversation")
        if origin:
            from chat_memory import ChatMemory, conversation_parts

            memory = ChatMemory(root)
            with memory.connect() as db:
                parts = conversation_parts(db, origin)
            if not parts:
                raise brain.BrainError("Conversa de origem não encontrada.")
            related = [f"memory/sessions/{parts[0]['id']}/context|Conversa de origem"]
        args = argparse.Namespace(brain=str(root), folder=section, title=title, type=kind, area=brain.route_key(section),
                                  summary=text, related=related, write=True,
                                  tag=[tag.strip()[:80] for tag in tags[:20] if tag.strip()])
        with self.write_lock:
            note, _ = brain.record_note(args)
        return {"id": note.relative_to(root).as_posix(), "title": title, "text": text}
