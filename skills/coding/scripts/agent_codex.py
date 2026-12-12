"""One Opus turn over the local Codex App Server JSON-RPC stdio transport."""
from pathlib import Path
import argparse
import json
import subprocess
import sys
import time
import queue
import threading


ITEMS = {"agentMessage": "agent_message", "commandExecution": "command_execution",
         "fileChange": "file_change", "mcpToolCall": "mcp_tool_call", "webSearch": "web_search"}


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

    def server_request(self, frame):
        parameters, method = frame.get('params') or {}, frame['method']
        if self.tools and parameters.get('threadId') == self.thread_id:
            try:
                if method == 'item/tool/requestUserInput':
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
                    raise ValueError('Esta solicitação não é uma pergunta ou ferramenta local do Opus.')
                self.write({'id': frame['id'], 'result': result})
                return
            except Exception as error:
                self.write({'id': frame['id'], 'error': {'code': -32602, 'message': str(error)}})
                return
        # Questions never expand filesystem or network authorization.
        self.write({'id': frame['id'], 'error': {'code': -32601, 'message': 'Not available in this Opus turn'}})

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
        if method == "item/agentMessage/delta":
            delta, item_id = params.get("delta"), params.get("itemId")
            if isinstance(delta, str) and isinstance(item_id, str):
                self.emit("agent.delta", id=item_id, text=delta)
        elif method in ("item/started", "item/completed"):
            item = params.get("item") or {}
            kind = ITEMS.get(item.get("type"))
            if kind:
                exposed = {"id": item.get("id"), "type": kind}
                if kind == "agent_message" and isinstance(item.get("text"), str):
                    exposed["text"] = item["text"]
                    if method == "item/completed":
                        self.messages[item["id"]] = item["text"]
                self.emit(method.replace("/", "."), item=exposed)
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

    def run(self, args, prompt):
        runtime = getattr(args, 'runtime', None)
        if runtime:
            from agent_tools import AgentTools
            self.tools = AgentTools(runtime)
        initialize = {"clientInfo": {"name": "opus_agent", "title": "Opus Agent", "version": "1"}}
        if self.tools:
            initialize['capabilities'] = {'experimentalApi': True}
        self.request("initialize", initialize)
        self.write({"method": "initialized"})
        sandbox = "read-only" if args.mode == "read-only" else "workspace-write"
        thread_args = {"cwd": args.cwd, "approvalPolicy": "never", "sandbox": sandbox}
        if args.resume:
            thread_args["threadId"] = args.resume
            thread_args["excludeTurns"] = True
            try:
                thread = self.request("thread/resume", thread_args)
            except RuntimeError as error:
                raise RuntimeError(f"Codex recusou retomar a sessão {args.resume}: {error}") from error
        else:
            thread = self.request("thread/start", thread_args)
        self.thread_id = thread["thread"]["id"]
        if args.resume and args.resume != self.thread_id:
            raise RuntimeError(f"Codex não retornou a sessão solicitada {args.resume}.")
        self.emit("thread.started", thread_id=self.thread_id)
        mode = ({"type": "readOnly", "networkAccess": False} if args.mode == "read-only" else
                {"type": "workspaceWrite", "writableRoots": [args.cwd], "networkAccess": False,
                 "excludeTmpdirEnvVar": True, "excludeSlashTmp": True})
        turn_args = {"threadId": self.thread_id, "cwd": args.cwd, "approvalPolicy": "never",
                     "sandboxPolicy": mode, "input": [{"type": "text", "text": prompt, "text_elements": []}]}
        if self.tools:
            turn_args['input'] += [{'type': 'localImage', 'path': a['path']} for a in self.tools.runtime.get('attachments', []) if a.get('image')]
        if args.model:
            turn_args["model"] = args.model
        if args.effort:
            turn_args["effort"] = args.effort
        self.turn_id = self.request("turn/start", turn_args)["turn"]["id"]
        queued, self.pending = self.pending, []
        turn = None
        for frame in queued:
            if finished := self.turn_event(frame):
                turn = finished
        while turn is None:
            turn = self.turn_event(self.read())
        if turn.get("status") != "completed":
            problem = turn.get("error") or {}
            raise RuntimeError(str(problem.get("message") or "Execução interrompida pelo Codex."))
        args.output.write_text("\n\n".join(self.messages.values()), encoding="utf-8")
        if self.context_usage and self.context_usage['usedTokens'] >= self.context_usage['windowTokens'] * .8:
            self.compact()
        self.emit("turn.completed", usage=self.usage, thread_id=self.thread_id)

    def compact(self):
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
                    self.emit('context.compaction', state='completed')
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
    parser.add_argument('--runtime', type=Path)
    parser.add_argument("command", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    command = args.command[1:] if args.command[:1] == ["--"] else args.command
    prompt = sys.stdin.buffer.read().decode("utf-8")
    process = None
    try:
        process = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                   encoding="utf-8", errors="replace")
        AppServer(process).run(args, prompt)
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

