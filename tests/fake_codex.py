"""A Codex CLI that answers by itself and writes down what it was asked, for tests of the real launch chain."""
import json
import os
from pathlib import Path
import sys
import time

heard = Path(__file__).with_name(f"heard-{os.getpid()}.jsonl")
if "--help" in sys.argv:
    print("Usage: codex [OPTIONS]\n  app-server  Run the app server")
    sys.exit(0)


def write(**frame):
    print(json.dumps(frame), flush=True)


for line in sys.stdin:
    frame = json.loads(line)
    method, parameters = frame.get("method"), frame.get("params") or {}
    with heard.open("a", encoding="utf-8") as log:
        log.write(json.dumps({"pid": os.getpid(), "at": time.time(), "method": method, "ephemeral": parameters.get("ephemeral", False), "thread": parameters.get("threadId"),
                              "tier": parameters.get("serviceTierForTurn"), "text": (parameters.get("input") or [{}])[0].get("text"),
                              "web": next((a for a in sys.argv if a.startswith("web_search=")), None), "inherited": "OPUS_AGENT_READY" in os.environ}) + "\n")
    if "id" not in frame:
        continue
    thread = parameters.get("threadId") or "thread-1"
    if method in ("thread/start", "thread/resume"):
        write(id=frame["id"], result={"thread": {"id": thread}})
    elif method == "turn/start":
        write(id=frame["id"], result={"turn": {"id": "turn-1"}})
        write(method="item/completed", params={"threadId": thread, "turnId": "turn-1",
                                               "item": {"id": "a", "type": "agentMessage", "text": "Tudo certo."}})
        write(method="turn/completed", params={"threadId": thread, "turn": {"id": "turn-1", "status": "completed"}})
    else:
        write(id=frame["id"], result={})
