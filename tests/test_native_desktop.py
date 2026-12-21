"""Native WPF workflow against the real isolated workspace and fake provider runner."""
import datetime as dt
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
import threading
import time
import traceback
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import unittest
import uuid
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
from agent_automations import LinkedAgents
from agent_search import fold
from account_management import AccountManager, MARKER
from fake_supabase import KEY, FakeSupabase
from opus_account import OpusAccount
from agent_workspace import AgentWorkspace
import space_sources
from fake_connector_service import FakeService
from automations import AutomationError, Automations
from brain_map import note_map, targets


def central_bank(url):
    """Figures for the site of the window test: nothing is asked of the internet."""
    last, step = {"432": (13.75, .25), "13522": (4.82, .11), "1": (5.7686, .03), "24369": (5.1, .07)}[url.split("bcdata.sgs.", 1)[1].split("/", 1)[0]]
    return [{"data": f"01/{month:02}/2026", "valor": str(round(last + step * ((month * 5) % 7 - 3) * (month < 12), 4))} for month in range(1, 13)]


# The sign-in of a provider's program: an address, then a code typed back or a wait for the other device.
LOGIN = """
import sys, time
if sys.argv[1] == "claude":
    print("If the browser didn't open, visit: https://claude.ai/oauth/authorize?code=true&client_id=teste\\n", flush=True)
    sys.exit(0 if sys.stdin.readline().strip() == "codigo-certo" else 1)
print("Open https://auth.openai.com/codex/device\\n\\n   ABCD-12345\\n", flush=True)
time.sleep(60)
"""


def accounts(home):
    """The real manager over logins of the test: no provider is asked and nobody's login is read."""
    work = home / "conta de trabalho"
    work.mkdir()
    (work / MARKER).write_text(json.dumps({"provider": "codex", "name": "trabalho", "verified": True, "email": "trabalho@example.com"}), encoding="utf-8")
    (home / "coding-opus-accounts.json").write_text(json.dumps({"providers": {"codex": [{"name": "trabalho", "home": str(work)}], "claude": []},
        "order": {"codex": ["trabalho", "default"]}}), encoding="utf-8")

    def start(provider, folder):
        return subprocess.Popen([sys.executable, "-c", LOGIN, provider], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, creationflags=subprocess.CREATE_NO_WINDOW)

    def check(provider, folder):
        if manager.nobody or (provider == "codex" and folder is None):
            return {"authenticated": False, "email": None}
        if provider == "agy":  # one login of its own, read from `agy usage --json`
            return {"authenticated": True, "plan": "Google · cota semanal", "models": "Gemini Helium, Gemini Hydrogen", "groups": "Gemini Models"}
        if provider == "claude":
            return {"authenticated": True, "email": "claude@example.com" if folder is None else "nova-claude@example.com", "plan": "max_5x", "organization": "Organização de teste", "id": "org-de-teste"}
        return {"authenticated": True, "email": "trabalho@example.com", "name": "Pessoa de Teste", "plan": "plus", "id": "conta-de-teste",
                "since": "2026-12-10T12:00:00+00:00", "paidUntil": "2027-01-08T12:00:00+00:00"}
    manager = AccountManager(home / "policy.json", starter=start, checker=check)
    manager.nobody = False
    return manager


