# Alvis

O visual parte de duas referências escolhidas pelo usuário. Do OpenBot vêm a janela inteiriça, a barra estreita de ícones e a lista de agentes com rosto próprio. As capturas do Claude orientam o contraste entre a coluna lateral e a conversa, a densidade da composição, os divisores discretos e a janela central de configurações.

## Cores

O aplicativo não tem cor de destaque própria: botões principais, links, controles ativos e foco usam a cor do texto, branco no escuro e preto no claro. A cor pertence aos agentes. Na conversa e nas tarefas, o botão de enviar, o medidor de contexto, os pontos de “trabalhando” e a linha selecionada usam a cor do rosto de quem responde. O Alvis é o único sem cor.

`AgentTone` pinta o botão cheio, `AgentMark` as marcas pequenas (mais escuras no claro) e `AgentSelection` mistura a cor ao fundo da lista. Cor de agente nunca vai em texto. Aviso, erro, sucesso, gráficos por provedor e as partes do contexto mantêm as cores deles.

| Papel | Claro | Escuro | WPF |
| --- | --- | --- | --- |
| Fundo atrás das configurações | `#E9E9E7` | `#101011` | `Backdrop` |
| Coluna lateral e painéis | `#F5F5F4` | `#1F1F22` | `Pane` |
| Área de leitura | `#FFFFFF` | `#18181A` | `Surface` |
| Campos | `#FAFAF9` | `#28282B` | `InputSurface` |
| Mensagem em edição | `#FAFAF9` | `#2C2C30` | `Composer` |
| Botões | `#ECECEA` | `#3D3D41` | `ButtonSurface` |
| Balão do pedido (pet branco-gelo) | `#F2F2F0` | `#28282B` | `Bubble` |
| Seleção | `#E3E3E0` | `#3D3D41` | `Selection` |
| Divisória | `#E2E2DF` | `#313135` | `Edge` |
| Texto | `#1D1D1F` | `#F1F1EF` | `Ink` |
| Texto secundário | `#636366` | `#A9A9AC` | `Muted` |
| Destaque e links | `#1D1D1F` | `#F1F1EF` | `Primary`, `Accent`, `Link` |

O fundo Preto, no escuro, tem só dois tons: `#000000` na janela, barras, páginas e menus, e `#171717` em campos, balões, botões, seleção e bordas. Dentro de um cartão cinza, botões e anexos voltam ao preto (`OneGrey`).

O fundo Quente, no claro, troca os cinzas por creme: `#FBF8F1` nas páginas, `#F2ECE0` nas barras e menus, `#FFFDF8` em campos e cartões, `#DED5C3` nas divisórias e `#2A2620` no texto.

Em Configurações → Aparência, a pessoa escolhe o tema (Claro, Escuro ou Acompanhar Windows), a cor de fundo (Neutro ou Quente no claro, Neutro ou Preto no escuro; cada tema lembra a sua), o tamanho do texto e as fontes independentes do chat e do código, com prévias ao vivo. O teste verifica, nos dois modos e em todos os fundos, contraste mínimo de 4,5 para 1 no texto e de 3 para 1 nas marcas coloridas.

## Tipografia e forma

- Inter em toda a interface; fonte monoespaçada somente em código.
- Na escala de 100%, títulos de entrada usam 24 a 26 px, títulos de página 22 px e títulos de seção 15 px. Mensagens e nomes em listas usam 14 px, com 21 px de entrelinha nas respostas. Textos de apoio usam 12 a 13,5 px.
- Raios: 8 px em abas, 10 px em campos e botões, 12 px em linhas de lista, 14 px em painéis, 22 px no compositor. O botão de envio mede 28 px, com seta para cima de 16 px. A criação na lista de agentes mantém o botão circular com o sinal de mais.
- Uma divisória de 1 px separa as colunas. Sombra aparece apenas em menus e janelas flutuantes.
- **Menus:** raio de 14 px, 6 px de respiro, linhas em 14 px com raio de 9 px e ícone de 15 px à esquerda. Os da lista de agentes abrem 6 px abaixo do botão, com a mesma borda direita (`DropEnd`). Um menu de classe própria precisa pedir o estilo com `SetResourceReference(StyleProperty, typeof(ContextMenu))`, ou abre branco.
- Ícones em um pacote único, de `art/icons/build.py`, que gera as cópias do Windows, do macOS e do Android: grade de 24, traço de 1,5 com pontas redondas, cantos largos e poucos detalhes, sem preenchimento. Abaixo de 18 px o traço engrossa para manter o mesmo peso. Geralmente de 18 px. O intervalo entre ícone e texto é de 8 px. As páginas centrais usam 24 px de margem interna e 18 px entre o cabeçalho e o conteúdo.

**Emojis:** com `emoji.zip` em `%LOCALAPPDATA%/Alvis/`, o app desenha os emojis da Apple no tamanho do texto, em mensagens, nomes, listas e avisos. Código e campos de digitação mantêm os caracteres. Sem o arquivo, ficam os do Windows, em uma cor.

