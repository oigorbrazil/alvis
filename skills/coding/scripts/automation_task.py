"""Execute one saved task for the local scheduler."""

import argparse
from pathlib import Path
import sys

import orchestrate as runner


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("policy", type=Path)
    args = parser.parse_args()
    folder = args.folder.resolve()
    plan_path = folder / "plan.json"
    try:
        plan = runner.read_json(plan_path)
        workers = plan.get("workers", []) if isinstance(plan, dict) else []
        if (not isinstance(workers, list) or len(workers) != 1
                or not isinstance(workers[0], dict)
                or workers[0].get("provider") not in {"codex", "claude"}
                or workers[0].get("fallback")
                or plan.get("strategy") != "economy" or plan.get("maxConcurrent") != 1
                or plan.get("budget", {}).get("maxCalls") != 1):
            raise runner.PlanError("Uma automação executa apenas uma tarefa com um agente.")
        return runner.run_batch(plan_path, folder / "run", args.policy.resolve(), "economy",
                                make_current=False, terminals=False)
    except (OSError, ValueError, AttributeError, runner.PlanError) as error:
        print(str(error), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
