"""When a provider runs out of quota, the same request can go on with the other one."""
import datetime as dt
from functools import cache
import json
import re
import uuid

import orchestrate as runner
from remote_jobs import BUSY, RemoteError, now
from agent_trash import KEPT, NOT_VOICE

LIMITED = ("rate_limited", "quota_low")
OTHER = {"codex": "claude", "claude": "codex", "agy": "claude"}
# Reads that may run together in a project: each one is a CLI of its own spending the same quota.
MODES = ("read-only", "write")
DEFAULTS = {"pratiques": "smart", "parallel_reads": "3", "on_limit": "ask", "new_agents": "read-only", "new_automations": "read-only",
            "trash_days": "30", "new_provider": ""}  # nobody chose: the one of the last agent
CHOICES = {"pratiques": ("fast", "smart", "rigorous"), "parallel_reads": ("1", "2", "3", "4", "5", "6"), "on_limit": ("ask", "switch"),
           "new_agents": MODES, "new_automations": MODES, "new_provider": tuple(OTHER), "trash_days": ("7", "30", "90", "0")}  # 0 keeps until the user deletes
SWITCH_WITHIN = dt.timedelta(hours=1)  # later than this, resuming a request by itself would be a surprise
NOTICE = re.compile(r"hit your (?:\w+ )?limit|usage limit|rate.?limit|limit reached|too many requests|\b429\b", re.IGNORECASE)


def out_of_quota(task):
    return bool(task) and task["failure_kind"] in LIMITED and task["state"] not in BUSY and task["state"] != "succeeded"


def without_notice(text):
    """The answer itself, without the provider's own message about the limit at its end."""
    parts = (text or "").split("\n\n")
    while parts and len(parts[-1]) < 400 and (not parts[-1].strip() or NOTICE.search(parts[-1])):
        parts.pop()
    return "\n\n".join(parts)