## Rosto dos agentes

Cada agente tem um quadrado arredondado colorido com um rosto feito de caracteres de terminal: `>_`, `><`, `^^`, `--`, `||` ou uma piscada. O identificador do agente escolhe cor e rosto, por isso ele mantém o mesmo rosto em todas as telas. As oito cores são `#EE9C86`, `#E9C06A`, `#A8C98B`, `#82C4BA`, `#95B6EA`, `#B9A8E6`, `#E8A0BA` e `#CDBFA2`, com traço `#26221C`. Dentro de um perfil, uma cor repetida passa para a próxima livre até as oito serem usadas.

O algoritmo está em `native-desktop/Controls.cs`.

O Alvis usa a marca do aplicativo na cor do texto, em qualquer tamanho. Nenhum outro agente usa esse rosto.

O perfil é um círculo, para não se confundir com os agentes. Mostra a foto escolhida pela pessoa ou a inicial do nome. A foto é recortada no centro, reduzida e guardada somente neste computador.

## Estrutura

- **Barra superior (44 px):** substitui a barra de título do Windows, como no Claude. À esquerda, menu do aplicativo, lista lateral, voltar, avançar e a troca entre agentes e projetos; essa parte termina na coluna lateral. Ela e a barra de áreas têm o mesmo tom (`Pane`) em todas as telas e formam uma moldura única; só a página usa `Surface`, separada por uma linha `Edge` em cima e à esquerda. No centro, rosto do agente, nome da conversa em negrito e nome do agente em tom de apoio, com o botão “…”; nas outras telas, o nome da área. À direita, nova conversa, painel da conversa, configurações do agente e os botões da janela. A área livre arrasta a janela, e o botão de maximizar oferece os layouts de encaixe do Windows 11. Atalhos: Alt+← e Alt+→ no histórico, Ctrl+B na lista.
- **Lista de agentes (288 px):** segue a do OpenBot. No alto, a busca em forma de pílula com o funil de filtros dentro dela e o botão circular de criar. Abaixo, as abas Todos e Não lidas, com traço de 2 px na ativa e contador; o botão de ajustes escolhe quais abas aparecem, inclusive uma por pasta. O funil mostra cada escolha com um círculo à esquerda, cheio quando vale, e a quantidade à direita: tipo (agentes ou grupos), não lidas, trabalhando e pastas; a ordem (de criação, atividade recente ou não lidas primeiro) abre ao lado. “Todas as conversas” limpa tudo, e um ponto no funil avisa que há filtro ligado. O + oferece Novo agente, Novo grupo e Nova pasta. Cada linha tem 62 px, com rosto de 46 px, nome em 15 px, hora à direita e a última mensagem em uma linha; sem mensagens, “Iniciar conversa”. O provedor não aparece. O número de conversas com novidade fica sobre o rosto, e “…” (28 px, no meio da linha, com pontos de 3 px na cor do texto) toma o lugar da hora com o mouse ou o teclado; a linha continua acesa sob ele, e o botão fica enquanto o menu está aberto. Agentes abre direto no último agente ou grupo aberto em cada perfil (`RememberTalk`), sem tela inicial. O grupo mostra dois participantes, com o líder à frente.
- **Barra de áreas:** Dashboard, Agentes, Cérebro, Workflows, Tarefas, Ideias, Biblioteca, Seu Alvis e, depois de uma linha, Criar um espaço; embaixo, a cota de cada provedor e as configurações. Começa recolhida em 56 px, só com ícones, e o nome aparece na dica. O botão de Seu Alvis mostra o pet da pessoa, com 30 px e as mesmas reações do Dashboard. O botão no pé da barra expande para 184 px, com ícone e nome, e a escolha vale para as próximas vezes, em qualquer largura de janela. Abaixo de Criar um espaço fica cada espaço da pessoa, com o ícone dentro de um quadrado colorido de 20 px, ou com o desenho que a IA fez para o site; ele pulsa enquanto o Alvis trabalha e ganha um ponto quando fica pronto em outra tela. Clicar em agentes com uma conversa aberta volta à primeira tela da área.
- **Workflows:** um quadro pontilhado (20 px) que ocupa a página inteira. Os blocos têm de 240 a 330 px, com ícone, nome e estado acima do cartão e os campos dentro dele. As ligações são curvas tracejadas, que saem da direita e entram pela esquerda; a condição sai por Sim e por Não. O que controla o quadro flutua em grupos: nome e “Salvo” no alto à esquerda, estado, execuções anteriores, agenda e Executar no alto à direita, zoom embaixo à esquerda e Adicionar bloco embaixo ao centro. A borda do bloco mostra só o que pede atenção: escolhido e trabalhando no destaque, aprovação em aviso, falha em perigo. A resposta abre em um painel à direita (420 px), e os controles recuam. O quadro abre com zoom de pelo menos 80%, a partir dos primeiros blocos. Tudo o que o mouse faz também está no menu do bloco ou no teclado: setas, Delete, Ctrl+D, Ctrl+Z, Ctrl+Y e Esc.
- **Painel da conversa (304 px):** abre pelo botão de lista da barra superior e divide o lugar com as configurações do agente. As seções têm ordem fixa: Ambiente, Contexto, Uso, Ferramentas, Saídas e Alterações. O título abre e recolhe a seção; com Alt, todas. Recolhida, ela mostra um resumo à direita. O aplicativo lembra o que ficou aberto. Listas mostram 3 ou 5 itens e “Mostrar mais”. A barra do contexto usa as cores `Part1` a `Part4`, sempre com o nome e o valor embaixo. Valor estimado leva “≈”; o total vem do provedor. O painel só volta sozinho quando a lista, a conversa e ele cabem na janela.
- **Biblioteca:** à esquerda (256 px), a busca e uma árvore: Todos os arquivos, Recentes, Fora de pastas e Favoritos; os Agentes, cada um com as pastas dele, uma dentro da outra (recuo de 16 px, até 4 níveis); e “Arquivos do sistema” fixo no rodapé. Com o mouse ou o teclado, a contagem da linha dá lugar às ações e a seta de abrir toma o lugar do ícone. À direita, o caminho com o rosto do agente e cada pasta clicável, Nova pasta, ordem, três formas de ver e Selecionar. Depois vêm os cartões de pasta (150 px), com até três arquivos saindo dela na cor do agente; os tipos, em pílulas com a contagem; e os arquivos. No mosaico (padrão) a imagem fica sozinha e o nome aparece com o mouse; na grade o nome fica embaixo; a lista separa os dias. As colunas têm pelo menos 200 px. O nome da pasta é escrito nela mesma, sem janela: Enter guarda, Esc desiste. Ao arrastar, quem não pode receber fica com 40% de opacidade e aparece um cartão tracejado de Nova pasta. Escolhe-se vários pelo círculo do canto, por Selecionar, por Shift ou Ctrl e arrastando um retângulo no vazio; as ações ficam em uma barra flutuante. Marcar não redesenha a página. Um arquivo abre no centro, com setas para o anterior e o próximo e Esc para fechar.
- **Ideias:** uma coluna de até 760 px, sem cartões nem bordas. As ideias em destaque (até 4) vêm primeiro, sem título; depois, os temas, com três linhas cada e “Ver mais”. Cada linha tem um ícone de 40 px na cor do tema, tirada da mesma família dos rostos, título, até três linhas de texto e o menu “…”. Clicar abre uma prévia no centro da página, com Como funciona, O que está incluído, Quem faz e o pedido editável; só “Vamos lá” envia algo. Uma ideia dispensada vira uma linha com Desfazer e motivos opcionais.
- **Espaços:** a página de criação é uma coluna de até 760 px: a pergunta, o campo já começado com “Quero criar um espaço sobre”, os espaços que existem, com a imagem de cada site, e seis sugestões em cartões de borda fina, que preenchem o campo sem enviar. A IA fica no campo, ao lado de enviar, no seletor descrito em Provedor e modelo, com o esforço em texto suave depois do modelo. Depois do envio, a página vira uma conversa na mesma coluna: o pedido em balão à direita, a pergunta da IA com opções de largura inteira e Decida por mim, a etapa do momento com Parar e, quando o site fica pronto, o aviso em negrito, o resumo, o cartão com a imagem do site (até 440 px de largura), o ícone e o nome, e a sugestão de próximo passo. Aberto pelo cartão ou pela barra, o site ocupa a página inteira, sob um cabeçalho de 48 px com ícone de 24 px, nome, a hora dos dados com o botão de atualizar, Pedir mudança, o menu e fechar. Pedir mudança abre a conversa em um painel de 392 px à direita, com o site em uso; em janelas estreitas ela toma o lugar do site. O site é desenhado fora do WPF, então uma imagem dele fica no lugar enquanto a busca, os avisos ou um cartão estão na frente. O visual do site é da IA e não segue esta paleta.
- **Provedor e modelo:** dois botões lado a lado, separados por uma linha de 1 px: o provedor, com a marca e o nome, e o modelo. O mesmo seletor serve ao chat do agente, aos espaços e a Seu Alvis, onde “Quem responde” é uma linha com a marca e o modelo, sem esforço. O menu do provedor traz Claude, Codex e, onde o CLI dele está instalado, Antigravity; no chat, também Outro agente. O do modelo traz só os modelos daquele provedor, com a marca no escolhido, teclas de 1 a 9 nos outros e Padrão; depois de uma linha, Mais modelos e, nos espaços, Esforço. Trocar o provedor nunca leva junto um modelo que não é dele. Com pouco espaço, o nome do provedor some e fica a marca.
- **Provedores de IA** em Agentes reúne uma linha por provedor com plano, login, estado e cota. Ao selecionar um provedor, os detalhes mostram o e-mail em 16 px, linhas de nome (170 px) e valor com 32 px de altura e os atalhos para cota, aparelhos e cobrança; um dado que o provedor não informa não aparece. As outras contas ficam embaixo, com “Usar” e o menu de três pontos.
- **Conta** fica em Você e reúne o perfil do Alvis, a aparência sincronizada e os aparelhos, com a inicial do nome em um círculo de 40 px, os dados em linhas e os aparelhos em linhas de 44 px; o aparelho atual leva uma etiqueta.
- **Entrada:** tem dois conteúdos, no mesmo desenho: a conta do Alvis (criar e entrar) e a conexão do Claude e do Codex. Cobre a janela abaixo da barra superior, com uma coluna central de até 460 px: a marca, o título de 26 px, uma frase e um cartão `Pane` de raio 16 e margem interna de 20 px. O cartão começa pelo e-mail e pelo botão principal, com o texto à esquerda e a seta à direita; os outros logins vêm em duas colunas de botões de 44 px, e o que sobra ocupa a linha inteira. Só aparecem os logins ligados no serviço. Abaixo do cartão, no centro, ficam a troca entre criar e entrar e a saída sem conta. O pet fica ao lado da marca, acima do título. O login em andamento do Claude ou do Codex abre um cartão no lugar do botão.
- **Conectores:** dentro de Configurações, uma busca e, ao lado, Disponível e Conectado. Em destaque traz três cartões; cada categoria mostra quatro linhas em um bloco só e “Ver tudo”. Uma linha tem o ícone de 36 px, o nome, para que serve e Conectar; a própria linha abre a página do serviço. O ícone é a inicial em branco sobre uma cor, sem usar a marca do serviço. A página tem um botão principal, que muda com a situação: conectar, esperar o navegador, tentar de novo ou reconectar. Com o serviço conectado vêm exemplos de pedido, permissões, ações, agentes e Desconectar. No chat, a confirmação é um cartão com a pergunta, o que será enviado e Permitir, Permitir sempre e Recusar.
- **Tarefas:** um campo em cápsula com o rosto do agente, anexos, microfone e envio; o nome do agente e a permissão ficam logo abaixo. O pedido espera 6 segundos antes de sair, com Desfazer e Abrir. A lista vem em Precisa de você, Trabalhando, Na fila, Vistas (6) e Arquivadas (2), com “Mostrar todas”. Só o que precisa de você fica em negrito. Cada linha tem ícone, título, estado e rosto. Clicar abre a tarefa ao lado (430 px, mínimo 340, divisória ajustável); se a lista não couber em 380 px, a tarefa ocupa a página. Esc fecha. Uma resposta lida só muda de grupo depois que o painel fecha.
- **Coluna lateral:** busca e botão de novo agente no topo, perfil no canto inferior; a barra superior troca entre agentes e projetos. Cada linha traz rosto, nome, provedor, horário e prévia. O agente selecionado mostra suas conversas logo abaixo; a busca de conversas aparece a partir de nove.
- **Dashboard** — o pet acompanha o ponteiro e a voz. Clique para falar. Ele ocupa 42% da altura útil, entre 190 e 440 px, com limite de 60% da largura. Durante a conversa, cresce para 60% da altura útil até 620 px em 420 ms, respeitando as preferências de animação do Windows. O estado aparece abaixo em 22 px e os painéis recuam para 22% de opacidade. A resposta aparece em um cartão de até 600 px com as cores da página. Esc ou Cancelar encerra a conversa. Ao sair da página, a conversa continua no popup. Os painéis abaixo usam duas colunas e passam para uma abaixo de 816 px úteis. A atualização preserva o campo de pedido.
- **Pedido do Dashboard** (`HomeComposer.cs`): coluna de 720 px. O Alvis fala primeiro: o cumprimento da hora em Inter de 28 px e, embaixo, o que está acontecendo (quem trabalha, ou quem tem uma pergunta, que abre a conversa). Sem novidade, convida a escrever ou a clicar no pet para falar. Só o Alvis, com 46 px e sem nome, fica na borda do campo (`PetPlay.cs`). Ele anda, pula, dá cambalhota, acena e se esconde atrás do campo, com pausas de 1,4 a 4 s; o temperamento do pet muda o ritmo. Com alguém escrevendo, para e olha o texto. Sob o ponteiro, para e acena. Ele não fala nem ouve: isso é do pet grande. Dá para pegá-lo e levar a qualquer canto da janela, pendurado pela cabeça; ao soltar, cai ou salta de volta para o campo em até 1 s. Fica quieto com a janela em segundo plano ou com as animações do Windows desligadas. Para passar a tarefa a um agente, basta citar o nome dele no pedido. Embaixo, só o que serve: continuar a última conversa e o modelo do Alvis.
- **Balão do pedido:** canto de 12 px e respiro de 16 × 10. A cor é a do pet de quem responde, 30% sobre `Bubble` no escuro e 42% no claro, com contraste mínimo de 4,5:1. Muda na hora quando o pet muda.
- **Criar um agente** (`AgentCreatePage.cs`): é uma página ao lado da lista, nunca uma janela. A barra superior mostra o pet e o nome do rascunho, com Cancelar (ou Esc) à direita. No centro, uma coluna de até 420 px: o pet de 88 px ao vivo, as cores do pelo, os acessórios na cor escolhida, Nome, “Em que este agente deve ajudar?”, as linhas Modelo e Pasta do projeto e o botão Criar agente. O erro aparece acima do botão e o rascunho fica. Embaixo, Sugestões em cartões de 272 px que rolam de lado: cada um preenche nome, função e pet, sem trocar o modelo. Um perfil sem agentes abre direto nela.
- **Primeira mensagem:** depois de criado, o agente fala primeiro: quem é, uma pergunta e três primeiros pedidos em linhas com setinha. Um clique envia o pedido, e as linhas somem quando a conversa continua.
- **Cor da conversa:** seleção, envio, medidor e marcas usam a cor do pelo do pet (`coatTones`), a mesma do balão. Mudar o pet muda tudo na hora.
- **Primeira tela de Agentes:** campo de pedido com escolha do agente e até quatro conversas para retomar. O pedido feito ali abre uma conversa nova em modo somente leitura.
- **Conversa:** pedidos em balões à direita e respostas sem caixa em uma coluna central. Copiar, agente e horário ficam em uma linha discreta.
- **Compositor:** um cartão com anexar (+), o texto, o ditado e o envio em uma linha só. Com várias linhas, com arquivos ou em uma conversa nova, o texto sobe e os botões ficam embaixo. Os anexos são miniaturas de 112 × 64 px. Logo abaixo, sempre à vista, sem cartão e sem setinhas: pasta, Local, branch (só com Git) e permissão à esquerda; modelo, esforço em cinza e o medidor de contexto de 28 × 12 px à direita. As palavras viram ícones só quando não cabem: primeiro a permissão, depois pasta, Local e branch.
- **Painéis sobre a linha:** modelo e contexto abrem um painel para cima (`OpenFlyout`), que fecha ao clicar fora ou com Esc. O de modelo tem os provedores em uma coluna de ícones, versão, busca, lista com marcação redonda, modelos anteriores recolhidos e, no rodapé, esforço e velocidade. O de contexto tem 360 px: uso, barra por categoria, tamanho da compactação, tokens, porcentagens e listas recolhidas.
- **Resposta:** o texto do agente aparece na ordem em que foi dito. O que ele fez entre um texto e outro vira uma linha cinza (“Editou 3 arquivos, executou 2 comandos +9 −11”), que abre os passos. A lista de tarefas do agente fica em um cartão com borda: feito, em andamento e pendente. Não há rodapé. Copiar aparece ao passar o cursor, e a dica do botão diz quem respondeu, o modelo e a hora.
- **Painel do agente:** abre à direita e mantém a conversa e o rascunho montados. É uma página só, sem abas: nome e os grupos Cérebro, Sabe, Faz e Regras, cada um em um cartão de linhas. A linha mostra ícone, nome e valor atual, e só abre outra tela quando o assunto precisa de espaço, com Voltar no alto. Cada escolha é salva na hora; só as instruções têm botão e pedem confirmação ao sair sem salvar. Duplicar, mover e excluir ficam no menu do agente.
- **Cérebro:** lista de notas na coluna lateral. Ao lado, um cérebro visto de perfil, feito de pontos na cor do texto, com uma nota em cada ponto colorido e as ligações em linhas finas. O tamanho do ponto vem do número de ligações; a cor e a região, do assunto, com a família de cores dos rostos. Ele balança devagar em vez de girar, para continuar parecendo um cérebro, e para quando o mouse entra. Os nomes só aparecem sob o mouse, em um assunto escolhido, em uma busca ou de perto. Com as animações do Windows desligadas, fica parado. Ao abrir uma nota, a leitura em Markdown ocupa o lugar dele, com as notas ligadas no fim e “Cérebro” para voltar.
- **Avisos:** o sino fica na barra superior, antes dos botões da janela, com o número de avisos novos. Ele abre uma lista de 400 px agrupada por dia, com o rosto do agente, o título, a conversa e um trecho; um ponto na cor de destaque e o título em negrito marcam o que é novo. O aviso na tela é um cartão de 380 px perto do relógio, com a mesma estrutura e um botão para o lugar certo. Aparecem até três cartões; quatro ou mais de uma vez viram um só. Uma conclusão fica 8 segundos, uma pergunta ou falha, 20, e nada some com o mouse em cima. Só a pergunta usa o botão cheio, porque só ela trava o trabalho.
- **Alterações:** cada mudança feita no aplicativo responde com um cartão no alto da janela, centralizado, sobre a página, que não se move. Fundo `Popup`, borda fina, raio de 14, até 520 px, com um sinal verde no sucesso e vermelho no erro. Fica de 4 a 14 segundos, conforme o texto, e espera enquanto o ponteiro está nele. No máximo três. Quando dá para voltar atrás, o mesmo cartão traz Desfazer por 12 segundos. Não use barra na parte de baixo.
- **Marcas dos provedores:** a estrela do Claude na cor dela e o símbolo da OpenAI e o arco do Antigravity na cor do texto, sem redesenho, onde o provedor aparece com ícone. Elas indicam o provedor e não entram na marca do aplicativo.
- **Escolhas de configuração:** só o valor e a setinha, sem caixa, alinhados à direita (`CompactChoice`). A lista abre abaixo, também pela direita. A cor de fundo leva uma amostra de 26 × 16 antes do nome. Não use botões de opção (bolinhas).
- **Interruptores de configuração** usam uma trilha de 36 × 20 com círculo de 16 à direita do texto. Desligado fica cinza com o círculo à esquerda. Ligado usa a cor do texto, com o círculo na cor do fundo, à direita. Use o estilo `SettingSwitch` para ligar e desligar opções e mantenha caixas de seleção para escolher vários itens de uma lista.
- **Configurações:** três grupos na lateral separados por linhas finas. Ícones de 20, itens de 32 de altura, busca de 28 e cabeçalho de 44. Títulos de 15, rótulos de 14 e descrições de 13,5. As opções têm divisórias de 1 e respiro vertical de 12 de cada lado. O controle fica à direita e passa para baixo em larguras menores. Com texto na busca, a coluna mostra as opções encontradas, com a seção de cada uma embaixo do nome. Abrir uma opção rola até ela e a contorna na cor de destaque por cerca de dois segundos. Toda opção nova entra na lista de `SettingsSearch.cs`.

