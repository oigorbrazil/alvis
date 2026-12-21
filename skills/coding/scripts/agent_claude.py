"""One Alvis turn over the Claude CLI, with its input open so that new messages reach it while it works."""
import argparse
import json
import subprocess
import sys
import threading
import uuid

from agent_steer import EVENT, NOTE, Inbox


class ClaudeTurn:
    def __init__(self, process, out):
        self.process, self.out = process, out
        self.lock = threading.Lock()
        self.waiting = {}  # sent and not read by the agent yet
        self.held, self.closed = None, False

    def say(self, text, identity):
        self.process.stdin.write(json.dumps({"type": "user", "message": {"role": "user", "content": text},
                                             "parent_tool_use_id": None, "uuid": identity}).encode("ascii") + b"\n")
        self.process.stdin.flush()

    def guide(self, message):
        identity = str(uuid.UUID(message["id"]))
        with self.lock:
            if self.closed:
                return
            self.waiting[identity] = message
            try:
                self.say(NOTE + message["text"], identity)
            except OSError:
                pass  # it ended; the service sees that nobody read the message

    def emit(self, event):
        self.out.write(json.dumps(event, ensure_ascii=True).encode("ascii") + b"\n")
        self.out.flush()

    def finish(self):
        self.closed = True
        try:
            self.process.stdin.close()
        except OSError:
            pass

    def line(self, raw):
        """Pass on what the CLI says, except what only concerns the open input."""
        if not (b'"command_lifecycle"' in raw or b'"isReplay"' in raw or b'"result"' in raw):
            self.out.write(raw)
            self.out.flush()
            return
        try:
            event = json.loads(raw)
        except ValueError:
            event = {}
        kind = event.get("type") if isinstance(event, dict) else None
        if kind == "command_lifecycle":
            return
        if kind == "user" and event.get("isReplay"):
            with self.lock:
                message = self.waiting.pop(event.get("uuid"), None)
            if message:
                self.emit({"type": EVENT, "id": message["id"], "text": message["text"]})
            return
        if kind != "result":
            self.out.write(raw)
            self.out.flush()
            return
        if self.held:
            event["usage"] = total(self.held.get("usage"), event.get("usage"))
        with self.lock:
            if self.waiting and not self.closed and not event.get("is_error"):
                self.held = event  # the answer ended before a message was read: it is answered next
                return
            self.finish()
        self.held = None
        self.emit(event)

    def run(self, prompt, inbox=None):
        box = Inbox(inbox, self.guide)
        try:
            try:
                self.say(prompt, str(uuid.uuid4()))
                box.open()
            except OSError:
                pass  # it refused to start, and says why itself
            for raw in self.process.stdout:
                self.line(raw)
                if self.closed:
                    box.close()
            if self.held:
                self.emit(self.held)
            return self.process.wait()
        finally:
            box.close()


def total(before, after):
    """The two answers were one request. Only the plain counts add up."""
    if not isinstance(before, dict) or not isinstance(after, dict):
        return after or before
    return {**after, **{key: after[key] + value for key, value in before.items()
                        if type(value) is int and type(after.get(key)) is int}}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--steer")
    parser.add_argument("command", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    command = args.command[1:] if args.command[:1] == ["--"] else args.command
    prompt = sys.stdin.buffer.read().decode("utf-8")
    process = None
    try:
        process = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        return ClaudeTurn(process, sys.stdout.buffer).run(prompt, args.steer)
    except OSError as error:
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
