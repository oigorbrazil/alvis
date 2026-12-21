"""Name what an agent did in a chat turn, from the provider's own event log.

Only file names, search terms, addresses and short commands are exposed. Tool output, file contents
and reasoning never leave the log.
"""
import json
import os
from pathlib import Path
import re
import threading
from urllib.parse import urlsplit

from connector_catalog import SERVICES

SHOWN = 60
DETAIL = 110
READ_LIMIT = 16 * 1024 * 1024
CACHED_TURNS = 128
# Other lines, mostly streamed text, are skipped without being decoded.
RELEVANT = (b'"tool_use', b'"tool_result"', b'"item.', b'"permission_denied"', b'"assistant"', b'"plan.updated"', b'"context.', b'"compact_boundary"', b'"user.steer"')
PLAN_STATES = {"pending": "pending", "doing": "doing", "done": "done", "in_progress": "doing", "inProgress": "doing", "completed": "done"}
WRITTEN = 12000

# running, done, failed, not allowed
VERBS = {
    "read": ("Lendo", "Leu", "Não conseguiu ler", "Sem permissão para ler"),
    "list": ("Listando", "Listou", "Não conseguiu listar", "Sem permissão para listar"),
    "search": ("Procurando", "Procurou", "Não conseguiu procurar", "Sem permissão para procurar"),
    "edit": ("Editando", "Editou", "Não conseguiu editar", "Sem permissão para editar"),
    "write": ("Criando", "Criou", "Não conseguiu criar", "Sem permissão para criar"),
    "delete": ("Excluindo", "Excluiu", "Não conseguiu excluir", "Sem permissão para excluir"),
    "run": ("Executando", "Executou", "Executou com erro", "Sem permissão para executar"),
    "web": ("Consultando", "Consultou", "Não conseguiu consultar", "Sem permissão para consultar"),
    "tool": ("Usando", "Usou", "Não conseguiu usar", "Sem permissão para usar"),
    "agent": ("Consultando um subagente", "Consultou um subagente", "O subagente falhou", "Sem permissão para usar um subagente"),
    "model": ("Trocando o modelo para", "Trocou o modelo para", "Não conseguiu trocar o modelo para", "Sem permissão para trocar o modelo para"),
    "ask": ("Perguntando a você", "Perguntou a você", "Não conseguiu perguntar", "Sem permissão para perguntar"),
    "memory": ("Consultando a memória", "Consultou a memória", "Não conseguiu consultar a memória", "Sem permissão para consultar a memória"),
}
HIDDEN = {"TodoWrite", "ToolSearch", "ExitPlanMode", "EnterPlanMode", "TaskCreate", "TaskUpdate", "TaskList",
          "TaskGet", "TaskOutput", "BashOutput", "StructuredOutput", "mcp__opus__opus_plan"}
PC_ACTIONS = {"screen": "ver a tela", "open": "abrir", "click": "clicar", "type": "digitar", "press": "tecla", "scroll": "rolar"}
OPUS_TOOLS = {"opus_tool_search": "memory", "opus_tool_call": "memory", "opus_ask_user": "ask"}
SHELL = re.compile(r"""^\s*["']?(?:[^"'\s]|(?<=\w)\s(?=\w))*?(?:powershell|pwsh|bash|zsh|sh|cmd)(?:\.exe)?["']?\s+"""
                   r"""(?:-(?!c\b|command\b|lc\b)\S+\s+(?:bypass\s+)?)*(?:-c|-command|-lc|/c)\s+""", re.IGNORECASE)
ASSIGNMENT = re.compile(r"(?:\$env:|\$|export\s+|set\s+)\w+\s*=", re.IGNORECASE)
ABSOLUTE = re.compile(r"""'(?:[A-Za-z]:[\\/]|/|~/)[^'\n]*'|"(?:[A-Za-z]:[\\/]|/|~/)[^"\n]*"|(?<![\w/:.'"])(?:[A-Za-z]:[\\/]|/(?=\w+/)|~/)[^\s'";|]+""")
SHELL_READS = {"get-content": "read", "gc": "read", "cat": "read", "type": "read", "rg": "search", "grep": "search",
               "get-childitem": "list", "gci": "list", "ls": "list", "dir": "list"}
