"""Narrow actions available to a phone only after the desktop owner opts in."""
import os
import stat
from pathlib import Path

from agent_workspace import RemoteError, field


def notes(policy, data):
    from knowledge_library import KnowledgeLibrary
    op = data.get("op")
    args = {"kind": "notes", "action": op}
    if op == "list":
        page = data.get("page", 0)
        if type(page) is not int or not 0 <= page <= 10000:
            raise RemoteError("Página inválida.")
        args.update(query=field(data, "query", 300, optional=True), page=page)
    elif op in ("read", "update"):
        args["id"] = field(data, "id", 2000)
    elif op == "record":
        args.update(title=field(data, "title", 180), group="00-Inbox", type="nota", tags="android")
    else:
        raise RemoteError("Operação de nota indisponível.")
    if op in ("update", "record"):
        field(data, "text", 40000)
        args["text"] = data["text"]
        if op == "update":
            args["revision"] = field(data, "revision", 64)
    result = KnowledgeLibrary(policy).action(args)
    if not result["ok"]:
        raise RemoteError("Confira o Second Brain no PC. Se a nota mudou, abra a versão atual.")
    value = result["value"]
    if op == "list":
        return {"entries": [{k: n.get(k) for k in ("id", "title", "group")} for n in value["entries"]],
                "total": value["total"], "pageSize": value["pageSize"]}
    return {k: value.get(k) for k in ("id", "title", "text", "revision")}


def routines(ws, project, agents, data):
    import automation_service
    from remote_jobs import task_store_home
    from agent_automations import LinkedAgents
    from automations import Automations, AutomationError
    # Linked agents follow their primary folder, so a secondary folder cannot be used here.
    if project["primary_folder"] != project["id"]:
        raise RemoteError("Esta automação precisa da pasta principal do projeto.")
    base = ws.home.parent
    store = Automations(task_store_home(ws.jobs.policy_path), agents=LinkedAgents(base, ws.jobs.policy_path))
    try:
        op = data.get("op")
        if op == "create":
            agent = field(data, "agent", 40)
            preset = data.get("preset")
            if agent not in agents or preset not in ("daily", "weekdays", "weekly"):
                raise RemoteError("Confira o agente e a frequência.")
            row = store.create(dict(name=field(data, "name", 80), prompt=field(data, "prompt", 24000),
                                    profile=agent, mode="read-only", preset=preset,
                                    hour=int(data["hour"]), minute=int(data["minute"]),
                                    weekday=int(data.get("weekday", 1))))
            return {"id": row["id"]}
        # Never enable local scripts, write jobs or jobs in a different project.
        rows = [r for r in store.listed() if r["profile"] in agents and r["mode"] == "read-only"
                and r["check_mode"] == "none" and not r["precheck"] and not r["isolate"]]
        if op == "list":
            if not automation_service.running(store.home):
                for row in rows:
                    if row["enabled"]:
                        row["schedule"] += " · Ative o agendador no PC"
                        row["next_run"] = "espera pelo agendador"
            return {"entries": [{k: r[k] for k in ("id", "name", "profile", "schedule", "enabled",
                                                    "next_run", "prompt")} for r in rows]}
        identity = field(data, "id", 40)
        if op not in ("pause", "resume") or not any(r["id"] == identity for r in rows):
            raise RemoteError("Automação indisponível.")
        # A conditional update keeps a desktop edit from turning a read into a write.
        from automations import local_now, next_occurrence, stamp
        current = next(r for r in rows if r["id"] == identity)
        enabled = op == "resume"
        date = local_now()
        with store.db() as db:
            changed = db.execute("""UPDATE automations SET enabled=?,next_run=?,updated=? WHERE
                id=? AND profile=? AND mode='read-only' AND check_mode='none' AND NOT isolate
                AND COALESCE(precheck,'')='' AND updated=? AND cron=?""",
                (int(enabled), stamp(next_occurrence(current["cron"], date)) if enabled else None,
                 stamp(date), identity, current["profile"], current["updated"], current["cron"]))
            if changed.rowcount != 1:
                raise RemoteError("A automação mudou. Atualize e tente de novo.")
        return {"id": identity}
    except (ValueError, TypeError, KeyError, AutomationError):
        raise RemoteError("Confira o horário e os dados da automação.")


def files(folder, data):
    """Only display regular project text. No following redirects or arbitrary absolute paths."""
    root = Path(folder).resolve(strict=True)
    parts = field(data, "path", 1000, optional=True).split("/")
    path = root
    def reserved(entry):
        if hasattr(os.path, "isreserved"):
            return os.path.isreserved(entry)
        return os.name == "nt" and entry.is_reserved()

    def visible(entry):
        name = entry.name.lower()
        if (name.startswith(".") or name in {"node_modules", "venv", "__pycache__", "target", "secrets",
            "credentials", "build", "dist", "id_rsa", "id_ed25519"} or name.endswith(
                (".pem", ".key", ".p12", ".pfx", ".env", ".keystore", ".jks", ".kdbx"))
                or any(word in name for word in ("credential", "secret", "password", "token."))
                or any(c in name for c in "\\/:") or name.endswith((" ", ".")) or reserved(entry)):
            return False
        try:
            info = entry.lstat()
            return (not getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
                    and (stat.S_ISDIR(info.st_mode) or (stat.S_ISREG(info.st_mode) and info.st_nlink == 1)))
        except OSError:
            return False
    try:
        for part in parts if parts != [""] else ():
            if not part or any(c in part for c in "\\/:") or not visible(path / part):
                raise RemoteError("Arquivo indisponível.")
            path = path / part
        if path.resolve(strict=True) != path or (path != root and root not in path.parents):
            raise RemoteError("Caminho indisponível.")
        if path.is_dir():
            query = field(data, "query", 100, optional=True).casefold()
            items = sorted((p for p in path.iterdir() if query in p.name.casefold() and visible(p)),
                           key=lambda p: (not p.is_dir(), p.name.casefold()))
            return {"entries": [{"name": p.name, "dir": p.is_dir()} for p in items[:250]],
                    "total": len(items)}
        with path.open("rb") as f:
            raw = f.read(128001)
        if len(raw) > 128000 or b"\0" in raw:
            raise RemoteError("Abra arquivos de texto de até 128 KB.")
        return {"text": raw.decode("utf-8-sig")}
    except (ValueError, OSError):
        raise RemoteError("O arquivo não está disponível como texto.")