class AgentLimits:
    def initialize_limits(self, db):
        db.execute("""CREATE TABLE IF NOT EXISTS limit_settings(
            name TEXT PRIMARY KEY, value TEXT NOT NULL, updated TEXT NOT NULL)""")

    def limit_settings(self, db):
        return {**DEFAULTS, **{row["name"]: row["value"] for row in db.execute("SELECT name,value FROM limit_settings")}}

    def save_limits(self, db, body):
        for name, choices in CHOICES.items():
            if name in body:
                if str(body[name]) not in choices:
                    raise RemoteError("Escolha uma das opções da lista.")
                db.execute("INSERT INTO limit_settings VALUES(?,?,?) ON CONFLICT(name) DO UPDATE SET "
                           "value=excluded.value,updated=excluded.updated WHERE value<>excluded.value",
                           (name, str(body[name]), now()))
        return self.limit_settings(db)

    @staticmethod
    def chat_approval(options, body, provider, mode, remote=False):
        # A saved permission alone never elevates background work, other providers or old deliveries.
        selected = body.get("approval")
        if not selected or remote or body.get("managed") or provider != "codex":
            return {}
        if selected not in ("ask","auto","full") or selected != options.get("approval","ask"):
            raise RemoteError("A aprovação do agente mudou. Confira as permissões e reenvie o pedido.")
        if options.get("autonomy") == "suggest":
            return {}
        if selected in ("auto","full") and mode != "write":
            raise RemoteError("A permissão não corresponde ao modo do pedido.")
        return {"approval":selected}

    def permissions(self, db, body):
        """What each agent of every profile may do by default, and how new ones start."""
        self.save_limits(db, body)
        if "approval" in body:
            agent, level = body.get("agent"), body["approval"]
            current = db.execute(f"""SELECT * FROM profiles WHERE id=? AND execution_only=0
                AND id {KEPT} AND id {NOT_VOICE}""", (agent,)).fetchone()
            if not current or level not in ("ask","auto","full"):
                raise RemoteError("Confira o agente e o tipo de aprovação.")
            if "revision" in body and body["revision"] != current["revision"]:
                raise RemoteError("As permissões mudaram. Reabra as configurações.")
            if level == "full" and body.get("confirmed") is not True:
                raise RemoteError("Confirme o acesso total para este agente neste computador.")
            opts = json.loads(current["preferences"])
            opts["approval"] = level
            if opts.get("autonomy") == "suggest":
                opts["autonomy"] = "ask"
            db.execute("UPDATE profiles SET preferences=?, revision=revision+1 WHERE id=?",
                       (self.validate_options(opts),agent))
        elif "agent" in body:
            mode = body.get("mode")
            if mode not in MODES:
                raise RemoteError("Escolha a permissão padrão.")
            # The revision moves, so settings left open elsewhere cannot bring the old permission back.
            if not db.execute(f"""UPDATE profiles SET default_mode=?,preferences=json_remove(preferences,'$.approval'),revision=revision+1
                    WHERE id=? AND execution_only=0 AND id {KEPT}
                        AND id {NOT_VOICE}""", (mode, body["agent"])).rowcount:
                raise RemoteError("Este agente não está mais disponível.")
        agents = [dict(row) for row in db.execute(f"""SELECT a.id,a.name,a.provider,a.default_mode AS mode,a.revision,
                COALESCE(json_extract(a.preferences,'$.approval'),'ask') AS approval,
                w.name AS workspace_name,CASE WHEN p.personal=1 THEN '' ELSE p.name END AS project_name
            FROM profiles a JOIN projects p ON p.id=a.project_id JOIN workspaces w ON w.id=p.workspace_id
            WHERE a.execution_only=0 AND a.id {KEPT} AND w.id {KEPT}
                AND a.id {NOT_VOICE} ORDER BY w.rowid,a.name COLLATE NOCASE""")]
        return {"agents": agents, **self.limit_settings(db)}

    def switch_on_limit(self, db):
        """Go on with the other provider by itself, when the user chose that, once for each stopped request."""
        choice = db.execute("SELECT updated FROM limit_settings WHERE name='on_limit' AND value='switch'").fetchone()
        if not choice:
            return
        recent = (dt.datetime.now(dt.timezone.utc) - SWITCH_WITHIN).isoformat(timespec="microseconds")
        with self.jobs.db() as jobs:
            stopped = [row["id"] for row in jobs.execute(
                f"SELECT id FROM tasks WHERE failure_kind IN ({','.join('?' * len(LIMITED))}) AND updated>? ORDER BY updated",
                (*LIMITED, max(recent, choice["updated"])))]
        for task in stopped:
            chat = db.execute("""SELECT c.*,t.id AS turn FROM turns t JOIN chats c ON c.id=t.chat_id
                JOIN projects p ON p.id=c.project_id LEFT JOIN queue_settings s ON s.agent_id=c.agent_id
                WHERE t.task_id=? AND COALESCE(s.paused,0)=0 AND c.id NOT IN (SELECT id FROM trash)
                AND c.agent_id NOT IN (SELECT id FROM trash) AND p.workspace_id NOT IN (SELECT id FROM trash)""", (task,)).fetchone()
            # A continuation the user cancelled, or that could not start, is not sent again.
            if not chat or db.execute("SELECT 1 FROM deliveries WHERE chat_id=? AND json_extract(payload,'$.continues')=?",
                                      (chat["id"], chat["turn"])).fetchone():
                continue
            last = next(iter(self.turns(db, chat, limit=1)), None)
            if last and last["id"] == chat["turn"] and last.get("limit") and last["limit"]["next"]:
                try:
                    self.continue_turn(db, chat, {"turn": last["id"], "provider": last["limit"]["next"], "request": uuid.uuid4().hex})
                except RemoteError:
                    continue  # the conversation still offers both choices

    def limit_of(self, db, jobs, turn, task):
        """Which provider stopped this turn and which one is still worth offering."""
        if not out_of_quota(task):
            return None
        other = OTHER[turn["provider"]]
        source = turn["continued"] and db.execute("""SELECT t.task_id,p.provider FROM turns t
            JOIN profiles p ON p.id=t.profile_id WHERE t.id=?""", (turn["continued"],)).fetchone()
        if source and source["provider"] == other and out_of_quota(
                jobs.execute("SELECT state,failure_kind FROM tasks WHERE id=?", (source["task_id"],)).fetchone()):
            other = ""
        return {"provider": turn["provider"], "next": other}

    def open_limit(self, db, agent, provider):
        """Only a new request on the same provider can supersede this limit."""
        # Requests can run side by side, so the one that ended last speaks, not the one that started last.
        turns = db.execute("""SELECT t.task_id,t.created,t.model FROM turns t JOIN chats c ON c.id=t.chat_id
            JOIN profiles p ON p.id=t.profile_id WHERE c.agent_id=? AND p.provider=?
            AND c.id NOT IN (SELECT id FROM trash) ORDER BY t.rowid DESC LIMIT 12""", (agent, provider)).fetchall()
        ended = None
        with self.jobs.db() as jobs:
            for turn in turns:
                task = jobs.execute("SELECT state,failure_kind,updated FROM tasks WHERE id=?", (turn["task_id"],)).fetchone()
                if task and task["state"] not in BUSY and (not ended or task["updated"] > ended[1]["updated"]):
                    ended = turn, task
        if not ended or not out_of_quota(ended[1]) or any(turn["created"] > ended[1]["updated"] for turn in turns):
            return None
        return {"since": runner.timestamp(ended[1]["updated"]),
                "model": ended[0]["model"] or "", "kind": ended[1]["failure_kind"]}

    def queue_limits(self, db, selected_provider=None):
        """One consistent quota reading per queue pass. Never contact a provider inside a transaction."""
        current = runner.timestamp(now())

        @cache
        def readings():
            try:
                return runner.saved_usage(self.jobs.policy_path)
            except (OSError, runner.PlanError):
                return {}  # A missing reading cannot clear an actual limit.

        @cache
        def provider_for(profile):
            row = db.execute("SELECT provider FROM profiles WHERE id=?", (profile,)).fetchone()
            return row["provider"] if row else ""

        @cache
        def stopped(agent, provider):
            return self.open_limit(db, agent, provider)

        def check(delivery, failure=None):
            if failure is None and (delivery["urgent"] or delivery["state"] != "queued"):
                return "", ""
            payload = json.loads(delivery["payload"])
            provider = selected_provider or provider_for(payload["profile"])
            failure = failure or stopped(delivery["agent_id"], provider)
            reading = readings().get(provider, {})
            observed = runner.timestamp(reading.get("observedAt"))
            windows = reading.get("windows", {})
            opus = provider == "claude" and "opus" in (payload.get("model") or "").lower()
            # A model-specific cap must not stop requests for the other Claude models.
            if failure and not opus and "opus" in failure["model"].lower() and "opus" in windows:
                if windows["opus"]["usedPercent"] >= 100 and runner.timestamp(windows["opus"]["resetsAt"]) > failure["since"]:
                    failure = None
            threshold = 100
            if failure and failure["kind"] == "quota_low":
                try:
                    threshold = runner.quota_thresholds(self.jobs.policy_path)[1]
                except runner.PlanError:
                    return provider, ""
            applicable = [w for key, w in windows.items() if key != "opus" or opus]
            resets = [runner.timestamp(w["resetsAt"]) for w in applicable if w["usedPercent"] >= threshold]
            if resets and max(resets) > current:
                return provider, max(resets).isoformat()
            if failure:
                # A positive reading from before the failed turn is not proof of renewal.
                renewed = resets and max(resets) > failure["since"]
                available = observed and observed > failure["since"] and any(
                    runner.timestamp(w["resetsAt"]) > current for w in applicable)
                if not (renewed or available):
                    return provider, ""
            return "", ""

        return check

    def resume_on_renewal(self, db, check):
        """Give the last interrupted chat turn its place back, even with no follow-ups.
        The workspace write lock covers the decision, receipt and queue dispatch."""
        candidates = db.execute("""SELECT d.*,t.task_id,t.model FROM turns t
            JOIN deliveries d ON d.id=t.id JOIN chats c ON c.id=t.chat_id
            JOIN projects p ON p.id=c.project_id LEFT JOIN queue_settings s ON s.agent_id=d.agent_id
            WHERE t.quota_resume=1 AND c.closed=0 AND c.archived=0 AND COALESCE(s.paused,0)=0
              AND c.id NOT IN (SELECT id FROM trash) AND c.agent_id NOT IN (SELECT id FROM trash)
              AND p.workspace_id NOT IN (SELECT id FROM trash)
              AND NOT EXISTS (SELECT 1 FROM deliveries x WHERE x.chat_id=c.id
                              AND json_extract(x.payload,'$.continues')=t.id)
            ORDER BY t.rowid""").fetchall()
        if not candidates:
            return
        with self.jobs.db() as jobs:
            for row in candidates:
                task = jobs.execute("SELECT state,failure_kind,updated FROM tasks WHERE id=?", (row["task_id"],)).fetchone()
                if not out_of_quota(task):
                    continue
                failure = {"since": runner.timestamp(task["updated"]), "model": row["model"] or "",
                           "kind": task["failure_kind"]}
                if check(row, failure)[0]:
                    continue
                # Preserve the original attachments, model and remote restrictions. _start_turn
                # revalidates them at dispatch. Never displace an explicit "send now".
                request = uuid.uuid5(uuid.NAMESPACE_URL, "alvis:renew:" + row["id"]).hex
                payload = {**json.loads(row["payload"]), "request": request, "continues": row["id"],
                           "renewed": True, "reset": False}
                first = db.execute("SELECT MIN(position) FROM deliveries WHERE agent_id=? AND state='queued'",
                                   (row["agent_id"],)).fetchone()[0]
                self.store_delivery(db, row["chat_id"], row["agent_id"], payload, row["remote"],
                                    first - 1 if first is not None else row["position"])
                db.execute("UPDATE turns SET quota_resume=0 WHERE id=?", (row["id"],))

    def substitute(self, db, project, provider):
        """The plain provider, so the agent keeps its own instructions instead of borrowing another agent's."""
        from agent_workspace import PROVIDERS
        row = db.execute(f"""SELECT id FROM profiles WHERE project_id=? AND provider=? AND execution_only=1
            AND id {KEPT} ORDER BY rowid LIMIT 1""", (project, provider)).fetchone()
        if row:
            return row["id"]
        identity = uuid.uuid4().hex
        db.execute("INSERT INTO profiles (id,project_id,name,provider,execution_only) VALUES(?,?,?,?,1)",
                   (identity, project, PROVIDERS[provider], provider))
        return identity

    def continue_turn(self, db, chat, body):
        from agent_workspace import field
        last = next(iter(self.turns(db, chat, limit=1)), None)
        if not last or last["id"] != field(body, "turn", 64) or not last.get("limit"):
            raise RemoteError("Este pedido já foi retomado.")
        waiting = db.execute("SELECT * FROM deliveries WHERE agent_id=? AND state='queued'", (chat["agent_id"],)).fetchall()
        if any(json.loads(item["payload"]).get("continues") == last["id"] for item in waiting):
            raise RemoteError("Este pedido já está na fila.")
        provider = body.get("provider")
        if provider == last["provider"]:
            profile, model = last["profile_id"], last["model"]
        elif provider and provider == last["limit"]["next"]:
            opts = self.agent_options(db,chat["agent_id"])
            primary = opts.get("provider") or db.execute("SELECT provider FROM profiles WHERE id=?", (chat["agent_id"],)).fetchone()[0]
            profile = self.substitute(db, chat["project_id"], provider)
            model = opts.get("alternative","") if provider != primary else ""
            check = self.queue_limits(db)
            for item in waiting:
                if check(item)[0] == last["provider"]:
                    payload = {**json.loads(item["payload"]), "profile": profile, "model": model}
                    db.execute("UPDATE deliveries SET payload=? WHERE id=?", (json.dumps(payload), item["id"]))
        else:
            raise RemoteError("Escolha Codex, Claude ou Antigravity.")
        request = field(body, "request", 64)
        self.enqueue(db, chat, {"request": request, "prompt": last["prompt"], "profile": profile, "mode": last["mode"],
                                "model": model or "", "attachments": [item["id"] for item in last["attachments"]],
                                "continues": last["id"]}, False)
        db.execute("UPDATE deliveries SET urgent=(id=?) WHERE agent_id=? AND state='queued'", (request, chat["agent_id"]))
