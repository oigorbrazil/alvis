"""Private standard I/O client. A Mac initiates agent requests, never hosts them."""
import json
import os
from pathlib import Path
import queue
import sys
import threading


def configure():
    here = Path(__file__).resolve().parent
    mobile = here.parent / "mobile"
    scripts = here.parent / "skills/coding/scripts"
    sys.path[:0] = [str(mobile), str(scripts)]
    os.environ["OPUS_MOBILE_SCRIPTS"] = str(scripts)
    if sys.platform == "darwin" and (mobile / "cryptography").exists():
        if not (3, 9) <= sys.version_info[:2] <= (3, 14) or sys.implementation.name != "cpython":
            raise ImportError("CPython")
        import sysconfig
        if sysconfig.get_config_var("Py_GIL_DISABLED"):
            raise ImportError("CPython")
        os.environ.setdefault("SSL_CERT_FILE", str(mobile / "certifi/cacert.pem"))


def serve(account, request, commands, emit):
    from internet import linked
    import pc_relay
    session = account.session()
    if not session or session["user"]["id"] != request["owner"]:
        raise PermissionError()
    if request.get("discover"):
        rows = linked(account, request["owner"], session["device"])
        prefix = pc_relay.identity(account)[1]
        if pc_relay.pc_marker(rows[session["device"]]) not in ("", prefix):
            raise PermissionError()
        peers = pc_relay.devices(account, rows, prefix)
        emit(dict(done=True, computers=peers))
        return
    spec = request["spec"]
    if spec.get("op") not in ("list", "create", "history", "archive", "run"):
        raise PermissionError()
    config = dict(host=False, mode="agent", scope="", peer=request["peer"],
                  device=request["device"], hosted=spec)
    pc_relay.run(account, config, None, commands, emit)


def main():
    def output(event):
        print(json.dumps(event), flush=True)

    try:
        configure()
        from opus_account import OpusAccount
        request = json.loads(sys.stdin.readline())
        account = OpusAccount(Path(os.environ["OPUS_MOBILE_POLICY"]).parent / "opus-account")
        commands = queue.Queue()
        if not request.get("discover"):
            def stop():
                os.read(0, 1)
                commands.put(None)
            threading.Thread(target=stop, daemon=True).start()
        serve(account, request, commands, output)
    except ImportError:
        output(dict(error="Confira o pacote do Alvis e use CPython 3.9 a 3.14 para conectar dispositivos."))
    except PermissionError:
        output(dict(error="Confira a conta e as permissões do computador. Atualize os dispositivos."))
    except Exception:
        output(dict(error="Confira a conexão e mantenha o Alvis aberto no Windows."))


if __name__ == "__main__":
    main()