# Options followed by a value that is not a file or a search term.
SHELL_VALUES = {"-encoding", "-totalcount", "-tail", "-head", "-first", "-filter", "-include", "-exclude", "-depth", "-g", "--glob",
                "-t", "--type", "-m", "--max-count", "-a", "-b", "-c", "-erroraction"}
SECRET = re.compile(r"(?i)((?:\b|_|-)(?:pass(?:word|wd)?|pwd|senha|secret|token|api[_-]?key|credential)s?[\"']?\s*(?:[:=]|\s)\s*[\"']?)"
                    r"(?!-)[^\s\"',;]{4,}")
CREDENTIAL = re.compile(r"(?i)\b(?:bearer|basic)\s+[\w.~+/=-]{8,}|\b(?:sk-|gh[pousr]_|github_pat_|xox[abprs]-|AKIA|AIza|eyJ)[\w.-]{8,}"
                        r"|(?<=://)[^/\s:@]+:[^/\s@]+(?=@)")


def short(text, limit=DETAIL):
    text = " ".join(str(text or "").split())
    return text if len(text) <= limit else text[:limit - 1].rstrip() + "…"


def safe(text):
    return CREDENTIAL.sub("[oculto]", SECRET.sub(lambda match: match[1] + "[oculto]", text))


def local_path(value, cwd):
    """Show a path inside the chat folder; anything outside it is only a name."""
    text = str(value or "").replace("\\", "/").rstrip("/")
    root = str(cwd or "").replace("\\", "/").rstrip("/")
    if root and text.lower() == root.lower():
        return "a pasta do projeto"
    if root and text.lower().startswith(root.lower() + "/"):
        return text[len(root) + 1:]
    if text.lower().endswith("/skill.md") and text.count("/") > 1:
        return "a skill " + text.rsplit("/", 2)[-2]
    outside = re.match(r"(?:[A-Za-z]:|~|\.\.)?/|\.\.$|~$", text)
    return (text.rsplit("/", 1)[-1] or "a pasta raiz") if outside else re.sub(r"^\./", "", text)


def plain_command(command):
    """Drop the shell that wraps a command and the variables set before it."""
    if isinstance(command, list):
        command = " ".join(map(str, command))
    text = str(command or "")[:4000].strip()
    inner = SHELL.sub("", text, count=1)
    if inner != text and len(inner) > 1 and inner[0] == inner[-1] and inner[0] in "\"'":
        inner = inner[1:-1]
    lines = [line.strip() for line in inner.splitlines() if line.strip() and not line.lstrip().startswith("#")]
    while len(lines) > 1 and ASSIGNMENT.match(lines[0]):
        lines.pop(0)
    return re.sub(r"^&\s+", "", "; ".join(lines))


def command_text(command, cwd):
    def name(match):
        quote = match[0][0] if match[0][0] in "\"'" else ""
        shown = local_path(match[0].strip("\"'"), cwd)
        return "." if shown == "a pasta do projeto" else quote + shown + quote if " " in shown else shown
    return short(safe(ABSOLUTE.sub(name, plain_command(command)))) or "um comando"


def shell_step(command, cwd):
    """Name the simplest shell reads and searches, which Codex does not classify on Windows."""
    text = plain_command(command)
    words = [word.strip("\"'") for word in re.findall(r"'[^']*'|\"[^\"]*\"|\S+", text)]
    name = words[0].lower() if words else ""
    if name in SHELL_READS and not re.search(r"[|;&<>`$]|\n", text):
        values, skip = [], False
        for word in words[1:]:
            if skip:
                skip = False
            elif word.startswith("-"):
                skip = word.lower() in SHELL_VALUES
            else:
                values.append(word)
        kind = SHELL_READS[name]
        if kind == "read" and values:
            return kind, joined(local_path(value, cwd) for value in values)
        if kind == "list":
            return kind, joined(local_path(value, cwd) if value != "." else "a pasta do projeto" for value in values) or "a pasta do projeto"
        if kind == "search" and values:
            return kind, search_text(values[0], values[1] if len(values) == 2 and values[1] != "." else None, cwd)
    return "run", command_text(command, cwd)


