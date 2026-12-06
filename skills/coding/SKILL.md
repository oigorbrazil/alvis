---
name: coding
description: Coding Opus é o editor e gerenciador das skills Memory Opus e Orchestration Opus. Use em /coding para abrir o editor, configurar skills, gerenciar contas e automações ou conectar o Context7 e o RTK.
license: MIT
metadata:
  version: "37"
  codingOpus: '1'
  upstream: 'Kc1t/alethe-orchestrate-skill@ab81104 + n1systempc/obsidian-second-brain@4f43c49'
---

# Coding Opus

## Skills independentes

- **Memory Opus** é a fonte das notas, conversas, checkpoints e do fluxo Continuar em.
  Use a skill para consultas e registros. A aba Memória usa o mesmo vault que os comandos
  e hooks já configurados. Os comandos antigos `brain.py` e `chat_memory.py` continuam
  encaminhando para a Memory Opus.
- **Orchestration Opus** define como executar, revisar ou delegar. Use a IA da sessão em
  tarefas comuns. Acione a skill para segunda opinião ou orquestração pedida pelo usuário.

Em **Integrações → Skills**, veja a instalação no Codex e no Claude Code e instale ou
atualize os pacotes administrados pelo editor. Cópias mantidas em checkouts locais usam
o Git do próprio checkout.

A configuração de primeiro uso usa a Memory Opus se disponível. Sem o hook do plugin,
rode `scripts/brain.py install --no-desktop` para configurar as rotas globais. Preserve
a autorização de captura de conversas e consulte a skill Memory Opus para usar o vault.

## Automações

Na aba **Automações**, escolha agente, pedido, pastas e horário. O agendador local
funciona em segundo plano enquanto estiver ligado. Para opções de agenda, histórico
e CLI, leia [references/automations.md](references/automations.md). Crie ou altere
automações só a pedido.

## Documentação de bibliotecas

Na aba **Integrações** do editor, configure o Context7 por cliente. Para dúvidas concretas
de API, migração ou configuração, confirme a versão instalada e, se o MCP Context7 estiver
disponível, use-o para buscar apenas o trecho necessário. Envie só a biblioteca, a versão
e a dúvida técnica genérica.

## Saída de terminal com RTK

O RTK é opcional. Na aba **Integrações**, o editor mostra se ele está instalado, ativa ou
desativa o hook por cliente com o próprio `rtk init` e exibe a economia medida pelo `rtk gain`.
O editor não instala o binário: mostra o comando para a pessoa rodar. Com o RTK ativo, use
`rtk bypass <comando>` quando precisar da saída completa.

## Comandos

Use `/coding` no Claude Code, `$coding` no Codex ou peça em texto.

| Pedido | Ação |
| --- | --- |
| Tarefa comum ou `econômico` | Resolver com a IA atual e verificações locais |
| `segunda opinião <tarefa>` | Revisão delimitada com um subagente do cliente |
| `onde`, `consultar`, `registrar` | Usar a Memory Opus |
| `setup` | Configurar o vault com a Memory Opus e registrar as rotas globais |
| `editor` | Rodar `scripts/editor_server.py --launch` com o Python da skill. O servidor local abre o aplicativo ou o navegador |
| `ajuda` | Mostrar os comandos desta tabela |

No Windows, use `py -3` se disponível ou o caminho absoluto do Python 3.9+. Se o servidor local
for bloqueado, informe o erro. A autorização para delegar não inclui publicar conteúdo, instalar
outra integração ou mudar de conta. Respeite os limites de ferramenta do cliente.
