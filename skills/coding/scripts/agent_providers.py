"""The program of each provider: the version on this computer, the newest one and the update, only when the user asks."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import threading
import time
from urllib.request import Request, urlopen

import orchestrate as runner
from remote_jobs import BUSY, RemoteError

PACKAGES = {"claude": "@anthropic-ai/claude-code", "codex": "@openai/codex"}
NEWEST_SECONDS = 3600
UPDATE_SECONDS = 600
NUMBERS = re.compile(r"\d+\.\d+\.\d+")


def number(version):
    found = NUMBERS.match(version or "")
    return tuple(int(part) for part in found[0].split(".")) if found else ()


def published(package):
    """The version that the public registry gives to everyone. Only the name of the package leaves this computer."""
    request = Request(f"https://registry.npmjs.org/{package}/latest", headers={"Accept": "application/json"})
    with urlopen(request, timeout=8) as answer:
        version = json.loads(answer.read(1 << 20)).get("version")
    return version if isinstance(version, str) and NUMBERS.fullmatch(version) else ""


def update_command(provider):
    """npm for what npm installed; otherwise the program has an update of its own."""
    place = shutil.which(provider)
    if not place:
        raise RemoteError("Este programa não está instalado neste computador.")
    folder = Path(place).parent
    if any((base / PACKAGES[provider]).is_dir() for base in (folder / "node_modules", folder.parent / "lib" / "node_modules")):
        npm = shutil.which("npm")
        if not npm:
            raise RemoteError("O npm não foi encontrado. Atualize o programa pelo site do provedor.")
        return [*runner.launch_command(npm), "install", "-g", f"{PACKAGES[provider]}@latest"]
    return [*runner.launch_command(place), "update"]


def run_update(command):
    flags = {"creationflags": subprocess.CREATE_NO_WINDOW} if os.name == "nt" else {}
    done = subprocess.run(command, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                          encoding="utf-8", errors="replace", timeout=UPDATE_SECONDS, check=False, **flags)
    if done.returncode:
        said = done.stdout or ""
        if re.search(r"\b(EBUSY|EPERM|EACCES)\b", said):
            raise RemoteError("O programa está aberto em outra janela. Feche e tente de novo.")
        raise RemoteError("A atualização não terminou. Tente de novo ou atualize pelo site do provedor.")


class AgentProviders:
    newest = None  # (when, {provider: version})
    updates = None  # {provider: "" while it runs, or why it failed}
    update_lock = threading.Lock()
    published, run_update = staticmethod(published), staticmethod(run_update)

    def newest_versions(self):
        if self.newest is None or time.monotonic() - self.newest[0] > NEWEST_SECONDS:
            found = {}
            for provider, package in PACKAGES.items():
                try:
                    found[provider] = self.published(package)
                except (OSError, ValueError, AttributeError):
                    found[provider] = ""  # without the internet there is nothing to offer
            self.newest = time.monotonic(), found
        return self.newest[1]

    def provider_programs(self, force=False):
        if force:
            self.newest = None
        here, newest, updates = self.cli_versions()["versions"], self.newest_versions(), self.updates or {}
        return {"programs": {provider: {"installed": here.get(provider, ""), "newest": newest.get(provider, ""),
                                        "offers": bool(here.get(provider)) and number(newest.get(provider)) > number(here.get(provider)),
                                        "updating": updates.get(provider) == "", "problem": updates.get(provider) or ""}
                             for provider in (*PACKAGES, "agy")}}  # Antigravity updates itself: only its version shows

    def provider_busy(self, provider):
        """A request under way would lose its program in the middle."""
        self.jobs.refresh()
        with self.db() as db, self.jobs.db() as jobs:
            running = [row["id"] for row in jobs.execute(f"SELECT id FROM tasks WHERE state IN ({','.join('?' * len(BUSY))})", tuple(BUSY))]
            return any(db.execute("""SELECT 1 FROM turns t JOIN profiles p ON p.id=t.profile_id
                WHERE t.task_id=? AND p.provider=?""", (task, provider)).fetchone() for task in running)

    def update_provider(self, body):
        provider = body.get("provider")
        if provider not in PACKAGES:
            raise RemoteError("Escolha o Claude ou o Codex.")
        with self.update_lock:
            if self.updates is None:
                self.updates = {}
            if self.updates.get(provider) != "":
                if self.provider_busy(provider):
                    raise RemoteError("Há um pedido em andamento com este provedor. Atualize quando ele terminar.")
                command = update_command(provider)
                self.updates[provider] = ""
                threading.Thread(target=self.finish_update, args=(provider, command), daemon=True).start()
        return self.provider_programs()

    def finish_update(self, provider, command):
        try:
            self.run_update(command)
            self.versions = None
            self.updates.pop(provider, None)
        except RemoteError as error:
            self.updates[provider] = str(error)
        except (OSError, subprocess.SubprocessError):
            self.updates[provider] = "A atualização não terminou. Tente de novo ou atualize pelo site do provedor."
