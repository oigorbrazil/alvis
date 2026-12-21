"""The real local service over temporary data and a simulated agent, for the checks of the macOS app.

Nothing here reads the accounts, the conversations or the Second Brain of this computer.
"""
import contextlib
import os
from pathlib import Path
import secrets
import subprocess
import sys
import tempfile
import threading
import time
from unittest import mock
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
import editor_server
import knowledge_library
from agent_workspace import AgentWorkspace

NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0)


class Fixture:
    def __init__(self, home):
        self.home = Path(home)
        self.children = []
        self.vault = self.home / "Second Brain"
        self.vault.mkdir()
        self.project = self.home / "Loja"
        self.project.mkdir()
        self.state = editor_server.EditorState(self.home / "policy.json", secrets.token_urlsafe(20))
        self.workspace = self.state.workspace = AgentWorkspace(self.home / "policy.json", launch=self.launch)
        self.workspace.brain_folder = lambda: str(self.vault)
        self.workspace.claude_usage = lambda turn, compact: None
        self.state.agent_usage = lambda: {"ok": True, "providers": {}}

    def launch(self, folder, identity, extra=None):
        child = subprocess.Popen([sys.executable, str(ROOT / "tests/fake_remote_runner.py"), str(folder)], env={**os.environ, **(extra or {})},
                                 stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=NO_WINDOW)
        self.children.append(child)
        return child

    def call(self, action, **body):
        result = self.workspace.action({"action": action, **body})
        if not result["ok"]:
            raise AssertionError(result)
        return result

    def say(self, agent, prompt, mode="read-only", title="", wait=True):
        place = {"project": agent["project"]}
        chat = self.call("new-chat", **place, agent=agent["id"], request=uuid.uuid4().hex)["id"]
        self.call("send", **place, chat=chat, profile=agent["id"], request=uuid.uuid4().hex, prompt=prompt, mode=mode)
        deadline = time.monotonic() + 20
        while wait and self.call("chat", **place, chat=chat)["turns"][-1]["state"] in ("starting", "running", "queued"):
            if time.monotonic() > deadline:
                raise AssertionError("A resposta simulada não terminou.")
            time.sleep(.03)
        if title:
            self.call("rename-chat", **place, chat=chat, title=title)
        return chat

    def fill(self):
        home = self.call("projects")["workspaces"][0]["id"]
        self.writer = self.call("add-agent", workspace=home, name="Escritor", provider="claude", path="")
        self.reviewer = self.call("add-agent", workspace=home, name="Revisor", provider="codex", path=str(self.project))
        self.say(self.writer, ":make-files: Escreva o guia do frete", title="Guia do frete")
        self.say(self.reviewer, "Revise os preços", title="Preços da loja")
        shelf = uuid.uuid4().hex
        page = self.call("file", operation="folder", id=shelf, name="Entregas", agent=self.writer["id"])
        guide = next(file["id"] for file in page["files"] if file["name"] == "guia-do-frete.md")
        self.call("file", operation="move", ids=[guide], folder=shelf)
        self.call("start-task", workspace=home, agent=self.writer["id"], prompt="Resuma as vendas da semana", mode="read-only",
                  chat=uuid.uuid4().hex, request=uuid.uuid4().hex, files=[])
        self.call("notebook", op="create-folder", name="Ideias")
        self.call("notebook", op="record", id=uuid.uuid4().hex + ".md", title="Reunião", text="- [ ] Fechar o frete\n- [x] Rever os preços", pinned=True)

    def close(self):
        for child in self.children:
            with contextlib.suppress(OSError):
                child.kill()
            child.wait(5)


@contextlib.contextmanager
def service(fill=True):
    """Yields the fixture and the address the app receives."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as temp:
        home = Path(temp).resolve()
        with mock.patch.dict(os.environ, {"CODEX_HOME": str(home / "codex"), "CLAUDE_CONFIG_DIR": str(home / "claude")}), \
                mock.patch.object(knowledge_library.brain, "brain_path", return_value=home / "Second Brain"):
            fixture = Fixture(home)
            if fill:
                fixture.fill()
            server = editor_server.LocalHTTPServer(("127.0.0.1", 0), None)
            server.RequestHandlerClass = editor_server.make_handler(fixture.state, server.server_port)
            threading.Thread(target=server.serve_forever, daemon=True).start()
            try:
                yield fixture, f"http://127.0.0.1:{server.server_port}/#token={fixture.state.token}"
            finally:
                server.shutdown()
                server.server_close()
                fixture.close()
                fixture.state.account_manager.close()
                fixture.state.opus_account.close()
