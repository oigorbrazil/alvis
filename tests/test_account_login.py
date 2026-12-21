import base64
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "skills/coding/scripts"))
import account_management as accounts
import orchestrate


def signed(claims):
    body = base64.urlsafe_b64encode(json.dumps(claims).encode()).decode().rstrip("=")
    return f"cabecalho.{body}.assinatura"


class AccountLoginTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="opus-account-login-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.policy = self.root / "policy.json"
        self.asked = []
        self.manager = accounts.AccountManager(self.policy, starter=self.start, checker=self.check)
        self.addCleanup(self.manager.close)
        self.answers = {"claude": {"authenticated": True, "email": "a@example.com", "plan": "max"}, "codex": {"authenticated": False, "email": None},
                        "agy": {"authenticated": True, "plan": "Google · cota semanal"}}

    def start(self, provider, home):
        return subprocess.Popen([sys.executable, "-c", "import sys; sys.exit(0 if sys.stdin.readline().strip() == 'certo' else 1)"],
                                stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE)

    def check(self, provider, home):
        self.asked.append((provider, home))
        answer = self.answers[provider]
        if isinstance(answer, Exception):
            raise answer
        return dict(answer)

    def test_claude_describes_the_login_without_repeating_the_address(self):
        value = {"loggedIn": True, "email": "a@example.com", "orgName": "a@example.com's Organization", "orgId": "org-1",
                 "subscriptionType": "max", "planTier": "max_5x", "loginExpiresAt": None, "authMethod": "claude.ai"}
        self.assertEqual(accounts.claude_details(value), {"email": "a@example.com", "plan": "max_5x", "organization": None,
                                                         "id": "org-1", "until": None, "method": "claude.ai"})
        self.assertEqual(accounts.claude_details({**value, "orgName": "Estúdio", "planTier": None})["organization"], "Estúdio")
        self.assertEqual(accounts.claude_details({**value, "planTier": 5})["plan"], "max")

    def test_codex_shows_claims_and_never_a_token(self):
        token = signed({"email": "b@example.com", "name": "Bia", "auth_time": 1796000000, "https://api.openai.com/auth": {
            "chatgpt_plan_type": "plus", "chatgpt_account_id": "conta-1", "chatgpt_subscription_active_until": "2027-01-08T00:00:00+00:00",
            "organizations": [{"title": "Outra"}, {"title": "Estúdio", "is_default": True}]}})
        (self.root / "auth.json").write_text(json.dumps({"tokens": {"id_token": token, "access_token": "segredo-a", "refresh_token": "segredo-r"}}), encoding="utf-8")
        found = accounts.codex_details(self.root)
        self.assertEqual((found["email"], found["name"], found["plan"], found["organization"], found["id"]),
                         ("b@example.com", "Bia", "plus", "Estúdio", "conta-1"))
        self.assertTrue(found["since"].startswith("2026-11-3"), found["since"])
        self.assertEqual(found["paidUntil"], "2027-01-08T00:00:00+00:00")
        self.assertNotIn("segredo", json.dumps(found))
        self.assertNotIn(token, json.dumps(found))

    def test_codex_survives_a_missing_or_strange_file(self):
        for text in (None, "", "[]", "{}", '{"tokens": null}', '{"tokens": {"id_token": "a"}}', json.dumps({"tokens": {"id_token": signed([1])}})):
            with self.subTest(text=text):
                if text is not None:
                    (self.root / "auth.json").write_text(text, encoding="utf-8")
                self.assertEqual(accounts.codex_details(self.root), {"email": None})
        (self.root / "auth.json").write_text(json.dumps({"tokens": {"id_token": signed({"email": 4, "auth_time": True, "https://api.openai.com/auth": "x"})}}), encoding="utf-8")
        found = accounts.codex_details(self.root)
        self.assertEqual({key for key, value in found.items() if value}, set())

    def test_details_are_kept_for_a_minute_and_say_what_is_missing(self):
        first = self.manager.action({"action": "details"})
        self.assertTrue(first["ok"])
        self.assertEqual(first["details"]["claude"]["default"], {"state": "in", "email": "a@example.com", "plan": "max"})
        self.assertEqual(first["details"]["codex"]["default"]["state"], "out")
        self.assertEqual(first["details"]["agy"]["default"], {"state": "in", "plan": "Google · cota semanal"})
        self.manager.action({"action": "details"})
        self.assertEqual(len(self.asked), 3)  # Claude, Codex and the one login of Antigravity, once each
        self.answers = {"claude": orchestrate.PlanError("executable not found"), "codex": subprocess.TimeoutExpired("codex", 15)}
        again = self.manager.action({"action": "details", "force": True})["details"]
        self.assertEqual((again["claude"]["default"], again["codex"]["default"]), ({"state": "missing"}, {"state": "unknown"}))

    def test_a_login_names_itself_and_becomes_the_one_in_use(self):
        for wanted in ("conta-1", "conta-2"):
            started = self.manager.action({"action": "add", "provider": "claude"})
            self.assertTrue(started["ok"], started)
            job = started["logins"][0]
            self.assertEqual((job["name"], job["state"]), (wanted, "pending"))
            with self.manager.lock:
                self.manager.jobs["claude"]["needsCode"] = True
            for _ in range(100):
                if self.manager.jobs["claude"]["process"]:
                    break
                time.sleep(.05)
            self.assertTrue(self.manager.action({"action": "input", "provider": "claude", "loginId": job["id"], "code": "certo"})["ok"])
            self.manager.jobs["claude"]["thread"].join(15)
            state = self.manager.action({"action": "state"})
            self.assertEqual(state["logins"][0]["state"], "complete")
            self.assertEqual(state["selected"]["claude"], wanted)
        with mock.patch.object(self.manager, "starter", side_effect=AssertionError):
            self.assertEqual(self.manager.action({"action": "add", "provider": "claude", "name": "Nome Ruim"}), {"ok": False, "error": "invalid-name"})


if __name__ == "__main__":
    unittest.main()
