"""How full a conversation is, as its provider counts it, when it is summed up by itself and which CLI answers."""
import json
import os
from pathlib import Path
import re
import shutil
import subprocess

import orchestrate as runner
from remote_jobs import RemoteError

SMALLEST, LARGEST = 100_000, 1_000_000  # the limits of the Claude CLI for its own setting
STEPS = (100_000, 150_000, 200_000, 300_000, 400_000, 600_000, 800_000)
NAMES = {"messages": "Mensagens", "mcp tools": "Ferramentas MCP", "system tools": "Ferramentas do sistema",
         "system prompt": "Instruções ao sistema", "skills": "Skills", "mcp server instructions": "Instruções do servidor MCP",
         "memory files": "Arquivos de memória", "custom agents": "Agentes personalizados",
         "free space": "Espaço livre", "autocompact buffer": "Reserva para o resumo automático",
         "mcp tools (deferred)": "Ferramentas MCP (só quando usadas)", "system tools (deferred)": "Ferramentas do sistema (só quando usadas)"}


def count(text):
    found = re.fullmatch(r"[<~≈]?\s*([\d.,]+)\s*([km]?)", text.strip().lower())
    return round(float(found[1].replace(",", "")) * {"": 1, "k": 1000, "m": 1_000_000}[found[2]]) if found else None


def read_usage(text):
    """The tables that /context writes. None when the CLI answered something else."""
    total = re.search(r"\*\*Tokens:\*\*\s*(\S+)\s*/\s*(\S+)", text)
    used, window = (count(total[1]), count(total[2])) if total else (None, None)
    if not used or not window:
        return None
    rows, groups = [], []
    for block in re.split(r"^### ", text, flags=re.MULTILINE)[1:]:
        title, _, body = block.partition("\n")
        table = [[cell.strip() for cell in line.strip().strip("|").split("|")] for line in body.splitlines() if line.startswith("|")]
        head, table = [cell.lower() for cell in table[0]] if table else [], table[2:]
        name = NAMES.get(title.strip().lower(), title.strip())
        if "percentage" in head:
            for cells in table:
                key, tokens = cells[0].lower(), count(cells[1])
                if tokens is not None:
                    rows.append({"name": NAMES.get(key, cells[0]), "tokens": tokens, "kind": "later" if key.endswith("(deferred)") else
                                 "free" if key == "free space" else "reserve" if key.endswith("buffer") else "used"})
        elif "tokens" in head and table:
            label, size = head.index("path") if "path" in head else 0, head.index("tokens")
            groups.append({"name": name, "count": len(table), "items": [
                {"name": cells[label], "tokens": count(cells[size]) or 0} for cells in table if len(cells) > max(label, size)]})
    rows.sort(key=lambda row: (("used", "reserve", "free", "later").index(row["kind"]), -row["tokens"]))
    return {"used": used, "window": window, "rows": rows, "groups": groups} if rows else None


def without_skills(usage):
    """The requests of the app run without skills, but /context only works with them on. Their share belongs to the messages,
    which the CLI counts as what is left of the real total."""
    if usage:
        extra = sum(row["tokens"] for row in usage["rows"] if row["name"] == "Skills")
        usage["rows"] = [row for row in usage["rows"] if row["name"] != "Skills"]
        usage["groups"] = [group for group in usage["groups"] if group["name"] != "Skills"]
        for row in usage["rows"]:
            if row["name"] == NAMES["messages"]:
                row["tokens"] += extra
    return usage