## Estados

- Passar o mouse escurece o fundo da linha ou do botão; o foco do teclado usa contorno na cor de destaque.
- Em linhas de agente, o botão “…” aparece ao passar o mouse, no foco e na linha selecionada.
- Na atividade do chat e de Tarefas, o pet de quem responde olha para cima ao pensar, abre um livro e vira a página ao ler arquivos, pastas ou memória e usa a lupa nas buscas locais e na internet. A ação mais recente ainda em execução define o gesto. Ao escrever ou executar comandos, ele digita no notebook. Quando precisa de resposta, acena. O fim bem-sucedido de uma tarefa em andamento dispara um salto com confetes. A comemoração se apaga sozinha e não se repete no histórico. No grupo, o pet aparece ao lado de “Respondendo…” só durante a vez daquele agente. Em Espaços, o pet do Alvis ocupa 54 px na linha de andamento e 28 px no cabeçalho. Em Ideias, ele olha para cima. Os três pontos na tampa do notebook acompanham a digitação. Com as animações do Windows desativadas, cada gesto vira uma pose estática.
- Enquanto o agente trabalha, o fim da resposta mostra a atividade ao vivo (`ChatActivity.cs`): um título com um brilho que passa a cada 1,8 s (“Pensando…”, “Lendo os arquivos…”, “Pesquisando na internet…”), há quanto tempo o pedido começou e a lista de passos do trecho atual. Cada passo tem um símbolo: giro na cor do agente, feito ou não concluído, com as linhas alteradas à direita. A lista tem até 208 px; depois disso, os passos antigos sobem e somem no topo. Quando o agente volta a escrever ou termina, a lista fecha em 220 ms. Com as animações do Windows desligadas, nada se move. Os passos prontos ficam recolhidos na linha cinza do lugar em que aconteceram, com “1 não concluído” quando algo falhou. Cada passo traz só nome de arquivo, termo de busca, site ou comando curto; saída de ferramentas, credenciais e pastas fora do projeto não aparecem.
- Fila e perguntas do agente usam um painel com borda junto da conversa.
- Uma cota sem leitura aparece como indisponível, nunca como cheia.

