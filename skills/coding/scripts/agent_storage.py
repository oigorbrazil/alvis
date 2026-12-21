"""How much room Alvis takes on this computer, what fills it and what can go away.

Only copies that nobody opens any more are offered. Agents, conversations and voices are never cleared from here.
"""
import datetime as dt
import os
from pathlib import Path
import re
import shutil
import socket

import state_home
from agent_backup import redirected
from agent_trash import KEPT, remove_folder
from remote_jobs import RemoteError

TOP_CHATS = 5
RELEASE = re.compile(r"[0-9a-f]{24}")


def weigh(path, seen):
    """Bytes and files inside, without following links. A big file with two names counts once."""
    size = count = 0
    waiting = [path]
    while waiting:
        place = waiting.pop()
        try:
            if redirected(place):
                continue
            if place.is_file():
                info = place.stat()
                size, count = size + info.st_size, count + 1
                continue
            with os.scandir(place) as inside:
                for entry in inside:
                    if entry.is_symlink() or getattr(entry, "is_junction", lambda: False)():
                        continue
                    if entry.is_dir(follow_symlinks=False):
                        waiting.append(Path(entry.path))
                        continue
                    here = entry.stat(follow_symlinks=False).st_size
                    if here >= state_home.BIG:  # the voice models are linked, not copied, by the change of name
                        info = os.stat(entry.path)
                        if info.st_nlink > 1:
                            if (info.st_dev, info.st_ino) in seen:
                                continue
                            seen.add((info.st_dev, info.st_ino))
                    size, count = size + here, count + 1
        except OSError:
            continue  # it went away, or Windows does not let it be read
    return size, count


class AgentStorage:
    def storage_places(self):
        """The folders of the app. Only the real home has some outside of it; a test stays in its own folder."""
        home = self.home.parent
        places = {"home": home, "preferences": None, "program": None, "releases": None, "former": []}
        local = os.environ.get("LOCALAPPDATA")
        if os.name == "nt" and local and home == (state_home.profile() / state_home.NAME).resolve():
            local = Path(local)
            places.update(preferences=local / state_home.PREFERENCES, program=local / "Programs" / "Alvis",
                          releases=local / "Coding Opus" / "Editor",
                          former=[state_home.profile() / state_home.FORMER, local / state_home.FORMER_PREFERENCES])
        return places

    def leftovers(self):
        """What can be cleared, by its name on the screen."""
        places, found = self.storage_places(), {"releases": [], "skills": [], "former": []}
        releases = places["releases"]
        if releases and releases.is_dir() and not redirected(releases):
            try:
                active = (releases / "active").read_text(encoding="ascii").strip()
            except (OSError, ValueError):
                active = ""
            # Without knowing which one is in use, none is old.
            found["releases"] = [one for one in releases.iterdir() if active and RELEASE.fullmatch(one.name) and one.name != active]
        found["skills"] = [places["home"] / "skill-backups"]
        found["former"] = places["former"]
        return {name: [one for one in folders if one.is_dir() and not redirected(one)] for name, folders in found.items()}

    def storage(self):
        places, seen = self.storage_places(), set()
        home = places["home"]
        with self.db() as db:
            agents = {row["id"]: dict(row) for row in db.execute(f"""SELECT a.id,a.name,a.project_id AS project,p.workspace_id AS workspace,p.personal,
                    a.id IN (SELECT agent_id FROM voice_agents) AS voice
                FROM profiles a JOIN projects p ON p.id=a.project_id
                WHERE a.execution_only=0 AND a.id {KEPT} AND p.workspace_id {KEPT} ORDER BY a.rowid""")}
            chats = {row["id"]: dict(row) for row in db.execute(f"""SELECT c.id,c.title,c.agent_id AS agent,c.project_id AS project,
                    EXISTS(SELECT 1 FROM turns WHERE chat_id=c.id AND private=1) AS private
                FROM chats c WHERE c.id {KEPT} AND EXISTS (SELECT 1 FROM turns WHERE chat_id=c.id)""") if row["agent"] in agents}
            tasks = [tuple(row) for row in db.execute("SELECT chat_id,task_id FROM turns ORDER BY rowid")]
            files = [tuple(row) for row in db.execute("SELECT chat_id,path FROM attachments")]
        for one in (*agents.values(), *chats.values()):
            one.update(size=0, files=0)
        for chat in chats.values():
            chat["messages"] = 0
        for agent in agents.values():
            agent["chats"] = sum(chat["agent"] == agent["id"] for chat in chats.values())

        def add(owner, found):
            owner["size"] += found[0]
            owner["files"] += found[1]

        shared = set()  # a conversation that went on from another one shows the same answers
        for chat, task in tasks:
            if chat in chats:
                found = (0, 0) if task in shared else weigh(self.jobs.task_folder(task), seen)
                shared.add(task)
                add(chats[chat], found)
                add(agents[chats[chat]["agent"]], found)
                chats[chat]["messages"] += 1
        for chat, path in files:
            if chat in chats:
                add(chats[chat], weigh(Path(path), set()))  # it lives in the folder of the agent, counted below
        taken = set()
        for agent in agents.values():
            add(agent, weigh(self.home / "agents" / agent["id"], seen))
            if agent["personal"] and agent["project"] not in taken:
                taken.add(agent["project"])
                add(agent, weigh(self.home / "standalone" / agent["project"], seen))

        seen = set()  # the parts are measured on their own: what is in use first, so a linked file belongs to it
        voice = weigh(places["preferences"] / "voice", seen)[0] if places["preferences"] else 0
        preferences = weigh(places["preferences"], set())[0] - weigh(places["preferences"] / "voice", set())[0] if places["preferences"] else 0
        program = weigh(places["program"], seen)[0] if places["program"] else 0
        work = weigh(self.home, seen)[0] + weigh(home / "remote-control", seen)[0]
        clean = {name: sum(weigh(folder, seen)[0] for folder in folders) for name, folders in self.leftovers().items()}
        whole = weigh(home, set())[0]
        parts = {"agents": work, "voice": voice, "program": program,
                 "data": max(0, whole - work - clean["skills"]) + preferences, "old": sum(clean.values())}
        disk = shutil.disk_usage(home)
        order = lambda one: (-one["size"], one["id"])
        return {"host": socket.gethostname(), "measured": dt.datetime.now(dt.timezone.utc).isoformat(),
                "total": sum(parts.values()), "free": disk.free, "disk": disk.total,
                "parts": [{"id": name, "size": size} for name, size in parts.items()],
                "agents": [{**{key: one[key] for key in ("id", "name", "workspace", "size", "files", "chats")}, "voice": bool(one["voice"])}
                           for one in sorted(agents.values(), key=order)],
                "chats": [{**{key: one[key] for key in ("id", "agent", "project", "size", "files", "messages")},
                           "title": "Conversa privada" if one["private"] else one["title"], "agent_name": agents[one["agent"]]["name"],
                           "workspace": agents[one["agent"]]["workspace"], "voice": bool(agents[one["agent"]]["voice"])}
                          for one in sorted(chats.values(), key=order)[:TOP_CHATS] if one["size"]],
                "clean": [{"id": name, "size": size} for name, size in clean.items() if size]}

    def clear_storage(self, body):
        found = self.leftovers()
        if body.get("part") not in found:
            raise RemoteError("Escolha o que limpar.")
        for folder in found[body["part"]]:
            try:
                remove_folder(folder)
            except OSError as error:
                raise RemoteError("Um arquivo desta pasta está em uso. O que estava livre já foi apagado; "
                                  "feche o programa que usa a pasta e limpe de novo.") from error
        return self.storage()
