---
name: coding
description: Abra o Opus Agent com /coding para trabalhar em projetos com Codex e Claude, acessar conversas e gerenciar dispositivos, skills e integrações.
license: MIT
metadata:
  version: "62"
  codingOpus: '1'
  upstream: 'Kc1t/alethe-orchestrate-skill@ab81104 + n1systempc/obsidian-second-brain@4f43c49'
---

# Opus Agent

No Windows, o pacote nativo usa WPF e inclui o runtime .NET. Os dados dos agentes e o
serviço local são os mesmos da versão anterior. macOS/Linux mantêm os launchers web.

Em **Agentes**, use a faixa de perfis no topo para alternar entre
espaços com projetos e bots próprios. Você pode mover um projeto com seus bots e
conversas para outro perfil em **Configurações do projeto**.
Em **Novo agente**, dê um nome, escolha um provedor e vincule uma pasta se precisar.
Abra **Contexto do agente** para consultar ou baixar o `context.md`: um resumo limitado
com memórias essenciais e trechos recentes. O histórico completo fica nos chats do agente
e pode ser pesquisado em **Conhecimento do agente**, sem carregar tudo em cada pedido.
Mensagens marcadas como privadas ficam fora do resumo e da busca compartilhada.
Ao abrir um agente, suas conversas aparecem abaixo dele na lista lateral. Use **Buscar conversas**
para localizar uma pelo título e **Retomar conversa** para voltar à última do perfil.
A lista alterna entre **Agentes** e **Projetos**, e o painel de contexto redimensionável abre pelo cabeçalho.
O seletor de agente do próximo pedido fica junto do campo de mensagem.
Cadastre uma pasta, escolha Codex ou Claude e envie o pedido. Trocar
de agente mantém a conversa no Opus Agent e leva um contexto curto ao provedor escolhido.
Cadastre pastas adicionais no projeto e escolha a pasta ao abrir a conversa.
Use o checkpoint para preservar decisões, arquivos, verificações e pendências.
Selecione o modelo adequado à tarefa. Em **Dispositivos**, vincule o computador ao
serviço móvel com código de uso único. Libere o acesso separadamente em cada projeto.
O aplicativo usa os logins locais dos provedores. Os chats e checkpoints pertencem
a cada agente e podem ser consultados junto do Markdown **Contexto do agente**.

## Configurações

A engrenagem lateral abre uma página com busca e seções para Geral, Aparência,
Notificações, Contas e modelos, Skills e integrações, Dispositivos e Atualizações.
O botão Voltar retorna à área anterior e preserva o rascunho da conversa.

O clique direito ou o botão **…** de cada agente reúne suas ações. O painel à direita
abre as **Configurações do agente**, com nome,
modelo padrão, instruções, conhecimento, contexto Markdown e pastas/permissões do projeto.
As instruções e o modelo padrão valem para os próximos pedidos. O pedido em andamento
mantém sua configuração. Abrir o painel preserva o chat e o rascunho. Em **Uso restante**,
consulte a cota do login do CLI, compartilhada pelos agentes, e os horários de renovação.
A leitura é separada da janela de contexto e respeita os limites de consulta do provedor.
Salvar usa a revisão original para impedir que uma edição
sobrescreva alterações de outra janela. A permissão de alterar arquivos continua explícita
em cada pedido; as permissões dos dispositivos continuam definidas por pasta.

No chat, Enter envia o pedido e Shift+Enter insere uma nova linha. As atividades do
agente são recolhíveis; o texto das respostas e os blocos de código têm cópia dedicada.
O compositor mantém visível a permissão atual.

## Fila, conhecimento e perguntas

Durante uma resposta, **Adicionar à fila** guarda o próximo pedido com o provedor,
modelo e permissão escolhidos. A fila persiste após fechar o aplicativo. Você pode
pausar, editar, reordenar ou cancelar os pedidos que ainda não iniciaram. Pedidos na
mesma pasta aguardam a execução anterior; pausar a fila não interrompe a tarefa atual.

Em **Conhecimento do agente**, adicione decisões e fixe apenas o essencial. As memórias
fixadas têm um limite total de 8 KB; o restante fica pesquisável. O resumo é atualizado
automaticamente. Memórias editadas ou fixadas por você ficam protegidas contra alterações
da IA. Decisões dos checkpoints também podem alimentar o conhecimento pesquisável.

