"""A Claude CLI with open input, for tests. It reads a second message after a step, or after the answer when told to."""
import json
import sys
import threading
import queue

lines = queue.Queue()
threading.Thread(target=lambda: [*map(lines.put, sys.stdin), lines.put(None)], daemon=True).start()


def say(**event):
    print(json.dumps(event), flush=True)


def hear(timeout=20):
    line = lines.get(timeout=timeout)
    if line is None:
        return None
    event = json.loads(line)
    say(type="command_lifecycle", state="started")
    say(**event, isReplay=True)
    return event["message"]["content"]


def answer(text, tokens):
    say(type="assistant", message={"content": [{"type": "text", "text": text}]})
    say(type="result", subtype="success", is_error=False, result=text, total_cost_usd=.01 * tokens, usage={"input_tokens": tokens, "output_tokens": 1})
    say(type="command_lifecycle", state="completed")


first = hear()
if "alone" in first:
    answer("Só isto.", 2)
elif "late" in first:
    more = lines.get(timeout=20)  # it arrived, but the answer was already being written
    answer("Primeira.", 2)
    lines.put(more)
    answer("Segunda: " + hear()[-5:], 3)
else:
    say(type="assistant", message={"content": [{"type": "tool_use", "id": "1", "name": "Read", "input": {"file_path": "a.txt"}}]})
    more = hear()
    answer("Com " + more[-5:], 4)
while lines.get(timeout=20) is not None:  # it only ends when the input closes
    pass
