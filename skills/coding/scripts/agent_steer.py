"""A message that reaches the agent while it works, without stopping it.

The service leaves it in a folder of the task. The process that talks to the provider takes it from there and
writes an event when the agent reads it. Until then the service keeps the message, so one that arrives too late
goes back to the queue instead of being lost.
"""
import json
from pathlib import Path
import shutil
import threading
import time

import orchestrate as runner

FOLDER = "steer"
EVENT = "user.steer"
POLL = .2
NOTE = ("Nova mensagem da pessoa, enviada enquanto você trabalha neste pedido. Leve em conta a partir de agora, "
        "sem recomeçar o que já foi feito, e termine no formato combinado.\n\n")


def inbox(task_folder):
    """It exists only while the turn takes messages."""
    return Path(task_folder) / "run/workers/remote" / FOLDER


def offer(task_folder, identity, text):
    folder = inbox(task_folder)
    if not folder.is_dir():
        return False
    try:
        runner.atomic_write_json(folder / f"{time.time_ns()}-{identity}.json", {"id": identity, "text": text})
    except OSError:
        return False
    return True


class Inbox:
    """In the process of the provider: opens with the turn and calls `take` for each message, in order."""

    def __init__(self, folder, take):
        self.folder, self.take = Path(folder) if folder else None, take
        self.done, self.seen = threading.Event(), set()

    def open(self):
        if self.folder:
            self.folder.mkdir(parents=True, exist_ok=True)
            threading.Thread(target=self.watch, daemon=True).start()
        return self

    def watch(self):
        while not self.done.wait(POLL):
            for path in sorted(self.folder.glob("*.json")):
                if path.name in self.seen:
                    continue
                try:
                    message = json.loads(path.read_text(encoding="utf-8"))
                except (OSError, ValueError):
                    continue  # still being written
                self.seen.add(path.name)
                self.take(message)

    def close(self):
        self.done.set()
        if self.folder:
            shutil.rmtree(self.folder, ignore_errors=True)