## Larguras

- Abaixo de 720 px, ou de 1060 px com o painel do agente aberto, a lista dá lugar à conversa e volta pelo botão da barra superior.

## Gráfico de pedidos

- Uma barra por dia, 14 dias, com Claude em cima de Codex e 2 px entre as partes. Sem eixo vertical: o total fica acima e o detalhe do dia aparece ao passar o mouse.
- As cores seguem o provedor e não mudam com o destaque: Claude `#C2613F` no claro e `#D9785A` no escuro, Codex `#3D7DC4` e `#5B93D6`, Antigravity `#A0528C` e `#C27BB0` (o roxo-avermelhado de Okabe-Ito). O trio foi conferido para daltonismo e contraste sobre `Pane`. A legenda traz o nome e o total de cada um.

## Uso e limites

- Segue a tela Usage do OpenBot. No alto, o seletor Uso | Limites e, à direita, CPU e RAM em anéis de 15 px (lidos a cada 2 s só com a página à vista), Agente, Medida (Custo ou Tokens), Período (7, 30, 90 dias ou 1 ano) e atualizar. Os filtros valem para tudo abaixo.
- Coluna de 236 px: o número principal em 44 px (US$ menor e cinza), conversas, parte da entrada que veio do cache e, quando houver, os pedidos sem tokens e os modelos sem preço. Depois, cada provedor com ponto da cor, marca, valor e a parte do total.
- Ao lado, custo ou tokens por dia, em barras de até 24 px, pontas de 4 px arredondadas só em cima, 2 px entre as partes, linhas de grade de 1 px com números redondos e até cinco datas. Passar o mouse ou as setas mostram o dia ao lado da barra, sem cobri-la. Um ano vai por semana; um período maior que o uso começa no primeiro pedido.
- Totais em quatro colunas (duas no estreito) e Detalhamento por Modelo, Agente ou Dia, oito linhas e “Mostrar todos”. Custo, parte, tokens e cache ficam alinhados à direita, em algarismos de mesma largura. “+” indica tokens de modelo sem preço; “sem preço” nunca vira zero.
- Rodapé com o início da contagem e a hora, e “Sobre estas estimativas” recolhido. A aba Limites guarda a cota e as escolhas de antes; o anel da barra, o Dashboard e os avisos de cota abrem nela.

