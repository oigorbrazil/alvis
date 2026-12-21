"""An Antigravity CLI (agy) for tests: its help, version, models, quota and one answer, as agy 1.6 prints them.

FAKE_AGY_LOGGED_OUT=1 answers as a computer where nobody signed in."""
import datetime as dt
import json
import os
import sys

HELP = """Usage of agy.exe:
  --add-dir                       Add a directory to the workspace (repeatable) (default [])
  --conversation                  Resume a previous conversation by ID
  --disable-slash-commands        Disable slash command and skill expansion in print mode
  --effort                        Reasoning effort for the current CLI session (none|low|medium|high|xhigh|max)
  --mode                          Set the agent execution mode for this session (accept-edits, auto, plan)
  --model                         Model for the current CLI session
  --output-format                 Output format for print mode (text, json, stream-json) (default text)
  -p                              Short alias for --print
  --print                         Run a single prompt non-interactively and print the response
  --print-timeout                 Optional time limit for print mode; 0 waits until the turn completes (default 0s)
"""
CONVERSATION = "7d0c2c55-0000-4000-8000-00000000a6e1"
USAGE = {"input_tokens": 1200, "output_tokens": 40, "thinking_tokens": 30, "cache_read_tokens": 1000, "total_tokens": 1240}


def say(value):
    print(json.dumps(value), flush=True)


def quota():
    reset = (dt.datetime.now(dt.timezone.utc) + dt.timedelta(days=6)).strftime("%Y-%m-%dT%H:%M:%SZ")
    return {"conversation_id": "", "status": "SUCCESS", "response": f"Gemini Models\tWeekly Limit Remaining\t97%\t{reset}\n",
            "usage": {"input_tokens": 0, "output_tokens": 0, "thinking_tokens": 0, "cache_read_tokens": 0, "total_tokens": 0},
            "command": {"name": "usage", "data": {
                "description": "Within each group, models share a weekly limit.",
                "groups": [{"name": "Gemini Models", "description": "Models within this group: Gemini Helium, Gemini Hydrogen",
                            "buckets": [{"id": "gemini-weekly", "name": "Weekly Limit Remaining", "window": "weekly",
                                         "remaining_fraction": 0.97, "reset_time": reset}]}]}}}


def main(args):
    if "--help" in args:
        print(HELP)
        return 0
    if "--version" in args:
        print("1.6.1")
        return 0
    if args[:1] == ["models"]:
        print("Fetching available models...\ngemini-helium-high\tGemini Helium (High)\ngemini-4-hydrogen-medium\tGemini Hydrogen (Medium)")
        return 0
    asks_usage = args[:1] == ["usage"] or "/usage" in args
    if os.environ.get("FAKE_AGY_LOGGED_OUT") == "1":
        print("Error: You are not logged into Antigravity. Run agy login.", file=sys.stderr)
        return 1
    if asks_usage:
        say(quota())
        return 0
    shape = args[args.index("--output-format") + 1] if "--output-format" in args else "text"
    if not any(arg.startswith("--print=") for arg in args):
        print("Error: no prompt", file=sys.stderr)
        return 2
    answer = "Oi! Tudo pronto."
    if shape != "stream-json":
        say({"conversation_id": CONVERSATION, "status": "SUCCESS", "response": answer + "\n", "num_turns": 1, "usage": USAGE})
        return 0
    say({"event": "init", "conversation_id": CONVERSATION, "init": {"model": "gemini-helium-high"}})
    say({"event": "step_update", "step_update": {"conversation_id": CONVERSATION, "step_index": 0, "state": "DONE", "step_type": "user_input"}})
    for piece in ("Oi! ", "Tudo pronto."):
        say({"event": "step_update", "step_update": {"conversation_id": CONVERSATION, "step_index": 1, "state": "ACTIVE",
                                                     "step_type": "agent_response", "text_delta": piece}})
    say({"event": "step_update", "step_update": {"conversation_id": CONVERSATION, "step_index": 1, "state": "DONE",
                                                 "step_type": "agent_response", "text_delta": "\n", "usage": USAGE}})
    say({"event": "result", "result": {"conversation_id": CONVERSATION, "status": "SUCCESS", "response": answer + "\n",
                                       "num_turns": 1, "usage": USAGE}})
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
