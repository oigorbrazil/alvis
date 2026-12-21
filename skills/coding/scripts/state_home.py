"""The folders that hold what Alvis keeps on Windows, and the move from the names of its first versions.

The old folder stays whole: the new one is a copy, with its own path written where the old one was. Nothing moves by
itself when a script asks for the folder. Only the installer does it, with the app closed (see installer_setup.py).
"""
from hashlib import sha256
import os
from pathlib import Path
import re
import shutil
import sqlite3
from contextlib import closing

NAME, FORMER = ".alvis", ".coding-opus"
PREFERENCES, FORMER_PREFERENCES, READY = "Alvis", "Opus Agent", ".pronto"
BIG = 1 << 20  # from this size on, a file of the preferences is linked: the voice models take more than 1 GB
AS_THEY_WERE = {"skill-backups", "local-backups", "harness-eval"}  # copies of other times, which no one opens by path


def profile():
    return Path(os.environ.get("USERPROFILE") or Path.home())


def state_dir():
    """The folder in use. Whoever has only the old one goes on with it until the installer brings the new one."""
    new, old = profile() / NAME, profile() / FORMER
    return old if old.is_dir() and not new.exists() else new


def swapper(old, new):
    """Write the new path where the old one is, however it was escaped, and never inside a longer name."""
    def forms(path):
        path = str(path)
        return (path, path.replace("\\", "\\\\"), path.replace("\\", "\\\\\\\\"), path.replace("\\", "/"))
    pairs = {a.lower(): b for a, b in zip(forms(old), forms(new))}
    found = re.compile("(?:" + "|".join(re.escape(a) for a in sorted(pairs, key=len, reverse=True)) + r")(?![\w.-])", re.I)
    return lambda text: found.sub(lambda hit: pairs[hit[0].lower()], text)


def rewrite_database(path, swap):
    with closing(sqlite3.connect(path)) as db, db:
        db.execute("PRAGMA foreign_keys=OFF")
        tables = [row[0] for row in db.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' AND sql NOT LIKE 'CREATE VIRTUAL%'")]
        if "library_files" in tables:  # a file of the library is known by its path, and its folder and star follow it
            known = lambda value: sha256(os.path.normcase(str(value)).encode()).hexdigest()[:32]
            for identity, value in db.execute("SELECT id,path FROM library_files").fetchall():
                moved = swap(value)
                if moved != value and identity == known(value):
                    db.execute("UPDATE OR IGNORE library_files SET id=? WHERE id=?", (known(moved), identity))
                    if "library_marks" in tables:
                        db.execute("UPDATE OR IGNORE library_marks SET id=? WHERE id=?", (known(moved), identity))
        for table in tables:
            for column in [row[1] for row in db.execute(f'PRAGMA table_info("{table}")')]:
                try:
                    rows = db.execute(f'SELECT rowid,"{column}" FROM "{table}" WHERE typeof("{column}")=\'text\' AND instr(lower("{column}"),?)', (FORMER,)).fetchall()
                except sqlite3.OperationalError:  # no rowid: only inner tables of the search
                    break
                for row, text in rows:
                    moved = swap(text)
                    if moved != text:
                        db.execute(f'UPDATE "{table}" SET "{column}"=? WHERE rowid=?', (moved, row))
    with closing(sqlite3.connect(path)) as db:
        if db.execute("PRAGMA integrity_check").fetchone()[0] != "ok":
            raise OSError(f"O banco {path.name} não ficou íntegro na cópia.")


def rewrite(folder, old, new):
    swap = swapper(old, new)
    for base, folders, files in os.walk(folder):
        if Path(base) == folder:
            folders[:] = [name for name in folders if name not in AS_THEY_WERE]
        for name in files:
            path = Path(base) / name
            if path.suffix == ".sqlite3":
                rewrite_database(path, swap)
            elif path.suffix == ".json":
                try:
                    text = path.read_bytes().decode("utf-8")
                except UnicodeDecodeError:
                    continue
                moved = swap(text)
                if moved != text:
                    path.write_bytes(moved.encode("utf-8"))


def slug(path):
    return re.sub(r"[^A-Za-z0-9]", "-", str(path))


def copy_claude_chats(old, new):
    """Claude looks for a conversation in a folder named after the place where it runs."""
    projects = Path(os.environ.get("CLAUDE_CONFIG_DIR") or profile() / ".claude") / "projects"
    if not projects.is_dir():
        return
    before, after = slug(old), slug(new)
    for folder in list(projects.iterdir()):
        if folder.is_dir() and folder.name.lower().startswith(before.lower() + "-"):
            shutil.copytree(folder, projects / (after + folder.name[len(before):]), dirs_exist_ok=True)


def move_state():
    """True when the new folder is in use. A failure leaves the old one working, and no half copy behind."""
    old, new = profile() / FORMER, profile() / NAME
    if new.exists() or not old.is_dir():
        return new.exists()
    draft = new.with_name(NAME + ".copiando")
    shutil.rmtree(draft, ignore_errors=True)
    try:
        shutil.copytree(old, draft, symlinks=True)
        rewrite(draft, old, new)
        copy_claude_chats(old, new)
        (draft / "MIGRATED_FROM.txt").write_text(f"Copied from {old}\n", encoding="utf-8")
        draft.rename(new)  # from here on, every part of Alvis uses it
        return True
    except Exception:
        shutil.rmtree(draft, ignore_errors=True)
        raise


def move_preferences():
    """The appearance, the choices and the voice of the window. READY is written last, and the window waits for it."""
    local = Path(os.environ["LOCALAPPDATA"])
    old, new = local / FORMER_PREFERENCES, local / PREFERENCES
    if (new / READY).exists() or not old.is_dir():
        return
    for base, _, files in os.walk(old):
        target = new / Path(base).relative_to(old)
        target.mkdir(parents=True, exist_ok=True)
        for name in files:
            source, copy = Path(base) / name, target / name
            copy.unlink(missing_ok=True)
            if source.stat().st_size >= BIG:
                try:
                    os.link(source, copy)
                    continue
                except OSError:
                    pass
            shutil.copy2(source, copy)
    (new / READY).write_text("", encoding="utf-8")


def pause_hidden_schedules():
    """The window has no screen for scheduled requests anymore. One that the phone does not show either must not go on by itself.

    It stays in the file, paused.
    """
    path = state_dir() / "remote-control" / "automations.sqlite3"
    if path.is_file():
        with closing(sqlite3.connect(path)) as db, db:
            db.execute("""UPDATE automations SET enabled=0,next_run=NULL WHERE enabled=1 AND (COALESCE(profile,'')='' OR mode<>'read-only'
                OR check_mode<>'none' OR COALESCE(precheck,'')<>'' OR isolate)""")
