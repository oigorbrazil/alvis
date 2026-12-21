"""One file with everything the agents know: save it anywhere, and bring it back later.

Project folders, Second Brain notes, provider logins and the local access token stay out of it.
"""
from contextlib import closing
import datetime as dt
import json
from pathlib import Path, PurePosixPath
import shutil
import sqlite3
import time
import uuid
import zipfile

import orchestrate as runner
from agent_trash import KEPT, NOT_VOICE, remove_folder
from opus_components import ComponentError
from remote_jobs import BUSY, RemoteError, now

FORMAT = 1
MANIFEST = "manifest.json"
WORKSPACE, TASKS = "agent-workspace/workspace.sqlite3", "agent-workspace/runner/jobs.sqlite3"
SCHEDULES, SCHEDULED_TASKS = "remote-control/automations.sqlite3", "remote-control/jobs.sqlite3"
DATABASES = (WORKSPACE, TASKS, SCHEDULES, SCHEDULED_TASKS)
REQUIRED = (WORKSPACE, TASKS, SCHEDULES)
FOLDERS = ("agent-workspace/agents", "agent-workspace/standalone", "agent-workspace/spaces", "agent-workspace/runner/tasks", "remote-control/tasks")
BROKEN = "Este arquivo não é uma cópia de segurança do Alvis ou está danificado."


def redirected(path):
    return path.is_symlink() or getattr(path, "is_junction", lambda: False)()


def files(folder):
    """Every file and empty folder inside, without following a link to somewhere else."""
    if not folder.is_dir() or redirected(folder):
        return
    inside = sorted(folder.iterdir())
    if not inside:
        yield folder  # an agent without a project works in a folder of its own, empty at first
    for path in inside:
        if redirected(path):
            continue
        if path.is_dir():
            yield from files(path)
        elif path.is_file():
            yield path


def copy_database(source, target):
    """A consistent copy even while the app uses the source, or the target."""
    target.parent.mkdir(parents=True, exist_ok=True)
    with closing(sqlite3.connect(source, timeout=30)) as before, closing(sqlite3.connect(target, timeout=30)) as after:
        before.backup(after)


def omit_splits(path, name):
    """Only persistent conversations go into a backup, even while a split is open."""
    with closing(sqlite3.connect(path)) as db, db:
        db.execute("PRAGMA secure_delete=ON")
        if name == WORKSPACE and db.execute("SELECT 1 FROM sqlite_master WHERE name='split_work'").fetchone():
            db.execute("DELETE FROM split_work")
            if db.execute("SELECT 1 FROM sqlite_master WHERE name='split_files'").fetchone():
                db.execute("DELETE FROM split_files")
        elif name == TASKS:
            db.execute("DELETE FROM sessions WHERE id IN (SELECT session_id FROM tasks WHERE request_id LIKE 'split:%')")
            db.execute("DELETE FROM tasks WHERE request_id LIKE 'split:%'")
            return {row[0] for row in db.execute("SELECT id FROM tasks")}


def query(path, sql, values=()):
    with closing(sqlite3.connect(path, timeout=30)) as db:
        return db.execute(sql, values).fetchall()


def counts(base):
    one = lambda path, sql: query(base / path, sql)[0][0]
    # A copy made before the voice assistant does not have its table.
    spoken = f"AND a.id {NOT_VOICE}" if one(WORKSPACE, "SELECT COUNT(*) FROM sqlite_master WHERE name='voice_agents'") else ""
    return {"profiles": one(WORKSPACE, f"SELECT COUNT(*) FROM workspaces WHERE id {KEPT}"),
            "agents": one(WORKSPACE, f"""SELECT COUNT(*) FROM profiles a JOIN projects p ON p.id=a.project_id
                WHERE a.execution_only=0 AND a.id {KEPT} AND p.workspace_id {KEPT} {spoken}"""),
            "chats": one(WORKSPACE, f"SELECT COUNT(*) FROM chats WHERE id {KEPT} AND agent_id {KEPT}"),
            "automations": one(SCHEDULES, "SELECT COUNT(*) FROM automations")}


def member(name):
    """Only the places a backup writes to: anything else in the file is refused."""
    name = name.removesuffix("/")
    path = PurePosixPath(name)
    if "\\" in name or ":" in name or path.is_absolute() or str(path) != name or any(part in ("..", ".") for part in path.parts):
        return False
    return name in (*DATABASES, MANIFEST) or any(f"{name}/".startswith(folder + "/") for folder in FOLDERS)


