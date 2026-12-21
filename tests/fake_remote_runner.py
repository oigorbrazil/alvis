import json
import os
from pathlib import Path
import sys
import time

folder = Path(sys.argv[1])
worker = json.loads((folder / "plan.json").read_text(encoding="utf-8"))["workers"][0]
if "OPUS_AGENT_READY" in os.environ:
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "skills/coding/scripts"))
    from ready_task import MARK, pending_request, wait_for_request
    asked = wait_for_request(pending_request(), folder / "run/stop")
    if not asked:
        sys.exit(0)
    worker["task"] = worker["task"].replace(MARK, asked)
request_text = worker['task'].rsplit('\n\nPedido atual\n', 1)[-1]
ideas_text = ""
if '{"ideias":[' in request_text:  # it quotes recent requests, and theirs are not orders for this one
    ideas_text, request_text = request_text, ""
space_text = ""
first_question = request_text.startswith("Você ajuda uma pessoa que não programa a começar um espaço")
mending = request_text.startswith("Você acabou de criar o site desta pasta")
tuning = request_text.startswith("Você configura o Alvis")
if tuning:
    tune_asked, request_text = request_text.rsplit("\n\nPedido da pessoa\n", 1)[-1], ""
if first_question:
    space_question, request_text = request_text.rsplit("\n\nPedido da pessoa\n", 1)[-1], ""
if request_text.startswith("Você faz sites pessoais"):
    space_text, request_text = request_text, ""
output = folder / "run/workers/remote"
output.mkdir(parents=True)
(folder / "run/state.json").write_text(json.dumps({"status": "running", "workers": {}}), encoding="utf-8")
if "simulate missing native session" in request_text and worker.get("resume"):
    (output / "stderr.log").write_text(f"no rollout found for thread id {worker['resume']}", encoding="utf-8")
    (output / "outcome.json").write_text(json.dumps({"finishedAt": "2026-11-15T23:00:00Z",
        "status": "failed", "error": "session not found"}), encoding="utf-8")
    sys.exit(0)
def step(identity, state, kind, **fields):
    return {"type": "item." + state, "item": {"id": identity, "type": kind, **fields}}


steps = [step("read", "completed", "command_execution", actions=[{"type": "read", "path": "docs/arquitetura.md"}]),
         step("search", "completed", "command_execution", actions=[{"type": "search", "query": "contexto", "path": "src"}]),
         step("edit", "completed", "file_change", changes=[{"path": "src/contexto.py", "kind": "update", "added": 9, "removed": 3}]),
         step("check", "completed", "command_execution", command="git status --short", exitCode=128),
         step("test", "started", "command_execution", command="python -m unittest discover -s tests")]
if "simulate streaming" in request_text or ":render-native-layout:" in request_text:
    said = "Encontrei o contexto em `src/contexto.py`. Vou ajustar a leitura e conferir."
    plan = [("Encontrar a leitura do contexto", "completed"), ("Ajustar e conferir", "inProgress"), ("Contar o resultado", "pending")]
    (output / "stdout.log").write_text("".join(json.dumps(event) + "\n" for event in (
        {"type": "agent.delta", "id": "1", "text": "Working"}, *steps[:2], step("said", "completed", "agent_message", text=said),
        {"type": "plan.updated", "steps": [{"text": text, "state": state} for text, state in plan]}, *steps[2:])), encoding="utf-8")
renewed = ":limit-once:" in request_text and "Retomada após renovação da cota" in worker["task"].partition("\n\nPedido atual\n")[0]
if f":limit-{worker['provider']}:" in request_text and not renewed:
    # What the real runner leaves when the quota ends: Codex exits with an error, Claude answers with the notice.
    text = "Encontrei o cálculo do frete em src/contexto.py. Falta recalcular quando o endereço muda."
    written = [{"type": "agent.delta", "id": "1", "text": text}, *steps[:3]]
    if worker["provider"] == "claude":
        written[0] = {"type": "assistant", "message": {"content": [{"type": "text", "text": text}]}}
        notice = "You've hit your limit · resets 3pm (America/Sao_Paulo)"
        written.append({"type": "assistant", "message": {"content": [{"type": "text", "text": notice}]}})
        (output / "result.md").write_text(notice, encoding="utf-8")
    (output / "stdout.log").write_text("".join(json.dumps(event) + "\n" for event in written), encoding="utf-8")
    while ":limit-later:" in request_text and not (folder / "release").exists():
        time.sleep(.02)
    (output / "outcome.json").write_text(json.dumps({"finishedAt": "2026-11-15T23:00:00Z", "status": "failed",
        "error": "worker exited with status 1", "failureKind": "rate_limited"}), encoding="utf-8")
    sys.exit(0)
