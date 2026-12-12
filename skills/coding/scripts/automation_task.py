"""Execute one saved task for the local scheduler."""

import argparse
from pathlib import Path
import sys
import os

import orchestrate as runner


def managed_plan(plan, folder, policy, provider):
    """Keep chat metadata out of the strict, provider-facing worker schema.

    Preserve plan.json for receipts and session recovery. Only the local managed
    entry point may consume this envelope; ordinary plans remain strictly checked.
    """
    worker = plan['workers'][0]
    if not provider or 'opusRuntime' not in worker:
        return folder / 'plan.json'
    runtime = worker.pop('opusRuntime')
    required = {'home', 'policy', 'project', 'agent', 'chat', 'mode', 'remote', 'private'}
    if (not isinstance(runtime, dict) or not required.issubset(runtime)
            or set(runtime) - required - {'attachments'}
            or any(not isinstance(runtime[key], str) or not runtime[key].strip()
                   for key in required - {'remote', 'private'})
            or any(type(runtime[key]) is not bool for key in ('remote', 'private'))
            or runtime['mode'] != worker.get('mode')
            or Path(runtime['policy']).resolve() != policy
            or Path(runtime['home']).resolve() != (policy.parent / 'agent-workspace').resolve()):
        raise runner.PlanError('Contexto interno do chat inválido. Reabra a conversa e envie um novo pedido.')
    runtime_path = folder / 'runtime.json'
    runner.atomic_write_json(runtime_path, {**runtime, 'interactionDir': str(folder / 'interactions')})
    os.environ['OPUS_AGENT_RUNTIME'] = str(runtime_path)
    execution_path = folder / 'execution-plan.json'
    runner.atomic_write_json(execution_path, plan)
    return execution_path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("policy", type=Path)
    parser.add_argument("--provider", choices=("codex", "claude"))
    args = parser.parse_args()
    folder = args.folder.resolve()
    plan_path = folder / "plan.json"
    policy = args.policy.resolve()
    previous_runtime = os.environ.pop('OPUS_AGENT_RUNTIME', None)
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
        execution_path = managed_plan(plan, folder, policy, args.provider)
        return runner.run_batch(execution_path, folder / "run", policy, "economy",
                                make_current=False, terminals=False, expected_provider=args.provider)
    except (OSError, ValueError, AttributeError, runner.PlanError) as error:
        print(str(error), file=sys.stderr)
        return 2
    finally:
        if previous_runtime is None:
            os.environ.pop('OPUS_AGENT_RUNTIME', None)
        else:
            os.environ['OPUS_AGENT_RUNTIME'] = previous_runtime


if __name__ == "__main__":
    raise SystemExit(main())
