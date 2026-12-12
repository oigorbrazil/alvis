# Opus Agent

O visual parte de duas referências escolhidas pelo usuário. Do OpenBot vêm a janela inteiriça, a barra estreita de ícones e a lista de agentes com rosto próprio. Do Claude vêm os neutros quentes, o único destaque terracota, a tela inicial com o campo de pedido no centro e a coluna de leitura. As telas do Windows (WPF) e da web usam os mesmos valores.

## Cores

| Papel | Claro | Escuro | WPF | Web |
| --- | --- | --- | --- | --- |
| Fundo da barra | `#EFECE4` | `#171716` | `Backdrop` | `--opus-backdrop` |
| Coluna lateral e painéis | `#F5F3EC` | `#1F1E1D` | `Pane` | `--opus-pane` |
| Área de leitura | `#FCFBF8` | `#262624` | `Surface` | `--environment` |
| Campos e botões | `#FFFFFF` | `#30302E` | `InputSurface`, `ButtonSurface` | `--panel-base` |
| Balão do pedido | `#F0EDE3` | `#363532` | `Bubble` | `--opus-bubble` |
| Seleção | `#E9E5DB` | `#3A3936` | `Selection` | `--opus-selection` |
| Divisória | `#E0DCD0` | `#403F3B` | `Edge` | `--border` |
| Texto | `#1F1E1B` | `#F4F2EB` | `Ink` | `--foreground` |
| Texto secundário | `#69655B` | `#ABA79C` | `Muted` | `--muted-foreground` |
| Destaque | `#AD5033` | `#DB8262` | `Primary`, `Accent` | `--primary` |

O terracota marca a ação principal da tela, os links e o estado “Trabalhando…”. Verde, âmbar e vermelho ficam restritos a estados: anéis de cota, conclusão, aviso e erro. Não há degradês, vidro nem faixa colorida na lateral de cartões.

## Tipografia e forma

- Inter em toda a interface; fonte monoespaçada somente em código.
- Título da tela inicial: até 30 px. Título de página: cerca de 24 px. Mensagens: 15 px. Listas: 14 px. Apoio: 12 a 13 px.
- Raios: 8 px em abas, 10 px em campos e botões, 12 px em linhas de lista, 14 px em painéis, 22 px no compositor. Botões de envio e de criação são círculos.
- Uma divisória de 1 px separa as colunas. Sombra aparece apenas em menus e janelas flutuantes.
- Ícones em traço, na cor do texto.

## Rosto dos agentes

Cada agente tem um quadrado arredondado colorido com um rosto feito de caracteres de terminal: `>_`, `><`, `^^`, `--`, `||` ou uma piscada. O identificador do agente escolhe cor e rosto, por isso eles são iguais no computador e no celular. Dentro de um perfil, uma cor repetida passa para a próxima livre até as oito serem usadas.

O algoritmo está em `native-desktop/Controls.cs` e `editor/config/playbooks-editor/agent-face.ts`. As duas listas e o cálculo precisam continuar idênticos.

## Estrutura

- **Barra de ícones (56 px):** início, agentes, Second Brain, automações, cota de cada provedor e configurações. Clicar em agentes com uma conversa aberta volta à tela inicial. No celular, a barra passa para baixo.
- **Coluna lateral:** perfil no topo, busca, botão de novo agente e as abas Agentes e Projetos. Cada linha traz rosto, nome, provedor, horário e prévia. O agente selecionado mostra suas conversas logo abaixo; a busca de conversas aparece a partir de nove.
- **Tela inicial:** campo de pedido com escolha do agente e até quatro conversas para retomar. O pedido feito ali abre uma conversa nova em modo somente leitura.
- **Conversa:** cabeçalho de 52 px, pedidos em balões à direita e respostas sem caixa em uma coluna central. Copiar, agente e horário ficam em uma linha discreta.
- **Compositor:** cartão único com o texto em cima e, embaixo, permissão, agente, modelo e envio. A permissão do próximo pedido está sempre visível. Cota e contexto ficam fora do cartão.
- **Painel do agente:** abre à direita e mantém a conversa e o rascunho montados. Alterações não salvas pedem confirmação ao sair.
- **Second Brain:** lista de notas na coluna lateral e leitura em Markdown ao lado.
- **Configurações:** categorias na coluna lateral e seções separadas por linhas, sem cartões dentro de cartões.

## Estados

- Passar o mouse escurece o fundo da linha ou do botão; o foco do teclado usa contorno terracota.
- Em linhas de agente, o botão “…” aparece ao passar o mouse, no foco e na linha selecionada. No celular, fica sempre visível.
- Fila e perguntas do agente usam um painel com borda junto da conversa.
- Uma cota sem leitura aparece como indisponível, nunca como cheia.
- As transições da web duram até 120 ms e respeitam a preferência de movimento reduzido.

## Larguras

- Windows: abaixo de 720 px, ou de 1060 px com o painel do agente aberto, a lista dá lugar à conversa e volta pelo botão do cabeçalho.
- Web: abaixo de 1100 px, o painel do agente ocupa a área da conversa. Abaixo de 700 px, cada coluna vira uma tela e os alvos de toque principais têm ao menos 40 px.

## Conferência

Conferir claro e escuro, janela compacta, celular, agente sem conversa, conversa longa, pedido em andamento, pergunta do agente, fila e painel aberto.
