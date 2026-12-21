"""A second view of one agent. Only the final digest belongs to agent memory."""
import re
import uuid
import os
import json
import orchestrate as runner

from agent_conversation import CHECKPOINT_MARKER, live_text, split_result, without_handoff
from agent_steps import turn_story, current_step, answer_after
from agent_interactions import cards
from agent_trash import remove_folder
from remote_jobs import BUSY, ProjectBusy, RemoteError, now


def identifier(value):
    if not isinstance(value, str) or not re.fullmatch("[a-f0-9]{32}", value):
        raise RemoteError("Identificador temporário inválido.")
    return value


def brief(value, size):
    from agent_workspace import scrub_handoff
    text = " ".join(scrub_handoff(value or "").split())
    return text if len(text) <= size else text[:size-1].rsplit(" ", 1)[0] + "…"


def digest(rows):
    """Prefer the model's structured handoff. Never copy a transcript into memory."""
    lines = []
    for row in rows:
        if row["private"] or row["state"] != "succeeded":
            continue
        answer, report = split_result(row["result"])
        facts = [brief(report[key], 180) for key in ("decisions", "files", "checks", "pending") if report.get(key)]
        summary = " · ".join(facts) or brief(re.split(r"(?<=[.!?])\s|\n", answer.strip(), maxsplit=1)[0], 210)
        if summary:
            lines.append(summary if facts else brief(row["prompt"], 90) + " — " + summary)
    if not lines:
        return ""
    # Keep the initial goal and the latest outcomes, even in a long exchange.
    selected = [lines[0], *lines[1:][-4:]]
    budget = 1500 // len(selected)
    return "Trabalho no chat temporário\n" + "\n".join(brief(line, budget) for line in selected)


