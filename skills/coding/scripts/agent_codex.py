"""One Alvis turn over the local Codex App Server JSON-RPC stdio transport."""
from pathlib import Path
import argparse
import json
import re
import subprocess
import sys
import time
import queue
import threading
import uuid

from agent_steer import EVENT, NOTE, Inbox


ITEMS = {"agentMessage": "agent_message", "commandExecution": "command_execution",
         "fileChange": "file_change", "mcpToolCall": "mcp_tool_call", "webSearch": "web_search",
         "dynamicToolCall": "mcp_tool_call"}

REFUSED_MODEL = re.compile(r"\bmodel\b.*(?:not supported|does not exist|not available|newer version)", re.IGNORECASE | re.DOTALL)


def line_counts(change):
    """Only how many lines changed: a new or deleted file comes whole, any other change as a patch."""
    lines = str(change.get("diff") or "").splitlines()
    kind = change["kind"].get("type") if isinstance(change.get("kind"), dict) else change.get("kind")
    if kind in ("add", "delete"):
        return {"added" if kind == "add" else "removed": len(lines)} if lines else {}
    return {key: count for key, sign in (("added", "+"), ("removed", "-"))
            if (count := sum(line.startswith(sign) and not line.startswith(sign * 3) for line in lines))}


def step_fields(item):
    """Keep what names a step in the chat; output, diffs and arguments stay in the provider."""
    kind = item.get("type")
    if kind == "commandExecution":
        return {"command": str(item.get("command") or "")[:2000], "status": item.get("status"), "exitCode": item.get("exitCode"),
                "actions": [{key: str(action[key])[:600] for key in ("type", "command", "name", "path", "query") if action.get(key)}
                            for action in (item.get("commandActions") or [])[:12] if isinstance(action, dict)]}
    if kind == "fileChange":
        return {"status": item.get("status"), "changes": [
            {"path": change.get("path"), "kind": change["kind"].get("type") if isinstance(change.get("kind"), dict) else change.get("kind"), **line_counts(change)}
            for change in (item.get("changes") or [])[:40] if isinstance(change, dict)]}
    if kind in ("mcpToolCall", "dynamicToolCall"):
        failed = item.get("success") is False
        return {"server": item.get("server"), "tool": item.get("tool"), "status": "failed" if failed else item.get("status"),
                **({"action": str(item["arguments"].get("name") or "")[:200]} if item.get("tool") == "opus_tool_call" and isinstance(item.get("arguments"), dict) else {})}
    if kind == "webSearch":
        action = item.get("action") if isinstance(item.get("action"), dict) else {}
        return {"query": str(item.get("query") or action.get("query") or "")[:400], "url": action.get("url")}
    return {}