class AgentContext:
    versions = None

    def initialize_context(self, db):
        db.execute("CREATE TABLE IF NOT EXISTS context_settings(provider TEXT PRIMARY KEY, tokens INTEGER NOT NULL)")

    @staticmethod
    def compact_at(db, provider):
        """The size chosen by the person for the automatic summary; 0 leaves it to the provider."""
        row = db.execute("SELECT tokens FROM context_settings WHERE provider=?", (provider,)).fetchone()
        return row[0] if row else 0

    def context_action(self, body):
        """The same count that Claude shows in /context. It reads the saved session: nothing is sent to the model."""
        provider, size = body.get("provider"), body.get("compact")
        with self.db() as db:
            db.execute("BEGIN IMMEDIATE")
            self.configure_runner(db)
            project = self.project(db, body.get("project"), False)
            if provider not in ("claude", "codex", "agy"):
                raise RemoteError("Escolha o provedor.")
            if size is not None:
                if type(size) is not int or size and not SMALLEST <= size <= LARGEST:
                    raise RemoteError("Escolha um tamanho disponível.")
                db.execute("INSERT OR REPLACE INTO context_settings VALUES(?,?)", (provider, size))
            found = {"compact": self.compact_at(db, provider), "context": {"working": False, "compacted": ""}, "usage": None}
            chat = db.execute("SELECT * FROM chats WHERE id=? AND project_id=?", (body.get("chat") or "", project["id"])).fetchone()
            last = None
            if chat:
                turns = list(self.turns(db, chat))
                found["context"] = self.panel_context(db, chat, turns)
                last = turns[-1] if turns else None
        window = found["context"].get("window") or 0
        found["steps"] = [step for step in STEPS if step < window * (.8 if provider == "codex" else 1)] if window else list(STEPS)
        if last and last["provider"] == "claude" and not found["context"]["working"] and last.get("native_id") and body.get("detail"):
            found["usage"] = self.claude_usage(last, found["compact"])
        return found

    def claude_usage(self, turn, compact):
        folder = self.jobs.task_folder(turn["task_id"])
        saved = folder / "context.json"
        kept = runner.read_optional_json(saved)
        if isinstance(kept, dict) and kept.get("compact") == compact:
            return kept["usage"]
        worker = next(iter((runner.read_optional_json(folder / "plan.json") or {}).get("workers", [])), {})
        try:
            launch = runner.launch_command(runner.resolve_executable("claude"))
            args = [*launch, "--print", "/context", "--output-format", "json", "--setting-sources", "user", "--permission-mode", "plan",
                    "--no-session-persistence", "--resume", turn["native_id"], "--disallowedTools", runner.CLAUDE_AGENT_TOOLS + ",AskUserQuestion"]
            if not worker.get("mcp"):
                args.append("--strict-mcp-config")
            if (folder / "opus-mcp.json").is_file():
                args += ["--mcp-config", str(folder / "opus-mcp.json")]
            if worker.get("model"):
                args += ["--model", worker["model"]]
            if compact:
                args += ["--autocompact", str(compact)]
            result = subprocess.run(args, cwd=worker.get("cwd"), env=runner.worker_environment("claude"), stdin=subprocess.DEVNULL,
                                    stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=40, check=False,
                                    creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            answer = json.loads(result.stdout.decode("utf-8", "replace"))
            answer = answer[-1] if isinstance(answer, list) else answer
            usage = without_skills(read_usage(str(answer.get("result") or "")))
        except (OSError, ValueError, AttributeError, IndexError, subprocess.SubprocessError, runner.PlanError):
            return None
        if usage:
            runner.atomic_write_json(saved, {"compact": compact, "usage": usage})
        return usage

    def cli_versions(self):
        """Asked again only when one of the CLIs was updated."""
        places = {name: shutil.which(name) for name in ("claude", "codex", "agy")}
        stamp = {name: place and Path(place).stat().st_mtime_ns for name, place in places.items()}
        if not self.versions or self.versions[0] != stamp:
            found = {}
            for name, place in places.items():
                said = runner.cli_version(runner.launch_command(place)) if place else None
                number = re.search(r"\d+\.\d+\.\d+\S*", said or "")
                found[name] = number[0] if number else ""
            self.versions = stamp, found
        return {"versions": self.versions[1]}


def usual_models(known):
    """The model that each CLI uses when nobody chooses, if its own settings say so."""
    found = {}
    try:
        text = (runner.codex_home() / "config.toml").read_text(encoding="utf-8")
        named = re.search(r'^model\s*=\s*"([^"]+)"', re.split(r"^\[", text, maxsplit=1, flags=re.MULTILINE)[0], re.MULTILINE)
        found["codex"] = named[1] if named else ""
    except OSError:
        pass
    try:
        home = Path(os.environ.get("CLAUDE_CONFIG_DIR") or Path.home() / ".claude")
        named = str(json.loads((home / "settings.json").read_text(encoding="utf-8")).get("model") or "").split("[")[0]
        found["claude"] = next((one for one in known["claude"] if one == named or one.startswith(f"claude-{named}-")), "") if named else ""
    except (OSError, ValueError, AttributeError):
        pass
    return {provider: model if model in known[provider] else "" for provider, model in {"claude": "", "codex": "", **found}.items()}