def search_text(pattern, path, cwd):
    where = local_path(path, cwd) if path else ""
    return short(f"“{safe(short(pattern, 60))}”" + (f" em {where}" if where else "")) if pattern else short(where or "arquivos")


def joined(names):
    names = list(dict.fromkeys(name for name in names if name))
    if len(names) > 3:
        return short(", ".join(names[:2]) + f" e mais {len(names) - 2}")
    return short(" e ".join([", ".join(names[:-1]), names[-1]] if len(names) > 1 else names))


def web_text(value):
    address = urlsplit(str(value or ""))
    return address.hostname or short(safe(str(value or "")), 80) or "a web"


def tool_text(server, tool):
    if tool in OPUS_TOOLS:
        return OPUS_TOOLS[tool], ""
    return "tool", short(f"{tool} ({server})" if server else tool, 80)


def service_step(tool, action):
    """An action of a connected service, which the agent asks for as `service.action`."""
    service, _, name = str(action or "").partition(".")
    if tool != "opus_tool_call" or not name or service in ("history", "memory"):
        return None
    if service == "pc":
        return "tool", "o PC: " + PC_ACTIONS.get(name, "ação")
    shown = SERVICES[service][0] if service in SERVICES else service
    return "tool", short(f"{shown}: {safe(re.sub('[_./:-]+', ' ', name))}", 80)


def claude_step(name, data, cwd):
    """Return (kind, detail) for a Claude tool call, or None when it is only bookkeeping."""
    if not isinstance(name, str) or name in HIDDEN:
        return None
    path = data.get("file_path") or data.get("notebook_path") or data.get("path")
    if name in ("Read", "NotebookRead"):
        return "read", short(local_path(path, cwd))
    if name in ("Edit", "MultiEdit", "NotebookEdit"):
        return "edit", short(local_path(path, cwd))
    if name == "Write":
        return "write", short(local_path(path, cwd))
    if name == "Glob" and str(data.get("pattern") or "") in ("*", "**", "**/*", "*.*"):
        return "list", short(local_path(path, cwd) if path else "a pasta do projeto")
    if name in ("Grep", "Glob"):
        return "search", search_text(data.get("pattern"), path, cwd)
    if name == "LS":
        return "list", short(local_path(path, cwd) or "arquivos")
    if name in ("Bash", "PowerShell"):
        return shell_step(data.get("command"), cwd)
    if name == "WebSearch":
        return "web", short(f"a web sobre “{safe(short(data.get('query'), 70))}”")
    if name == "WebFetch":
        return "web", web_text(data.get("url"))
    if name in ("Task", "Agent"):
        return "agent", short(safe(str(data.get("description") or "")), 80)
    if name == "AskUserQuestion":
        return "ask", ""
    if name == "Skill":
        return "tool", short(f"a skill {data.get('skill') or data.get('command') or ''}", 80)
    if name.startswith("mcp__"):
        server, _, tool = name[5:].partition("__")
        if server == "opus" and (step := service_step(tool, data.get("name"))):
            return step
        return tool_text("" if server == "opus" else server, tool or server)
    return "tool", short(name, 80)


def codex_step(item, cwd):
    kind = item.get("type")
    if kind == "command_execution":
        actions = [action for action in item.get("actions") or [] if isinstance(action, dict)]
        kinds = {action.get("type") for action in actions}
        if kinds == {"read"}:
            return "read", joined(local_path(action.get("path") or action.get("name"), cwd) for action in actions)
        if kinds == {"listFiles"}:
            return "list", joined(local_path(action.get("path"), cwd) for action in actions) or "arquivos"
        if kinds == {"search"}:
            return "search", search_text(actions[0].get("query"), actions[0].get("path"), cwd)
        return shell_step(actions[0].get("command") if len(actions) == 1 and actions[0].get("command")
                          else item.get("command"), cwd)
    if kind == "file_change":
        changes = [change for change in item.get("changes") or [] if isinstance(change, dict)]
        kinds = {change.get("kind") for change in changes}
        return ({"add": "write", "delete": "delete"}.get(next(iter(kinds)), "edit") if len(kinds) == 1 else "edit",
                joined(local_path(change.get("path"), cwd) for change in changes) or "arquivos")
    if kind == "mcp_tool_call":
        if item.get("tool") == "opus_plan":
            return None
        if step := service_step(item.get("tool"), item.get("action")):
            return step
        return tool_text(item.get("server") or "", item.get("tool") or "uma ferramenta")
    if kind == "model_change":
        return "model", short(f"{item.get('model')}, porque {item.get('refused')} não funciona nesta conta")
    if kind == "web_search":
        if item.get("url"):
            return "web", web_text(item["url"])
        return "web", short(f"a web sobre “{safe(short(item['query'], 70))}”") if item.get("query") else "a web"
    return None


