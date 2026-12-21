"""The real native app living in the background: hidden start, one window, reconnection and giving way."""
import ctypes
from ctypes import wintypes
import json
import os
from pathlib import Path
import secrets
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
from agent_workspace import AgentWorkspace

EXE = Path(os.environ.get("OPUS_NATIVE_EXE", str(ROOT / "native-desktop/bin/Release/net10.0-windows/Alvis.exe")))
WM_CLOSE = 0x10


def windows(pid):
    """Visible top-level windows of one process that are not minimized."""
    user, found = ctypes.windll.user32, []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def visit(handle, _):
        owner = wintypes.DWORD()
        user.GetWindowThreadProcessId(handle, ctypes.byref(owner))
        title = ctypes.create_unicode_buffer(64)
        user.GetWindowTextW(handle, title, 64)
        if owner.value == pid and title.value == "Alvis" and user.IsWindowVisible(handle) and not user.IsIconic(handle):
            found.append(handle)
        return True

    user.EnumWindows(visit, 0)
    return found


@unittest.skipUnless(os.name == "nt" and EXE.exists(), "Build the native Windows app before this test")
class NativeBackgroundTest(unittest.TestCase):
    def wait(self, check, message, seconds=25):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            if check():
                return
            time.sleep(.1)
        self.fail(message)

    def service(self, workspace, address):
        token, seen = secrets.token_urlsafe(20), []

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *_): pass

            def respond(self, data):
                body = json.dumps({"ok": True, **data}).encode()
                self.send_response(200)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)

            def allowed(self):
                if self.headers.get("X-Coding-Opus-Token") == token:
                    seen.append(self.path)
                    return True
                self.send_error(401)

            def do_GET(self):
                if self.allowed():
                    self.respond({})

            def do_POST(self):
                data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
                if self.allowed():
                    self.respond(workspace.action(data) if self.path == "/api/agent-workspace" else {})

        server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        address.write_text(json.dumps({"url": f"http://127.0.0.1:{server.server_port}/#token={token}"}), encoding="utf-8")
        return server, seen

    def test_background_life(self):
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as temp:
            home = Path(temp)
            workspace = AgentWorkspace(home / "policy.json", launch=lambda *_: None)
            address, behavior = home / "address.json", home / "behavior.json"
            behavior.write_text('{"background":true,"explained":true}', encoding="utf-8")
            stub = home / "service.py"
            stub.write_text(f"print(open({str(address)!r}, encoding='utf-8').read())", encoding="utf-8")
            launcher = home / "launcher.json"
            launcher.write_text(json.dumps({"python": sys.executable, "script": str(stub), "policy": "policy.json"}), encoding="utf-8")
            options = ["--launcher", str(launcher), "--behavior-file", str(behavior)]
            server, seen = self.service(workspace, address)
            newer = home / "newer"
            shutil.copytree(EXE.parent, newer)
            started = []

            def run(exe, *extra):
                started.append(subprocess.Popen([str(exe), *options, *extra]))
                return started[-1]

            try:
                app = run(EXE, "--background")
                self.wait(lambda: seen.count("/api/ping") > 1, "The hidden app did not start working")
                self.assertEqual(windows(app.pid), [], "Starting with Windows must not open the window")
                self.assertEqual(run(EXE, "--background").wait(20), 0)
                self.assertEqual(windows(app.pid), [], "A second sign-in start must stay quiet")
                self.assertEqual(run(EXE).wait(20), 0, "Opening again must not create another window")
                self.wait(lambda: windows(app.pid), "Opening again did not bring the window back")

                ctypes.windll.user32.PostMessageW(wintypes.HWND(windows(app.pid)[0]), WM_CLOSE, 0, 0)
                self.wait(lambda: not windows(app.pid), "Closing did not hide the window")
                self.assertIsNone(app.poll(), "Closing must keep the app running")

                server.shutdown()
                server.server_close()
                server, seen = self.service(workspace, address)
                self.wait(lambda: seen.count("/api/ping") > 1, "The app did not find the restarted service", 60)

                other = run(newer / EXE.name)
                self.assertEqual(app.wait(25), 0, "The hidden older version did not give way")
                self.wait(lambda: windows(other.pid), "The newer version did not open")
            finally:
                for process in started:
                    if process.poll() is None:
                        process.kill()
                    process.wait(10)
                server.shutdown()
                server.server_close()


if __name__ == "__main__":
    unittest.main()