## Janelas que pedem algo

- Abrem dentro do app (`Sheet.cs`), nunca como janela separada do Windows: o app escurece atrás e a folha fica no meio, com Esc para cancelar e Enter para o botão principal. As perguntas de sim ou não (`InApp.Show`) também. Só a barra do controle do PC e a tela cheia do computador remoto continuam fora, porque precisam ficar sobre outros programas.
- Uma moldura só (`DialogFrame.cs`): ícone de 38 px num quadrado arredondado, título de 19 px e, abaixo, para que serve. Depois os campos, cada um com o nome e uma dica curta, e um rodapé separado por uma linha com Cancelar e a ação principal à direita.
- A janela tem 520 px (600 com texto longo) e a altura do que contém, até 88% da tela; nunca abre alta e vazia. Uma janela sem campos explica em passos numerados o que fazer (Adicionar computador).
- Os botões do rodapé medem 34 px, sem margem embaixo (`DialogButton`); o principal tem a borda da própria cor, para ter a mesma altura do outro. Botões lado a lado (`Across`, `Row`) ficam centrados e não esticam. O teste mede altura e base dos dois.

## Pastas da lista de agentes

- Como no OpenBot: "Sem pasta" primeiro (só quando tem algo), depois cada pasta, na ordem que a pessoa escolheu. O cabeçalho da pasta tem 32 px: nome em negrito, a contagem em cinza e, à direita, a pasta aberta ou fechada. Não há setinha.
- Arrastar (`RosterDrag.cs`) não usa o arraste do Windows. A linha some do lugar, uma cópia dela com sombra segue o ponteiro e o resto da lista desliza em 150 ms para abrir espaço onde ela vai cair. A pasta que vai receber ganha fundo `Selection` e contorno fino. Ao soltar, a cópia desliza até o lugar; Esc devolve tudo.
- Agentes e grupos vão entre quaisquer duas linhas, dentro ou fora das pastas, e a ordem fica salva (op `place`, tabela `roster_positions`). Pastas vão entre as outras pastas (op `order`). Só se arrasta na aba Todos, sem busca, filtro nem ordem automática; durante o arraste a lista não se redesenha.
- A pasta vazia diz "Arraste agentes ou grupos para cá." Ao abrir uma pasta, as linhas descem para o lugar. O menu continua com "Mover para pasta" e, na pasta, "Mover para cima" e "Mover para baixo", para quem usa o teclado.

