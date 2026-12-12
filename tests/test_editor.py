"""The local app: one self-contained page served on 127.0.0.1."""

import json
import os
import re
import subprocess
import sys
import tempfile
import time
import unittest
import urllib.error
import urllib.request
from pathlib import Path

# Tests read the generic playbooks, not the personal default the skill ships.
os.environ.setdefault("CODING_OPUS_BUNDLED_PLAYBOOKS", str(Path(__file__).resolve().parent / "fixtures" / "playbooks.yaml"))
os.environ.setdefault("CODING_OPUS_TERMINALS", "0")

ROOT = Path(__file__).resolve().parent.parent
SCRIPT = ROOT / "skills" / "coding" / "scripts" / "editor_server.py"
PAGE = ROOT / "skills" / "coding" / "assets" / "editor.html"
BUNDLED = Path(os.environ["CODING_OPUS_BUNDLED_PLAYBOOKS"])


class EditorPageTest(unittest.TestCase):
    def test_page_is_one_file_without_external_resources(self):
        page = PAGE.read_text(encoding="utf-8")
        self.assertIn('<div id="root">', page)
        self.assertNotRegex(page, r'<script[^>]+src=')
        self.assertNotRegex(page, r'<link[^>]+href=(?!["\']data:)')
        # The page talks only to the server that served it, through relative /api paths.
        self.assertNotRegex(page, r'fetch\(\s*["\']https?://')
        self.assertIn("/api/library", page)
        self.assertNotIn("/api/playbooks", page)
        self.assertNotIn("/api/remote", page)


class EditorServerTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="coding-opus-editor-")
        self.root = Path(self.temp.name)
        self.policy = self.root / "coding-opus-orchestrate.json"
        self.copy = self.root / "coding-opus-playbooks.yaml"
        self.env = {**os.environ, "CODING_OPUS_POLICY": str(self.policy), "CODING_OPUS_HOME": str(self.root)}
        self.env.pop("CODING_OPUS_PLAYBOOKS", None)
        self.pids = []

    def tearDown(self):
        for pid in self.pids:
            try:
                if os.name == "nt":
                    subprocess.run(["taskkill", "/PID", str(pid), "/F"], capture_output=True)
                else:
                    os.kill(pid, 9)
            except OSError:
                pass
        self.temp.cleanup()

    def start(self):
        result = subprocess.run([sys.executable, str(SCRIPT), "--launch", "--no-open"], env=self.env,
                                capture_output=True, text=True, encoding="utf-8", timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.pids.append(payload["pid"])
        self.assertFalse(payload["opened"])
        match = re.fullmatch(r"(http://127\.0\.0\.1:\d+)/#token=(\S+)", payload["url"])
        self.assertIsNotNone(match, payload["url"])
        return match.group(1), match.group(2), payload

    def request(self, base, path, token=None, body=None, host=None):
        data = json.dumps(body).encode("utf-8") if body is not None else None
        request = urllib.request.Request(base + path, data=data, method="POST" if data else "GET")
        request.add_header("Content-Type", "application/json")
        if token is not None:
            request.add_header("X-Coding-Opus-Token", token)
        if host is not None:
            request.add_header("Host", host)
        try:
            with urllib.request.urlopen(request, timeout=10) as response:
                return response.status, response.read()
        except urllib.error.HTTPError as error:
            return error.code, error.read()

    def test_serves_the_page_and_guards_the_api_with_token_and_host(self):
        base, token, _ = self.start()
        status, page = self.request(base, "/")
        self.assertEqual(status, 200)
        self.assertEqual(page, PAGE.read_bytes())
        self.assertEqual(self.request(base, "/api/library")[0], 401)
        self.assertEqual(self.request(base, "/api/library", token="wrong")[0], 401)
        self.assertEqual(self.request(base, "/api/library", token=token, host="evil.example:80")[0], 403)
        self.assertEqual(self.request(base, "/api/ping", token=token)[0], 200)
        self.assertEqual(self.request(base, "/api/agent-usage")[0], 401)
        self.assertEqual(self.request(base, "/api/agent-usage", token=token, host="evil.example:80")[0], 403)

    def test_app_preferences_are_authenticated_and_reject_invalid_updates(self):
        self.env['LOCALAPPDATA'] = str(self.root / 'local-app-data')
        self.env['XDG_CONFIG_HOME'] = str(self.root / 'config-home')
        base, token, _ = self.start()
        self.assertEqual(self.request(base, '/api/app-preferences')[0], 401)
        status, _ = self.request(base, '/api/app-preferences', token=token,
                                 body={'theme': 'dark', 'notifications': False})
        self.assertEqual(status, 200)
        status, data = self.request(base, '/api/app-preferences', token=token)
        self.assertEqual(json.loads(data)['theme'], 'dark')
        self.assertFalse(json.loads(data)['notifications'])
        self.assertEqual(self.request(base, '/api/app-preferences', token=token,
                                     body={'theme': 'light', 'notifications': 'invalid'})[0], 400)
        self.assertEqual(json.loads(self.request(base, '/api/app-preferences', token=token)[1])['theme'], 'dark')

    def test_starts_when_the_token_begins_with_a_hyphen(self):
        # token_urlsafe starts with "-" about once in 64 launches; argparse must not read it as an option.
        sys.path.insert(0, str(SCRIPT.parent))
        import editor_server
        from unittest import mock
        with mock.patch("secrets.token_urlsafe", return_value="-" + "a" * 31):
            payload = editor_server.launch(self.policy, open_browser=False)
        self.pids.append(payload["pid"])
        self.assertIn("#token=-aaa", payload["url"])
        base = payload["url"].split("/#")[0]
        self.assertEqual(self.request(base, "/api/ping", token="-" + "a" * 31)[0], 200)

    def test_automations_start_locally_without_the_remote_routes(self):
        base, token, _ = self.start()
        for path in ("/api/remote", "/api/remote/open"):
            with self.subTest(path=path):
                self.assertEqual(self.request(base, path, token)[0], 404)
                self.assertEqual(self.request(base, path, token, {"action": "start"})[0], 404)

        def automation(body=None):
            status, result = self.request(base, "/api/automations", token, body)
            self.assertEqual(status, 200)
            result = json.loads(result)
            self.assertTrue(result["ok"], result)
            return result

        self.assertFalse(automation()["running"])
        folder = self.root / "project"
        folder.mkdir()
        result = automation({"action": "create", "data": {
            "name": "Test local scheduler", "prompt": "Review", "agent": "codex",
            "projects": [str(folder)], "enabled": False,
        }})
        automation_id = result["automations"][0]["id"]
        folder.rmdir()  # The queue is exercised without starting a real agent.
        sys.path.insert(0, str(SCRIPT.parent))
        from automations import Automations
        from automation_service import scheduler_lock, stop
        from remote_jobs import task_store_home
        home = task_store_home(self.policy)
        Automations(home).request_run(automation_id)
        try:
            self.assertTrue(automation({"action": "start-scheduler"})["running"])
            deadline = time.monotonic() + 8
            while time.monotonic() < deadline:
                runs = automation({"action": "runs", "id": automation_id})["runs"]
                if runs[0]["status"] == "skipped_unavailable":
                    break
                time.sleep(.1)
            self.assertEqual([item["status"] for item in runs], ["skipped_unavailable"])
            self.assertFalse(automation({"action": "stop-scheduler"})["running"])
        finally:
            stop(home)
            deadline = time.monotonic() + 4
            while time.monotonic() < deadline:
                with scheduler_lock(home) as acquired:
                    if acquired:
                        break
                time.sleep(.1)

    def test_lists_the_agent_clis_on_the_computer(self):
        base, token, _ = self.start()
        self.assertEqual(self.request(base, "/api/clis")[0], 401)
        body = json.loads(self.request(base, "/api/clis", token=token)[1])
        self.assertTrue(body["ok"], body)
        ids = [cli["id"] for cli in body["clis"]]
        self.assertEqual(ids[:4], ["codex", "claude", "agy", "kimi"])
        self.assertIn("gemini", ids)
        self.assertEqual({cli["kind"] for cli in body["clis"]}, {"builtin", "custom"})

    def test_lists_the_models_each_provider_offers(self):
        codex_home = self.root / "codex"
        codex_home.mkdir()
        (codex_home / "models_cache.json").write_text(json.dumps({"models": [
            {"slug": "gpt-9-sol", "visibility": "list", "description": "Latest workhorse."},
            {"slug": "gpt-8-sol", "visibility": "list", "upgrade": {"model": "gpt-9-sol"}},
            {"slug": "internal-review", "visibility": "hide"},
        ]}), encoding="utf-8")
        self.env["CODEX_HOME"] = str(codex_home)
        base, token, _ = self.start()
        self.assertEqual(self.request(base, "/api/models")[0], 401)
        body = json.loads(self.request(base, "/api/models", token=token)[1])
        self.assertTrue(body["ok"], body)
        codex = body["catalog"]["providers"]["codex"]
        self.assertEqual(codex[:2], [
            {"id": "gpt-9-sol", "source": "cli", "description": "Latest workhorse.", "upgrade": None},
            {"id": "gpt-8-sol", "source": "cli", "description": None, "upgrade": "gpt-9-sol"},
        ])
        self.assertNotIn("internal-review", [model["id"] for model in codex])
        self.assertIn("claude-opus-5-5", [model["id"] for model in body["catalog"]["providers"]["claude"]])

    def test_lists_and_orders_accounts(self):
        codex_home = self.root / "codex"
        codex_home.mkdir()
        managed = self.root / "managed" / "home"
        managed.mkdir(parents=True)
        self.env["CODEX_HOME"] = str(codex_home)
        # An account added in Coding Opus (`account add`); Coding Agent accounts are no longer imported.
        (self.root / "coding-opus-accounts.json").write_text(json.dumps({
            "providers": {"codex": [{"name": "work", "home": str(managed)}], "claude": []}, "order": {},
        }), encoding="utf-8")
        base, token, _ = self.start()
        self.assertEqual(self.request(base, "/api/accounts")[0], 401)
        body = json.loads(self.request(base, "/api/accounts", token=token)[1])
        self.assertTrue(body["ok"], body)
        codex = body["accounts"]["providers"]["codex"]
        self.assertEqual([row["name"] for row in codex], ["default", "work"])
        self.assertEqual(codex[0]["from"], "cli")
        status, raw = self.request(base, "/api/accounts/order", token=token,
                                   body={"provider": "codex", "names": ["work", "default"]})
        body = json.loads(raw)
        self.assertEqual(status, 200)
        self.assertEqual([row["name"] for row in body["accounts"]["providers"]["codex"]],
                         ["work", "default"])
        body = json.loads(self.request(base, "/api/accounts/order", token=token,
                                       body={"provider": "codex", "names": ["ghost"]})[1])
        self.assertFalse(body["ok"])
        self.assertIn("unknown: ghost", body["error"])

    def test_legacy_playbook_and_workspace_mutations_are_retired(self):
        base, token, _ = self.start()
        for path in ("/api/playbooks", "/api/playbooks/generate", "/api/workspace"):
            with self.subTest(path=path):
                self.assertEqual(self.request(base, path, token=token, body={"action": "start"})[0], 404)


class SandboxBlockedTest(unittest.TestCase):
    """A sandbox that refuses the local port gets a clear way out, not a traceback."""

    def setUp(self):
        sys.path.insert(0, str(SCRIPT.parent))
        import editor_server

        self.server = editor_server
        temp = tempfile.TemporaryDirectory(prefix="coding-opus-sandbox-")
        self.addCleanup(temp.cleanup)
        self.policy = Path(temp.name) / "coding-opus-orchestrate.json"
        (Path(temp.name) / "editor-server.log").write_text("Old PermissionError from another day\n", encoding="utf-8")

    def child(self, stderr_line, code):
        import subprocess as real
        from unittest import mock

        original = real.Popen

        def fake(command, **options):
            script = f"import sys; sys.stderr.write({stderr_line!r} + '\n'); sys.exit({code})"
            return original([sys.executable, "-c", script], **options)

        return mock.patch("subprocess.Popen", side_effect=fake)

    def test_a_refused_port_probe_explains_the_sandbox(self):
        from unittest import mock

        with mock.patch("socket.socket.bind", side_effect=PermissionError(1, "Operation not permitted")), \
                mock.patch.dict(os.environ, {"CODEX_SANDBOX": "seatbelt"}):
            with self.assertRaises(SystemExit) as raised:
                self.server.launch(self.policy, open_browser=False)
        self.assertIn("sandbox", str(raised.exception.code))
        self.assertIn("network_access", str(raised.exception.code))

    def test_a_server_refused_by_the_sandbox_explains_it(self):
        from unittest import mock

        with self.child("PermissionError: [Errno 1] Operation not permitted", 1), \
                mock.patch.dict(os.environ, {"CODEX_SANDBOX": "", "CODEX_SANDBOX_NETWORK_DISABLED": ""}):
            with self.assertRaises(SystemExit) as raised:
                self.server.launch(self.policy, open_browser=False)
        message = str(raised.exception.code)
        self.assertIn("Abra o app Opus Agent", message)
        self.assertNotIn("network_access", message)

    def test_other_failures_keep_their_own_error(self):
        # Only this launch's output counts: the old PermissionError in the log is ignored.
        with self.child("ValueError: playbooks unreadable", 1):
            with self.assertRaises(SystemExit) as raised:
                self.server.launch(self.policy, open_browser=False)
        message = str(raised.exception.code)
        self.assertIn("did not start", message)
        self.assertIn("playbooks unreadable", message)
        self.assertNotIn("sandbox", message)


if __name__ == "__main__":
    unittest.main()