def invented_year(workspace):
    """Twelve days in a row until today, thirty in another month and some loose ones."""
    today = dt.date.today()
    back = [*range(12), *range(60, 90), *range(120, 300, 9)]
    days = [{"day": (today - dt.timedelta(days=n)).isoformat(), "requests": 5, "tokens": 5000 + (n * 7919) % 60000} for n in sorted(back, reverse=True)]
    with workspace.db() as db:
        agents = [dict(row) for row in db.execute("SELECT a.id,a.name,p.workspace_id AS workspace FROM profiles a JOIN projects p ON p.id=a.project_id WHERE a.execution_only=0 LIMIT 4")]
    run = lambda first, last: {"days": first - last + 1, "from": (today - dt.timedelta(days=first)).isoformat(), "to": (today - dt.timedelta(days=last)).isoformat()}
    return {"today": today.isoformat(), "tokens": 1200000, "requests": 310, "days": days, "peak": {"day": days[3]["day"], "tokens": 64321},
            "streak": run(11, 0), "longest": run(89, 60), "busiest": 3, "cost": 3.4, "costComplete": False,
            "providers": [{"provider": "codex", "tokens": 900000}, {"provider": "claude", "tokens": 300000}],
            "models": [{"provider": "codex", "model": "gpt-6-luna", "tokens": 700000}, {"provider": "claude", "model": "claude-opus-5-5", "tokens": 300000},
                       {"provider": "codex", "model": "gpt-6.3-astra", "tokens": 195000}, {"provider": "codex", "model": "gpt-6.1-terra", "tokens": 5000}],
            "agents": [{**agent, "voice": False, "tokens": 600000 // (place + 1)} for place, agent in enumerate(agents)]}


def invented_usage(workspace, body):
    """Thirty days of two providers, with a model without a price, requests without tokens and an agent already deleted."""
    today, days = dt.date.today(), body["days"]
    def used(tokens, cost, requests=3, complete=True):
        return {"tokens": tokens, "requests": requests, "inputTokens": tokens * 7 // 10, "cacheWriteTokens": tokens * 2 // 10, "outputTokens": tokens // 10,
                "cacheReadTokens": tokens * 4, "cacheShare": .81, "cost": cost, "costComplete": complete}
    with workspace.db() as db:
        agents = [dict(row) for row in db.execute("SELECT a.id,a.name,p.workspace_id AS workspace FROM profiles a JOIN projects p ON p.id=a.project_id WHERE a.execution_only=0 LIMIT 3")]
    daily = []
    for n in range(days - 1, -1, -1):
        if n % 7 in (3, 4) and n:
            continue
        parts = [{"provider": "claude", **used(9000 + n * 5171 % 60000, .1 + n * 7 % 11 / 12)}]
        if n % 3 != 1:
            parts.append({"provider": "codex", **used(20000 + n * 3313 % 90000, .04 + n * 5 % 7 / 20, 5, False)})
        daily.append({"day": (today - dt.timedelta(days=n)).isoformat(), "providers": parts})
    return {"days": days, "agent": body.get("agent", ""), "today": today.isoformat(), "from": (today - dt.timedelta(days=days - 1)).isoformat(),
            "at": dt.datetime.now().astimezone().isoformat(timespec="seconds"), "since": (today - dt.timedelta(days=300)).isoformat(),
            "total": used(1840000, 12.8412, 214, False), "chats": 23, "measured": 211, "missing": [{"provider": "codex", "requests": 3}],
            "providers": [{"provider": "claude", **used(620000, 10.21)}, {"provider": "codex", **used(1220000, 2.6312, 5, False)}],
            "models": [{"provider": "claude", "model": "claude-opus-5-5", **used(410000, 8.4)}, {"provider": "codex", "model": "gpt-6-sol", **used(900000, 2.6312)},
                       {"provider": "claude", "model": "claude-sonnet-5-5", **used(190000, 1.8)}, {"provider": "claude", "model": "claude-haiku-5-5", **used(20000, .0061)},
                       {"provider": "codex", "model": "gpt-6.3-astra", **used(320000, None, 4, False)}],
            "agents": [{**agent, "voice": False, **used(900000 // (place + 1), 7.2 / (place + 1))} for place, agent in enumerate(agents)]
                      + [{"id": "", "name": "", "workspace": "", "voice": False, **used(40000, .31)}],
            "daily": daily, "choices": [{"id": agent["id"], "name": agent["name"]} for agent in agents], "pricesAsOf": "2026-10-22"}


def old_copies(home, place, workspace):
    """Old versions of the app and of the skill, in folders of the test."""
    releases = Path(place) / "versoes"
    for name in ("a" * 24, "b" * 24):
        (releases / name).mkdir(parents=True, exist_ok=True)
        (releases / name / "app.exe").write_bytes(b"x" * 60_000_000)
    (releases / "active").write_text("b" * 24, encoding="ascii")
    (home / "skill-backups/antiga").mkdir(parents=True, exist_ok=True)
    (home / "skill-backups/antiga/skill.zip").write_bytes(b"x" * 9_000_000)
    workspace.storage_places = lambda: {"home": home, "preferences": None, "program": None, "releases": releases, "former": []}


def one_request(workspace):
    """An agent that already answered, for the run that goes straight to the settings."""
    agent = workspace.action({"action": "add-agent", "name": "Ana", "provider": "codex", "path": "", "request": uuid.uuid4().hex})
    chat, task, when = uuid.uuid4().hex, uuid.uuid4().hex, dt.datetime.now(dt.timezone.utc).isoformat()
    with workspace.db() as db:
        folder = db.execute("SELECT primary_folder FROM projects WHERE id=?", (agent["project"],)).fetchone()[0]
        db.execute("INSERT INTO chats(id,project_id,title,updated,agent_id,folder_id) VALUES(?,?,?,?,?,?)", (chat, agent["project"], "Plano da viagem", when, agent["id"], folder))
        db.execute("INSERT INTO turns(id,chat_id,profile_id,mode,prompt,task_id,created) VALUES(?,?,?,'read-only','oi',?,?)", (uuid.uuid4().hex, chat, agent["id"], task, when))
    folder = workspace.jobs.task_folder(task) / "run/workers/remote"
    folder.mkdir(parents=True)
    (folder / "outcome.json").write_text(json.dumps({"metrics": {"usage": {"inputTokens": 900, "outputTokens": 100}}}), encoding="utf-8")


EXE = Path(os.environ.get("OPUS_NATIVE_EXE", str(ROOT / "native-desktop/bin/Release/net10.0-windows/Alvis.exe")))

@unittest.skipUnless(os.name == "nt" and EXE.exists(), "Build the native Windows app before this test")
class NativeDesktopTest(unittest.TestCase):
    def test_native_pages_and_cross_provider_context(self):
        self.run_native()

    def test_native_reference_layout_with_six_agents(self):
        self.run_native(reference=True)

    def test_account_phone_access(self):
        self.run_native(account_only=True)

    def test_pc_screen_and_file_staging(self):
        self.run_native(pc_only=True)

    def test_native_notebook(self):
        self.run_native(notebook_only=True)

    def test_native_roster(self):
        self.run_native(roster_only=True)

    def test_native_split_chat(self):
        self.run_native(split_only=True)

    def test_native_agent_settings(self):
        self.run_native(agent_only=True)

    def test_native_queue_panel(self):
        self.run_native(queue_panel_only=True)

    def test_native_ideas(self):
        self.run_native(ideas_only=True)

    def test_native_library(self):
        self.run_native(library_only=True)

    def test_native_pets(self):
        self.run_native(pets_only=True)

    def test_native_emojis(self):
        self.run_native(emoji_only=True)

    def test_native_account_storage_and_providers(self):
        self.run_native(computer_only=True)

    def test_native_message_tools(self):
        self.run_native(messages_only=True)

    def run_native(self, messages_only=False, computer_only=False, reference=False, account_only=False, pc_only=False, notebook_only=False, pets_only=False, emoji_only=False, ideas_only=False, agent_only=False, split_only=False, queue_panel_only=False, library_only=False, roster_only=False):
        fetch = mock.patch.object(space_sources, "fetch", central_bank)
        fetch.start()
        self.addCleanup(fetch.stop)
        with tempfile.TemporaryDirectory() as temp:
            home = Path(temp)
            # The real ~/.codex and ~/.claude carry this PC's own quota; a spent one would hold every test request.
            codex = mock.patch.dict(os.environ, {"CODEX_HOME": str(home / "codex"), "CLAUDE_CONFIG_DIR": str(home / "claude")})
            codex.start()
            self.addCleanup(codex.stop)
            project_folder = home / "Projeto de teste"
            project_folder.mkdir()
            children = []
            def launch(folder, identity, extra=None):
                child = subprocess.Popen([sys.executable, str(ROOT / "tests/fake_remote_runner.py"), str(folder)], env={**os.environ, **(extra or {})},
                    stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
                children.append(child)
                return child
            workspace = AgentWorkspace(home / "policy.json", launch=launch)
            workspace.write_note = lambda title, text: "00-Inbox/nota.md"  # never the real Second Brain
            workspace.inbox_notes = lambda: 5
            workspace.claude_usage = lambda turn, compact: None  # never the real CLI
            versions_room = tempfile.TemporaryDirectory()
            self.addCleanup(versions_room.cleanup)
            versions = {"claude": "2.1.325", "codex": "0.167.0", "agy": "1.6.1"}
            workspace.agy_models = lambda: [("gemini-helium-high", "Gemini Helium (High)"), ("gemini-4-hydrogen-medium", "Gemini Hydrogen (Medium)")]  # never the real CLI
            workspace.cli_versions = lambda: {"versions": dict(versions)}
            workspace.published = lambda package: "2.1.353" if "claude" in package else "0.167.0"  # never the registry
            workspace.run_update = lambda command: (time.sleep(.3), versions.update(claude="2.1.353"))  # never the real npm
            updater = mock.patch("agent_providers.update_command", return_value=["nada"])
            updater.start()
            self.addCleanup(updater.stop)
            if computer_only or roster_only:
                one_request(workspace)
            if roster_only:
                workspace.action({"action":"add-agent","name":"Bia","provider":"codex","path":"","request":uuid.uuid4().hex})
            brain = home / "Second Brain"
            (brain / "00-Inbox").mkdir(parents=True)
            workspace.brain_folder = lambda: str(brain)
            vault = mock.patch("knowledge_library.brain.brain_path", return_value=brain)
            vault.start()
            self.addCleanup(vault.stop)
            workspace.note_titles = lambda: [note["title"] for note in notes.values()]
            logins = accounts(home)
            cloud = FakeSupabase()
            self.addCleanup(cloud.close)
            opus = OpusAccount(home / "opus-account", {})
            self.addCleanup(opus.close)
            service = FakeService()  # on this computer: the real ones are never contacted
            with workspace.db() as db:
                db.execute("INSERT INTO connectors(id,service,name,url,kind,tools,created,updated) VALUES('linear','linear','Linear','https://127.0.0.1:9/mcp','login',?,'2026-12-10','2026-12-10')",
                           (json.dumps([{"name": "list_issues", "title": "List issues", "about": "List the issues", "reads": True, "schema": {}}]),))
            token = secrets.token_urlsafe(20)
            history_chat = []
            failures = []
            notes = {
                "30-Projetos/decisoes-atlas.md": {"id": "30-Projetos/decisoes-atlas.md", "title": "Decisões do projeto Atlas", "group": "30-Projetos", "updated": "2026-12-10T15:30:00-03:00", "revision": "1", "type": "decisao", "text": "## Contexto\n\nO projeto reúne os agentes, as conversas e as referências da equipe em um só lugar.\n\n## Decisões\n\n- Manter o contexto compartilhado em **Markdown**.\n- Organizar as notas por assunto e projeto.\n- Permitir a troca de provedor na mesma conversa.\n\n## Próxima etapa\n\nRevisar a navegação e conferir a leitura em janelas menores.\n\n| Área | Situação |\n| --- | --- |\n| Agentes | Revisado |\n| Second Brain | Em verificação |"},
                "30-Projetos/roteiro.md": {"id": "30-Projetos/roteiro.md", "title": "Roteiro de verificação da interface e dos estados de uso", "group": "30-Projetos", "updated": "2026-12-09T10:00:00-03:00", "revision": "1", "type": "nota", "text": "## Verificações\n\nConferir os estados vazios, a busca de notas e os controles de cada conversa."},
                "10-Trabalho/entregas.md": {"id": "10-Trabalho/entregas.md", "title": "Próximas entregas", "group": "10-Trabalho", "updated": "2026-12-08T09:00:00-03:00", "revision": "1", "type": "meeting", "text": "## Pendências\n\nReunir as referências e revisar as notas antes da próxima entrega. A base está em [[decisoes-atlas]] e no [[roteiro]]."},
            }
            # Invented notes that only the map shows, so the brain in the images has something to say.
            subjects = {"atlas": "Decisões do projeto Atlas", "aulas": "Plano das aulas", "receitas": "Caderno de receitas", "viagem": "Roteiro da viagem", "leituras": "Lista de leituras"}
            brain_notes = []
            for place, (tag, hub) in enumerate(subjects.items()):
                names = [hub, *(f"{hub}, parte {part}" for part in range(1, 14 - place * 2))]
                brain_notes += [{"id": f"00-Inbox/{tag}-{part}.md", "title": name, "group": "00-Inbox", "updated": f"2026-12-0{1 + part % 7}", "type": "nota", "tags": [tag],
                                 "text": (f"[[{tag}-0]] [[{tag}-{part // 2}]]" if part else "[[decisoes-atlas]]") + (f" [[{list(subjects)[place - 1]}-{part}]]" if part == 4 else "")} for part, name in enumerate(names)]
            agents = LinkedAgents(home, workspace=workspace)
            store = Automations(home / "remote-control", agents=agents)
            scheduler = [False]
            def schedules():
                example = {"id": "test-schedule", "name": "Revisar notas do projeto", "prompt": "Confira as notas e prepare um resumo das pendências para a equipe.", "agent": "claude", "mode": "read-only", "cron": "0 9 * * *", "enabled": True}
                agents.advance(store.open_requests)
                saved = store.listed()
                return {"ok": True, "automations": [example, *saved], "running": bool(saved) or scheduler[0], "workflows": agents.scheduled_workflows(),
                        "agents": [agent for agent in agents.listed() if not agent["trashed"]]}
            class Handler(BaseHTTPRequestHandler):
                def log_message(self, *_): pass
                def respond(self, data, status=200):
                    body = json.dumps(data).encode()
                    self.send_response(status)
                    self.send_header("Content-Type", "application/json")
                    self.send_header("Content-Length", str(len(body)))
                    self.end_headers()
                    self.wfile.write(body)
                def handle_one_request(self):
                    # An error in the fixture would only reach the app as a dropped connection.
                    try:
                        super().handle_one_request()
                    except Exception:
                        failures.append(traceback.format_exc())
                        raise
                def do_GET(self):
                    if self.headers.get("X-Coding-Opus-Token") != token:
                        return self.respond({"ok": False}, 401)
                    if self.path == "/api/automations":
                        return self.respond(schedules())
                    if self.path == "/api/accounts":
                        return self.respond(logins.snapshot())
                    values = {"/api/ping": {"nativeTestFixture": True, "nativeTestProject": str(project_folder)},
                        "/api/agent-usage": {"providers": {provider: {"name": provider.title(), "state": "ok", "remainingPercent": remaining, "message": "", "observedAt": "2026-12-11T12:00:00Z", "windows": [{"id": "5h", "label": "5 horas", "remainingPercent": remaining, "resetsAt": "2030-01-02T00:00:00Z"}, {"id": "week", "label": "Semanal", "remainingPercent": remaining + 5, "resetsAt": "2030-01-07T00:00:00Z"}]} for provider, remaining in [("codex", 65), ("claude", 85)]} | {"agy": {"name": "Antigravity", "state": "ok", "remainingPercent": 96, "message": "", "observedAt": "2026-12-11T12:00:00Z", "windows": [{"id": "week", "label": "Semanal", "remainingPercent": 96, "resetsAt": "2030-01-07T00:00:00Z"}]}}},
                        "/api/components": {"components": [{"name": "alvis-memory", "codex": "local", "claude": "missing"}]}}
                    self.respond({"ok": True, **values.get(self.path, {})})
                def do_POST(self):
                    if self.headers.get("X-Coding-Opus-Token") != token:
                        return self.respond({"ok": False}, 401)
                    data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
                    if self.path == "/api/opus-account":
                        return self.respond(opus.action(data))
                    if self.path == "/api/native-test/opus":
                        person = next(iter(cloud.users.values()), None)
                        if data["action"] == "open":
                            cloud.outside = {"google", "azure", "github", "apple", "discord"}
                            opus.named = {"url": cloud.url, "key": KEY}
                        elif data["action"] in ("device","android"):
                            cloud.issue(person, "outro")
                            cloud.devices["outro"] = {"id": "outro", "user_id": person["id"], "name": "Notebook de teste", "system": "Android|op1|public" if data["action"]=="android" else "P0123456789abcdef",
                                                      "created_at": "2026-12-10T12:00:00+00:00", "seen_at": "2026-12-13T12:00:00+00:00"}
                        elif data["action"] == "end":
                            cloud.sessions.clear()
                        elif data["action"] == "look":  # what the account keeps; with a theme chosen later on another computer
                            row = cloud.preferences.get(person["id"], {"user_id": person["id"], "appearance": {}})
                            if data.get("theme"):
                                cloud.preferences[person["id"]] = row = {**row, "appearance": {**row["appearance"], "theme": data["theme"], "accent": "purple", "palette": "black"}, "changed_at": "2999-01-01T00:00:00+00:00"}
                            return self.respond({"ok": True, **row["appearance"]})
                        return self.respond({"ok": True, **(cloud.mail[-1] if cloud.mail else {})})
                    if self.path == "/api/accounts/manage":
                        return self.respond(logins.action(data))
                    if self.path == "/api/native-test/computer":
                        if data["part"] == "year":
                            workspace.year = lambda: invented_year(workspace)
                        elif data["part"] == "copies":
                            old_copies(home, versions_room.name, workspace)
                        elif data["part"] == "usage":
                            workspace.usage_report = lambda body: invented_usage(workspace, body)
                        elif data["part"] == "usage-none":
                            workspace.usage_report = lambda body: {**invented_usage(workspace, body), "total": {"requests": 0, "tokens": 0}}
                        elif data["part"] == "usage-end":
                            del workspace.usage_report
                        else:
                            del workspace.year, workspace.storage_places
                        return self.respond({"ok": True})
                    if self.path == "/api/native-test/login":
                        logins.nobody = data["nobody"]
                        return self.respond({"ok": True})
                    if self.path == "/api/native-test/note-conflict":
                        notes[data["id"]]["revision"] = str(int(notes[data["id"]]["revision"])+1)
                        return self.respond({"ok": True})
                    if self.path == "/api/native-test/panel":
                        if data.get("git"):
                            for words in (["init", "-b", "principal"], ["add", "."], ["-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "--allow-empty", "-m", "início"]):
                                subprocess.run(["git", *words], cwd=data["git"], check=True, capture_output=True)
                        if data.get("used"):
                            with workspace.db() as db:
                                task = db.execute("SELECT task_id FROM turns WHERE chat_id=? ORDER BY rowid DESC", (data["chat"],)).fetchone()[0]
                            with open(workspace.jobs.task_folder(task) / "run/workers/remote/stdout.log", "a", encoding="utf-8") as log:
                                log.write("\n" + json.dumps({"type": "context.usage", "usedTokens": data["used"], "windowTokens": data["window"], "estimated": False}) + "\n")
                        return self.respond({"ok": True})
                    if self.path == "/api/native-test/history":
                        history_chat[:] = [data["chat"]]
                        return self.respond({"ok": True})
                    if self.path == "/api/automations":
                        if data["action"] in ("start-scheduler", "stop-scheduler"): scheduler[0] = data["action"] == "start-scheduler"
                        if data["action"] == "create": store.create(data["data"])
                        if data["action"] == "remove": store.remove(data["id"])
                        if data["action"] == "edit":
                            try: store.edit(data["id"], data["data"])
                            except AutomationError as error: return self.respond({"ok": False, "error": str(error)})
                        if data["action"] == "run":
                            store.request_run(data["id"])
                            store.tick(None)
                        return self.respond(schedules())
                    if self.path == "/api/agent-workspace":
                        if data.get("action") == "chat" and history_chat == [data.get("chat")]:
                            end = int(data["before"].split("-")[1]) if data.get("before") else 65
                            turns = [{"id": f"history-{i}", "prompt": f"Pedido {i}", "result": f"Resposta {i}",
                                "profile": "Test", "state": "succeeded"} for i in range(max(0, end-30), end)]
                            return self.respond({"ok": True, "turns": turns, "hasOlder": end > 30, "taskCompleted": False})
                        return self.respond(workspace.action(data))
                    if self.path == "/api/library":
                        if data.get("action") == "map":
                            return self.respond({"ok": True, "value": note_map([{**note, "tags": note.get("tags", []), "targets": targets(note["text"])} for note in (*notes.values(), *brain_notes)])})
                        if data.get("action") == "list":
                            query = fold(data.get("query", ""))
                            group = data.get("group", "")
                            entries = [n for n in notes.values() if (not group or n["group"] == group) and query in fold(n["title"]+" "+n["text"])]
                            page = data.get("page", 0)
                            return self.respond({"ok": True, "value": {"entries": entries[page*2:page*2+2], "groups": [{"id": "00-Inbox", "label": "Inbox"}, {"id": "10-Trabalho", "label": "Trabalho"}, {"id": "30-Projetos", "label": "Projetos"}], "exists": True, "total": len(entries), "count": len(entries), "pageSize": 2, "found": [n["id"] for n in entries] if query else None}})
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
                elif emoji_only: shots.append("--light-smoke")
                if os.environ.get("OPUS_NATIVE_LIGHT") == "1": shots.append("--light-smoke")
                if os.environ.get("OPUS_APPEARANCE_PREVIEW_DIR"):
                    look = Path(os.environ["OPUS_APPEARANCE_PREVIEW_DIR"])
                    look.mkdir(parents=True, exist_ok=True)
                    for mode in ("light", "dark", "large", "black"):
                        shots += [f"--appearance-{mode}-screenshot", str(look / f"appearance-{mode}.png")]
                if os.environ.get("OPUS_PC_PREVIEW_DIR"):
                    pc = Path(os.environ["OPUS_PC_PREVIEW_DIR"])
                    pc.mkdir(parents=True, exist_ok=True)
                    shots += ["--pc-share-screenshot", str(pc / "pc-share.png"), "--pc-folder-screenshot", str(pc / "pc-folder.png")]
                    shots += ["--pc-rights-screenshot", str(pc / "pc-rights.png")]
                    shots += ["--pc-live-screenshot", str(pc / "pc-live.png")]
                    for section in ("notifications", "appearance", "conversations", "behavior"):
                        shots += ["--settings-" + section, str(pc / ("settings-" + section + ".png"))]
                    shots += ["--group-screenshot", str(pc / "group.png")]
                    shots += ["--pc-transfer-screenshot", str(pc / "pc-transfer.png")]
                if os.environ.get("OPUS_NATIVE_PREVIEW_DIR"):
                    preview = Path(os.environ["OPUS_NATIVE_PREVIEW_DIR"])
                    if reference: preview = preview / "reference"
                    preview.mkdir(parents=True, exist_ok=True)
                    for name in ("split", "devices-empty", "devices-list", "devices-phone", "agent-instructions", "agent-rules"):
                        shots += [f"--{name}-screenshot", str(preview / f"{name}.png")]
                    shots += ["--screenshot", str(preview / "overview.png"), "--chat-screenshot", str(preview / "chat.png"),
                        "--context-screenshot", str(preview / "context.png"), "--running-screenshot", str(preview / "running.png"), "--composer-menu-screenshot", str(preview / "composer-menu.png"),
                        "--many-chats-screenshot", str(preview / "many-chats.png"), "--activity-screenshot", str(preview / "activity.png"), "--activity-sliding-screenshot", str(preview / "activity-sliding.png"), "--roster-screenshot", str(preview / "roster.png"), "--roster-drag-screenshot", str(preview / "roster-drag.png"), "--roster-folders-screenshot", str(preview / "roster-folders.png"), "--roster-unread-screenshot", str(preview / "roster-unread.png")]
                    for name in ("context-codex", "context-claude", "context-line"):
                        shots += [f"--{name}-screenshot", str(preview / f"{name}.png")]
                    shots += ["--chat-start-screenshot", str(preview / "chat-start.png")]
                    shots += ["--rich-chat-screenshot", str(preview / "rich-chat.png")]
                    shots += ["--queue-screenshot", str(preview / "queue.png"), "--limit-screenshot", str(preview / "limit.png"), "--continued-screenshot", str(preview / "continued.png"), "--parallel-screenshot", str(preview / "parallel.png"), "--question-screenshot", str(preview / "question.png"), "--knowledge-screenshot", str(preview / "knowledge.png")]
                    shots += ["--settings-screenshot", str(preview / "settings.png"), "--switch-film", str(preview), "--settings-expand-screenshot", str(preview / "settings-expand.png"), "--settings-shrink-screenshot", str(preview / "settings-shrink.png"), "--appearance-large-screenshot", str(preview / "appearance-large.png"), "--overview-large-screenshot", str(preview / "overview-large.png"), "--chat-large-screenshot", str(preview / "chat-large.png"), "--shortcuts-screenshot", str(preview / "shortcuts.png"), "--about-screenshot", str(preview / "about.png"), "--voice-setup-screenshot", str(preview / "voice-setup.png"), "--voice-screenshot", str(preview / "voice.png"), "--voice-ball-screenshot", str(preview / "voice-ball.png"), "--voice-pill-screenshot", str(preview / "voice-pill.png"), "--voice-request-screenshot", str(preview / "voice-request.png"), "--voice-answer-screenshot", str(preview / "voice-answer.png"), "--voice-named-screenshot", str(preview / "voice-named.png"), "--voice-audio-screenshot", str(preview / "voice-audio.png"), "--voice-local-setup-screenshot", str(preview / "voice-local-setup.png"), "--voice-local-screenshot", str(preview / "voice-local.png"), "--voice-choice-screenshot", str(preview / "voice-choice.png"), "--voice-done-screenshot", str(preview / "voice-done.png"), "--voice-writing-screenshot", str(preview / "voice-writing.png"), "--home-screenshot", str(preview / "home.png"), "--home-narrow-screenshot", str(preview / "home-narrow.png"), "--home-short-screenshot", str(preview / "home-short.png"), "--rail-screenshot", str(preview / "rail.png"), "--tasks-empty-screenshot", str(preview / "tasks-empty.png"), "--tasks-held-screenshot", str(preview / "tasks-held.png"), "--tasks-question-screenshot", str(preview / "tasks-question.png"), "--tasks-screenshot", str(preview / "tasks.png"), "--tasks-narrow-screenshot", str(preview / "tasks-narrow.png"), "--tasks-list-screenshot", str(preview / "tasks-list.png"), *(part for name in ("spaces-first", "space-ai", "space-making", "space-question", "space-ready", "space-live", "space-beside", "space-site", "space-working", "space-changed", "space-narrow-talk", "space-failed", "space-name", "space-narrow", "opus-closed", "opus-login", "opus-enter", "opus-email", "opus-done", "opus-account", "teams", "account", "account-codex", "account-antigravity", "account-others", "login", "login-code", "login-narrow", "login-first", "connectors", "connectors-all", "connectors-search", "connector-new", "connector-google", "connector-waiting", "connector", "connector-expired", "connector-address", "connector-narrow", "connector-approval", "chat-provider", "chat-model", "chat-ai", "home-agent", "home-listening", "home-answer", "home-moved", "spaces", "spaces-rail", "chat-panel", "growth-start", "growth", "growth-saved", "chat-panel-closed", "settings-search", "settings-found", "agent-knows", "agent-works", "rail-open", "notifications-quiet", "notices-empty", "notices", "notices-silent", "notice-cards", "notice-plain", "ideas-agents", "ideas-team", "ideas-pair", "ideas-first", "ideas", "ideas-narrow", "idea-task", "idea-routine", "brain", "brain-topic", "brain-note", "brain-narrow", "library-empty", "library", "library-grid", "library-list", "library-narrow", "library-file", "library-image", "library-picked", "library-choosing", "library-dragging", "library-folders", "library-agent", "library-system", "library-folder", "workflows-models", "workflows-approval", "workflows-result", "workflows", "workflows-narrow") for part in (f"--{name}-screenshot", str(preview / f"{name}.png"))), "--home-voice-screenshot", str(preview / "home-voice.png"), "--home-chat-screenshot", str(preview / "home-chat.png"), "--home-continue-screenshot", str(preview / "home-continue.png"), "--voice-activity-screenshot", str(preview / "voice-activity.png"), "--voice-chat-screenshot", str(preview / "voice-chat.png"), "--notifications-screenshot", str(preview / "notifications.png"), "--limits-screenshot", str(preview / "limits.png"), "--permissions-screenshot", str(preview / "permissions.png"), "--pc-free-screenshot", str(preview / "pc-free.png"), "--conversations-screenshot", str(preview / "conversations.png"), "--data-screenshot", str(preview / "data.png"), "--behavior-screenshot", str(preview / "behavior.png"), "--preferences-screenshot", str(preview / "preferences.png"), "--duplicate-screenshot", str(preview / "duplicate.png"), "--appearance-screenshot", str(preview / "appearance.png"), "--agent-settings-screenshot", str(preview / "agent-settings.png")]
                    shots += ["--studio-screenshot", str(preview / "studio.png"), "--voice-preview-screenshot", str(preview / "voice-preview.png"),
                              "--toast-screenshot", str(preview / "toast.png"), "--voice-buttons-screenshot", str(preview / "voice-buttons.png"), "--voice-pc-screenshot", str(preview / "voice-pc.png"), "--voice-model-screenshot", str(preview / "voice-model.png")]
                    shots += ["--quota-screenshot", str(preview / "quota.png"), "--profile-screenshot", str(preview / "profile.png")]
                    for name in ("message-answer", "message-request", "message-pin", "message-back", "message-steer", "message-queue"):
                        shots += [f"--{name}-screenshot", str(preview / f"{name}.png")]
                    for name in ("year", "year-end", "share", "storage", "storage-end", "providers", "provider-update", "usage", "usage-tokens", "limits", "group-dialog", "add-computer", "form-dialog", "ask"):
                        shots += [f"--{name}-screenshot", str(preview / f"{name}.png")]
                    shots += ["--trash-screenshot", str(preview / "trash.png"), "--undo-screenshot", str(preview / "undo.png"), "--roster-filter-screenshot", str(preview / "roster-filter.png"), "--roster-add-screenshot", str(preview / "roster-add.png"), "--roster-row-screenshot", str(preview / "roster-row.png"),
                        "--search-screenshot", str(preview / "search.png"), "--attachments-screenshot", str(preview / "attachments.png"),
                        "--archived-screenshot", str(preview / "archived.png")]
                    if pets_only:
                        if os.environ.get("OPUS_PET_MOTION") == "1":
                            shots += ["--pet-motion", str(preview / "motion")]
                        if os.environ.get("ALVIS_WELCOME_FILM") == "1":
                            shots += ["--pet-welcome", str(preview / "abertura.gif")]
                        if os.environ.get("ALVIS_FAREWELL_FILM") == "1":
                            shots += ["--pet-farewell", str(preview / "tchau.gif")]
                        for scene in ("opening", "landing", "goodbye", "work", "studio", "dashboard", "edit", "agent", "desktop", "popup", "reply", "gallery", "roster", "play", "carried"):
                            shots += [f"--pet-{scene}", str(preview / f"pet-{scene}.png")]
                    for name in ("agent-first", "agent-create", "agent-hello", "agent-folder", "agent-narrow"):
                        shots += [f"--{name}-screenshot", str(preview / f"{name}.png")]
                    shots += ["--emoji-screenshot", str(preview / "emoji.png")]
                    if os.environ.get("OPUS_EMOJI_FILE"):  # the real pictures, which only this PC has
                        shots += ["--emoji-file", os.environ["OPUS_EMOJI_FILE"]]
                    shots += ["--notebook-screenshot", str(preview / "notebook.png")]
                    shots += ["--notes-screenshot", str(preview / "notes.png"), "--notes-edit-screenshot", str(preview / "notes-edit.png"),
                        "--automations-screenshot", str(preview / "automations.png"), "--accounts-screenshot", str(preview / "accounts.png")]
                local = Path(os.environ["LOCALAPPDATA"])
                own = local / ("Alvis" if (local / "Alvis/.pronto").exists() else "Opus Agent") / "behavior.json"
                before = set(json.loads(own.read_bytes())) if own.exists() else set()
                result = subprocess.run([str(EXE), "--url", f"http://127.0.0.1:{server.server_port}/#token={token}",
                    "--smoke", "--exercise-roster" if roster_only else "--exercise-split" if split_only else "--exercise-agent-settings" if agent_only else "--exercise-queue-panel" if queue_panel_only else "--exercise-ideas" if ideas_only else "--exercise-library" if library_only else "--exercise-messages" if messages_only else "--exercise-computer" if computer_only else "--exercise-emoji" if emoji_only else "--exercise-pets" if pets_only else "--exercise-notebook" if notebook_only else "--exercise-pc" if pc_only else "--exercise-account" if account_only else "--reference-preview" if reference else "--exercise", "--report", str(report), *shots], timeout=360, env={**os.environ, "OPUS_CONNECTOR_TEST": service.url})
                self.assertEqual(result.returncode, 0, "\n".join(failures) + (report.read_text(encoding='utf-8') if report.exists() else "No native report"))
                # The person may be using their own window meanwhile, which changes values. A check that wrote there would lose choices.
                self.assertLessEqual(before, set(json.loads(own.read_bytes())) if own.exists() else set(), "The check changed the preferences of this computer.")
                if roster_only or split_only or agent_only or queue_panel_only or library_only or ideas_only or messages_only or computer_only or account_only or pc_only or notebook_only or pets_only or emoji_only:
                    return
                diagnostics = report.with_name(report.name + '.background-errors')
                self.assertFalse(diagnostics.exists(), diagnostics.read_text(encoding='utf-8') if diagnostics.exists() else '')
                self.assertIn("All five native pages", report.read_text(encoding='utf-8'))
                self.assertIn("Atualização do teste nativo", notes["30-Projetos/decisoes-atlas.md"]["text"])
                plans = [p for p in home.rglob("plan.json") if not (p.parent / "ready.json").exists()]  # without the run opened ahead
                self.assertEqual(len(plans), 1 if reference else 31,
                                 [json.loads(p.read_text(encoding='utf-8'))['workers'][0]['task'].rsplit('Pedido atual\n',1)[-1][:70] for p in plans])
                rounds = [p for p in plans if '{"ideias":[' in json.loads(p.read_text(encoding='utf-8'))['workers'][0]['task']]
                self.assertEqual(len(rounds), 0 if reference else 1)  # only the one that was asked for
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
                workspace.sites.close()
                service.close()
                while workspace.sites.shooting: time.sleep(.1)
                for child in children:
                    if child.poll() is None: child.kill()
                    child.wait(timeout=5)

if __name__ == "__main__": unittest.main()
