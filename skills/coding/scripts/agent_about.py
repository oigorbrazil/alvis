"""What the person wrote about themselves in a profile. Every agent of the profile reads it in each request."""
from agent_trash import KEPT, NOT_VOICE
from remote_jobs import RemoteError

ABOUT_LIMIT = 2000
FIELDS = ("about", "replies")


class AgentAbout:
    def about(self, db, body, workspace):
        values = {}
        for name in FIELDS:
            if name in body:
                text = body[name]
                if not isinstance(text, str) or len(text.strip()) > ABOUT_LIMIT:
                    raise RemoteError(f"Escreva até {ABOUT_LIMIT} caracteres em cada campo.")
                values[name] = text.strip()
        if values:
            db.execute(f"UPDATE workspaces SET {','.join(name + '=?' for name in values)} WHERE id=? AND id {KEPT}",
                       (*values.values(), workspace))
        row = db.execute(f"SELECT name,about,replies FROM workspaces WHERE id=? AND id {KEPT}", (workspace,)).fetchone()
        if not row:
            raise RemoteError("Perfil indisponível.")
        agents = db.execute(f"""SELECT COUNT(*) FROM profiles a JOIN projects p ON p.id=a.project_id
            WHERE p.workspace_id=? AND a.execution_only=0 AND a.id {KEPT}
            AND a.id {NOT_VOICE}""", (workspace,)).fetchone()[0]
        return {**dict(row), "agents": agents, "limit": ABOUT_LIMIT}

    def about_person(self, db, project):
        """Read when the request starts, so an edit counts from the next one, also in conversations already open."""
        titles = (("about", "Sobre a pessoa"), ("replies", "Como ela prefere as respostas"))
        if self.opus_project(db, project):
            # Alvis serves every profile: it reads what was written in each one.
            parts = [f"{title}, no perfil {row['name']}\n{row[name][:1200]}" for row in db.execute(
                f"SELECT name,about,replies FROM workspaces WHERE id {KEPT} ORDER BY rowid LIMIT 6") for name, title in titles if row[name]]
        else:
            row = db.execute("SELECT about,replies FROM workspaces WHERE id=(SELECT workspace_id FROM projects WHERE id=?)",
                             (project,)).fetchone()
            parts = [f"{title}\n{row[name]}" for name, title in titles if row and row[name]]
        if not parts:
            return ""
        return "\n\n".join(("Escrito pela pessoa que usa este agente, para todos os agentes dela. Use quando ajudar no pedido, "
                            "sem repetir estes dados à toa. Se as instruções deste agente disserem outra coisa, siga as do agente.",
                            *parts))