if "simulate streaming" in request_text:
    deadline = time.monotonic() + 10
    while time.monotonic() < deadline and not (folder / "release").exists() and not (folder / 'run/stop').exists():
        time.sleep(.025)
if ":guided" in request_text:  # takes messages while it works, as the processes of Codex and Claude do
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "skills/coding/scripts"))
    from agent_steer import Inbox

    heard = []
    log = open(output / "stdout.log", "a", encoding="utf-8")

    def tell(*events):
        log.write("".join(json.dumps(event) + "\n" for event in events))
        log.flush()

    def take(message):
        if ":guided-deaf:" not in request_text:
            heard.append(message["text"])
            tell({"type": "user.steer", **message}, *steps[2:3])

    tell(*steps[:2], step("said", "completed", "agent_message", text="Encontrei o contexto. Vou ajustar."))
    box = Inbox(output / "steer", take).open()
    deadline = time.monotonic() + 15
    while time.monotonic() < deadline and not (folder / "release").exists() and not (folder / "run/stop").exists():
        time.sleep(.02)
    box.close()
    log.close()
if ":voice-slow:" in request_text:
    (output / "stdout.log").write_text(json.dumps({"type": "agent.delta", "id": "1", "text": "Primeiro, abra o projeto. Depois, conf"}) + "\n",
                                       encoding="utf-8")
    deadline = time.monotonic() + 4
    while time.monotonic() < deadline and not (folder / "run/stop").exists():
        time.sleep(.02)
if request_text.startswith("wait"):
    deadline = time.monotonic() + 30  # long enough for slow CI; tests stop it explicitly
    while time.monotonic() < deadline and not (folder / "run/stop").exists():
        time.sleep(.02)
stopped = (folder / "run/stop").exists()
result = "Resposta de teste · ação concluída"
if ":guided:" in request_text and heard:
    result = "Pronto, com o que você pediu no caminho."
if ':ask-native:' in request_text:
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'skills/coding/scripts'))
    from agent_interactions import ask
    answer = ask({**worker['opusRuntime'], 'interactionDir': str(folder / 'interactions')},
                 [{'id': 'choice', 'question': 'Qual banco usar?', 'options': ['SQLite', 'PostgreSQL']}], timeout=15)
    result += '\nEscolha recebida: ' + str(answer['answers'].get('choice', 'cancelled'))
if ":connector:" in request_text:  # the same path that Codex and Claude take to a connected service
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'skills/coding/scripts'))
    from agent_tools import AgentTools
    path = folder / "connector-runtime.json"
    path.write_text(json.dumps({**worker['opusRuntime'], 'interactionDir': str(folder / 'interactions')}), encoding="utf-8")
    try:
        result = AgentTools(path).call("opus_tool_call", {"name": "planilha-da-equipe.create-page", "arguments": {
            "title": "Plano de maio", "text": "Três entregas, com a primeira no dia 6."}})["result"]
    except Exception as error:
        result = str(error)
if request_text.startswith("Você acabou de ser criado"):
    time.sleep(.8)  # long enough for the window to show that it is writing
    result = ("Oi! Eu reviso mudanças de código e aponto o que pode quebrar antes de publicar. Por onde você quer começar?\n<opus-checkpoint>" +
              json.dumps({"suggestions": [{"title": "Revisar a última mudança", "prompt": "Revise a última mudança do projeto e liste os problemas por gravidade."},
                                          {"title": "Achar riscos no projeto", "prompt": "Aponte os três pontos mais frágeis do projeto."},
                                          {"title": "Montar uma lista de conferência", "prompt": "Monte uma lista curta para conferir antes de publicar."}]}, ensure_ascii=False) + "</opus-checkpoint>")
if ":voice-slow:" in request_text:
    result = "Primeiro, abra o projeto. Depois, confira o título."
if ":voice-task:" in request_text:
    time.sleep(1.5)
    result = "Entendi, é um ajuste no título.\n\nTAREFA: Corrija o título da página inicial."
if ":answer-yes:" in request_text:
    result = "Sim.\nHá um prazo para hoje."