## Grupo

- Como no OpenBot, o grupo é uma conversa como as outras: rostos e nome no topo (com o menu "Editar grupo"), a pessoa à direita num balão e cada agente à esquerda com rosto, nome e o texto em markdown. Sem conversa, os rostos grandes e o nome ficam no meio.
- A caixa de mensagem tem "Mensagem para <grupo>", quem responde à esquerda e, à direita, chamada de voz (ícone de onda, vira X vermelho durante a chamada), microfone durante a chamada, parar e enviar.

## Resposta do agente

- O texto aparece palavra por palavra enquanto o agente escreve (`ChatTyping.cs`), cerca de 25 palavras por segundo e mais rápido quando há muito texto esperando, para nunca ficar mais de um segundo atrás. Respostas que já estavam prontas ao abrir a conversa aparecem inteiras. Sem animação quando o Windows pede menos animação.
- O texto segue o desenho do Claude (`MarkdownView.cs`): listas com marcador numa margem própria e listas dentro de itens recuadas, títulos pequenos no chat (19, 17 e 15,5), 12 px entre parágrafos, citação com barra à esquerda e linha fina para `---`.
- O agente escreve como o Claude: resposta primeiro, frases curtas, uma frase antes de cada etapa e, no fim, o que mudou e o que ficou pendente (`WRITING_PROMPT`). Os passos aparecem numa linha que abre ao clicar e não são recontados no texto.

