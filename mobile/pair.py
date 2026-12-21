"""Local, opt-in pairing dialog. Closing it stops the listener."""
import socket
import ipaddress
import tkinter as tk
from tkinter import ttk, messagebox
import time

import segno
from bridge import AgentWorkspace, Companion, Server
from orchestrate import default_policy_path


def addresses():
    for ip in dict.fromkeys(socket.gethostbyname_ex(socket.gethostname())[2]):
        addr = ipaddress.ip_address(ip)
        if any(addr in ipaddress.ip_network(mask) for mask in
               ("192.168.0.0/16", "10.0.0.0/8", "172.16.0.0/12", "100.64.0.0/10")):
            yield ip


def main():
    root = tk.Tk()
    root.title("Alvis • Celular")
    root.configure(bg="#151514")
    root.resizable(False, False)
    workspace = AgentWorkspace(default_policy_path())
    session = None
    project = None
    catalog = workspace.action({"action": "projects"})
    projects = [p for p in catalog["projects"] if p["available"] and not p["personal"]
                and any(b["project_id"] == p["id"] for b in catalog["bots"])]
    profiles = {w["id"]: w["name"] for w in catalog["workspaces"]}
    frame = tk.Frame(root, bg="#151514", padx=24, pady=20)
    frame.pack()
    def label(text, size=11):
        view = tk.Label(frame, text=text, wraplength=410, justify="left", fg="#efede9", bg="#151514",
                        font=("Segoe UI", size, "bold" if size > 12 else "normal"))
        view.pack(anchor="w", pady=5)
        return view

    label("Conectar o Android", 18)
    label("Use a mesma rede privada no PC e no celular. Escolha o projeto que deseja compartilhar.")
    choice = ttk.Combobox(frame, state="readonly", width=56, values=[
        profiles[p["workspace_id"]] + "  /  " + p["name"] for p in projects])
    choice.pack(fill="x", pady=5)
    if projects:
        choice.current(0)
    else:
        label("Crie um agente com uma pasta de projeto no Alvis e reabra esta janela.")
    ips = list(addresses())
    network = ttk.Combobox(frame, state="readonly", values=ips)
    network.pack(fill="x", pady=5)
    if ips:
        network.current(0)
    else:
        label("Conecte o PC ao Wi-Fi e abra esta janela novamente.")
    label("Quem ler o QR poderá ver as conversas do projeto e enviar pedidos aos agentes, usando sua cota. O acesso à pasta será somente para leitura. Fechar esta janela encerra a conexão.")
    note = label("")
    image = tk.Label(frame, bg="#151514")
    image.pack()
    def stop():
        nonlocal session, project
        if session:
            session.end()
            session = None
        if project and not project["remote"]:
            workspace.action({"action": "sharing", "project": project["id"], "remote": False})
        project = None
        image.configure(image="")
        note.configure(text="")
        choice.configure(state="readonly")
        network.configure(state="readonly")
        button.configure(text="Gerar QR de uso único", command=start)
        copy.pack_forget()

    def start():
        nonlocal session, project
        project = projects[choice.current()]
        try:
            session = Server(network.get(), Companion(workspace, project["id"]))
            if not project["remote"]:
                result = workspace.action({"action": "sharing", "project": project["id"], "remote": True, "write": False})
                if not result["ok"]:
                    raise ValueError(result["error"])
            qr = segno.make(session.code, micro=False)
            image.picture = tk.PhotoImage(data=qr.png_data_uri(scale=4).split(",")[1])
            image.configure(image=image.picture)
            note.configure(text="Abra Sessões no Alvis do celular e leia o código em até 5 minutos.")
            session.start()
            button.configure(text="Encerrar conexão", command=stop)
            copy.pack(fill="x", pady=3)
            choice.configure(state="disabled")
            network.configure(state="disabled")
        except Exception as err:
            if session:
                session.server_close()
                session = None
            stop()
            messagebox.showerror("Alvis", str(err))

    def copy_code():
        if session and session.invite:
            root.clipboard_clear()
            root.clipboard_append(session.code)
    def tick():
        if session:
            if not session.active or time.monotonic() >= session.expires:
                stop()
                note.configure(text="Sessão encerrada. Gere outro código para reconectar.")
            elif session.token:
                image.configure(image="")
                copy.pack_forget()
                note.configure(text="Celular conectado • A sessão dura até 8 horas.")
        root.after(900, tick)
    def close():
        stop()
        root.destroy()
    button = ttk.Button(frame, text="Gerar QR de uso único", command=start)
    button.pack(fill="x", ipady=6, pady=6)
    copy = ttk.Button(frame, text="Copiar código para colar no celular", command=copy_code)
    if not ips or not projects:
        button.configure(state="disabled")
    root.protocol("WM_DELETE_WINDOW", close)
    tick()
    root.mainloop()


if __name__ == "__main__":
    main()
