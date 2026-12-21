"""Next steps inside a single agent chat. No provider request or task is started here."""
from hashlib import sha256
import re

from agent_conversation import split_result
from agent_search import fold
from remote_jobs import RemoteError, now


STARTERS = (
    ("Descobrir por onde começar", "Faça três perguntas, uma por vez, para descobrir o que quero resolver. Depois proponha um primeiro passo que caiba em 15 minutos."),
    ("Tirar uma ideia do papel", "Ajude-me a transformar uma ideia em um plano simples. Pergunte qual é a ideia e o que já tenho à disposição."),
    ("Encontrar algo para automatizar", "Pergunte quais tarefas mais se repetem na minha semana. Escolha uma e mostre como economizar tempo sem mudar nada ainda."),
)
STARTER_OPTIONS = {
    "Criar": (
        ("Esboçar um projeto", "Quero começar um projeto pequeno. Pergunte quem vai usá-lo e qual problema quero resolver. Depois proponha uma primeira versão que eu consiga testar."),
        ("Criar conteúdo", "Pergunte sobre meu público e minha área. Proponha cinco temas de conteúdo com um título e uma pergunta de abertura para cada um."),
    ),
    "Aprender": (
        ("Aprender com um exemplo", "Pergunte o que quero aprender e qual é meu nível. Explique com um exemplo prático e depois me dê um exercício curto."),
        ("Treinar uma conversa", "Pergunte qual conversa difícil quero preparar. Faça o papel da outra pessoa e me dê uma dica depois de cada resposta."),
    ),
    "Organizar": (
        ("Planejar a semana", "Peça meus compromissos e as tarefas pendentes. Organize a semana com tempo para imprevistos e destaque o que posso adiar."),
        ("Decidir entre opções", "Pergunte quais opções estou considerando e o que mais importa para mim. Monte uma comparação e mostre o que falta descobrir."),
    ),
}
OPTIONS = {
    "Explorar": (
        ("Usar outra abordagem", "Proponha duas maneiras diferentes de chegar ao mesmo resultado. Compare tempo, esforço e o que eu perderia em cada uma."),
        ("Buscar uma oportunidade", "Que problema relacionado ainda não resolvemos? Dê um exemplo concreto e proponha um experimento pequeno para verificar se vale a pena."),
    ),
    "Revisar": (
        ("Procurar pontos cegos", "Revise o resultado como alguém que precisa usá-lo pela primeira vez. Aponte até três pontos de dúvida e como resolvê-los."),
        ("Questionar uma premissa", "Qual é a suposição mais frágil da última resposta? Mostre um caso em que ela falha e como conferir isso na prática."),
    ),
    "Aplicar": (
        ("Montar uma lista de execução", "Converta o resultado em uma lista de ações por prioridade. Diga o que depende de mim e como saber quando cada ação está pronta."),
        ("Ensinar outra pessoa", "Transforme o que fizemos em um guia curto para alguém sem experiência. Inclua um exemplo e o erro mais comum a evitar."),
    ),
}
GENERAL = (
    ("Escolher a próxima ação", "Com base no que acabamos de fazer, qual é a ação de maior impacto que posso concluir hoje? Mostre como começar."),
    ("Ver um exemplo completo", "Mostre como aplicar o resultado da última resposta em um caso realista, do início ao fim. Identifique os dados ilustrativos."),
    ("Separar fatos de hipóteses", "O que ficou comprovado, o que ainda é hipótese e qual verificação simples reduziria mais a incerteza?"),
)


def initialize_growth(db):
    db.execute("""CREATE TABLE IF NOT EXISTS growth_saved(
        agent TEXT NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
        id TEXT NOT NULL, title TEXT NOT NULL, prompt TEXT NOT NULL, created TEXT NOT NULL,
        PRIMARY KEY(agent,id))""")


