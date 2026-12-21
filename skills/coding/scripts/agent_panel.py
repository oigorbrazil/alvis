"""What the panel beside a conversation shows: how full the context is, what the conversation made and what changed in the folder."""
from pathlib import Path
import re

import orchestrate as runner
from agent_library import KIND_OF
from remote_jobs import BUSY, RemoteError

LETTERS = 3.7  # characters in a token, on average, in Portuguese text and code. Only for the parts, which no provider reports.
CODEX_COMPACTS = .8  # agent_codex.py compacts after an answer that reaches this share of the window
CHANGES, FILES = 60, 40


def parts_of(turns, texts, sent):
    """Split the last measure by what the app knows it sent. The rest is the provider: its instructions, tools and what it read."""
    letters = {"asked": 0, "answered": 0, "instructions": 0, "shared": 0}
    for turn in turns:
        prompt = sent(turn)
        asked = len(turn["prompt"])
        instructions = sum(len(text) for text in texts if text and text in prompt)
        letters["asked"] += asked
        letters["answered"] += len(turn.get("result") or "")
        letters["instructions"] += instructions
        letters["shared"] += max(0, len(prompt) - asked - instructions)
        if (turn.get("contextUsage") or {}).get("compaction") == "completed":
            letters = dict.fromkeys(letters, 0)  # what came before is now a summary written by the provider
    return {name: round(count / LETTERS) for name, count in letters.items()}


class AgentPanel:
    def sent_text(self, turn):
        try:
            plan = runner.read_optional_json(self.jobs.task_folder(turn["task_id"]) / "plan.json") or {}
        except RemoteError:
            plan = {}
        return next(iter(plan.get("workers", [])), {}).get("task") or turn["prompt"]

    def panel_context(self, db, chat, turns):
        """The measure belongs to the native session of the last answer that had one."""
        working = bool(turns) and turns[-1]["state"] in (*BUSY, "needs_input")
        found = {"working": working, "compacted": next((turn["created"] for place, turn in reversed(list(enumerate(turns)))
                 if place and turn["reset"] or (turn.get("contextUsage") or {}).get("compaction") == "completed"), "")}
        last = next((turn for turn in reversed(turns) if (turn.get("contextUsage") or {}).get("windowTokens")), None)
        if not last:
            return found
        usage = last["contextUsage"]
        used, window = usage["usedTokens"], usage["windowTokens"]
        found.update(used=used, window=window, estimated=bool(usage.get("estimated")), measured=last["created"], provider=last["provider"],
                     stale=bool(usage.get("stale")) or last["id"] != turns[-1]["id"])
        chosen = self.compact_at(db, last["provider"])
        if last["provider"] == "codex":
            found["compacts"] = min(round(window * CODEX_COMPACTS), chosen or window)
        elif chosen:
            found["compacts"] = min(chosen, window)
        if usage.get("stale"):
            return found
        session = [turn for turn in turns[:turns.index(last) + 1] if turn.get("session_id") == last.get("session_id")]
        owner = db.execute("SELECT instructions FROM profiles WHERE id=?", (chat["agent_id"] or last["profile_id"],)).fetchone()
        parts = parts_of(session, (owner["instructions"] if owner else "", self.about_person(db, chat["project_id"])), self.sent_text)
        known = sum(parts.values())
        if known > used:  # the average was wrong for this text
            parts = {name: int(count * used / known) for name, count in parts.items()}
        found["parts"] = {**parts, "provider": used - sum(parts.values())}
        return found

    @staticmethod
    def panel_changes(folder):
        """None when the folder has no Git."""
        def git(*words):
            return runner.run_git(Path(folder), list(words), timeout=8).decode("utf-8", "replace")
        try:
            entries = iter(git("status", "--porcelain=v1", "-z", "--untracked-files=all", "--", ".").split("\0"))
            branch = git("branch", "--show-current").strip()
            inside = git("rev-parse", "--show-prefix").strip("\r\n")  # status names files from the top of the repository
        except (OSError, runner.PlanError):
            return None
        try:
            origin = re.fullmatch(r"(?:https://(?:[^@/]+@)?|(?:ssh://)?git@)github\.com[:/]([\w.-]+/[\w.-]+?)(?:\.git)?/?", git("remote", "get-url", "origin").strip())
        except (OSError, runner.PlanError):
            origin = None
        files = []
        for entry in entries:
            if len(entry) < 4:
                continue
            state, path = entry[:2], entry[3:].removeprefix(inside)
            if state[0] in "RC":
                next(entries, "")  # the name it had
            files.append({"path": path, "kind": KIND_OF.get(Path(path).suffix.lower(), "other"), "state": "new" if state == "??" or "A" in state else "removed" if "D" in state else "moved" if state[0] == "R" else "changed"})
        lines = {}
        try:
            for row in git("diff", "HEAD", "--numstat", "-z", "--no-renames", "--no-ext-diff", "--no-textconv", "--relative").split("\0"):
                added, _, rest = row.partition("\t")
                removed, _, path = rest.partition("\t")
                if added.isdigit() and removed.isdigit():
                    lines[path] = (int(added), int(removed))
        except (OSError, runner.PlanError):
            pass  # no commit yet
        for file in files:
            if file["path"] in lines:
                file["added"], file["removed"] = lines[file["path"]]
        return {"branch": branch, "github": "https://github.com/" + origin[1] if origin else "", "files": files[:CHANGES], "total": len(files)}

    def panel(self, body):
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            self.configure_runner(db)
            project = self.project(db, body.get("project"), False)
            identity = body.get("chat") or ""
            chat = db.execute("SELECT * FROM chats WHERE id=? AND project_id=?", (identity, project["id"])).fetchone() if identity else None
            if identity and not chat:
                raise RemoteError("Chat indisponível.")
            folder = self.folder(db, project["id"], chat["folder_id"] if chat else body.get("folder") or self.default_folder(db, project, False), False)
            agent = (chat["agent_id"] if chat else "") or body.get("agent") or ""
            owner = db.execute("SELECT instructions FROM profiles WHERE id=?", (agent,)).fetchone()
            files = [file for file in self.library_page(db, identity)["files"] if not file["code"]] if chat else []
            found = {"context": self.panel_context(db, chat, list(self.turns(db, chat))) if chat else {"working": False, "compacted": ""},
                     "files": files[:FILES], "folder": {"label": folder["label"], "path": folder["path"]}, "personal": bool(project["personal"]) and Path(folder["path"]).is_relative_to(self.home),
                     "instructions": bool(owner and owner["instructions"]), "memories": len(self.memories(db, agent))}
        # Git may take long in a big project: the other requests do not wait for it.
        found["changes"] = None if found["personal"] else self.panel_changes(found["folder"]["path"])
        return found