def plan_of(rows):
    """The list of tasks that an agent keeps of its own work."""
    found = []
    for row in rows if isinstance(rows, list) else []:
        text = short(safe(str(row.get("text") or row.get("content") or row.get("step") or "")), 140) if isinstance(row, dict) else ""
        if text:
            found.append({"text": text, "state": PLAN_STATES.get(row.get("state") or row.get("status"), "pending")})
    return found[:20]


def counted(number, one, many):
    return one if number == 1 else many.format(number)


def group_text(rows):
    """“Editou 3 arquivos, executou 2 comandos”: what a stretch of work was, in one line."""
    if len(rows) == 1 and rows[0]["kind"] == "run" and rows[0].get("title"):
        return rows[0]["title"]
    places = {}
    for row in rows:
        kind = "change" if row["kind"] in ("edit", "write", "delete") else "read" if row["kind"] in ("read", "list") else row["kind"]
        places.setdefault(kind, []).append(row)
    parts = []
    for kind, same in places.items():
        names = list(dict.fromkeys(name for row in same for name in row.get("files") or [row["detail"]]))
        last = names[0].rsplit("/", 1)[-1] if names else ""
        if kind == "change":
            made = {row["kind"] for row in same}
            verb = {"edit": "editou", "write": "criou", "delete": "excluiu"}[made.pop()] if len(made) == 1 else "alterou"
            parts.append(f"{verb} " + counted(len(names), last, "{} arquivos"))
        elif kind == "read":
            parts.append("leu " + counted(len(names), last if same[0]["kind"] == "read" else "uma pasta", "{} arquivos"))
        elif kind == "run":
            parts.append("executou " + counted(len(same), "1 comando", "{} comandos"))
        elif kind == "search":
            parts.append("fez " + counted(len(same), "uma busca", "{} buscas"))
        elif kind == "web":
            parts.append("consultou " + counted(len(names), names[0], "a web {} vezes"))
        elif kind == "tool":
            parts.append("usou " + counted(len(names), names[0], "{} ferramentas"))
        elif kind == "agent":
            parts.append("consultou " + counted(len(same), "um subagente", "{} subagentes"))
        else:
            parts.append(" ".join(filter(None, (VERBS[kind][1][0].lower() + VERBS[kind][1][1:], names[0] if kind == "model" else ""))))
    text = ", ".join(parts)
    return text[0].upper() + text[1:]


def changed_lines(patch):
    """How many lines an edit added and removed, from the patch that Claude reports."""
    lines = [line for part in patch if isinstance(part, dict) for line in part.get("lines") or [] if isinstance(line, str)]
    return sum(line.startswith("+") for line in lines), sum(line.startswith("-") for line in lines)


