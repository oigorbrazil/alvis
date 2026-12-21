"""A service on this computer that signs people in (OAuth 2.1 with PKCE) and offers actions through MCP, for the tests only."""
import base64
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import threading
from urllib.parse import parse_qs, urlencode, urlsplit

TOOLS = [
    {"name": "search", "title": "Buscar páginas", "description": "Search pages by words", "annotations": {"readOnlyHint": True},
     "inputSchema": {"type": "object", "properties": {"query": {"type": "string"}}, "required": ["query"]}},
    {"name": "create-page", "description": "Create a page", "inputSchema": {"type": "object", "properties": {"title": {"type": "string"}}}},
    {"name": "delete_page", "description": "Delete a page", "annotations": {"destructiveHint": True}, "inputSchema": {"type": "object"}},
]


class FakeService:
    """`mode`: login, key or open. The test reads what arrived in `used` and changes `valid` to end a key."""

    def __init__(self, mode="login"):
        service = self
        self.mode, self.clients, self.codes, self.valid, self.refreshes = mode, {}, {}, {"chave-certa"} if mode == "key" else set(), {}
        self.used, self.renewed, self.revoked, self.count, self.streams, self.closed_door = [], 0, [], 0, True, False

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *_args):
                return

            def reply(self, status, body=b"", kind="application/json", **headers):
                data = body if isinstance(body, bytes) else json.dumps(body).encode()
                self.send_response(status)
                for name, value in {"Content-Type": kind, "Content-Length": str(len(data)), **{k.replace("_", "-"): v for k, v in headers.items()}}.items():
                    self.send_header(name, value)
                self.end_headers()
                self.wfile.write(data)

            def do_GET(self):
                parts = urlsplit(self.path)
                if service.mode == "login" and parts.path == "/.well-known/oauth-protected-resource/mcp":
                    return self.reply(200, {"resource": service.url, "authorization_servers": [service.root], "scopes_supported": ["read", "write"]})
                if service.mode == "login" and parts.path == "/.well-known/oauth-authorization-server":
                    return self.reply(200, {"issuer": service.root, "authorization_endpoint": service.root + "/authorize", "token_endpoint": service.root + "/token",
                                            "registration_endpoint": service.root + "/register", "revocation_endpoint": service.root + "/revoke",
                                            "code_challenge_methods_supported": ["S256"], "token_endpoint_auth_methods_supported": ["client_secret_basic"]})
                if parts.path == "/authorize":
                    asked = {name: values[0] for name, values in parse_qs(parts.query).items()}
                    if asked["redirect_uri"] not in service.clients[asked["client_id"]]["redirect_uris"] or asked["resource"] != service.url:
                        return self.reply(400)
                    service.count += 1
                    code = f"code-{service.count}"
                    service.codes[code] = asked
                    return self.reply(302, Location=asked["redirect_uri"] + "?" + urlencode({"code": code, "state": asked["state"], "iss": service.root}))
                return self.reply(404)

            def do_POST(self):
                body = self.rfile.read(int(self.headers.get("Content-Length") or 0))
                if self.path == "/register":
                    if service.closed_door:
                        return self.reply(403, {"error": "invalid_client_metadata"})
                    asked = json.loads(body)
                    identity = f"client-{len(service.clients) + 1}"
                    service.clients[identity] = {**asked, "secret": "segredo"}
                    return self.reply(201, {**asked, "client_id": identity, "client_secret": "segredo"})
                fields = {name: values[0] for name, values in parse_qs(body.decode()).items()} if self.path in ("/token", "/revoke") else {}
                if self.path == "/revoke":
                    service.revoked.append(fields["token"])
                    return self.reply(200)
                if self.path == "/token":
                    pair = base64.b64decode(self.headers.get("Authorization", "Basic ")[6:]).decode()
                    known = service.clients.get(fields.get("client_id"))
                    if not known or pair != f"{fields['client_id']}:{known['secret']}":
                        return self.reply(401, {"error": "invalid_client"})
                    if fields["grant_type"] == "authorization_code":
                        asked = service.codes.pop(fields["code"], None)
                        proof = base64.urlsafe_b64encode(hashlib.sha256(fields["code_verifier"].encode()).digest()).rstrip(b"=").decode()
                        if not asked or proof != asked["code_challenge"] or fields["redirect_uri"] != asked["redirect_uri"]:
                            return self.reply(400, {"error": "invalid_grant"})
                    elif not service.refreshes.pop(fields["refresh_token"], None):  # each one works once, like in the real ones
                        return self.reply(400, {"error": "invalid_grant"})
                    else:
                        service.renewed += 1
                    service.count += 1
                    access, refresh = f"access-{service.count}", f"refresh-{service.count}"
                    service.valid.add(access)
                    service.refreshes[refresh] = True
                    return self.reply(200, {"access_token": access, "refresh_token": refresh, "token_type": "Bearer", "expires_in": 3600})
                if self.path == "/moved":
                    return self.reply(307, Location=service.url)
                if service.mode != "open" and self.headers.get("Authorization", "")[7:] not in service.valid:
                    return self.reply(401, WWW_Authenticate=f'Bearer resource_metadata="{service.root}/.well-known/oauth-protected-resource/mcp"' if service.mode == "login" else "Bearer")
                message = json.loads(body)
                method = message["method"]
                if "id" not in message:
                    return self.reply(202)
                if method != "initialize" and self.headers.get("Mcp-Session-Id") != "sessao":
                    return self.reply(400)
                if method == "initialize":
                    result = {"protocolVersion": "2025-06-18", "capabilities": {"tools": {}}, "serverInfo": {"name": "fake", "version": "1"}}
                elif method == "tools/list":  # in two pages
                    result = {"tools": TOOLS[2:]} if message["params"].get("cursor") else {"tools": TOOLS[:2], "nextCursor": "2"}
                else:
                    asked = message["params"]
                    service.used.append((asked["name"], asked["arguments"]))
                    failed = asked["arguments"].get("title") == "falha"
                    result = {"content": [{"type": "text", "text": "Página não encontrada" if failed else "feito: " + asked["name"]}], "isError": failed}
                answer = {"jsonrpc": "2.0", "id": message["id"], "result": result}
                if service.streams and method == "tools/call":
                    note = json.dumps({"jsonrpc": "2.0", "method": "notifications/progress", "params": {}})
                    return self.reply(200, f"event: message\ndata: {note}\n\nevent: message\ndata: {json.dumps(answer)}\n\n".encode(), "text/event-stream")
                return self.reply(200, answer, Mcp_Session_Id="sessao")

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.root = f"http://127.0.0.1:{self.server.server_port}"
        self.url = self.root + "/mcp"
        threading.Thread(target=self.server.serve_forever, kwargs={"poll_interval": .05}, daemon=True).start()

    def close(self):
        self.server.shutdown()
        self.server.server_close()
