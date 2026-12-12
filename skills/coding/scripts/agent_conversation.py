"""Translate native worker progress and handoff data into Opus conversation state."""
import json
import re

from orchestrate import json_values, text_from_value
from workspace_playbook import read_tail

CHECKPOINT_FIELDS = ("objective", "decisions", "files", "checks", "pending")
CHECKPOINT_MARKER = "\n<opus-checkpoint>"
CHECKPOINT_PROMPT = (
    "\n\nSe houver decisões, arquivos alterados, verificações ou pendências úteis para retomar, "
    "acrescente ao final da resposta <opus-checkpoint> seguido de um objeto JSON de texto com "
    "as chaves decisions, files, checks e pending, e feche com </opus-checkpoint>. "
    "Informe apenas o que ocorreu e indique verificações que ficaram pendentes."
)


def split_result(text):
    visible, marker, tail = (text or "").rpartition(CHECKPOINT_MARKER)
    if not marker or not tail.strip().endswith("</opus-checkpoint>"):
        return text, {}
    try:
        data = json.loads(tail.strip()[:-len("</opus-checkpoint>")])
    except ValueError:
        return text, {}
    if not isinstance(data, dict):
        return text, {}
    return visible.rstrip(), {
        key: value.strip()[:3000] for key, value in data.items()
        if key in CHECKPOINT_FIELDS[1:] and isinstance(value, str) and value.strip()
    }


def merge_lines(original, additions, limit=3000):
    lines = dict.fromkeys(line.strip() for line in (original + "\n" + additions).splitlines() if line.strip())
    return "\n".join(lines)[-limit:]


def worker_events(folder):
    raw = read_tail(folder / "run/workers/remote/stdout.log", 96000)
    return [event for event in json_values(raw or "", "jsonl") if isinstance(event, dict)]


def live_progress(folder):
    """Expose assistant text and stage labels, never raw tool output or reasoning."""
    visible, activity = [], ""
    codex_partial = {}
    block_open = False
    for event in worker_events(folder):
        kind = event.get("type")
        if kind == "agent.delta" and isinstance(event.get("text"), str) and isinstance(event.get("id"), str):
            key = event["id"]
            codex_partial[key] = (codex_partial.get(key, "") + event["text"])[-12000:]
        elif kind in ("item.started", "item.completed"):
            item = event.get("item") or {}
            if not isinstance(item, dict):
                continue
            match = item.get("type")
            if match == "agent_message" and isinstance(item.get("text"), str):
                visible.append(item["text"])
                if isinstance(item.get("id"), str):
                    codex_partial.pop(item["id"], None)
            elif match in ("command_execution", "file_change", "mcp_tool_call", "web_search"):
                activity = {"command_execution": "Executando comando", "file_change": "Alterando arquivos",
                            "mcp_tool_call": "Usando ferramenta", "web_search": "Consultando documentação"}[match]
        elif kind == "assistant":
            if block_open and visible:
                visible.pop()  # Claude's completed assistant event also carries the streamed text.
            block_open = False
            text = text_from_value(event)
            if text:
                visible.append(text)
            if isinstance(event.get("message"), dict) and any(isinstance(block, dict) and block.get("type") == "tool_use"
                       for block in (event["message"].get("content") or [])):
                activity = "Usando ferramenta"
        elif kind == "stream_event":
            inner = event.get("event") or {}
            if not isinstance(inner, dict):
                continue
            delta = inner.get("delta") or {}
            if isinstance(delta, dict) and delta.get("type") == "text_delta" and isinstance(delta.get("text"), str):
                if not block_open:
                    visible.append("")
                    block_open = True
                visible[-1] += delta["text"]
    text = "\n\n".join([*visible, *codex_partial.values()])[-12000:]
    return text.split(CHECKPOINT_MARKER, 1)[0], activity


def context_progress(folder):
    result = {}
    assistant_usage, assistant_model = None, None
    for event in worker_events(folder):
        if event.get('type') == 'assistant' and isinstance(event.get('message'), dict):
            assistant_usage = event['message'].get('usage')
            assistant_model = event['message'].get('model')
        if event.get('type') == 'result' and isinstance(assistant_usage, dict):
            models = event.get('modelUsage') or {}
            model = models.get(assistant_model) or (next(iter(models.values())) if len(models) == 1 else {})
            window = model.get('contextWindow') if isinstance(model, dict) else None
            if type(window) is int and window > 0:
                numbers = [assistant_usage.get(key, 0) for key in ('input_tokens', 'cache_read_input_tokens', 'cache_creation_input_tokens', 'output_tokens')]
                if all(type(n) is int and n >= 0 for n in numbers):
                    result.update(usedTokens=sum(numbers), windowTokens=window, estimated=True, stale=False)
        if event.get('type') == 'context.usage':
            used, window = event.get('usedTokens'), event.get('windowTokens')
            if type(used) is int and type(window) is int and 0 <= used and window > 0:
                result.update(usedTokens=used, windowTokens=window, estimated=event.get('estimated') is True, stale=False)
        elif event.get('type') == 'context.compaction':
            result['compaction'] = event.get('state')
            if event.get('state') == 'running':
                result['stale'] = True
    return result


def resume_was_refused(folder, native):
    """Recognize a missing native session only before any assistant action."""
    events = worker_events(folder)
    if any(event.get("type") in ("assistant", "stream_event", "agent.delta", "item.started", "item.completed", "turn.completed")
           for event in events):
        return False
    raw = read_tail(folder / "run/workers/remote/stderr.log", 10000) or ""
    raw += "\n" + "\n".join(str(event.get("message", "")) for event in events
                               if event.get("type") in ("error", "result", "turn.failed"))
    pattern = (r"no conversation found|no rollout found|(?:session|thread)(?: with id)? [^\n]{0,120}"
               r"(?:not found|does not exist)|could not find (?:session|thread)")
    return bool(native and (native in raw or "no conversation found" in raw.lower())
                and re.search(pattern, raw, re.IGNORECASE))