class TurnLog:
    """Read each event once: a chat is polled every second and a log can reach many megabytes."""

    def __init__(self, path, cwd):
        self.path, self.cwd = path, cwd
        self.restart()

    def restart(self):
        self.offset, self.steps, self.more = 0, {}, {}
        self.flow, self.plan, self.used = [], [], 0  # texts, steps and summaries in the order they happened

    def wrote(self, text):
        if isinstance(text, str) and text.strip():
            self.flow.append(("text", text[:WRITTEN]))

    def add(self, identity, step, state, **more):
        if identity not in self.steps:
            self.flow.append(("step", identity))
        self.steps[identity] = [*step, state]
        if more := {key: value for key, value in more.items() if value}:
            self.more[identity] = {**self.more.get(identity, {}), **more}

    def refresh(self):
        try:
            with self.path.open("rb") as handle:
                size = os.fstat(handle.fileno()).st_size
                if size < self.offset:
                    self.restart()
                if size - self.offset > READ_LIMIT:
                    self.offset = size - READ_LIMIT
                if size == self.offset:
                    return
                handle.seek(self.offset)
                data = handle.read(size - self.offset)
        except OSError:
            return
        complete = data.rfind(b"\n") + 1  # The last line may still be being written.
        self.offset += complete
        for line in data[:complete].splitlines():
            if any(token in line for token in RELEVANT):
                try:
                    event = json.loads(line)
                except ValueError:
                    continue
                if isinstance(event, dict):
                    self.apply(event)

    def apply(self, event):
        kind = event.get("type")
        if kind in ("item.started", "item.completed") and isinstance(event.get("item"), dict):
            item = event["item"]
            if item.get("type") == "agent_message" and kind == "item.completed":
                self.wrote(item.get("text"))
            step = codex_step(item, self.cwd)
            if step and isinstance(item.get("id"), str):
                failed = item.get("status") in ("failed", "declined") or item.get("exitCode") not in (None, 0)
                # A search without matches also ends with code 1; that is an answer, not a failure.
                if step[0] == "search" and item.get("exitCode") == 1:
                    failed = False
                state = "running" if kind == "item.started" else "denied" if item.get("status") == "declined" else "failed" if failed else "done"
                changes = [change for change in item.get("changes") or [] if isinstance(change, dict)]
                self.add(item["id"], step, state, files=[local_path(change.get("path"), self.cwd) for change in changes],
                         added=sum(change.get("added") or 0 for change in changes), removed=sum(change.get("removed") or 0 for change in changes))
        elif kind == "user.steer" and isinstance(event.get("text"), str):
            self.flow.append(("steer", {"steer": event["text"], "id": str(event.get("id") or "")}))
        elif kind == "plan.updated":
            self.plan = plan_of(event.get("steps"))
        elif kind == "context.usage" and type(event.get("usedTokens")) is int:
            self.used = event["usedTokens"]
        elif kind == "context.compaction" and event.get("state") == "completed":
            self.flow.append(("compacted", event.get("before") or self.used))
        elif kind == "system" and event.get("subtype") == "compact_boundary":
            about = event.get("compact_metadata") or event.get("compactMetadata") or {}
            self.flow.append(("compacted", about.get("pre_tokens") or about.get("preTokens") or 0))
        elif kind == "system" and event.get("subtype") == "permission_denied":
            if event.get("tool_use_id") in self.steps:
                self.steps[event["tool_use_id"]][2] = "denied"
        elif kind in ("assistant", "user") and not event.get("parent_tool_use_id") and isinstance(event.get("message"), dict):
            blocks = event["message"].get("content")
            for block in blocks if isinstance(blocks, list) else []:
                if not isinstance(block, dict):
                    continue
                if block.get("type") == "text" and kind == "assistant":
                    self.wrote(block.get("text"))
                if block.get("type") == "tool_use" and isinstance(block.get("id"), str):
                    data = block.get("input") if isinstance(block.get("input"), dict) else {}
                    if block.get("name") in ("TodoWrite", "mcp__opus__opus_plan"):
                        self.plan = plan_of(data.get("todos") or data.get("steps"))
                    step = claude_step(block.get("name"), data, self.cwd)
                    if step:
                        title = short(safe(str(data.get("description") or "")), 90) if step[0] == "run" else ""
                        self.add(block["id"], step, "running", title=title)
                elif block.get("type") == "tool_result" and block.get("tool_use_id") in self.steps:
                    step = self.steps[block["tool_use_id"]]
                    if step[2] == "running":
                        step[2] = "failed" if block.get("is_error") else "done"
                        outcome = event.get("tool_use_result")
                        if step[0] in ("edit", "write") and isinstance(outcome, dict) and isinstance(outcome.get("structuredPatch"), list):
                            added, removed = changed_lines(outcome["structuredPatch"])
                            if not outcome["structuredPatch"] and outcome.get("type") == "create":
                                added = len(str(outcome.get("content") or "").splitlines())
                            self.add(block["tool_use_id"], step[:2], step[2], added=added, removed=removed)