## Botões no fim de uma linha

- Têm 30 px de altura, sem margem própria embaixo, fundo transparente e borda fina (`RowShape`). “Permissões” leva uma setinha que aponta para baixo e gira ao abrir; remover é a lixeira de 30 px, cinza, vermelha sob o ponteiro, com o nome “Remover” para leitores de tela.

## Abertura do aplicativo

A primeira tela usa o fundo `Pane` e mantém os controles da janela disponíveis. O pet escolhido acena duas vezes acima do nome Alvis. As estrelas e a faixa de atividade de 176 × 4 px são brancas. No tema claro, uma sombra neutra preserva o contraste. A etapa atual aparece em 14 px. A faixa indica atividade sem estimar uma porcentagem. Com as animações do Windows desligadas, o texto continua acompanhando cada etapa. Se a abertura falhar, a tela oferece **Tentar novamente**.

Quando o Dashboard fica pronto, o mesmo pet se desloca por 600 ms até o botão de voz e assume o tamanho da página. O gesto pode terminar no Dashboard. Com o movimento reduzido, o pet aparece diretamente no lugar final. A abertura é exclusiva da inicialização. As mudanças de página continuam com o indicador discreto de 120 × 3 px quando a espera passa de 500 ms e não há uma tela anterior guardada.

## Despedida