def read_manifest(package):
    try:
        manifest = json.loads(package.read(MANIFEST))
        names = set(package.namelist())
    except (KeyError, ValueError, zipfile.BadZipFile) as error:
        raise RemoteError(BROKEN) from error
    if not isinstance(manifest, dict) or manifest.get("app") not in ("alvis", "opus-agent") or not isinstance(manifest.get("counts"), dict):
        raise RemoteError(BROKEN)
    if manifest.get("format") != FORMAT:
        raise RemoteError("Esta cópia foi feita por outra versão do Alvis. Atualize o aplicativo e tente de novo.")
    if not all(map(member, names)) or not names.issuperset(REQUIRED):
        raise RemoteError(BROKEN)
    return manifest


class AgentBackup:
    @property
    def base(self):
        return self.home.parent

    def backup_action(self, action, body):
        if action == "data":
            size = sum(path.stat().st_size for folder in ("agent-workspace", "remote-control") for path in files(self.base / folder))
            with self.db() as db:
                return {"home": str(self.base), "size": size, "brain": self.brain_folder(),
                        "trashDays": self.limit_settings(db)["trash_days"]}
        path = body.get("path")
        if not isinstance(path, str) or not Path(path).is_absolute() or Path(path).suffix.lower() != ".zip":
            raise RemoteError("Escolha um arquivo .zip.")
        if action == "backup":
            return self.save_backup(Path(path))
        try:
            with zipfile.ZipFile(path) as package:
                manifest = read_manifest(package)
                return self.restore_backup(package, manifest) if action == "restore-backup" else {
                    "created": manifest.get("created"), "counts": manifest["counts"]}
        except (zipfile.BadZipFile, EOFError) as error:
            raise RemoteError(BROKEN) from error

    @staticmethod
    def brain_folder():
        try:
            import brain
            folder = brain.brain_path()
        except (ComponentError, ImportError, OSError, ValueError):
            return ""
        return str(folder) if folder and folder.is_dir() else ""

    def save_backup(self, target):
        from automations import Automations

        if any(target.resolve().is_relative_to((self.base / folder).resolve()) for folder in ("agent-workspace", "remote-control")):
            raise RemoteError("Escolha outra pasta: esta guarda os dados em uso.")
        Automations(self.base / "remote-control")  # its file only exists after the first automation
        stage, draft, skipped = self.base / f"copia-{uuid.uuid4().hex[:8]}", target.with_name(target.name + ".parte"), 0
        try:
            stage.mkdir()
            with zipfile.ZipFile(draft, "w", zipfile.ZIP_DEFLATED, strict_timestamps=False) as package:
                kept = set()
                for name in DATABASES:
                    if (self.base / name).is_file():
                        copy_database(self.base / name, stage / name)
                        if name in (WORKSPACE, TASKS):
                            kept = omit_splits(stage / name, name) or kept
                        package.write(stage / name, name)
                for folder in FOLDERS:
                    for path in files(self.base / folder):
                        if folder == "agent-workspace/runner/tasks" and path != self.base / folder:
                            if path.relative_to(self.base / folder).parts[0] not in kept:
                                continue
                        try:
                            package.write(path, path.relative_to(self.base).as_posix())
                        except (PermissionError, FileNotFoundError):  # open in another program, or just removed
                            skipped += 1
                manifest = {"app": "alvis", "format": FORMAT, "created": now(), "counts": counts(stage)}
                package.writestr(MANIFEST, json.dumps(manifest, ensure_ascii=False))
            draft.replace(target)
        finally:
            draft.unlink(missing_ok=True)
            remove_folder(stage)
        return {"path": str(target), "size": target.stat().st_size, "skipped": skipped, **manifest}

    def require_rest(self):
        self.jobs.refresh()
        marks = ",".join("?" * len(BUSY))
        scheduled = self.base / SCHEDULED_TASKS
        if query(self.base / TASKS, f"SELECT 1 FROM tasks WHERE state IN ({marks})", BUSY) or (scheduled.is_file() and any(
                pid and runner.pid_alive(pid) for pid, in query(scheduled, f"SELECT pid FROM tasks WHERE state IN ({marks})", BUSY))):
            raise RemoteError("Há um agente trabalhando. Interrompa ou aguarde a resposta antes de restaurar.")

    def restore_backup(self, package, manifest):
        import automation_service
        from automations import Automations

        self.require_rest()
        if sum(item.file_size for item in package.infolist()) > shutil.disk_usage(self.base).free:
            raise RemoteError("Não há espaço livre no disco para restaurar esta cópia.")
        remote = self.base / "remote-control"
        stage, policy = self.base / f"copia-{uuid.uuid4().hex[:8]}", self.jobs.policy_path
        scheduled = automation_service.running(remote)
        if scheduled:
            automation_service.stop(remote)
        try:
            if scheduled:
                self.wait_scheduler(automation_service, remote)
            new, old = stage / "nova", stage / "atual"
            new.mkdir(parents=True)
            package.extractall(new)
            self.settle_backup(new)
            # The present state stays in a file of its own: restoring can be undone.
            safety = self.base / "copias" / f"antes-de-restaurar-{dt.datetime.now():%Y%m%d-%H%M%S-%f}.zip"
            safety.parent.mkdir(exist_ok=True)
            if self.save_backup(safety)["skipped"]:
                raise RemoteError("Há arquivos dos agentes abertos em outro programa. Feche-os e tente de novo.")
            with self.jobs.lock:
                self.require_rest()
                self.swap(new, old)
                self.jobs.initialize()
                self.initialize()
                Automations(remote)
        finally:
            if scheduled:
                automation_service.start(policy, wait=30)
            remove_folder(stage)
        return {"safety": str(safety), "counts": counts(self.base), "created": manifest.get("created")}

    @staticmethod
    def wait_scheduler(service, home):
        for _attempt in range(300):
            with service.scheduler_lock(home) as free:
                if free:
                    return
            time.sleep(.1)
        raise RemoteError("O agendador está concluindo uma execução. Tente restaurar de novo em instantes.")

    @staticmethod
    def settle_backup(base):
        """Nothing that was waiting or running when the copy was made starts again by itself."""
        marks = ",".join("?" * len(BUSY))
        for name in DATABASES:
            if not (base / name).is_file():
                continue
            try:
                with closing(sqlite3.connect(base / name)) as db, db:
                    if db.execute("PRAGMA integrity_check").fetchone()[0] != "ok":
                        raise RemoteError(BROKEN)
                    if name in (TASKS, SCHEDULED_TASKS):
                        db.execute(f"UPDATE tasks SET state='cancelled',pid=NULL,process_start=NULL WHERE state IN ({marks})", BUSY)
                    elif name == SCHEDULES:
                        db.execute("DELETE FROM runs WHERE status='queued'")
                    else:
                        # Consent to computer-wide access belongs to this installation, not a backup.
                        if any(col[1]=="preferences" for col in db.execute("PRAGMA table_info(profiles)")):
                            db.execute("""UPDATE profiles SET preferences=json_set(preferences,'$.approval','ask'),
                                default_mode='read-only',revision=revision+1
                                WHERE json_extract(preferences,'$.approval')='full'""")
                        db.execute("UPDATE deliveries SET urgent=0,state=CASE state WHEN 'steering' THEN 'queued' ELSE state END")
                        db.execute("""INSERT INTO queue_settings(agent_id,paused)
                            SELECT DISTINCT agent_id,1 FROM deliveries WHERE state='queued'
                            ON CONFLICT(agent_id) DO UPDATE SET paused=1""")
                        # What the copy brings back gets its whole time in the trash again.
                        db.execute("UPDATE trash SET deleted=? WHERE kind<>'purged'", (now(),))
            except sqlite3.DatabaseError as error:
                raise RemoteError(BROKEN) from error

    def swap(self, new, old):
        """Everything changes, or everything stays as it was."""
        moved, changed = [], []
        try:
            for name in FOLDERS:
                live = self.base / name
                if live.exists():
                    (old / name).parent.mkdir(parents=True, exist_ok=True)
                    live.rename(old / name)
                moved.append(name)
                if (new / name).exists():
                    live.parent.mkdir(parents=True, exist_ok=True)
                    (new / name).rename(live)
            for name in DATABASES:
                live = self.base / name
                if not (new / name).is_file():
                    continue
                if live.is_file():
                    copy_database(live, old / name)
                    changed.append(name)
                copy_database(new / name, live)
        except (OSError, sqlite3.Error) as error:
            for name in changed:
                copy_database(old / name, self.base / name)
            for name in moved:
                remove_folder(self.base / name)
                if (old / name).exists():
                    (old / name).rename(self.base / name)
            raise RemoteError("Não foi possível restaurar, e nada mudou. Feche os arquivos dos agentes e tente de novo.") from error
