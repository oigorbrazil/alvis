"""Interactive desktop approval. No background service or inbound public port."""
import os
from pathlib import Path
import queue
import threading
import tkinter as tk
from tkinter import messagebox, ttk

from bridge import AgentWorkspace, Companion
from internet import Internet, phones
from opus_account import OpusAccount
from orchestrate import default_policy_path
import pair


def main():
    policy = Path(os.getenv("OPUS_MOBILE_POLICY") or default_policy_path())
    account = OpusAccount(policy.parent / "opus-account")
    workspace = AgentWorkspace(policy)
    root = tk.Tk()
    root.title("Alvis • Acesso pelo celular")
    root.configure(bg="#1c1b19")
    root.resizable(False, False)
    frame = tk.Frame(root, bg="#1c1b19", padx=26, pady=22)
    frame.pack()
    results = queue.Queue()
    session = project = identity = None
    devices = []
    catalog = workspace.action({"action": "projects"})
    projects = [p for p in catalog["projects"] if p["available"] and not p["personal"]
                and any(b["project_id"] == p["id"] for b in catalog["bots"])]
    profiles = {w["id"]: w["name"] for w in catalog["workspaces"]}

    def label(text, size=11, color="#eeeae4"):
        view = tk.Label(frame, text=text, wraplength=440, justify="left", fg=color, bg="#1c1b19",
                        font=("Segoe UI", size, "bold" if size > 12 else "normal"))
        view.pack(anchor="w", pady=5)
        return view

    label("Acesso pelo celular", 18)
    email = label("Entre no Alvis no PC e no Android com a mesma conta.")
    label("Celular autorizado", 11, "#c2bcb3")
    phone = ttk.Combobox(frame, state="readonly", width=60)
    phone.pack(fill="x", pady=4)
    label("Projeto e agentes", 11, "#c2bcb3")
    choice = ttk.Combobox(frame, state="readonly", width=60, values=[
        profiles[p["workspace_id"]] + "  /  " + p["name"] for p in projects])
    choice.pack(fill="x", pady=4)
    if projects:
        choice.current(0)
    else:
        label("Adicione uma pasta de projeto a um agente no Alvis e reabra esta janela.")
    label("O celular poderá ler as conversas compartilhadas e enviar pedidos aos agentes usando a sua cota. A pasta será somente para leitura. Mantenha esta janela aberta, mesmo minimizada.")
    note = label("", 10, "#f1aa82")

    def load():
        try:
            kept = account.current()
            ids = kept["user"]["id"], kept["device"]
            results.put((ids, kept["user"]["email"], phones(account, *ids)))
        except Exception:
            results.put((None, "", []))

    def reload_devices():
        retry.configure(state="disabled")
        grant.configure(state="disabled")
        note.configure(text="Procurando aparelhos da conta…")
        threading.Thread(target=load, daemon=True).start()

    def stop():
        nonlocal session, project
        if session:
            session.end()
            session = None
        if project and not project["remote"]:
            workspace.action({"action": "sharing", "project": project["id"], "remote": False})
        project = None
        choice.configure(state="readonly")
        phone.configure(state="readonly")
        retry.configure(state="normal")
        local.configure(state="normal")
        grant.configure(text="Permitir acesso pela internet", command=start)
        note.configure(text="Acesso encerrado.")

    def start():
        nonlocal session, project
        if not identity or phone.current() < 0 or choice.current() < 0:
            return
        try:
            project = projects[choice.current()]
            session = Internet(Companion(workspace, project["id"]), account, *identity, devices[phone.current()])
            if not project["remote"]:
                result = workspace.action({"action": "sharing", "project": project["id"], "remote": True, "write": False})
                if not result["ok"]:
                    raise ValueError(result["error"])
            session.start()
            grant.configure(text="Encerrar acesso", command=stop)
            for view in (choice, phone, retry, local):
                view.configure(state="disabled")
        except Exception:
            stop()
            messagebox.showerror("Alvis", "Não foi possível liberar o acesso. Atualize os aparelhos e confira o projeto.")

    def tick():
        nonlocal devices, identity
        if not results.empty():
            identity, user, devices = results.get()
            retry.configure(state="normal")
            phone.set("")
            phone.configure(values=[d["name"] + "   ·   " + d["id"][:8] for d in devices])
            if identity:
                email.configure(text=user)
            if devices and projects:
                phone.current(0)
                grant.configure(state="normal")
            note.configure(text=("Confira o identificador do celular em Sessões." if devices else
                                 "Entre no Android e clique em Atualizar aparelhos." if identity else
                                 "Confira a internet e o login em Configurações → Conta no Alvis."))
        if session:
            status = session.status
            if session.stopped.is_set():
                stop()
                grant.configure(state="disabled")
            note.configure(text=status)
        root.after(600, tick)

    def close():
        stop()
        root.destroy()

    grant = ttk.Button(frame, text="Permitir acesso pela internet", command=start)
    retry = ttk.Button(frame, text="Atualizar aparelhos", command=reload_devices)
    local = ttk.Button(frame, text="Usar rede local (opcional)", command=lambda: (close(), pair.main()))
    for button in (grant, retry, local):
        button.pack(fill="x", ipady=5, pady=4)
    root.protocol("WM_DELETE_WINDOW", close)
    reload_devices()
    tick()
    root.mainloop()


if __name__ == "__main__":
    main()
