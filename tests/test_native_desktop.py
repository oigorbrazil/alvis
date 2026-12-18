"""Native WPF workflow against the real isolated workspace and fake provider runner."""
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
from agent_workspace import AgentWorkspace

EXE = Path(os.environ.get("OPUS_NATIVE_EXE", str(ROOT / "native-desktop/bin/Release/net10.0-windows/Opus Agent Native.exe")))

@unittest.skipUnless(os.name == "nt" and EXE.exists(), "Build the native Windows app before this test")
class NativeDesktopTest(unittest.TestCase):
    def test_native_pages_and_cross_provider_context(self):
        self.run_native()

    def test_native_reference_layout_with_six_agents(self):
        self.run_native(reference=True)

    def run_native(self, reference=False):
        with tempfile.TemporaryDirectory() as temp:
            home = Path(temp)
            project_folder = home / "Projeto de teste"
            project_folder.mkdir()
            children = []
            def launch(folder, identity):
                child = subprocess.Popen([sys.executable, str(ROOT / "tests/fake_remote_runner.py"), str(folder)],
                    stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
                children.append(child)
                return child
            workspace = AgentWorkspace(home / "policy.json", launch=launch)
            token = secrets.token_urlsafe(20)
            history_chat = []
            notes = {
                "30-Projetos/decisoes-atlas.md": {"id": "30-Projetos/decisoes-atlas.md", "title": "Decisões do projeto Atlas", "group": "30-Projetos", "updated": "2026-12-10T15:30:00-03:00", "revision": "1", "type": "decisao", "text": "## Contexto\n\nO projeto reúne os agentes, as conversas e as referências da equipe em um só lugar.\n\n## Decisões\n\n- Manter o contexto compartilhado em **Markdown**.\n- Organizar as notas por assunto e projeto.\n- Permitir a troca de provedor na mesma conversa.\n\n## Próxima etapa\n\nRevisar a navegação e conferir a leitura em janelas menores.\n\n| Área | Situação |\n| --- | --- |\n| Agentes | Revisado |\n| Second Brain | Em verificação |"},
                "30-Projetos/roteiro.md": {"id": "30-Projetos/roteiro.md", "title": "Roteiro de verificação da interface e dos estados de uso", "group": "30-Projetos", "updated": "2026-12-09T10:00:00-03:00", "revision": "1", "type": "nota", "text": "## Verificações\n\nConferir os estados vazios, a busca de notas e os controles de cada conversa."},
                "10-Trabalho/entregas.md": {"id": "10-Trabalho/entregas.md", "title": "Próximas entregas", "group": "10-Trabalho", "updated": "2026-12-08T09:00:00-03:00", "revision": "1", "type": "meeting", "text": "## Pendências\n\nReunir as referências e revisar as notas antes da próxima entrega."},
            }
            class Handler(BaseHTTPRequestHandler):
                def log_message(self, *_): pass
                def respond(self, data, status=200):
                    body = json.dumps(data).encode()
                    self.send_response(status)
                    self.send_header("Content-Type", "application/json")
                    self.send_header("Content-Length", str(len(body)))
                    self.end_headers()
                    self.wfile.write(body)
                def do_GET(self):
                    if self.headers.get("X-Coding-Opus-Token") != token:
                        return self.respond({"ok": False}, 401)
                    values = {"/api/ping": {"nativeTestFixture": True, "nativeTestProject": str(project_folder)},
                        "/api/agent-usage": {"providers": {provider: {"name": provider.title(), "state": "ok", "remainingPercent": remaining, "message": "", "observedAt": "2026-12-11T12:00:00Z", "windows": [{"id": "5h", "label": "5 horas", "remainingPercent": remaining, "resetsAt": "2030-01-02T00:00:00Z"}, {"id": "week", "label": "Semanal", "remainingPercent": remaining + 5, "resetsAt": "2030-01-07T00:00:00Z"}]} for provider, remaining in [("codex", 65), ("claude", 85)]}},
                        "/api/automations": {"automations": [{"id": "test-schedule", "name": "Revisar notas do projeto", "prompt": "Confira as notas e prepare um resumo das pendências para a equipe.", "agent": "claude", "mode": "read-only", "cron": "0 9 * * *", "enabled": True}], "running": False},
                        "/api/accounts": {"accounts": {"providers": {"codex": [{"name": "Conta de trabalho", "email": "conta-teste@example.com", "selected": True, "manageable": True, "available": True}], "claude": [{"name": "default", "selected": True, "manageable": False, "available": True}]}}, "logins": []},
                        "/api/components": {"components": [{"name": "alvis-memory", "codex": "local", "claude": "missing"}, {"name": "orchestration-opus", "codex": "managed", "claude": "managed"}]}}
                    self.respond({"ok": True, **values.get(self.path, {})})
                def do_POST(self):
                    if self.headers.get("X-Coding-Opus-Token") != token:
                        return self.respond({"ok": False}, 401)
                    data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
                    if self.path == "/api/native-test/note-conflict":
                        notes[data["id"]]["revision"] = str(int(notes[data["id"]]["revision"])+1)
                        return self.respond({"ok": True})
                    if self.path == "/api/native-test/history":
                        history_chat[:] = [data["chat"]]
                        return self.respond({"ok": True})
                    if self.path == "/api/agent-workspace":
                        if data.get("action") == "chat" and history_chat == [data.get("chat")]:
                            end = int(data["before"].split("-")[1]) if data.get("before") else 65
                            turns = [{"id": f"history-{i}", "prompt": f"Pedido {i}", "result": f"Resposta {i}",
                                "profile": "Test", "state": "succeeded"} for i in range(max(0, end-30), end)]
                            return self.respond({"ok": True, "turns": turns, "hasOlder": end > 30, "taskCompleted": False})
                        return self.respond(workspace.action(data))
                    if self.path == "/api/library":
                        if data.get("action") == "list":
                            query = data.get("query", "").casefold()
                            group = data.get("group", "")
                            entries = [n for n in notes.values() if (not group or n["group"] == group) and query in (n["title"]+" "+n["text"]).casefold()]
                            page = data.get("page", 0)
                            return self.respond({"ok": True, "value": {"entries": entries[page*2:page*2+2], "groups": [{"id": "00-Inbox", "label": "Inbox"}, {"id": "10-Trabalho", "label": "Trabalho"}, {"id": "30-Projetos", "label": "Projetos"}], "exists": True, "total": len(entries), "count": len(entries), "pageSize": 2}})
                        note = notes.get(data.get("id"))
                        if data.get("action") == "update":
                            if not note or data.get("revision") != note["revision"]:
                                return self.respond({"ok": False, "error": "A nota mudou. Reabra para continuar."})
                            note.update(text=data["text"], revision=str(int(note["revision"])+1))
                        return self.respond({"ok": True, "value": note or {}})
                    self.respond({"ok": True, "linked": False})
            class FixtureServer(ThreadingHTTPServer):
                request_queue_size = 64
            server = FixtureServer(("127.0.0.1", 0), Handler)
            thread = threading.Thread(target=server.serve_forever, daemon=True)
            thread.start()
            try:
                report = home / "report.txt"
                shots = []
                if os.environ.get("OPUS_NATIVE_COMPACT") == "1": shots.append("--compact-smoke")
                if os.environ.get("OPUS_NATIVE_DARK") == "1": shots.append("--dark-smoke")
                if os.environ.get("OPUS_NATIVE_LIGHT") == "1": shots.append("--light-smoke")
                if os.environ.get("OPUS_NATIVE_PREVIEW_DIR"):
                    preview = Path(os.environ["OPUS_NATIVE_PREVIEW_DIR"])
                    if reference: preview = preview / "reference"
                    preview.mkdir(parents=True, exist_ok=True)
                    shots += ["--screenshot", str(preview / "overview.png"), "--chat-screenshot", str(preview / "chat.png"),
                        "--context-screenshot", str(preview / "context.png"), "--running-screenshot", str(preview / "running.png"),
                        "--many-chats-screenshot", str(preview / "many-chats.png")]
                    shots += ["--chat-start-screenshot", str(preview / "chat-start.png")]
                    shots += ["--rich-chat-screenshot", str(preview / "rich-chat.png")]
                    shots += ["--queue-screenshot", str(preview / "queue.png"), "--question-screenshot", str(preview / "question.png"), "--knowledge-screenshot", str(preview / "knowledge.png")]
                    shots += ["--settings-screenshot", str(preview / "settings.png"), "--appearance-screenshot", str(preview / "appearance.png"), "--agent-settings-screenshot", str(preview / "agent-settings.png")]
                    shots += ["--quota-screenshot", str(preview / "quota.png")]
                    shots += ["--notes-screenshot", str(preview / "notes.png"), "--notes-edit-screenshot", str(preview / "notes-edit.png"),
                        "--automations-screenshot", str(preview / "automations.png"), "--accounts-screenshot", str(preview / "accounts.png"),
                        "--integrations-screenshot", str(preview / "integrations.png"), "--devices-screenshot", str(preview / "devices.png")]
                result = subprocess.run([str(EXE), "--url", f"http://127.0.0.1:{server.server_port}/#token={token}",
                    "--smoke", "--reference-preview" if reference else "--exercise", "--report", str(report), *shots], timeout=75)
                self.assertEqual(result.returncode, 0, report.read_text() if report.exists() else "No native report")
                diagnostics = report.with_name(report.name + '.background-errors')
                self.assertFalse(diagnostics.exists(), diagnostics.read_text() if diagnostics.exists() else '')
                self.assertIn("All six native pages", report.read_text())
                self.assertIn("Atualização do teste nativo", notes["30-Projetos/decisoes-atlas.md"]["text"])
                plans = list(home.rglob("plan.json"))
                self.assertEqual(len(plans), 1 if reference else 8,
                                 [json.loads(p.read_text(encoding='utf-8'))['workers'][0]['task'].rsplit('Pedido atual\n',1)[-1][:70] for p in plans])
                if reference:
                    catalog=workspace.action({"action":"projects"})
                    self.assertEqual(len(catalog["bots"]),6)
                    self.assertEqual(len(catalog["projects"]),1)
                else:
                    self.assertTrue(any("Native context marker" in p.read_text(encoding="utf-8") and
                        "Continue in a second chat" in p.read_text(encoding="utf-8") for p in plans))
            finally:
                server.shutdown()
                server.server_close()
                for child in children:
                    if child.poll() is None: child.kill()
                    child.wait(timeout=5)

if __name__ == "__main__": unittest.main()