if ideas_text:
    def suggest(title, group, kind, icon, text, prompt, star=False, **more):
        return {"titulo": title, "descricao": text, "tema": group, "icone": icon, "destaque": star, "tipo": kind, "pedido": prompt,
                "passos": ["O agente lê o que já existe.", "O resultado chega em Tarefas."], **more}

    time.sleep(1.2)  # long enough for the window to show that it is thinking
    found = [suggest("Mais uma no caminho dos orçamentos", "trabalho", "tarefa", "file", "Uma variação da ideia escolhida.", "Compare os orçamentos.")] \
        if "quer mais 3 no mesmo caminho" in ideas_text else [
        suggest("Transforme as anotações do frete em um guia", "conhecimento", "tarefa", "brain",
                "Um guia curto com as regras de frete que hoje estão espalhadas em notas e conversas.",
                "Reúna as regras de frete das minhas notas e escreva um guia de uma página.", True, agente="Escritor", altera_arquivos=True),
        suggest("Receba os pedidos parados toda manhã", "rotina", "rotina", "bell",
                "Um aviso curto com o que está esperando resposta, antes de o dia começar.",
                "Liste os pedidos sem resposta há mais de dois dias.", True, quando="dias-uteis", hora=8),
        suggest("Converse sobre o próximo passo da loja", "projetos", "conversa", "chat",
                "Uma conversa para decidir o que fazer primeiro, com os prós e contras de cada caminho.",
                "Quero decidir o próximo passo da loja. Faça perguntas, uma de cada vez.", True)]
    if "Todas as ideias devem ser em dupla" in ideas_text:
        found = [suggest("Revise o guia em dupla", "trabalho", "tarefa", "file", "Escrita e revisão.", "Escreva o guia.",
                         agente="A1", revisor="A2", revisao="Revise as regras.", altera_arquivos=True)]
        found[0]["passos"] = ["O primeiro agente redige o guia.", "O segundo confere as regras e devolve o texto revisado."]
    elif "Só sugira tarefas ou rotinas específicas" in ideas_text:
        found = [suggest("Confira os dados do projeto", "projetos", "tarefa", "file", "Revisão do projeto.", "Confira os dados.", agente="A1")]
    result = "Aqui estão:\n" + json.dumps({"ideias": found}, ensure_ascii=False)
if first_question:
    result = '{"pergunta":""}'
    if "ask with:" in space_question:
        result = "Claro:\n" + json.dumps(json.JSONDecoder().raw_decode(space_question.split("ask with:", 1)[1])[0], ensure_ascii=False)
    elif "economia do brasil" in space_question:
        time.sleep(.6)
        result = json.dumps({"nome": "Economia do Brasil", "pergunta": "Que foco você quer para esse espaço sobre a economia do Brasil?",
                             "opcoes": ["Painel de indicadores", "Notícias e análises", "Economia para meu bolso"]}, ensure_ascii=False)
if tuning:
    asked_for = tune_asked.casefold()
    tuned = {"petCoat": "sky"} if "azul" in asked_for else {} if "pizza" in asked_for else {
        "call": "senhor", "tone": "formal", "rate": "-2", "popup": "island", "length": "enorme", "instructions": "Fale como o Jarvis."}
    time.sleep(.5)  # long enough for the window to show that it is reading
    result = "Pronto:\n" + json.dumps({"mudancas": tuned, "resposta": "Para pedir isso, fale com ele no Dashboard." if "pizza" in asked_for else ""}, ensure_ascii=False)
if ":voice-pc:" in request_text:
    result = "Preciso do Controle do PC para clicar nisso.\n\nPRECISA: controle do PC"
if mending:
    for name, content in json.loads((Path(worker["cwd"]) / "conserto.json").read_text(encoding="utf-8")).items():
        (Path(worker["cwd"]) / name).write_text(json.dumps(content), encoding="utf-8")
    result = "Pronto."
