"""Translate native worker progress and handoff data into Alvis conversation state."""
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


# How an answer reads in the chat: short and plain, the way Claude writes. The steps already show as one line each.
WRITING_PROMPT = (
    "Como escrever no chat do Alvis: comece pela resposta ou pelo resultado, em uma ou duas frases. "
    "Escreva como quem conversa, com frases curtas e palavras do dia a dia; use termo técnico só quando for preciso "
    "e explique-o na primeira vez. Antes de cada etapa de trabalho, diga em uma frase o que vai fazer. "
    "As leituras, comandos e edições já aparecem resumidos na tela: não os descreva de novo. "
    "No fim, diga o que mudou, o que foi verificado e o que ficou pendente, sem recontar o caminho. "
    "Prefira parágrafos curtos; títulos, listas e tabelas só quando ajudarem a ler algo longo. "
    "Cite arquivos e comandos pelo nome, em `código`. Sem preâmbulo, elogio, emojis ou resumo repetido. "
    "Responda no idioma da pessoa."
)


SUGGESTIONS_PROMPT = (
    "\nAo concluir um trabalho, inclua no mesmo JSON a chave suggestions com até 3 objetos "
    '{"title":"ação curta","prompt":"pedido pronto para a pessoa enviar"}. '
    "Sugira próximos passos diferentes e específicos do resultado, em até 2 frases cada, sem dados sensíveis. "
    "Não os execute. Omitir se não houver um próximo passo útil ou se o pedido exigir formato exato."
)

# What a new agent receives by itself. The conversation keeps the short form, which also makes sense in an app that shows it.
HELLO = "Apresente-se e pergunte por onde começar."
HELLO_PROMPT = (
    "Você acabou de ser criado e esta é a primeira mensagem da conversa. Cumprimente a pessoa em uma frase, "
    "diga em outra como pode ajudar conforme as suas instruções e pergunte por onde ela quer começar. "
    "Responda só com esse texto curto, sem título e sem citar este pedido. "
    "Não use ferramentas, não leia arquivos e não comece nenhum trabalho antes da resposta. "
    "Ao final, acrescente <opus-checkpoint> seguido de um objeto JSON com a chave suggestions, uma lista de exatamente 3 "
    'primeiros pedidos diferentes, simples e próprios do seu papel, no formato {"title":"ação em até 6 palavras",'
    '"prompt":"pedido pronto para a pessoa enviar"}, e feche com </opus-checkpoint>. '
    "Cada pedido precisa funcionar enviado sozinho, sem lacunas: se faltar um texto ou um dado, o pedido diz para você perguntar."
)


def suggestions(items):
    """A model can propose plain draft text only, never a tool call, permission or destination."""
    if not isinstance(items, list):
        return []
    found, seen = [], set()
    for item in items[:12]:
        if not isinstance(item, dict) or not all(isinstance(item.get(k), str) for k in ("title", "prompt")):
            continue
        title, prompt = (" ".join(item[k].split()) for k in ("title", "prompt"))
        if not 1 <= len(title) <= 72 or not 1 <= len(prompt) <= 480 or prompt.casefold() in seen:
            continue
        if any(ord(c) < 32 or 0xD800 <= ord(c) <= 0xDFFF for c in title + prompt):
            continue
        found.append({"title": title, "prompt": prompt})
        seen.add(prompt.casefold())
        if len(found) == 3:
            break
    return found


# Sessions started before the chat had its own rules still end replies with the worker handoff.
HANDOFF_TAIL = re.compile(
    r"(?:\A|\n)[\s>*_`#-]*STATUS[*_`]*[ \t]*:[*_` \t]*(?:DONE_WITH_CONCERNS|DONE|BLOCKED|NEEDS_CONTEXT)[*_`. \t\r]*"
    r"(?:\n[\s>*_`#-]*SUMMARY[*_`]*[ \t]*:[*_` \t]*([^\n]*))?\s*\Z", re.IGNORECASE)


def without_handoff(text):
    match = HANDOFF_TAIL.search(text or "")
    if not match:
        return text
    return text[:match.start()].rstrip() or (match.group(1) or "").strip(" *_`\r")


def split_result(text):
    text, report = split_checkpoint(without_handoff(text))
    return without_handoff(text), report


def split_checkpoint(text):
    visible, marker, tail = (text or "").rpartition(CHECKPOINT_MARKER)
    if not marker or not tail.strip().endswith("</opus-checkpoint>"):
        return text, {}
    try:
        data = json.loads(tail.strip()[:-len("</opus-checkpoint>")])
    except ValueError:
        return text, {}
    if not isinstance(data, dict):
        return text, {}
    report = {key: value.strip()[:3000] for key, value in data.items()
              if key in CHECKPOINT_FIELDS[1:] and isinstance(value, str) and value.strip()}
    if followups := suggestions(data.get("suggestions")):
        report["suggestions"] = followups
    return visible.rstrip(), report


def merge_lines(original, additions, limit=3000):
    lines = dict.fromkeys(line.strip() for line in (original + "\n" + additions).splitlines() if line.strip())
    return "\n".join(lines)[-limit:]


def worker_events(folder):
    raw = read_tail(folder / "run/workers/remote/stdout.log", 96000)
    return [event for event in json_values(raw or "", "jsonl") if isinstance(event, dict)]


def live_text(folder):
    """Return the assistant text written so far, never raw tool output or reasoning."""
    visible = []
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
        elif kind == "assistant":
            if block_open and visible:
                visible.pop()  # Claude's completed assistant event also carries the streamed text.
            block_open = False
            text = text_from_value(event)
            if text:
                visible.append(text)
        elif event.get("event") == "step_update":
            # Antigravity's stream-json: each answer step arrives in pieces, numbered by step_index.
            step = event.get("step_update")
            if isinstance(step, dict) and step.get("step_type") == "agent_response" and isinstance(step.get("text_delta"), str):
                key = f"agy:{step.get('conversation_id')}:{step.get('step_index')}"
                codex_partial[key] = (codex_partial.get(key, "") + step["text_delta"])[-12000:]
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
    return without_handoff(text.split(CHECKPOINT_MARKER, 1)[0])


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

