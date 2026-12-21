"""Headless Alvis host. Reuse the Android protocol, runner and account registry."""
import argparse
from getpass import getpass
import os
from pathlib import Path
import shutil
import signal
import sys
import threading
from urllib.parse import urlsplit

from phone_service import AgentWorkspace, GRANT, OpusAccount, PhoneAccess, RemoteError
import automation_service
from remote_jobs import task_store_home


def environment(root):
    root.mkdir(mode=0o700, parents=True, exist_ok=True)
    policy = root / "policy.json"
    os.environ["CODING_OPUS_POLICY"] = str(policy)
    brain = root / "brain"
    os.environ["CODING_OPUS_BRAIN"] = str(brain)
    for folder in ("00-Inbox", "10-Projetos"):
        (brain / folder).mkdir(parents=True, exist_ok=True)
    return policy


def login(account):
    if not account.session():
        email = input("E-mail da sua conta Alvis (Enter para Google): ").strip()
        account.begin("email" if email else "google", email, False)
        entry = account.entry
        port = urlsplit(entry.back).port
        print("Se for usar um link, primeiro abra outro terminal no PC e faça o túnel SSH:")
        print(f"ssh -N -L 127.0.0.1:{port}:127.0.0.1:{port} usuario@servidor")
        print("Substitua usuario@servidor pelo endereço SSH do VPS.")
        if email:
            print("Use o código do e-mail ou, com o túnel aberto, clique no link no PC.")
        else:
            print("Com o túnel aberto, entre pelo navegador do PC:", entry.url)
        try:
            code = getpass("Código do e-mail ou Enter depois de concluir no navegador: ").strip()
            with account.lock:
                if code and entry.state == "pending":
                    account.code(code)
                if entry.state != "complete":
                    raise ValueError(entry.error or "Login pendente. Execute setup novamente.")
        finally:
            account.cancel()
    account.refresh()


def call(ws, action, **data):
    result = ws.action(dict(action=action, **data))
    if not result.get("ok"):
        raise ValueError(result.get("error") or "Não foi possível abrir o projeto.")
    return result


def select(items, title, multiple=False):
    if not items:
        raise ValueError("Nenhuma opção disponível. " + title)
    print(title)
    for i, row in enumerate(items, 1):
        print(f"  {i}. {row.get('label') or row['name']}")
    while True:
        numbers = input("Números separados por vírgula: " if multiple else "Número: ").strip().split(",")
        if (multiple or len(numbers) == 1) and all(
                n.strip().isdecimal() and 1 <= int(n) <= len(items) for n in numbers):
            return list(dict.fromkeys(items[int(n)-1]["id"] for n in numbers))
        print("Escolha um número da lista.")


def yes(question):
    return input(question + " [s/N] ").strip().lower() in ("s", "sim")


def project_folder(value, root):
    path = Path(value).expanduser()
    if not path.is_absolute():
        raise ValueError("Informe o caminho absoluto da pasta.")
    path = path.resolve()
    if (path == Path(path.anchor) or path == Path.home() or path in Path.home().parents
            or path == root or root in path.parents or path in root.parents
            or any(part.startswith(".") for part in path.parts)):
        raise ValueError("Use uma pasta de projeto separada dos dados do Alvis.")
    path.mkdir(mode=0o700, parents=True, exist_ok=True)
    return path


def add_project(workspace, root):
    profiles = call(workspace, "projects")["workspaces"]
    profile = select([*profiles, dict(id="", name="+ Novo perfil")], "Perfil do servidor")[0]
    if not profile:
        profile = call(workspace, "add-workspace", name=input("Nome do perfil: ").strip())["id"]
    folder = project_folder(input("Pasta do projeto no Linux (será criada se necessário): ").strip(), root)
    call(workspace, "add-project", workspace=profile, path=str(folder))


def configure(control, root):
    login(control.account)
    data = control.choices()
    if not data["phones"]:
        raise ValueError("Entre no Android com a mesma conta, abra Sessões e rode setup novamente.")
    phone = select(data["phones"], "Android que poderá acessar este servidor")[0]
    while not data["projects"] or yes("Adicionar uma pasta ou criar outro perfil?"):
        add_project(control.workspace, root)
        data = control.choices()
    projects = select(data["projects"], "Projetos liberados neste Android", True)
    print("O acesso básico permite conversar com agentes e consultar o contexto dos projetos.")
    manage = yes("Permitir gerenciar agentes, conversas, arquivos e rotinas?")
    write = yes("Permitir solicitar alterações de arquivos pelos agentes?")
    notes = yes("Liberar o Second Brain e as anotações de todo o servidor?")
    notebook = not notes and yes("Liberar as anotações de todo o servidor?")
    grant = control.prepare_grant(dict(project=projects[0], extra=projects[1:], phone=phone,
                                       manage=manage, write=write, notes=notes,
                                       notebook=notebook, remember=True))
    control.account.keys.save(GRANT, grant)
    print("Autorização salva para", grant["phone"]["name"])


def serve(control, policy, done):
    home = task_store_home(policy)
    started = False
    try:
        control.resume()
        if not control.session:
            print("Sem autorização válida. Execute alvis-vps setup.", flush=True)
            return 2
        print("Alvis iniciado. Aguardando conexão com a conta.", flush=True)
        last = None
        while not done.is_set():
            state = control.state()
            if state["status"] != last:
                last = state["status"]
                print(last, flush=True)
            if not state["active"]:
                return 2
            # Do not restart queued jobs after a reboot until the account confirms this grant.
            if control.session.verified.is_set() and (not started or not automation_service.running(home)):
                automation_service.start(policy)
                started = True
            done.wait(5)
        return 0
    finally:
        try:
            if started:
                automation_service.stop(home)
        finally:
            control.stop(revoke=False)


def main():
    parser = argparse.ArgumentParser(description="Alvis para Linux")
    parser.add_argument("action", choices=["setup", "serve", "doctor", "revoke", "logout"])
    args = parser.parse_args()
    os.umask(0o077)
    if hasattr(os, "geteuid") and os.geteuid() == 0:
        raise ValueError("Execute com um usuário dedicado sem privilégios de root.")
    root = Path.home() / ".local/share/alvis-vps/data"
    policy = environment(root)
    account = OpusAccount(root / "opus-account")
    control = PhoneAccess(account, AgentWorkspace(policy))
    if args.action == "doctor":
        from opus_components import memory_scripts
        memory_scripts()
        call(control.workspace, "projects")
        if not account.service():
            raise ValueError("Configuração de conta ausente.")
        print("Banco, memória e serviço de contas configurados.")
        print("Sessão local:", "sim" if account.session() else "não")
        grant = account.keys.read(GRANT)
        if grant:
            print("Android:", grant["phone"]["name"])
            for row in [grant, *grant.get("extra", [])]:
                print(" •", row["label"])
        for name in ("codex", "claude"):
            print(name, shutil.which(name) or "não encontrado")
        return 0
    import fcntl
    with (root / "service.lock").open("a") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise ValueError("Pare o serviço com alvis-vps stop antes de alterar a configuração.") from None
        if args.action == "setup":
            configure(control, root)
        elif args.action == "logout":
            account.leave()
        elif args.action == "revoke":
            control.forget()
        else:
            done = threading.Event()
            for sig in (signal.SIGINT, signal.SIGTERM):
                signal.signal(sig, lambda *_: done.set())
            return serve(control, policy, done)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (RemoteError, ValueError, PermissionError) as error:
        sys.exit(str(error.args[0]) if error.args else "Confira a conta e as permissões.")
    except (KeyboardInterrupt, EOFError):
        sys.exit("Cancelado.")