if space_text:
    wanted, place = space_text.rsplit("\n\nPedido da pessoa\n", 1)[-1], Path(worker["cwd"])
    if "answer with:" in wanted:
        asked = json.JSONDecoder().raw_decode(wanted.split("answer with:", 1)[1])[0]
        result = asked.pop("say", "Pronto.")
        wait = asked.pop("wait", 0)
        for name, content in asked.items():
            (place / name).parent.mkdir(parents=True, exist_ok=True)
            (place / name).write_text(content if isinstance(content, str) else json.dumps(content, ensure_ascii=False), encoding="utf-8")
        deadline = time.monotonic() + wait
        while time.monotonic() < deadline and not (folder / "run/stop").exists():
            time.sleep(.02)
    else:  # the site of the window test, with the steps that the window shows while it is made
        live = "economia do brasil" in wanted
        example, changing = Path(__file__).with_name("space_live_example" if live else "space_site_example"), (place / "index.html").exists()
        names = ["index.html"] if changing else ["index.html", "estilo.css", "painel.js"]
        with open(output / "stdout.log", "a", encoding="utf-8") as log:
            for number, name in enumerate(names):
                log.write("\n" + json.dumps({"type": "assistant", "message": {"content": [{"type": "tool_use", "id": str(number), "name": "Write", "input": {"file_path": str(place / name), "content": "x"}}]}}) + "\n")
                log.flush()
                (place / name).write_bytes((example / name).read_bytes())
                time.sleep(.6)
        if changing:
            page = (place / "index.html").read_text(encoding="utf-8")
            (place / "index.html").write_text(page.replace("<h1>Clientes da loja</h1>", "<h1>Clientes e entregas</h1>"), encoding="utf-8")
            result = "Agora o título mostra clientes e entregas."
        elif live:
            for name in ("fontes.json", "icone.svg", "espaco.json"):
                (place / name).write_bytes((example / name).read_bytes())
            result = ("O painel reúne a Selic, a inflação, o dólar e o desemprego, com a evolução dos últimos meses.\n\n"
                      "Próximo passo: Quer que eu destaque algum indicador específico para você?")
        else:
            (place / "dados.json").write_bytes((example / "dados.json").read_bytes())
            (place / "espaco.json").write_text(json.dumps({"nome": "Clientes da loja", "icone": "user", "descricao": "Quem está comprando, em que ponto está e quando falar de novo."}, ensure_ascii=False), encoding="utf-8")
            result = "Um quadro com as etapas da venda e os três clientes que você citou. Clique em um cartão para mudar a etapa."
if ":voice-named:" in request_text:
    result = "Vou passar para o Escritor.\n\nPARA: Escritor\nTAREFA: Revise o texto da página."
if ":make-files:" in request_text or request_text.startswith("Monte um plano de frete para a loja e prepare um guia de entrega."):
    place = Path(worker["cwd"])
    (place / "guia-do-frete.md").write_text("# Guia do frete\n\nRegras de entrega para a loja.\n\n- Até 2 kg: valor fixo\n- Acima disso: por distância\n\n| Região | Prazo |\n| --- | --- |\n| Sul | 3 dias |\n", encoding="utf-8")
    (place / "src").mkdir(exist_ok=True)
    (place / "src/frete.py").write_text("def frete(peso):\n    return 12 if peso <= 2 else 20\n", encoding="utf-8")
    (place / "precos.csv").write_text("produto,preco\nCaderno,18\nCaneta,4\n", encoding="utf-8")
    (output / "stdout.log").write_text("".join(json.dumps(event) + "\n" for event in (
        {"type": "assistant", "message": {"content": [{"type": "tool_use", "id": "1", "name": "Write", "input": {"file_path": str(place / "guia-do-frete.md"), "content": "x"}}]}},
        step("2", "completed", "file_change", changes=[{"path": "src/frete.py", "kind": "add"}, {"path": "src/antigo.py", "kind": "delete"}]))), encoding="utf-8")
    result = "Pronto. O guia está em `guia-do-frete.md` e os preços em [precos.csv](precos.csv)."
    if "suggestions" in request_text:
        ideas = [
            {"title": "Simular entregas por região", "prompt": "Compare o custo e o prazo de uma entrega de 2 kg para o Sul e o Nordeste. Mostre quais dados ainda faltam."},
            {"title": "Conferir a mudança de tarifa", "prompt": "Calcule o frete para 1,9 kg, 2 kg e 2,1 kg. A regra de peso do guia bate com o cálculo do sistema?"},
            {"title": "Explicar o prazo ao cliente", "prompt": "Transforme as regras do guia em uma resposta curta para quem pergunta quando o pedido vai chegar."},
        ]
        result += "\n<opus-checkpoint>" + json.dumps({"suggestions": ideas}) + "</opus-checkpoint>"
if ":render-native-layout:" in request_text:
    result += "\n\n## Contexto preservado\n" + "\n\n".join(
        f"Etapa {n}: o agente mantém decisões e arquivos do projeto durante a troca de provedor."
        for n in range(1, 9))
    result += "\n\n- **Verificação concluída**\n- [Documentação WPF](https://learn.microsoft.com/dotnet/desktop/wpf/)\n\n```python\nprint('contexto compartilhado')\n```"
    result += "\n\n| Agente | Estado |\n| --- | --- |\n| Codex | Concluído |\n| Claude | Concluído |"
(output / "result.md").write_text(result, encoding="utf-8")
(output / "outcome.json").write_text(json.dumps({"finishedAt": "2026-11-15T23:00:00Z", "sessionId": "fake-native",
                                               "account": "default", "status": "stopped" if stopped else "succeeded"}), encoding="utf-8")
