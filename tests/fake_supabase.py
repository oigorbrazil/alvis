"""A small Supabase project on this computer: the routes that the Opus account uses, with the rules of the real ones."""
import base64
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import re
import secrets
import threading
from urllib.parse import parse_qs, urlencode, urlsplit

KEY = "sb_publishable_" + "a" * 24


class FakeSupabase:
    def __init__(self):
        self.outside, self.email, self.table, self.down, self.allowed = {"google"}, True, True, False, None
        self.users, self.sessions, self.flows, self.codes, self.mail, self.devices, self.asked = {}, {}, {}, {}, [], {}, []
        self.preferences = {}
        fake = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *_args):
                return

            def answer(self, status, value=None, headers=None):
                body = b"" if value is None else json.dumps(value).encode()
                self.send_response(status)
                for name, text in {"Content-Type": "application/json", "Content-Length": str(len(body)), **(headers or {})}.items():
                    self.send_header(name, text)
                self.end_headers()
                self.wfile.write(body)

            def handle_one(self):
                size = int(self.headers.get("Content-Length") or 0)
                body = json.loads(self.rfile.read(size) or b"{}") if size else {}
                parts = urlsplit(self.path)
                query = {name: values[0] for name, values in parse_qs(parts.query).items()}
                fake.asked.append((self.command, parts.path, query, body))
                if fake.down:
                    return self.answer(503, {})
                if parts.path == "/auth/v1/authorize":  # the browser comes without the key
                    assert query["provider"] in fake.outside and (query["provider"] != "azure" or query["scopes"] == "email"), query
                    return self.back(query["redirect_to"], fake.flow(query, query["provider"] + "@example.com", "Pessoa do " + query["provider"].title()))
                if parts.path == "/auth/v1/verify" and self.command == "GET":
                    flow = fake.codes.pop(query["token"], None)
                    target = query["redirect_to"]
                    if not flow:
                        return self.answer(302, None, {"Location": target + "?" + urlencode({"error": "access_denied", "error_code": "otp_expired"})})
                    return self.back(target, flow)
                if self.headers.get("apikey") != KEY:
                    return self.answer(401, {"message": "Invalid API key"})
                return fake.route(self, parts.path, query, body)

            def back(self, target, flow):
                self.answer(302, None, {"Location": target + "?" + urlencode({"code": flow})})

            do_GET = do_POST = do_PUT = do_PATCH = do_DELETE = handle_one

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.url = f"http://127.0.0.1:{self.server.server_port}"
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def close(self):
        self.server.shutdown()
        self.server.server_close()

    def flow(self, fields, email, name=""):
        assert fields["code_challenge_method"] == "s256"
        assert re.fullmatch(r"http://127\.0\.0\.1:\d+/conta/[\w-]+", fields["redirect_to"]), fields["redirect_to"]
        code = secrets.token_hex(8)
        self.flows[code] = (fields["code_challenge"], email, name)
        return code

    def enter(self, email, name=""):
        user = self.users.setdefault(email, {"id": f"00000000-0000-4000-8000-{len(self.users):012d}", "email": email, "created_at": "2026-12-01T12:00:00Z",
                                             "user_metadata": {"full_name": name} if name else {}})
        return self.issue(user, secrets.token_hex(6))

    def issue(self, user, session):
        access, refresh = "acesso-" + secrets.token_hex(8), "renova-" + secrets.token_hex(8)
        self.sessions[session] = {"user": user, "access": access, "refresh": refresh}
        return {"access_token": access, "refresh_token": refresh, "expires_in": 3600, "token_type": "bearer", "user": user}

    def who(self, handler):
        access = (handler.headers.get("Authorization") or "").removeprefix("Bearer ")
        return next(((key, one) for key, one in self.sessions.items() if one["access"] == access), (None, None))

    def route(self, handler, path, query, body):
        if path == "/auth/v1/settings":
            return handler.answer(200, {"external": {**{name: name in self.outside for name in ("google", "azure", "github", "apple", "discord", "gitlab")}, "email": self.email, "phone": False}, "disable_signup": False})
        if path == "/auth/v1/otp":
            if self.allowed is not None and body["email"] not in self.allowed:
                return handler.answer(400, {"code": 400, "error_code": "email_address_not_authorized", "msg": "Email address not authorized"})
            if not body["create_user"] and body["email"] not in self.users:
                return handler.answer(422, {"code": 422, "error_code": "otp_disabled", "msg": "Signups not allowed for otp"})
            flow, token, code = self.flow({**body, **query}, body["email"]), secrets.token_hex(8), f"{secrets.randbelow(10 ** 6):06d}"
            self.codes[token] = flow
            self.mail.append({"to": body["email"], "code": code, "link": f"{self.url}/auth/v1/verify?" + urlencode({"token": token, "type": "magiclink", "redirect_to": query["redirect_to"]})})
            return handler.answer(200, {})
        if path == "/auth/v1/verify":
            last = next((one for one in reversed(self.mail) if one["to"] == body.get("email")), None)
            if body.get("type") != "email" or not last or last["code"] != body.get("token"):
                return handler.answer(403, {"code": 403, "error_code": "otp_expired", "msg": "Token has expired or is invalid"})
            last["code"] = None
            return handler.answer(200, self.enter(body["email"]))
        if path == "/auth/v1/token" and query["grant_type"] == "pkce":
            challenge, email, name = self.flows.pop(body["auth_code"], (None, "", ""))
            if not challenge:
                return handler.answer(404, {"code": 404, "error_code": "flow_state_not_found"})
            if base64.urlsafe_b64encode(hashlib.sha256(body["code_verifier"].encode()).digest()).rstrip(b"=").decode() != challenge:
                return handler.answer(400, {"code": 400, "error_code": "bad_code_verifier"})
            return handler.answer(200, self.enter(email, name))
        if path == "/auth/v1/token":
            session, one = next(((key, one) for key, one in self.sessions.items() if one["refresh"] == body["refresh_token"]), (None, None))
            return handler.answer(200, self.issue(one["user"], session)) if one else handler.answer(400, {"code": 400, "error_code": "refresh_token_not_found"})
        session, one = self.who(handler)
        if not one:
            return handler.answer(401 if path.startswith("/rest") else 403, {"error_code": "bad_jwt"})
        user = one["user"]
        if path == "/auth/v1/user":
            if handler.command == "PUT":
                user["user_metadata"].update(body["data"])
            return handler.answer(200, user)
        if path == "/auth/v1/logout":
            for key in [key for key, other in self.sessions.items() if other["user"] is user and (key == session) == (query["scope"] == "local")]:
                del self.sessions[key]
            return handler.answer(204)
        if path == "/rest/v1/rpc/alvis_computers":
            return handler.answer(200, {"peers": [], "shared": []})
        if path == "/rest/v1/rpc/alvis_files":
            req = body["req"]
            if req["actor"] != user["id"]:
                return handler.answer(200, {"error": "Conta incorreta"})
            op = req["op"]
            if op == "begin":
                self.parts = []
                return handler.answer(200, {"id": "upload"})
            if op == "put":
                self.parts.append(req["data"])
            if op == "get":
                return handler.answer(200, {"data": self.parts[req["n"]]})
            if op in ("list", "news"):
                return handler.answer(200, {"items": [{"name": "Briefing do projeto.pdf", "id": "pdf", "bytes": 1850450,
                    "sender": "leo", "recipient": user["id"], "expires": "2027-01-07T12:00:00Z", "downloads": 0},
                    {"name": "Referências.zip", "id": "zip", "bytes": 6407500, "sender": "leo", "recipient": user["id"]}]})
            return handler.answer(200, {"ok": True})
        if path == "/rest/v1/rpc/alvis_teams":
            req = body["req"]
            if req["actor"] != user["id"]:
                return handler.answer(200, {"error": "Conta incorreta"})
            team = {"name": "Estúdio", "id": "studio", "owner": True}
            if req["op"] == "list":
                return handler.answer(200, {"teams": [team], "invites": [{"id": "other", "name": "Design", "from": "bia@example.org"}]})
            if req["op"] == "open" and req["team"] == team["id"]:
                return handler.answer(200, {**team, "published": True, "members": [{"id": user["id"], "email": user["email"], "owner": True}, {"id": "leo", "email": "leo@example.org"}],
                                             "notes": [{"id": "agenda", "title": "Planejamento da semana", "path": "Projetos/agenda.md"}, {"id": "ideas", "title": "Ideias da equipe"}]})
            return handler.answer(200, {"error": "Operação inesperada"})
        if path == "/rest/v1/devices":
            if not self.table:
                return handler.answer(404, {"code": "PGRST205", "message": "Could not find the table 'public.devices' in the schema cache"})
            mine = [row for row in self.devices.values() if row["user_id"] == user["id"]]
            if handler.command == "POST":
                assert "resolution=merge-duplicates" in handler.headers["Prefer"] and query["on_conflict"] == "id"
                known = self.devices.get(body["id"])
                if known and known["user_id"] != user["id"]:
                    return handler.answer(403, {"code": "42501", "message": "new row violates row-level security policy"})
                self.devices[body["id"]] = {"created_at": "2026-12-14T12:00:00+00:00", **(known or {}), **body, "user_id": user["id"]}
                return handler.answer(201)
            if handler.command == "PATCH":
                for row in mine:
                    if query["id"] == "eq." + row["id"]:
                        row.update(body)
                return handler.answer(204)
            if handler.command == "DELETE":
                rule, value = query["id"].split(".", 1)
                for row in mine:
                    if (row["id"] == value) == (rule == "eq"):
                        del self.devices[row["id"]]
                return handler.answer(204)
            return handler.answer(200, sorted(({key: row.get(key) for key in query["select"].split(",")} for row in mine), key=lambda row: row.get("seen_at") or "", reverse=True))
        if path == "/rest/v1/preferences":
            if not self.table:
                return handler.answer(404, {"code": "PGRST205", "message": "Could not find the table 'public.preferences' in the schema cache"})
            if handler.command == "POST":
                assert "resolution=merge-duplicates" in handler.headers["Prefer"] and query["on_conflict"] == "user_id"
                if body.get("user_id") != user["id"]:
                    return handler.answer(403, {"code": "42501", "message": "new row violates row-level security policy"})
                self.preferences[user["id"]] = {**body}
                return handler.answer(201)
            row = self.preferences.get(user["id"])
            return handler.answer(200, [{key: row.get(key) for key in query["select"].split(",")}] if row else [])
        return handler.answer(404, {})
