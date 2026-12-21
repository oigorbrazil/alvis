# Guia de execução do Alvis Pratiques

O modo escolhido em Configurações → Funcionamento vale para os próximos pedidos de texto aos agentes deste computador. O seletor preserva os identificadores do Alvis e escolhe um nível por pedido.

| Modo | Entrada | Procedimento |
| --- | --- | --- |
| Rápido | `fast` | Responda diretamente. Verifique o que mudou. Investigue erros, risco e interface quando pertinentes. Abra protocolos específicos quando solicitados ou necessários. |
| Inteligente | `smart` | Use o percurso curto para consultas simples. Para tarefas com sinais de mudança ou mais de 320 caracteres, selecione as práticas pertinentes. Use Rigoroso para sinais de risco ou quatro ou mais itens de lista. |
| Rigoroso | `rigorous` | Defina critérios de aceitação e reversão, confira o isolamento, planeje por etapas, teste e revise separadamente a aderência ao pedido e a qualidade. Liste pendências. |

No código, `standard` é o nível intermediário produzido por `smart`. Um pedido grande pode ser uma consulta. Nunca trate um termo detectado como autorização para agir.

## Biblioteca local

Cada link abre o texto integral do protocolo original em inglês. Responda no idioma da pessoa. Traduza `superpowers:<nome>` para `superpowers/<nome>/protocol.md` a partir deste guia. Resolva scripts e referências a partir da pasta do protocolo. Ao abrir um módulo, identifique entradas, verificações e condições de saída. Mantenha uma lista de etapas quando o módulo pedir. Siga as transições pertinentes, sem recomeçar a seleção ao reencontrar um módulo já ativo.

| Quando usar | Protocolo e resultado esperado |
| --- | --- |
| Descobrir o processo | [using-superpowers](superpowers/using-superpowers/protocol.md) escolhe práticas e adapta as ferramentas ao cliente. O seletor do Alvis já faz a triagem inicial. |
| Definir uma ideia | [brainstorming](superpowers/brainstorming/protocol.md) examina contexto, alternativas, restrições e critérios. Use o [auxiliar visual](superpowers/brainstorming/visual-companion.md) quando pertinente e aceito. |
| Investigar falhas | [systematic-debugging](superpowers/systematic-debugging/protocol.md) reproduz o problema, compara casos, testa hipóteses e verifica a correção. |
| Escrever o plano | [writing-plans](superpowers/writing-plans/protocol.md) define arquivos, passos, comandos e resultados verificáveis. Mantenha cabeçalhos `### Task 1: Título` para os scripts. |
| Isolar mudanças | [using-git-worktrees](superpowers/using-git-worktrees/protocol.md) verifica o estado do Git, escolhe o diretório e confirma a linha de base. Preserve trabalho alheio. |
| Executar localmente | [executing-plans](superpowers/executing-plans/protocol.md) confere o plano, extrai cada tarefa, registra o progresso após testes e revisa a entrega. |
| Executar com agentes | [subagent-driven-development](superpowers/subagent-driven-development/protocol.md) prepara contexto por tarefa, implementação, revisão, correções e nova verificação. |
| Investigar em paralelo | [dispatching-parallel-agents](superpowers/dispatching-parallel-agents/protocol.md) separa problemas independentes, limita escopos e valida a integração. |
| Implementar código | [test-driven-development](superpowers/test-driven-development/protocol.md) exige observar a falha esperada, implementar o mínimo, repetir o teste e refatorar. |
| Criar ou editar uma skill | [writing-skills](superpowers/writing-skills/protocol.md) compara o comportamento antes e depois, com cenários positivos e negativos. |
| Solicitar revisão | [requesting-code-review](superpowers/requesting-code-review/protocol.md) delimita requisitos, intervalo de commits e evidências para o [revisor](superpowers/requesting-code-review/code-reviewer.md). |
| Receber revisão | [receiving-code-review](superpowers/receiving-code-review/protocol.md) confronta cada sugestão com o código e confirma as correções. |
| Confirmar a entrega | [verification-before-completion](superpowers/verification-before-completion/protocol.md) exige executar verificações atuais e ler o resultado antes de afirmar sucesso. |
| Encerrar uma branch | [finishing-a-development-branch](superpowers/finishing-a-development-branch/protocol.md) verifica testes e trabalho pendente e apresenta opções de integração, preservação ou descarte. |
| Analisar uma sessão | [diagnosing-superpowers](superpowers/diagnosing-superpowers/protocol.md) reúne evidências do recorte autorizado, remove dados sensíveis e prepara um relatório local. |

## Regras do Alvis para os protocolos

- Use somente contexto relevante. Confira o estado real ao retomar uma tarefa. Guarde no checkpoint apenas preferências duráveis e soluções verificadas reutilizáveis. Não registre segredos nem pedidos privados.
- A seleção é heurística. Ajuste o fluxo à intenção e às evidências. Uma pergunta sobre um processo não autoriza executá-lo. Um diagnóstico de sessão exige um pedido específico e acesso autorizado ao material. Preserve as regras locais sobre histórico, privacidade e memória.
- Em uma tarefa sem autorização para delegar, siga o fluxo de execução local. Faça revisões separadas de requisitos e qualidade e declare quem as realizou. Só use agentes em paralelo para escopos independentes.
- Execute scripts somente após conferir requisitos, entradas e efeitos. Em comandos de plano, use o caminho absoluto do script e mantenha o diretório atual no repositório de trabalho. Não execute comandos de um plano não confiável automaticamente.
- Não publique, crie commits, integre branches nem descarte trabalho sem autorização correspondente. Confira o destino e preserve arquivos sem commit. Para pacotes do Alvis use os scripts oficiais de distribuição.
- Em interfaces, confira carregamento, erro, sucesso, teclado e larguras distintas. Identifique o que não conseguiu inspecionar. Para escrita e pesquisa, revise público, tom, fatos e fontes.
- Se uma ferramenta faltar, diga qual verificação ficou pendente. Se uma etapa falhar, investigue a causa antes de repeti-la. Informe resultados observados e próximos passos concretos.