Os pedidos enviados pelo aplicativo recebem três ferramentas locais: descobrir ferramentas,
chamar a ferramenta escolhida e perguntar ao usuário. A busca de histórico e a edição de
memórias são descobertas conforme a tarefa. Uma pergunta aparece no próprio chat, com
opções e texto livre; responda ou recuse explicitamente. Responder não altera as permissões
de arquivos do pedido.

O indicador **Contexto** usa os dados fornecidos pelo provedor, separado da cota da conta.
Quando o Codex informa pelo menos 80% da janela ocupada, o aplicativo solicita compactação
após a resposta. O indicador só confirma a conclusão ao receber o evento do provedor.
No Claude, a medição é aproximada quando há dados suficientes; sem dados, mostra indisponível.

No Windows nativo, anexe até cinco arquivos de até 8 MB por pedido. O aplicativo guarda
uma cópia para a conversa, sem modificar o original. Abra **Arquivos alterados e diff**
no cabeçalho do chat para revisar o Git. As notificações de conclusão, falha e pergunta
aparecem quando o aplicativo está em segundo plano; podem ser desligadas em Configurações.
O Windows também controla a exibição dessas notificações.

## Skills independentes

- **Alvis Memory** organiza as notas do Obsidian, acessíveis em **Second Brain**.
  Use a skill para consultar o vault. O comando `brain.py` encaminha as consultas.
- **Orchestration Opus** define como executar, revisar ou delegar. Use a IA da sessão em
  tarefas comuns. Acione a skill para segunda opinião ou orquestração pedida pelo usuário.

Em **Configurações → Skills e integrações**, veja a instalação no Codex e no Claude Code e instale ou
atualize os pacotes administrados pelo editor. Cópias mantidas em checkouts locais usam
o Git do próprio checkout.

A configuração de primeiro uso usa a Alvis Memory se disponível. Sem o hook do plugin,
rode `scripts/brain.py install --no-desktop` para configurar as rotas globais.
Consulte a skill Alvis Memory para usar o vault.

## Automações

Na aba **Automações**, escolha agente, pedido, pastas e horário. O agendador local
funciona em segundo plano enquanto estiver ligado. Para opções de agenda, histórico
e CLI, leia [references/automations.md](references/automations.md). Crie ou altere
automações só a pedido.

## Documentação de bibliotecas

Em **Configurações → Skills e integrações** do editor, configure o Context7 por cliente. Para dúvidas concretas
de API, migração ou configuração, confirme a versão instalada e, se o MCP Context7 estiver
disponível, use-o para buscar apenas o trecho necessário. Envie só a biblioteca, a versão
e a dúvida técnica genérica.

## Saída de terminal com RTK

O RTK é opcional. Em **Configurações → Skills e integrações**, o editor mostra se ele está instalado, ativa ou
desativa o hook por cliente com o próprio `rtk init` e exibe a economia medida pelo `rtk gain`.
O editor não instala o binário: mostra o comando para a pessoa rodar. Com o RTK ativo, use
`rtk bypass <comando>` quando precisar da saída completa.

## Comandos

Use `/coding` no Claude Code, `$coding` no Codex ou peça em texto.

| Pedido | Ação |
| --- | --- |
| Tarefa comum ou `econômico` | Resolver com a IA atual e verificações locais |
| `segunda opinião <tarefa>` | Revisão delimitada com um subagente do cliente |
| `onde`, `consultar`, `registrar` | Usar a Alvis Memory |
| `setup` | Configurar o vault com a Alvis Memory e registrar as rotas globais |
| `editor` | Rodar `scripts/editor_server.py --launch` com o Python da skill. O servidor local abre o aplicativo ou o navegador |
| `ajuda` | Mostrar os comandos desta tabela |

No Windows, use `py -3` se disponível ou o caminho absoluto do Python 3.9+. Se o servidor local
for bloqueado, informe o erro. A autorização para delegar não inclui publicar conteúdo, instalar
outra integração ou mudar de conta. Respeite os limites de ferramenta do cliente.
