import json
from pathlib import Path
import sys
import time

folder = Path(sys.argv[1])
worker = json.loads((folder / "plan.json").read_text(encoding="utf-8"))["workers"][0]
request_text = worker['task'].rsplit('\n\nPedido atual\n', 1)[-1]
output = folder / "run/workers/remote"
output.mkdir(parents=True)
(folder / "run/state.json").write_text(json.dumps({"status": "running", "workers": {}}), encoding="utf-8")
if "simulate missing native session" in request_text and worker.get("resume"):
    (output / "stderr.log").write_text(f"no rollout found for thread id {worker['resume']}", encoding="utf-8")
    (output / "outcome.json").write_text(json.dumps({"finishedAt": "2026-11-15T23:00:00Z",
        "status": "failed", "error": "session not found"}), encoding="utf-8")
    sys.exit(0)
if "simulate streaming" in request_text:
    (output / "stdout.log").write_text(json.dumps({"type": "agent.delta", "id":"1", "text":"Working"}) + "\n",
                                         encoding="utf-8")
    deadline = time.monotonic() + 10
    while time.monotonic() < deadline and not (folder / "release").exists() and not (folder / 'run/stop').exists():
        time.sleep(.025)
if request_text.startswith("wait"):
    deadline = time.monotonic() + 30  # long enough for slow CI; tests stop it explicitly
    while time.monotonic() < deadline and not (folder / "run/stop").exists():
        time.sleep(.02)
stopped = (folder / "run/stop").exists()
result = "Resposta de teste · ação concluída"
if ':ask-native:' in request_text:
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'skills/coding/scripts'))
    from agent_interactions import ask
    answer = ask({**worker['opusRuntime'], 'interactionDir': str(folder / 'interactions')},
                 [{'id': 'choice', 'question': 'Qual banco usar?', 'options': ['SQLite', 'PostgreSQL']}], timeout=15)
    result += '\nEscolha recebida: ' + str(answer['answers'].get('choice', 'cancelled'))
if ":render-native-layout:" in request_text:
    result += "\n\n## Contexto preservado\n" + "\n\n".join(
        f"Etapa {n}: o agente mantém decisões e arquivos do projeto durante a troca de provedor."
        for n in range(1, 9))
    result += "\n\n- **Verificação concluída**\n- [Documentação WPF](https://learn.microsoft.com/dotnet/desktop/wpf/)\n\n```python\nprint('contexto compartilhado')\n```"
    result += "\n\n| Agente | Estado |\n| --- | --- |\n| Codex | Concluído |\n| Claude | Concluído |"
(output / "result.md").write_text(result, encoding="utf-8")
(output / "outcome.json").write_text(json.dumps({"finishedAt": "2026-11-15T23:00:00Z", "sessionId": "fake-native",
                                               "account": "default", "status": "stopped" if stopped else "succeeded"}), encoding="utf-8")
