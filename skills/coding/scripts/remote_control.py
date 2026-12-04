"""Shut down the retired panel when updating from a release that still had it."""

import http.client
import json
import sys
import time


def stop_legacy_server(home):
    try:
        config = json.loads((home / "config.json").read_text(encoding="utf-8"))
        port, token = config["port"], config["token"]
        if type(port) is not int or not 1024 <= port <= 65535 or not isinstance(token, str):
            return False
    except (OSError, ValueError, KeyError, TypeError):
        return False

    def call(method, path):
        connection = http.client.HTTPConnection("127.0.0.1", port, timeout=.6)
        try:
            connection.request(method, path, body=b"{}" if method == "POST" else None,
                               headers={"Authorization": "Bearer " + token})
            response = connection.getresponse()
            return json.loads(response.read(4096)) if response.status == 200 else {}
        except (OSError, ValueError, http.client.HTTPException):
            return {}
        finally:
            connection.close()

    def is_legacy():
        status = call("GET", "/health")
        return isinstance(status, dict) and status.get("server") == "coding-opus-remote"

    if not is_legacy():
        return False
    result = call("POST", "/_stop")
    if not isinstance(result, dict) or result.get("stopped") is not True:
        raise OSError("O serviço antigo do Coding Opus não encerrou.")
    deadline = time.monotonic() + 4
    while is_legacy():
        if time.monotonic() >= deadline:
            raise OSError("O serviço antigo do Coding Opus ainda está em execução.")
        time.sleep(.1)
    return True


if __name__ == "__main__":
    # Skill updates replace files in place. The old entry point can no longer start a service.
    print("O Controle remoto foi removido. Use a aba Automações para gerenciar agendamentos.", file=sys.stderr)
    raise SystemExit(1)