logs = {}
lock = threading.Lock()


def turn_steps(folder, state):
    """Return the latest steps of a turn and how many it had in total."""
    steps, count, _, _ = turn_story(folder, state)
    return steps, count


def answer_after(flow, answer):
    """The flow keeps what was said between the steps, so the answer keeps only what came after them."""
    rest, texts = answer or "", [item["text"] for item in flow if "text" in item]
    for text in texts:
        after = rest.lstrip()[len(text.strip()):] if rest.lstrip().startswith(text.strip()) else None
        if after is not None and (not after or after[0].isspace() and "\n" in after[:3] or len(text) >= WRITTEN):
            rest = after  # an answer may only begin with the same words
    if texts and len(answer or "") >= WRITTEN - 10:  # a long answer in progress arrives without its beginning
        _, said, after = rest.rpartition(texts[-1].strip()[-200:])
        rest = after if said else rest
    return rest.strip()


def turn_story(folder, state):
    """Return the latest steps, how many there were, the turn in the order it happened and the list of tasks."""
    path = Path(folder) / "run/workers/remote/stdout.log"
    with lock:
        log = logs.pop(path, None)
        if log is None:
            try:
                cwd = json.loads((Path(folder) / "plan.json").read_text(encoding="utf-8"))["workers"][0].get("cwd")
            except (OSError, ValueError, KeyError, IndexError, TypeError, AttributeError):
                cwd = None
            log = TurnLog(path, cwd)
        logs[path] = log
        while len(logs) > CACHED_TURNS:
            logs.pop(next(iter(logs)))
        log.refresh()
        rows = [(identity, *step) for identity, step in log.steps.items()]
        more, happened, plan = dict(log.more), list(log.flow), log.plan
    busy = state in ("starting", "running", "stopping", "needs_input")
    steps = []
    for identity, kind, detail, progress in rows[-SHOWN:]:
        if progress == "running" and not busy:  # The turn ended before the provider reported this one.
            progress = "done" if state == "succeeded" else "stopped"
        running, done, failed, denied = VERBS[kind]
        text = {"running": running, "done": done, "failed": failed, "denied": denied,
                "stopped": "Interrompido: " + running[0].lower() + running[1:]}[progress]
        steps.append({"id": identity, "kind": kind, "text": text, "detail": detail, "state": progress, **more.get(identity, {})})
    known = {identity: {"kind": kind, "detail": detail, "state": progress, **more.get(identity, {})} for identity, kind, detail, progress in rows}
    shown = {step["id"] for step in steps}
    flow, group = [], []

    def close():
        rows = [known[identity] for identity in group]
        if busy and rows and rows[-1]["state"] == "running":  # still being done: the line of the moment tells it
            rows.pop()
        if rows:
            flow.append({"group": group_text(rows), "added": sum(row.get("added") or 0 for row in rows), "removed": sum(row.get("removed") or 0 for row in rows),
                         "problems": sum(row["state"] in ("failed", "denied") for row in rows), "steps": [identity for identity in group[:len(rows)] if identity in shown]})
        group.clear()
    for kind, value in happened:
        if kind == "step":
            group.append(value)
            continue
        close()
        flow.append(value if kind == "steer" else {kind: value})
    open_group = bool(group)
    close()
    if busy and open_group and flow and "group" in flow[-1]:  # the list of what is being done still shows these steps
        flow[-1]["live"] = True
    while flow and "text" in flow[-1]:
        flow.pop()  # what comes after the last step is the answer itself
    return steps, len(rows), flow, plan


def active_step(steps):
    return next((step for step in reversed(steps) if step["state"] == "running"), None)


def current_step(steps):
    step = active_step(steps)
    return " ".join(filter(None, (step["text"], step["detail"]))) if step else ""
