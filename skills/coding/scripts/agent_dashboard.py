"""What the start page shows: every profile and its agents, what is going on, and how much was asked each day."""
import datetime as dt

from agent_conversation import split_result
from agent_interactions import cards
from agent_trash import KEPT, NOT_VOICE
from remote_jobs import BUSY

DAYS, LINES = 14, 8
RECENT = dt.timedelta(hours=6)  # for this long, a request of the first page goes on in the last conversation


def local_day(stamp):
    return dt.datetime.fromisoformat(stamp.replace("Z", "+00:00")).astimezone().date()


class AgentDashboard:
    def dashboard(self, db):
        assistant = self.assistant(db)
        team = self.colleagues(db)
        for agent in team:
            agent.pop("instructions")
        profiles = [{"id": row["id"], "name": row["name"], "agents": [a for a in team if a["workspace"] == row["id"]]}
                    for row in db.execute(f"SELECT id,name FROM workspaces WHERE id {KEPT} ORDER BY rowid")]
        self.jobs.refresh()
        # The last request of each conversation says how it stands. Alvis answers on its own page.
        latest = db.execute(f"""SELECT t.id,t.task_id,t.created,t.prompt,t.private,c.id AS chat,c.title,c.project_id AS project,
                c.agent_id AS agent,a.name,w.id AS workspace,w.name AS profile
            FROM turns t JOIN chats c ON c.id=t.chat_id JOIN profiles a ON a.id=c.agent_id JOIN projects p ON p.id=c.project_id
            JOIN workspaces w ON w.id=p.workspace_id WHERE t.rowid=(SELECT MAX(rowid) FROM turns WHERE chat_id=c.id)
                AND c.archived=0 AND c.id {KEPT} AND a.id {KEPT} AND a.id {NOT_VOICE} AND w.id {KEPT}
            ORDER BY t.rowid DESC LIMIT 60""").fetchall()
        handed = {row["id"] for row in db.execute("SELECT id FROM voice_tasks")}
        lines, working = [], set()
        with self.jobs.db() as jobs:
            for row in latest:
                task = jobs.execute("SELECT state,result,error,updated FROM tasks WHERE id=?", (row["task_id"],)).fetchone()
                state = task["state"] if task else "interrupted"
                if state in BUSY:
                    working.add(row["agent"])
                    if any(card["state"] == "pending" for card in cards(self.jobs.task_folder(row["task_id"]))):
                        state = "needs_input"
                preview = "" if row["private"] or not task or state in BUSY else split_result(task["result"])[0] or task["error"] or ""
                lines.append({"workspace": row["workspace"], "profile": row["profile"], "project": row["project"], "agent": row["agent"],
                              "name": row["name"], "chat": row["chat"], "title": "Conversa privada" if row["private"] else row["title"],
                              "state": state, "when": task["updated"] if task else row["created"], "by_opus": row["id"] in handed,
                              "preview": " ".join(preview.split())[:160]})
        for agent in team:
            agent["working"] = agent["id"] in working
        talks = db.execute(f"""SELECT id,title,updated FROM chats WHERE agent_id=? AND archived=0 AND id {KEPT}
            AND EXISTS (SELECT 1 FROM turns WHERE chat_id=chats.id) ORDER BY updated DESC,rowid DESC LIMIT 6""", (assistant["id"],)).fetchall()
        continues = ""
        if talks and dt.datetime.now(dt.timezone.utc) - dt.datetime.fromisoformat(talks[0]["updated"].replace("Z", "+00:00")) < RECENT:
            last = list(self.turns(db, db.execute("SELECT * FROM chats WHERE id=?", (talks[0]["id"],)).fetchone()))[-1]
            if last["state"] not in (*BUSY, "needs_input") and not last["private"]:  # it would refuse another request
                continues = talks[0]["id"]
        waiting = [line for line in lines if line["state"] == "needs_input"]
        running = [line for line in lines if line["state"] in BUSY]
        return {"assistant": {key: assistant[key] for key in ("id", "name", "project_id")} | {
                    "provider": assistant["settings"]["provider"], "model": assistant["settings"]["model"],
                    "call": assistant["settings"]["call"], "talks": [dict(talk) for talk in talks], "continues": continues},
                "profiles": profiles, "waiting": waiting, "running": running,
                "recent": [line for line in lines if line not in waiting and line not in running][:LINES],
                "days": self.requests_by_day(db)}

    @staticmethod
    def requests_by_day(db):
        """Requests of the last two weeks, in the time of this computer, including the ones made to Alvis."""
        today = dt.datetime.now().astimezone().date()
        days = {today - dt.timedelta(days=back): {"codex": 0, "claude": 0, "agy": 0} for back in range(DAYS - 1, -1, -1)}
        since = (dt.datetime.now(dt.timezone.utc) - dt.timedelta(days=DAYS + 1)).isoformat()
        for row in db.execute("""SELECT t.created,p.provider FROM turns t JOIN profiles p ON p.id=t.profile_id WHERE t.created>=? GROUP BY t.task_id""", (since,)):
            day = days.get(local_day(row["created"]))
            if day is not None and row["provider"] in day:
                day[row["provider"]] += 1
        return [{"day": day.isoformat(), **count} for day, count in days.items()]