Ao fechar a janela visível, o pet acena duas vezes, sorri e fecha os olhos. O texto “Até logo!” fica centralizado em 26 px, com as mesmas estrelas brancas da abertura. A animação dura 1,04 s e acontece uma única vez por fechamento. Ao sair, as confirmações de salvamento vêm primeiro. O X continua respeitando a preferência de segundo plano. Se a janela estiver oculta, minimizada ou iniciando, o fechamento é direto. A despedida também é dispensada ao encerrar a sessão do Windows ou com as animações desativadas.

## Troca de telas

- A barra lateral tem uma linha `Edge` de 1 px à direita em todas as telas, com ou sem lista ao lado, que encontra a linha do título.
- A moldura (barra lateral e título) nunca é refeita. A tela anterior fica como está até a nova ter todo o conteúdo, e a troca acontece em um único quadro, sem blur nem fade.
- Todas as áreas ficam sobre `Surface`. Uma tela sem fundo próprio mostraria o `Backdrop` da janela e piscaria.
- Ao voltar, a área aparece como foi vista, na mesma rolagem, enquanto os dados são lidos de novo. Nas Configurações só o detalhe muda.
- Um clique não apaga o botão nem a janela. Depois de 0,6 s, o ponteiro mostra a espera.
- A tela que sai fica escondida, sem ser retirada, até a nova estar desenhada (`Show` alterna `page` e `cover`). Retirar primeiro deixava a janela vazia por até 60 ms enquanto o pet se movia.
- As Configurações se expandem a partir da engrenagem em 280 ms e encolhem de volta em 200 ms. Fecham no X, no Esc da busca ou com um clique fora da janela delas.
- Os avisos entram de cima em 180 ms e saem para cima em 480 ms, esmaecendo. Os de baixo sobem junto. A saída conta os quadros desenhados, e não o relógio: com a tela ocupada, ela espera em vez de pular para o fim.
- Com as animações do Windows desligadas, tudo abre e fecha de uma vez.
- Ao trocar tema ou fundo, `Recolour` repinta a janela inteira: a tela aberta, as áreas guardadas e a imagem atrás das Configurações.
- O teste `ExerciseSwitching` grava cada quadro e falha se a tela mudar mais de uma vez. `ExerciseScreen` lê a tela real do Windows e falha se ela ficar vazia no meio de uma troca.

## Ilha da voz

- Aparece quando a conversa por voz acontece fora do Dashboard. Com o Dashboard à vista e a janela em uso, a conversa fica na própria página.
- Fica no topo da tela em que está o ponteiro, sempre preta, com texto branco, em qualquer tema. O destaque usa a versão escura da cor escolhida.
- Fora do Dashboard, a voz aparece no topo da tela em uma faixa grafite de 288 × 68 px. O pet fica à esquerda, o estado no centro e Encerrar à direita. Sete barras azuis acompanham o microfone e dão lugar a três pontos enquanto o Alvis pensa. A primeira frase ou uma confirmação abre o cartão de 440 px para baixo. O cabeçalho permanece visível e o texto longo tem rolagem. Falar de novo recolhe a faixa sem tomar o foco do teclado.
- Movimento de mola com um único balanço curto. Com as animações do Windows desligadas, os tamanhos mudam de uma vez.
- A pergunta “Qual agente deve fazer?” mostra a tarefa em um bloco `#2A2A2D` e um botão por agente, com rosto e nome; o lápis marca quem pode alterar arquivos. As barras de som ficam no canto enquanto ela ouve a resposta.
- A resposta aparece frase a frase enquanto é escrita. A tecla para falar interrompe a qualquer momento.
- Nomes repetidos em perfis diferentes levam o perfil entre parênteses.
- Nunca toma o foco do teclado. Sai sozinha depois do tempo de leitura e espera enquanto o ponteiro está sobre ela.

## Conferência

Conferir claro e escuro, janela compacta, agente sem conversa, conversa longa, pedido em andamento, pergunta do agente, fila e painel aberto.