def local_options(topic, report):
    if report.get("pending"):
        yield "Revisar pendências", "Confira as pendências da última entrega. Separe o que já foi resolvido do que ainda precisa de ação e indique por onde começar."
    if report.get("files") or re.search(r"\b(teste[s]?|codigo|app|aplicativo|api|bug|funcao|python|sistema|implement\w+)\b", topic):
        yield "Testar os casos extremos", "Monte três testes para a última alteração, incluindo uma entrada vazia e um caso no limite. Descreva o resultado esperado de cada um."
        yield "Verificar regressões", "Revise a última alteração e identifique os fluxos existentes que podem ter sido afetados. Como testar cada um sem alterar arquivos?"
    if re.search(r"\b(texto|post|artigo|roteiro|e-mail|email|mensagem|publicacao)\b", topic):
        yield "Variar o tom", "Reescreva o texto em duas versões, uma direta e outra mais acolhedora. Preserve os fatos e destaque o que muda para o leitor."
        yield "Enxugar o texto", "Reduza o texto pela metade sem perder a ideia central. Mostre o que cortou e por quê."
    if re.search(r"\b(planilha|dados|grafico|relatorio|receita|preco|orcamento|vendas)\b", topic):
        yield "Conferir os números", "Revise as contas da última resposta, confira unidades e datas e destaque qualquer valor que precise de confirmação."
        yield "Comparar cenários", "Crie uma tabela com três cenários usando os dados disponíveis. Explique qual variável mais altera a conclusão."
    yield from GENERAL


def next_steps(workspace, chat, db):
    """Only use the latest answer. An older job should not supply the context for a private or new turn."""
    if not chat:
        return "", list(STARTERS)
    turn = db.execute("SELECT id,task_id,prompt,private FROM turns WHERE chat_id=? ORDER BY rowid DESC LIMIT 1", (chat,)).fetchone()
    if not turn or turn["private"]:
        return "", list(STARTERS)
    with workspace.jobs.db() as jobs:
        task = jobs.execute("SELECT result FROM tasks WHERE id=? AND state='succeeded'", (turn["task_id"],)).fetchone()
    if not task:
        return "", list(STARTERS)
    answer, report = split_result(task["result"])
    from agent_workspace import scrub_handoff
    supplied = [(scrub_handoff(item["title"]), scrub_handoff(item["prompt"])) for item in report.get("suggestions", [])]
    topic = fold(turn["prompt"][:1500] + " " + (answer or "")[:1500])
    return turn["id"], supplied + list(local_options(topic, report))


def growth_page(workspace, db, project, body):
    from agent_workspace import field
    agent = field(body, "agent", 40)
    chat = field(body, "chat", 40, optional=True)
    if not db.execute("SELECT 1 FROM profiles WHERE project_id=? AND id=? AND execution_only=0",
                      (project["id"], agent)).fetchone():
        raise RemoteError("Agente indisponível.")
    if chat and (workspace.trashed(db, chat) or not db.execute(
            "SELECT 1 FROM chats WHERE id=? AND agent_id=? AND project_id=?", (chat, agent, project["id"])).fetchone()):
        raise RemoteError("Conversa indisponível neste agente.")
    turn, choices = next_steps(workspace, chat, db)
    items = {}

    def options(pairs, limit):
        result = []
        for title, prompt in pairs:
            key = sha256(prompt.casefold().encode()).hexdigest()[:32]
            if key in items or not prompt.strip():
                continue
            items[key] = {"id": key, "title": title, "prompt": prompt}
            result.append(items[key])
            if len(result) == limit:
                break
        return result

    main = options(choices, 3)
    paths = OPTIONS if turn else STARTER_OPTIONS
    groups = [{"name": name, "items": options(pairs, 2)} for name, pairs in paths.items()]
    operation = body.get("operation", "list")
    if operation == "save":
        item = items.get(field(body, "id", 32))
        if not item:
            raise RemoteError("As sugestões mudaram. Abra a aba novamente.")
        db.execute("INSERT OR IGNORE INTO growth_saved VALUES(?,?,?,?,?)",
                   (agent, item["id"], item["title"], item["prompt"], now()))
    elif operation == "remove":
        db.execute("DELETE FROM growth_saved WHERE agent=? AND id=?", (agent, field(body, "id", 32)))
    elif operation != "list":
        raise RemoteError("Opção indisponível.")
    saved = db.execute("SELECT id,title,prompt FROM growth_saved WHERE agent=? ORDER BY created DESC", (agent,))
    return {"turn": turn, "suggestions": main, "groups": groups, "saved": [dict(row) for row in saved]}
