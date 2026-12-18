"""Discover and install the independent Opus skills."""

import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

REPOS = {
    "alvis-memory": "https://github.com/oigorbrazil/alvis-memory.git",
    "orchestration-opus": "https://github.com/oigorbrazil/orchestration-opus.git",
}
MARKER = ".coding-opus-component.json"
MEMORY_NAMES = ("alvis-memory", "memory-opus")  # memory-opus: instalações anteriores à troca de nome
MEMORY_MODULES = ("brain", "chat_memory", "chat_memory_setup", "chat_memory_import", "chat_titles")


class ComponentError(Exception):
    pass


def skill_locations(name):
    claude = Path(os.environ.get("CLAUDE_CONFIG_DIR") or Path.home() / ".claude").expanduser()
    return {"codex": Path.home() / ".agents" / "skills" / name, "claude": claude / "skills" / name}


def candidates(name):
    targets = skill_locations(name)
    codex = Path(os.environ.get("CODEX_HOME") or Path.home() / ".codex").expanduser()
    return {**targets, "codex-legacy": codex / "skills" / name}


def valid_skill(root, name, required_modules=("brain",)):
    try:
        source = (root / "SKILL.md").read_text(encoding="utf-8-sig")
    except (OSError, ValueError):
        return False
    frontmatter = source.split("---", 2)
    if len(frontmatter) != 3 or frontmatter[0].strip() or f"name: {name}" not in frontmatter[1].splitlines():
        return False
    return name not in MEMORY_NAMES or all((root / "scripts" / (part + ".py")).is_file() for part in required_modules)


def memory_scripts(required_modules=MEMORY_MODULES):
    for name in MEMORY_NAMES:
        for path in candidates(name).values():
            if valid_skill(path, name, required_modules):
                return (path / "scripts").resolve()
    raise ComponentError("Instale a Alvis Memory em Integrações para usar este recurso.")


def activate_memory(required_modules=MEMORY_MODULES):
    scripts = memory_scripts(required_modules)
    path = str(scripts)
    if path not in sys.path:
        sys.path.insert(0, path)
    return scripts


def load_memory_module(name):
    # Keep the historic module names for existing imports and the same classes across callers.
    source = activate_memory(("brain",) if name == "brain" else MEMORY_MODULES) / (name + ".py")
    module = sys.modules[name]
    spec = importlib.util.spec_from_file_location(name, source)
    module.__file__ = str(source)
    module.__spec__ = spec
    spec.loader.exec_module(module)


def linked(path):
    return path.is_symlink() or (hasattr(path, "is_junction") and path.is_junction())


def managed_commit(path, name):
    if not linked(path):
        try:
            marker = json.loads((path / MARKER).read_text(encoding="utf-8"))
            if marker.get("repository") == REPOS[name] and re.fullmatch(r"[0-9a-f]{40}", marker["commit"]):
                return marker["commit"]
        except (OSError, ValueError, TypeError, AttributeError, KeyError):
            pass
    return None


def installation(path, name):
    if not path.exists() and not linked(path):
        return "missing"
    if not valid_skill(path, name):
        return "existing"
    return "managed" if managed_commit(path, name) else "local"


def component_status(name):
    targets = candidates(name)
    states = {client: installation(path, name) for client, path in targets.items()}
    if states["codex"] == "missing" and states["codex-legacy"] in ("local", "managed"):
        states["codex"] = states["codex-legacy"]
    return {"name": name, "codex": states["codex"], "claude": states["claude"]}


def status():
    return {"ok": True, "components": [component_status(name) for name in REPOS]}


def git(*args):
    executable = shutil.which("git")
    if not executable:
        raise ComponentError("Instale o Git para gerenciar skills no Coding Opus.")
    try:
        return subprocess.run(
            [executable, *args], stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
            stderr=subprocess.DEVNULL, encoding="utf-8", errors="replace", check=True, timeout=45,
            env={**os.environ, "GIT_TERMINAL_PROMPT": "0", "GCM_INTERACTIVE": "never"},
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        ).stdout.strip()
    except (OSError, subprocess.SubprocessError) as error:
        raise ComponentError("Não foi possível baixar a skill. Confira a conexão e o acesso do Git ao repositório.") from error


def deploy(source, target, name, commit, update):
    target.parent.mkdir(parents=True, exist_ok=True)
    directory = Path(tempfile.mkdtemp(prefix=".opus-skill-", dir=target.parent))
    staging = directory / "new"
    backup = directory / "previous"
    try:
        shutil.copytree(source, staging, ignore=shutil.ignore_patterns("__pycache__", "*.pyc"))
        (staging / MARKER).write_text(json.dumps({"repository": REPOS[name], "commit": commit}) + "\n",
                                     encoding="utf-8")
        expected = "managed" if update else "missing"
        if installation(target, name) != expected:
            raise ComponentError("A instalação mudou durante a operação. Atualize o status e tente novamente.")
        if update:
            target.rename(backup)
        try:
            staging.rename(target)
        except OSError:
            if update:
                backup.rename(target)
            raise
        if update:
            shutil.rmtree(backup)
    finally:
        # If rollback itself failed, retain the previous install for recovery.
        if not backup.exists():
            shutil.rmtree(directory)


def manage(name, action):
    if not isinstance(name, str) or name not in REPOS or action not in ("install", "update"):
        raise ComponentError("Skill ou ação desconhecida.")
    targets = skill_locations(name)
    state = component_status(name)
    expected = "missing" if action == "install" else "managed"
    upgrade = action == "update"
    paths = set()
    for client, target in targets.items():
        if state[client] != expected:
            continue
        if client == "codex" and installation(target, name) != expected:
            target = candidates(name)["codex-legacy"]
        if installation(target, name) == expected:
            paths.add(target)
    bundled = Path(__file__).resolve().parents[2] / "components" / name
    bundled_revision = managed_commit(bundled, name) if action == "install" else None
    if bundled_revision and valid_skill(bundled, name):
        for target in sorted(paths):
            deploy(bundled, target, name, bundled_revision, update=False)
        return status()
    if paths:
        with tempfile.TemporaryDirectory(prefix="opus-component-") as directory:
            checkout = Path(directory) / "checkout"
            git("clone", "--depth=1", "--single-branch", "--branch", "main", REPOS[name], str(checkout))
            commit = git("-C", str(checkout), "rev-parse", "HEAD")
            source = checkout / "skills" / name
            if not re.fullmatch(r"[0-9a-f]{40}", commit) or not valid_skill(source, name):
                raise ComponentError("O repositório não contém uma versão compatível da skill.")
            for target in sorted(paths):
                if not upgrade or managed_commit(target, name) != commit:
                    deploy(source, target, name, commit, upgrade)
    return status()