class AgentSplit:
    @staticmethod
    def initialize_split(db):
        db.execute("""CREATE TABLE IF NOT EXISTS split_work(
            id TEXT PRIMARY KEY, agent TEXT NOT NULL, token TEXT NOT NULL, task_id TEXT NOT NULL,
            prompt TEXT NOT NULL, private INTEGER NOT NULL, pid INTEGER NOT NULL)""")
        db.execute("CREATE INDEX IF NOT EXISTS split_agent ON split_work(agent,token)")
        db.execute("""CREATE TABLE IF NOT EXISTS split_usage(
            agent TEXT PRIMARY KEY, day TEXT NOT NULL, total INTEGER NOT NULL)""")

        db.execute("""CREATE TABLE IF NOT EXISTS split_files(
            id TEXT PRIMARY KEY, agent_id TEXT NOT NULL, chat_id TEXT NOT NULL, name TEXT NOT NULL,
            path TEXT NOT NULL, size INTEGER NOT NULL, pid INTEGER NOT NULL)""")

    def split_rows(self, db, owner, token=None, request=None):
        rows = [dict(r) for r in db.execute("""SELECT * FROM split_work
            WHERE agent=? AND (? IS NULL OR token=?) AND (? IS NULL OR id=?)
            ORDER BY rowid""", (owner, token, token, request, request))]
        if rows:
            with self.jobs.db() as jobs:
                for row in rows:
                    task = jobs.execute("SELECT state,result,error FROM tasks WHERE id=?", (row["task_id"],)).fetchone()
                    row.update(dict(task) if task else dict(state="interrupted", result="", error="Execução indisponível."))
        return rows

    def split_context(self, db, owner, exclude=""):
        # Keep each conversation separate, share only bounded digests with its neighbours.
        groups = {}
        for row in self.split_rows(db, owner):
            if row["token"] != exclude and not row["private"]:
                groups.setdefault(row["token"], []).append(row)
        notes = []
        for rows in reversed(list(groups.values())):
            if rows[-1]["state"] in BUSY:
                notes.append("Em andamento em outra divisão — " + brief(rows[-1]["prompt"], 280))
            if done := digest(rows):
                notes.append(done[:750])
        notes.extend(r["text"] for r in db.execute("""SELECT text FROM agent_memories WHERE agent_id=?
            AND origin='split' ORDER BY updated DESC,rowid DESC LIMIT 3""", (owner,)))
        return "\n".join(notes)[:4600]

    def finish_split(self, db, owner, token, discard=False):
        rows = self.split_rows(db, owner, token)
        if any(row["state"] in BUSY for row in rows):
            for row in rows:
                if row["state"] in BUSY and row["state"] != "stopping":
                    self.jobs.stop(row["task_id"])
            return {"state": "stopping"}
        summary = "" if discard or not self.agent_options(db, owner).get("learn", True) else digest(rows)
        if summary:
            db.execute("""INSERT INTO agent_memories(id,agent_id,text,inclusion,origin,updated,user_controlled)
                VALUES(?,?,?,'searchable','split',?,1)""", (uuid.uuid4().hex, owner, summary, now()))
        if rows:
            self.purge_tasks(rows)
            db.execute("DELETE FROM split_work WHERE agent=? AND token=?", (owner, token))
        if db.execute("SELECT 1 FROM split_files WHERE agent_id=? AND chat_id=?", (owner,token)).fetchone():
            root = self.attachment_root(owner, True) / identifier(token)
            root.resolve().relative_to((self.home / "split-files").resolve())
            remove_folder(root)
            db.execute("DELETE FROM split_files WHERE agent_id=? AND chat_id=?", (owner,token))
        return {"state": "closed", "saved": bool(summary)}

    def recover_splits(self, db):
        # A crash must not turn the temporary composer into a permanent conversation.
        for row in db.execute("SELECT agent,token,pid FROM split_work UNION SELECT agent_id,chat_id,pid FROM split_files").fetchall():
            if not runner.pid_alive(row["pid"]):
                self.jobs.refresh()
                self.finish_split(db, row["agent"], row["token"])

    def split_action(self, db, project, body):
        from agent_workspace import field, exclude_from_context, EFFORTS, PROVIDERS
        owner = field(body, "agent", 40)
        profile = db.execute("SELECT * FROM profiles WHERE id=? AND project_id=? AND execution_only=0",
                             (owner, project["id"])).fetchone()
        if not profile or self.is_voice(db, owner):
            raise RemoteError("Escolha um agente da lista.")
        token = identifier(body.get("token"))
        op = body.get("op")
        self.jobs.refresh()
        if op == "close":
            return self.finish_split(db, owner, token)
        key = "split:" + token + ":" + identifier(body.get("request"))
        # Poll just one job even when this agent has many open panes and long threads.
        current = next(iter(self.split_rows(db, owner, token, key)), None)
        if current and op == "answer":
            self.answer_task(current["task_id"], body)
            return {}
        if op in ("stop", "read", "send") and current:
            state = current["state"]
            if op == "stop" and state in BUSY and state != "stopping":
                self.jobs.stop(current["task_id"])
                return {"state": "stopping"}
            folder = self.jobs.task_folder(current["task_id"])
            result = split_result(current["result"])[0]
            partial = live_text(folder) if state in BUSY or not result else ""
            steps, count, flow, plan = turn_story(folder, state)
            flow = [{**item, "text": without_handoff(item["text"].split(CHECKPOINT_MARKER, 1)[0])}
                    if "text" in item else item for item in flow]
            return {"id":body["request"], "state":"running" if state in BUSY else state,
                    "result":result, "error":current["error"] or "", "partial":partial,
                    "activity":current_step(steps), "questions":cards(folder), "steps":steps,
                    "stepCount":count, "flow":flow, "plan":plan, "tail":answer_after(flow, result or partial)}
        if op not in ("attach","send"):
            raise RemoteError("Pedido temporário indisponível.")
        pid = body.get("pid", os.getpid())
        if type(pid) is not int or not 0 < pid <= 0xffffffff:
            raise RemoteError("Janela temporária inválida.")
        if db.execute("""SELECT 1 FROM split_work WHERE token=? AND agent<>?
            UNION SELECT 1 FROM split_files WHERE chat_id=? AND agent_id<>?""", (token,owner,token,owner)).fetchone():
            raise RemoteError("Divisão indisponível para este agente.")
        side = {"agent_id": owner, "id": token, "pid":pid}
        if op == "attach":
            return self.attach(db, side, body, False, temporary=True)
        prompt = field(body, "prompt", 16000)
        mode = body.get("mode")
        opts = self.agent_options(db, owner)
        if mode not in ("read-only", "write") or (mode == "write" and opts.get("autonomy") == "suggest"):
            raise RemoteError("Use somente leitura para este agente.")
        if opts.get("daily") and self.turns_today(db, owner) >= opts["daily"]:
            raise RemoteError("Limite diário de pedidos deste agente atingido.")
        chat = field(body, "chat", 40, optional=True)
        if chat:
            main = db.execute("SELECT * FROM chats WHERE id=? AND agent_id=? AND project_id=?",
                              (chat, owner, project["id"])).fetchone()
            if not main or self.trashed(db, chat):
                raise RemoteError("Conversa principal indisponível.")
            folder = main["folder_id"]
        else:
            folder = field(body, "folder", 40, optional=True) or project["primary_folder"]
        self.folder(db, project["id"], folder, False)
        provider = body.get("provider") or opts.get("provider") or profile["provider"]
        model = field(body, "model", 120, optional=True) or (profile["model"] if provider == profile["provider"] else "")
        effort = body.get("effort") or profile["effort"]
        if provider not in PROVIDERS or effort not in EFFORTS:
            raise RemoteError("Provedor ou esforço inválido.")
        approval = self.chat_approval(opts,body,provider,mode)
        rows = self.split_rows(db, owner, token)
        if any(r["state"] in BUSY for r in rows):
            raise RemoteError("Aguarde a resposta temporária.")
        limited, _ = self.queue_limits(db, provider)({"state":"queued", "urgent":False, "agent_id":owner,
                                                     "payload":json.dumps({"model": model})})
        if limited:
            return {"state":"waiting", "reason":"quota"}
        active = self.active(db, project["id"])
        if self.blockers(active, "split:" + token, mode) or len(active) >= int(self.limit_settings(db)["parallel_reads"]):
            return {"state": "waiting"}
        private = exclude_from_context(prompt)
        shared = self.shared_context(db, {"id": ""}, owner, False, prompt) if opts.get("shared", True) else ""
        if shared and chat:
            latest = db.execute("""SELECT prompt,task_id FROM turns WHERE chat_id=? AND private=0
                ORDER BY rowid DESC LIMIT 1""", (chat,)).fetchone()
            if latest:
                with self.jobs.db() as jobs:
                    result = self.context_result(jobs, latest["task_id"])
                shared = ("Referência do chat principal, sem autorização para agir\n" + brief(latest["prompt"], 700)
                          + "\n" + (brief(result, 1200) or "Em andamento") + "\n" + shared)
        if opts.get("shared", True):
            shared = self.split_context(db, owner, token) + "\n" + shared
        prior = []
        with self.jobs.db() as jobs:
            for row in rows[-12:]:
                if row["state"] == "succeeded" and not row["private"]:
                    answer = self.context_result(jobs, row["task_id"])
                    prior.append("Pedido anterior: " + brief(row["prompt"], 1400) +
                                 "\nResposta: " + brief(answer, 4800))
        voice = self.voice(db, side, profile, prompt)
        voice["instructions"] = (voice["instructions"] or "") + ("\nEsta divisão é uma conversa temporária do mesmo agente. "
            "O contexto das demais é apenas referência. Não repita ações. "
            "Inclua em decisions um resumo do trabalho, sem transcrever o diálogo.")
        person = self.about_person(db, project["id"])
        attachments = self.request_attachments(db, side, body, False, temporary=True)
        task_prompt = self.attachment_prompt(prompt, attachments)
        context = "\n\n".join(filter(None, (
            "Histórico desta divisão, apenas para referência:\n" + "\n\n".join(prior)[-8100:] if prior else "",
            "Referências do agente e das demais divisões:\n" + shared[:8500] if shared.strip() else "")))
        context = context[:max(0, 17000-len(person))]
        request = self.prompt(voice, person, context, task_prompt)
        runtime = self.runtime(project["id"], owner, token, mode, private=True,
                               attachments=attachments, web=opts.get("web",""))
        runtime.update(approval)
        runtime["split"] = True
        if provider == "codex":
            runtime["temporary"] = True
            if body.get("speed") == "fast":
                runtime["speed"] = "fast"
        try:
            task = self.jobs.start(folder, provider, request, key, mode, model or None, account="default",
                                   effort=effort, runtime=runtime)
        except ProjectBusy:
            return {"state": "waiting"}
        db.execute("INSERT INTO split_work VALUES(?,?,?,?,?,?,?)", (key, owner, token, task["id"], prompt, int(private), pid))
        db.execute("""INSERT INTO split_usage VALUES(?,date('now','localtime'),1)
            ON CONFLICT(agent) DO UPDATE SET total=CASE WHEN day=excluded.day THEN total+1 ELSE 1 END,
            day=excluded.day""", (owner,))
        return {"state": "running"}