class AppServer:
    def __init__(self, process):
        self.process = process
        self.identity = 0
        self.messages = {}
        self.pending = []
        self.turn_id = None
        self.thread_id = None
        self.usage = {}
        self.context_usage = None
        self.tools = None
        self.review = ""
        self.files = {}
        self.steer = None
        self.waiting = {}  # messages sent during the turn that the agent has not read yet
        self.frames = queue.Queue()
        def consume():
            try:
                for line in process.stdout:
                    self.frames.put(line)
            finally:
                self.frames.put(None)
        threading.Thread(target=consume, daemon=True).start()

    def write(self, frame):
        self.process.stdin.write(json.dumps(frame, ensure_ascii=True) + "\n")
        self.process.stdin.flush()

    @staticmethod
    def emit(event, **fields):
        print(json.dumps({"type": event, **fields}, ensure_ascii=True), flush=True)

    def read(self, timeout=None):
        while True:
            try:
                line = self.frames.get(timeout=timeout)
            except queue.Empty:
                raise RuntimeError('O Codex demorou para confirmar a compactação.')
            if line is None:
                break
            try:
                frame = json.loads(line)
            except ValueError:
                continue
            if not isinstance(frame, dict):
                continue
            if "method" in frame and "id" in frame:
                self.server_request(frame)
                continue
            return frame
        raise RuntimeError("Codex encerrou a conexão antes de concluir.")

    def review_request(self, method, params):
        from agent_interactions import ask
        if self.review not in ("ask","auto") or not self.turn_id or params.get("turnId") != self.turn_id:
            raise ValueError("Pedido fora da execução autorizada.")
        permissions = params.get("permissions") if method == "item/permissions/requestApproval" else None
        details = []
        if method == "item/commandExecution/requestApproval":
            title = "Permitir que o Codex execute este comando?"
            if params.get("command"):
                details.append(params["command"])
            if params.get("networkApprovalContext"):
                title = "Permitir este acesso à rede?"
                details.append(json.dumps(params["networkApprovalContext"], ensure_ascii=False))
        elif method == "item/fileChange/requestApproval":
            title = "Permitir esta alteração de arquivos?"
            if params.get("grantRoot"):
                details.append("Pasta solicitada: " + params["grantRoot"])
            details.extend(self.files.get(params.get("itemId"), []))
        elif isinstance(permissions, dict) and permissions:
            title = "Permitir estes acessos até o fim do pedido?"
            details.append(json.dumps(permissions, ensure_ascii=False, indent=2))
        else:
            raise ValueError("Tipo de aprovação desconhecido.")
        if not details:
            raise ValueError("O provedor não informou o escopo da autorização.")
        question = title + "\n\n" + "\n".join(filter(None, [*details, params.get("cwd"), params.get("reason")]))
        allow = "Permitir neste pedido" if permissions else "Permitir uma vez"
        response = ask(self.tools.runtime,[{"id":"choice","question":question,
                                          "options":[allow,"Recusar"]}],kind="approval")
        accepted = not response.get("cancelled") and response.get("answers",{}).get("choice")==allow
        if permissions:
            return {"permissions":permissions if accepted else {}, "scope":"turn"}
        return {"decision":"accept" if accepted else "decline"}

    def server_request(self, frame):
        parameters, method = frame.get('params') or {}, frame['method']
        if self.tools and parameters.get('threadId') == self.thread_id:
            try:
                if method in ("item/commandExecution/requestApproval","item/fileChange/requestApproval","item/permissions/requestApproval"):
                    result = self.review_request(method, parameters)
                elif method == 'item/tool/requestUserInput':
                    from agent_interactions import ask
                    response = ask(self.tools.runtime, parameters.get('questions'))
                    result = {'answers': {key: {'answers': [value]} for key, value in response['answers'].items()}}
                elif method == 'item/tool/call':
                    try:
                        value = self.tools.call(parameters.get('tool'), parameters.get('arguments', {}))
                        result = {'success': True, 'contentItems': [{'type': 'inputText', 'text': json.dumps(value, ensure_ascii=False)}]}
                    except Exception as error:
                        result = {'success': False, 'contentItems': [{'type': 'inputText', 'text': str(error)}]}
                else:
                    raise ValueError('Esta solicitação não é uma pergunta ou ferramenta local do Alvis.')
                self.write({'id': frame['id'], 'result': result})
                return
            except Exception as error:
                self.write({'id': frame['id'], 'error': {'code': -32602, 'message': str(error)}})
                return
        # Questions never expand filesystem or network authorization.
        self.write({'id': frame['id'], 'error': {'code': -32601, 'message': 'Not available in this Alvis turn'}})

    def request(self, method, parameters, timeout=None):
        self.identity += 1
        self.write({"id": self.identity, "method": method, "params": parameters})
        deadline = time.monotonic() + timeout if timeout is not None else None
        while True:
            if deadline is not None and time.monotonic() >= deadline:
                raise RuntimeError('O Codex demorou para confirmar a compactação.')
            frame = self.read(timeout=max(.1, deadline - time.monotonic()) if deadline is not None else None)
            if frame.get("id") == self.identity:
                if problem := frame.get("error"):
                    raise RuntimeError(str(problem.get("message") or method))
                return frame.get("result") or {}
            if frame.get("method"):
                self.pending.append(frame)
                if len(self.pending) > 512:
                    self.pending.pop(0)

    def turn_event(self, frame):
        method, params = frame.get("method"), frame.get("params") or {}
        if params.get("threadId") != self.thread_id:
            return None
        if params.get("turnId") not in (None, self.turn_id):
            return None
        if method == "item/completed" and (params.get("item") or {}).get("type") == "userMessage":
            self.read_by_agent(params["item"])
        elif method == "item/agentMessage/delta":
            delta, item_id = params.get("delta"), params.get("itemId")
            if isinstance(delta, str) and isinstance(item_id, str):
                self.emit("agent.delta", id=item_id, text=delta)
        elif method in ("item/started", "item/completed"):
            item = params.get("item") or {}
            if item.get("type") == "fileChange" and method == "item/started":
                self.files[item.get("id")] = [change["path"] for change in item.get("changes",[]) if change.get("path")]
            kind = ITEMS.get(item.get("type"))
            if kind:
                exposed = {"id": item.get("id"), "type": kind, **step_fields(item)}
                if kind == "agent_message" and isinstance(item.get("text"), str):
                    exposed["text"] = item["text"]
                    if method == "item/completed":
                        self.messages[item["id"]] = item["text"]
                self.emit(method.replace("/", "."), item=exposed)
        elif method == "turn/plan/updated":
            self.emit("plan.updated", steps=[{"text": str(step.get("step") or "")[:300], "state": step.get("status")}
                                             for step in (params.get("plan") or [])[:30] if isinstance(step, dict)])
        elif method == "thread/tokenUsage/updated":
            reported = params.get('tokenUsage') or {}
            last = reported.get("last") or {}
            self.usage = {key: last.get(original, 0) for key, original in (
                ("input_tokens", "inputTokens"), ("output_tokens", "outputTokens"),
                ("cached_input_tokens", "cachedInputTokens"), ("reasoning_output_tokens", "reasoningOutputTokens"))}
            used, window = last.get('totalTokens'), reported.get('modelContextWindow')
            if type(used) is int and type(window) is int and used >= 0 and window > 0:
                self.context_usage = {'usedTokens': used, 'windowTokens': window, 'estimated': False}
                self.emit('context.usage', **self.context_usage)
        elif method == "turn/completed":
            turn = params.get("turn") or {}
            if turn.get("id") == self.turn_id:
                return turn
        return None

    def guide(self, message):
        identity = str(uuid.UUID(message["id"]))
        self.waiting[identity] = message
        self.identity += 1  # the answer is not needed: what counts is the agent reading it
        self.write({"id": self.identity, "method": "turn/steer", "params": {
            "threadId": self.thread_id, "expectedTurnId": self.turn_id, "clientUserMessageId": identity,
            "input": [{"type": "text", "text": NOTE + message["text"], "text_elements": []}]}})

    def read_by_agent(self, item):
        said = "".join(str(part.get("text") or "") for part in item.get("content") or [] if isinstance(part, dict))
        identity = item.get("clientId") if item.get("clientId") in self.waiting else next(
            (key for key, message in self.waiting.items() if said == NOTE + message["text"]), None)
        if identity:
            message = self.waiting.pop(identity)
            self.emit(EVENT, id=message["id"], text=message["text"])

    def run(self, args, prompt):
        self.steer = getattr(args, "steer", None)
        runtime = getattr(args, 'runtime', None)
        if runtime:
            from agent_tools import AgentTools
            self.tools = AgentTools(runtime)
        initialize = {"clientInfo": {"name": "opus_agent", "title": "Alvis", "version": "1"}}
        if self.tools:
            initialize['capabilities'] = {'experimentalApi': True}
        self.request("initialize", initialize)
        self.write({"method": "initialized"})
        sandbox = "read-only" if args.mode == "read-only" else "workspace-write"
        config = self.tools.runtime if self.tools else {}
        self.review = config.get("approval","") if config.get("remote") is False else config.get("hostedReview","")
        if self.review in ("auto","full") and args.mode != "write":
            raise RuntimeError("A aprovação não corresponde ao modo de execução.")
        review = {"approvalPolicy":"never"}
        if config.get("hostedReview")=="ask":
            sandbox="read-only"
        if self.review in ("ask","auto"):
            review = {"approvalPolicy":"on-request","approvalsReviewer":"auto_review" if self.review=="auto" else "user"}
        elif self.review == "full":
            sandbox = "danger-full-access"
        thread_args = {"cwd": args.cwd, **review, "sandbox": sandbox}
        if args.resume:
            thread_args["threadId"] = args.resume
            thread_args["excludeTurns"] = True
            try:
                thread = self.request("thread/resume", thread_args)
            except RuntimeError as error:
                raise RuntimeError(f"Codex recusou retomar a sessão {args.resume}: {error}") from error
        else:
            if getattr(args, "ephemeral", False):
                thread_args["ephemeral"] = True
            thread = self.request("thread/start", thread_args)
        self.thread_id = thread["thread"]["id"]
        if args.resume and args.resume != self.thread_id:
            raise RuntimeError(f"Codex não retornou a sessão solicitada {args.resume}.")
        self.emit("thread.started", thread_id=self.thread_id)
        prompt = prompt() if callable(prompt) else prompt  # the conversation may open before the request exists
        if not prompt.strip():
            return
        mode = ({"type": "readOnly", "networkAccess": False} if sandbox == "read-only" else
                {"type": "workspaceWrite", "writableRoots": [args.cwd], "networkAccess": False,
                 "excludeTmpdirEnvVar": True, "excludeSlashTmp": True})
        if self.review=="full":
            mode = {"type":"dangerFullAccess"}
        turn_args = {"threadId": self.thread_id, "cwd": args.cwd, **review,
                     "sandboxPolicy": mode, "input": [{"type": "text", "text": prompt, "text_elements": []}]}
        if self.tools:
            turn_args['input'] += [{'type': 'localImage', 'path': a['path']} for a in self.tools.runtime.get('attachments', []) if a.get('image')]
        if args.model:
            turn_args["model"] = args.model
        if args.effort:
            turn_args["effort"] = args.effort
        choices = self.tools.runtime if self.tools else {}
        if choices.get("speed") == "fast":
            turn_args["serviceTierForTurn"] = "priority"  # only this request: the conversation goes back to the usual speed
        problem = self.turn(turn_args)
        if problem and REFUSED_MODEL.search(problem):
            used = args.model or thread.get("model") or "configurado"
            # The model in the Codex settings may belong to another app or version. One chosen here is never replaced.
            other = None if args.model or self.messages else self.default_model(used)
            if not other:
                raise RuntimeError(f"O Codex não aceita o modelo {used} nesta conta. Escolha outro modelo nas configurações do agente.")
            self.emit("item.completed", item={"id": "model-change", "type": "model_change", "model": other, "refused": used})
            problem = self.turn({**turn_args, "model": other})
        if problem:
            raise RuntimeError(problem)
        args.output.write_text("\n\n".join(self.messages.values()), encoding="utf-8")
        if self.context_usage and self.context_usage['usedTokens'] >= min(self.context_usage['windowTokens'] * .8, choices.get("compact") or float("inf")):
            self.compact()
        self.emit("turn.completed", usage=self.usage, thread_id=self.thread_id)

    def turn(self, turn_args):
        """Run one turn. Return what went wrong, or None."""
        try:
            self.turn_id = self.request("turn/start", turn_args)["turn"]["id"]
        except RuntimeError as error:
            if REFUSED_MODEL.search(str(error)):
                return str(error)
            raise
        queued, self.pending = self.pending, []
        turn = None
        for frame in queued:
            if finished := self.turn_event(frame):
                turn = finished
        # The thread only passes the message on: everything is written by this one.
        box = Inbox(self.steer, lambda message: self.frames.put(json.dumps({"steer": message}))).open()
        try:
            while turn is None:
                frame = self.read()
                if "steer" in frame:
                    self.guide(frame["steer"])
                else:
                    turn = self.turn_event(frame)
        finally:
            box.close()
        if turn.get("status") == "completed":
            return None
        return str((turn.get("error") or {}).get("message") or "Execução interrompida pelo Codex.")

    def default_model(self, refused):
        try:
            models = self.request("model/list", {}, timeout=20).get("data") or []
        except RuntimeError:
            return None
        return next((model.get("model") for model in models if model.get("isDefault") and model.get("model") != refused), None)

    def compact(self):
        before = (self.context_usage or {}).get('usedTokens', 0)
        self.emit('context.compaction', state='running')
        try:
            self.request('thread/compact/start', {'threadId': self.thread_id}, timeout=30)
            queued, self.pending = self.pending, []
            deadline = time.monotonic() + 90
            while time.monotonic() < deadline:
                frame = queued.pop(0) if queued else self.read(timeout=max(.1, deadline - time.monotonic()))
                parameters = frame.get('params') or {}
                if parameters.get('threadId') != self.thread_id:
                    continue
                if frame.get('method') == 'thread/tokenUsage/updated':
                    parameters.pop('turnId', None)
                    self.turn_event(frame)
                item = parameters.get('item') or {}
                if (frame.get('method') == 'item/completed' and item.get('type') == 'contextCompaction') or frame.get('method') == 'thread/compacted':
                    self.emit('context.compaction', state='completed', before=before)
                    return
            raise RuntimeError('Compactação não confirmada.')
        except RuntimeError as error:
            self.emit('context.compaction', state='failed', message=str(error))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--mode", choices=("read-only", "write"), required=True)
    parser.add_argument("--model")
    parser.add_argument("--effort")
    parser.add_argument("--resume")
    parser.add_argument("--ephemeral", action="store_true")
    parser.add_argument('--runtime', type=Path)
    parser.add_argument("--steer")
    parser.add_argument("command", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    command = args.command[1:] if args.command[:1] == ["--"] else args.command
    process = None
    try:
        process = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                   encoding="utf-8", errors="replace")
        AppServer(process).run(args, lambda: sys.stdin.buffer.read().decode("utf-8"))
        return 0
    except (OSError, RuntimeError, ValueError, KeyError, TypeError) as error:
        print(str(error), file=sys.stderr)
        return 1
    finally:
        if process is not None and process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()


if __name__ == "__main__":
    raise SystemExit(main())

