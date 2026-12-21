import base64
import json
from pathlib import Path
import sys
import tempfile
import time
import unittest
import urllib.error
import urllib.request

sys.path[:0] = [str(Path(__file__).resolve().parent), str(Path(__file__).resolve().parents[1] / "skills/coding/scripts")]
from fake_supabase import KEY, FakeSupabase
from opus_account import SERVICE, OpusAccount, project

SQL = SERVICE.with_suffix(".sql")


def browser(url):
    """What the browser does with the link: follows it back to this computer."""
    try:
        with urllib.request.urlopen(url, timeout=10) as reply:
            return reply.read().decode()
    except urllib.error.HTTPError as error:
        error.close()
        return str(error.code)


class OpusAccountTest(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="opus-conta-", ignore_cleanup_errors=True)
        self.addCleanup(temporary.cleanup)
        self.home = Path(temporary.name)
        self.cloud = FakeSupabase()
        self.addCleanup(self.cloud.close)

    def open(self, name="pc", ready=True):
        account = OpusAccount(self.home / name, {"url": self.cloud.url, "key": KEY} if ready else {})
        self.addCleanup(account.close)
        return account

    def good(self, account, action, **body):
        result = account.action({"action": action, **body})
        self.assertTrue(result["ok"], result)
        return result

    def bad(self, account, action, **body):
        result = account.action({"action": action, **body})
        self.assertFalse(result["ok"], result)
        return result["error"]

    def until(self, account, state):
        for _ in range(200):
            login = account.state()["login"]
            if login["state"] == state:
                return login
            time.sleep(.02)
        self.fail(account.state())

    def enter(self, account, email="pessoa@example.com"):
        self.good(account, "email", email=email)
        browser(self.cloud.mail[-1]["link"])
        self.until(account, "complete")
        return self.good(account, "refresh")

    def test_service_comes_with_the_app_and_only_with_the_public_key(self):
        account = self.open(ready=False)
        self.assertFalse(account.state()["configured"])
        self.assertIn("ainda não foram abertas", self.bad(account, "email", email="a@example.com"))
        role = base64.urlsafe_b64encode(json.dumps({"role": "service_role"}).encode()).decode().rstrip("=")
        for secret in ("sb_secret_" + "b" * 24, f"aaaaaaaaaa.{role}.bbbbbbbbbb"):
            account.named = {"url": self.cloud.url, "key": secret}
            self.assertFalse(account.state()["configured"])
            self.bad(account, "methods")
        self.assertEqual(self.cloud.asked, [])  # a secret key never leaves
        kept = json.loads(SERVICE.read_text(encoding="utf-8"))
        self.assertEqual(set(kept), {"url", "key"})
        self.assertEqual(bool(kept["url"]), bool(kept["key"]))
        if kept["key"]:
            self.assertIsNotNone(OpusAccount(self.home / "app").service())
        account = self.open()
        self.cloud.outside = {"google", "azure", "gitlab"}
        self.assertEqual(self.good(account, "methods")["methods"], {"email": True, "google": True, "azure": True, "github": False, "apple": False, "discord": False})

    def test_creating_is_different_from_entering(self):
        account = self.open()
        self.assertIn("Não existe uma conta", self.bad(account, "email", email="a@example.com", create=False))
        self.assertFalse(account.busy())
        self.assertEqual(self.cloud.mail, [])
        self.enter(account, "a@example.com")
        self.good(account, "leave")
        self.good(account, "email", email="a@example.com", create=False)
        browser(self.cloud.mail[-1]["link"])
        self.until(account, "complete")
        self.assertEqual(len(self.cloud.users), 1)

    def test_other_logins(self):
        self.cloud.outside = {"google", "azure", "github", "apple", "discord"}
        for name in sorted(self.cloud.outside):
            with self.subTest(name):
                account = self.open(name)
                browser(self.good(account, "outside", provider=name)["login"]["url"])
                self.until(account, "complete")
                self.assertEqual(account.state()["user"]["email"], name + "@example.com")
        self.assertIn("Escolha", self.bad(self.open("outro"), "outside", provider="gitlab"))

    def test_address_of_the_project(self):
        self.assertEqual(project("https://supabase.com/dashboard/project/abcdefghijklmnopqrst/settings/api-keys"), "https://abcdefghijklmnopqrst.supabase.co")
        self.assertEqual(project("abcdefghijklmnopqrst.supabase.co/rest/v1/"), "https://abcdefghijklmnopqrst.supabase.co")
        for wrong in ("http://example.com", "", "https://user:pass@example.com", "ftp://example.com"):
            with self.subTest(wrong), self.assertRaises(Exception):
                project(wrong)

    def test_link_from_the_email_enters_and_no_key_reaches_the_window(self):
        account = self.open()
        waiting = self.good(account, "email", email=" pessoa@example.com ")["login"]
        self.assertEqual((waiting["state"], waiting["email"], waiting["url"]), ("pending", "pessoa@example.com", ""))
        self.assertTrue(account.busy())
        self.assertIn("Login concluído", browser(self.cloud.mail[-1]["link"]))
        self.until(account, "complete")
        state = self.good(account, "refresh")
        self.assertEqual((state["signedIn"], state["user"]["email"], state["user"]["since"]), (True, "pessoa@example.com", "2026-12-01T12:00:00Z"))
        self.assertEqual([(one["here"], bool(one["name"])) for one in state["devices"]], [(True, True)])
        shown = json.dumps(state) + json.dumps(account.state())
        self.assertNotIn("acesso-", shown)
        self.assertNotIn("renova-", shown)
        if sys.platform == "win32":
            for file in self.home.rglob("*"):
                if file.is_file():
                    self.assertNotIn(b"renova-", file.read_bytes(), file)
        self.assertTrue(self.open("pc").state()["signedIn"])  # after restarting
        self.assertIn("já entrou", self.bad(account, "outside", provider="google"))

    def test_google_and_the_way_back(self):
        account = self.open()
        login = self.good(account, "outside", provider="google")["login"]
        self.assertTrue(login["url"].startswith(self.cloud.url + "/auth/v1/authorize?provider=google"))
        door = account.entry.back
        self.assertEqual(browser(door.rsplit("/", 1)[0] + "/outra?code=roubado"), "404")
        browser(login["url"])
        self.until(account, "complete")
        self.assertEqual(account.state()["user"]["name"], "Pessoa do Google")

    def test_a_code_made_for_someone_else_is_refused(self):
        account = self.open()
        self.good(account, "outside", provider="google")
        stranger = self.cloud.flow({"code_challenge": "x", "code_challenge_method": "s256", "redirect_to": account.entry.back}, "outro@example.com")
        browser(account.entry.back + "?code=" + stranger)
        self.assertIn("não pertence", self.until(account, "error")["error"])
        self.assertFalse(account.state()["signedIn"])

    def test_code_typed_by_hand(self):
        account = self.open()
        self.good(account, "email", email="a@example.com")
        self.assertIn("só com números", self.bad(account, "code", code="abc"))
        self.assertIn("não aceitou", self.bad(account, "code", code="0000000"))
        self.assertEqual(account.state()["login"]["state"], "pending")
        code = self.cloud.mail[-1]["code"]
        self.assertTrue(self.good(account, "code", code=f"{code[:3]} {code[3:]}")["signedIn"])
        self.assertFalse(account.busy())

    def test_problems_are_explained(self):
        account = self.open()
        self.assertIn("Confira o e-mail", self.bad(account, "email", email="sem-arroba"))
        self.cloud.allowed = []
        self.assertIn("só atende quem faz parte do projeto", self.bad(account, "email", email="a@example.com"))
        self.assertIsNone(account.state()["login"])
        self.cloud.allowed = None
        self.good(account, "email", email="a@example.com")
        link = self.cloud.mail[-1]["link"]
        self.cloud.codes.clear()
        self.assertIn("O login não foi feito", browser(link))
        self.assertIn("expirou", self.until(account, "error")["error"])
        self.good(account, "email", email="a@example.com")
        self.assertEqual(self.good(account, "cancel")["login"]["state"], "cancelled")

    def test_remove_device_cannot_restore_by_refresh(self):
        first, second, third = self.open(), self.open("other"), self.open("elsewhere")
        self.enter(first)
        self.enter(second)
        self.enter(third, "another@example.com")
        for bad in [first.session()["device"], third.session()["device"], "x&other=true", None]:
            self.bad(first, "remove-device", device=bad)
        self.assertEqual(len(self.cloud.devices), 3)
        second_id = second.session()["device"]
        self.assertEqual(len(self.good(first, "remove-device", device=second_id)["devices"]), 1)
        self.assertIn("encerrada", self.bad(second, "refresh"))
        self.assertFalse(second.session())
        self.assertNotIn(second_id, self.cloud.devices)
        self.assertEqual(len(self.cloud.devices), 2)
        self.assertIsNotNone(first.session())
        self.enter(second)
        self.assertNotEqual(second.session()["device"], second_id)

    def test_devices_and_leaving_the_others(self):
        first, second = self.open("pc"), self.open("notebook")
        self.enter(first)
        self.enter(second)
        self.enter(self.open("alheio"), "outra@example.com")
        self.assertEqual(len(self.good(first, "refresh")["devices"]), 2)
        self.assertEqual([one["here"] for one in self.good(first, "leave-others")["devices"]], [True])
        self.assertEqual(len(self.cloud.devices), 2)  # the other person keeps theirs
        self.assertIn("foi encerrada", self.bad(second, "refresh"))
        state = second.state()
        self.assertEqual((state["signedIn"], state["ended"]), (False, "pessoa@example.com"))
        self.enter(second)
        self.assertEqual(second.state()["ended"], "")

    def test_renews_the_session_and_keeps_it_without_internet(self):
        account = self.open()
        self.enter(account)
        kept = account.session()
        account.keys.save("sessao", {**kept, "until": 0})
        self.good(account, "refresh")
        self.assertNotEqual(account.session()["refresh"], kept["refresh"])
        account.keys.save("sessao", {**account.session(), "until": 0})
        self.cloud.down = True
        self.assertIn("não respondeu", self.bad(account, "refresh"))
        self.assertTrue(account.state()["signedIn"])
        self.assertFalse(self.good(account, "leave")["signedIn"])  # leaving works without internet too

    def test_a_login_on_its_way_does_not_enter_after_leaving(self):
        account = self.open()
        self.good(account, "email", email="a@example.com")
        entry = account.entry
        browser(self.cloud.mail[-1]["link"])
        self.good(account, "leave")
        time.sleep(.5)
        if entry.state == "complete":  # it entered before leaving
            self.skipTest("the login was faster")
        self.assertEqual((entry.state, account.state()["signedIn"], self.cloud.sessions), ("cancelled", False, {}))

    def test_name_table_and_leaving(self):
        account = self.open()
        self.cloud.table = False
        state = self.enter(account)
        self.assertEqual((state["devices"], state["devicesMissing"]), (None, True))
        self.cloud.table = True
        self.assertEqual(self.good(account, "rename", name="  Nome   Novo ")["user"]["name"], "Nome Novo")
        self.assertIn("até 80", self.bad(account, "rename", name="x" * 81))
        self.good(account, "refresh")
        self.assertEqual(self.good(account, "leave")["user"], None)
        self.assertEqual((self.cloud.sessions, self.cloud.devices), ({}, {}))

    def test_the_newest_look_follows_the_account(self):
        first, second = self.open("pc"), self.open("notebook")
        self.enter(first)
        self.enter(second)
        self.enter(self.open("alheio"), "outra@example.com")
        dark = {"theme": "dark", "accent": "#4096AF", "palette": "black", "scale": "1.1", "chatFont": "Georgia", "code": "Consolas", "outra": "x", "changed": "y"}

        def sync(account, values, changed=""):
            return self.good(account, "appearance", appearance=values, changed=changed)["appearance"]

        sent = sync(first, dark, "2026-12-15T10:00:00.000Z")
        self.assertEqual((sent["from"], sent["values"]), ("here", {k: dark[k] for k in ("theme", "palette", "scale", "chatFont", "code")}))
        stored = next(iter(self.cloud.preferences.values()))["appearance"]
        self.assertEqual(set(stored), {"theme", "palette", "scale", "chatFont", "code"})
        stored.update(accent="graphite", palette="warm")  # an older desktop, with a background that no longer exists
        got = sync(second, {"theme": "light"})  # never chosen here: the account wins
        self.assertEqual(got["values"], {k: v for k, v in sent["values"].items() if k != "palette"})
        self.assertEqual((got["from"], got["values"]["theme"], got["changed"]), ("account", "dark", "2026-12-15T10:00:00+00:00"))
        self.assertEqual(sync(second, got["values"], got["changed"])["from"], "account")  # the same moment changes nothing
        newer = sync(second, {"theme": "light"}, "2026-12-15T11:00:00Z")
        self.assertEqual(newer["from"], "here")
        self.assertEqual(sync(first, dark, "2026-12-15T10:00:00Z")["values"], {"theme": "light"})
        self.assertEqual(len(self.cloud.preferences), 1)  # the other person has none until choosing one
        other = self.open("alheio")
        self.assertEqual(sync(other, {})["values"], None)

    def test_background_palette_without_accent(self):
        from opus_account import look
        for key, palette in (("palette", "neutral"), ("palette", "black"), ("paletteLight", "neutral"), ("paletteLight", "warm")):
            self.assertEqual(look({key: palette, "accent": "#CC8844"}), {key: palette})
        self.assertEqual(look({"palette": "warm", "paletteLight": "black"}), {})  # each one belongs to the other theme
        for invalid in ("warm", "#232323", "blue", 1, ["neutral"], None):
            self.assertEqual(look({"palette": invalid, "accent": "graphite"}), {})

    def test_look_without_the_table_or_the_account(self):
        account = self.open()
        self.assertIn("Entre na sua conta", self.bad(account, "appearance", appearance={"theme": "dark"}))
        self.cloud.table = False
        self.enter(account)
        self.assertTrue(self.good(account, "appearance", appearance={"theme": "dark"})["appearance"]["missing"])

    def test_file_delivery_is_bound_to_active_account(self):
        from unittest.mock import patch
        account = self.open()
        actor = self.enter(account)["user"]["id"]
        with patch.object(account, "mine", return_value={"items": []}) as rpc:
            self.bad(account, "team-files", op="news", actor="other")
            self.bad(account, "team-files", op="execute", actor=actor)
            rpc.assert_not_called()
            self.good(account, "team-files", op="list", actor=actor, team="a", path="private")
            rpc.assert_called_once_with("/rest/v1/rpc/alvis_files", {"req": {"actor": actor, "team": "a", "op": "list"}})
            rpc.return_value = {"error": "Arquivo indisponível"}
            self.assertIn("indisponível", self.bad(account, "team-files", op="get", actor=actor))

    def test_team_copy_is_explicit_complete_and_private(self):
        from unittest.mock import patch
        account = self.open()
        self.assertIn("Entre", self.bad(account, "teams", op="list"))
        actor = self.enter(account)["user"]["id"]
        root = self.home / "notes"
        for name in ("00-Inbox", "memory", ".hidden"):
            (root / name).mkdir(parents=True)
            (root / name / "a.md").write_text("Texto", encoding="utf8")
        (root / "b.md").write_text("Outra", encoding="utf8")
        (root / "ignore.txt").write_text("Oculto", encoding="utf8")
        sent = []
        def request(path, data):
            self.assertEqual(path, "/rest/v1/rpc/alvis_teams")
            item = data["req"]
            self.assertEqual(item["actor"], actor)
            sent.append(item)
            return {"batch": "one"}
        team = {"team": "first", "actor": actor}
        with patch("knowledge_library.brain.brain_path", return_value=root), patch.object(account, "mine", request):
            self.bad(account, "teams", op="preview", team="first", actor="other")
            plan = self.good(account, "teams", op="preview", **team)
            self.assertEqual(plan["count"], 2)
            self.assertNotIn("Texto", str(plan))
            self.assertEqual(sent, [])
            self.bad(account, "teams", op="copy", token=plan["token"], actor=actor, team="other")
            plan = self.good(account, "teams", op="preview", **team)
            self.good(account, "teams", op="copy", token=plan["token"], **team)
            self.bad(account, "teams", op="copy", token=plan["token"], **team)
            self.assertEqual([r["op"] for r in sent], ["begin", "upload", "publish"])
            self.assertEqual(sorted(n["path"] for n in sent[1]["notes"]), ["00-Inbox/a.md", "b.md"])
            self.assertEqual(sent[-1]["count"], 2)
            plan = self.good(account, "teams", op="preview", **team)
            (root / "b.md").write_text("mudou", encoding="utf8")
            self.bad(account, "teams", op="copy", token=plan["token"], **team)
            self.assertEqual(sent[-1]["op"], "abort")
            self.assertEqual((root / "b.md").read_text(encoding="utf8"), "mudou")

    def test_sql_protects_each_account(self):
        sql = " ".join(SQL.read_text(encoding="utf-8").split())
        for part in ("enable row level security", "revoke all on public.devices from anon", "revoke all on public.preferences from anon", "using ((select auth.uid()) = user_id)", "with check ((select auth.uid()) = user_id)"):
            self.assertIn(part, sql)
        self.assertEqual(sql.count("enable row level security"), 2)


if __name__ == "__main__":
    unittest.main()
