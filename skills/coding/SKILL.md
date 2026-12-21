---
name: coding
description: Abra o Alvis com /coding para trabalhar em projetos com Codex e Claude, acessar conversas e gerenciar skills e integrações.
license: MIT
metadata:
  version: "63"
  codingOpus: '1'
  upstream: 'Kc1t/alethe-orchestrate-skill@ab81104 + n1systempc/obsidian-second-brain@4f43c49'
---

# Alvis

O aplicativo descrito aqui é o do Windows: usa WPF e inclui o runtime .NET. No macOS há um aplicativo à parte, com agentes e
chat, Tarefas, Anotações, Biblioteca e Configurações; ele é aberto pela pasta Aplicativos, não por esta skill. No Linux,
a skill oferece a memória e os comandos, sem o aplicativo.

Em **Agentes**, use o perfil no canto inferior da lista para alternar entre
espaços com projetos e bots próprios, e para adicionar ou trocar a foto do perfil. Você pode mover um projeto com seus bots e
conversas para outro perfil em **Configurações do projeto**. Clique com o botão direito
em uma conversa para renomear, fixar no topo, arquivar ou excluir. Agentes, perfis e conversas excluídos
ficam por 30 dias, ou pelo prazo escolhido em **Configurações → Dados**, em **Configurações → Lixeira**, de onde podem ser restaurados; as pastas dos projetos não são apagadas.
Em **Novo agente**, dê um nome, escolha um provedor e vincule uma pasta se precisar.
Abra **Contexto do agente** para consultar ou baixar o `context.md`: um resumo limitado
com memórias essenciais e trechos recentes. O histórico completo fica nos chats do agente
e pode ser pesquisado em **Memórias**, nas configurações do agente, sem carregar tudo em cada pedido.
Mensagens marcadas como privadas ficam fora do resumo e da busca compartilhada.
Ao abrir um agente, suas conversas aparecem abaixo dele na lista lateral. Use **Buscar conversas**
para localizar uma pelo título e **Retomar conversa** para voltar à última do perfil.
A barra de áreas começa recolhida, só com ícones; o botão no pé dela expande e recolhe.
A barra superior alterna a lista entre agentes e projetos, volta e avança no histórico e abre o painel redimensionável do agente.
O provedor e o modelo do próximo pedido ficam junto do campo de mensagem, em dois menus. Trocar o provedor mantém o agente.
Cadastre uma pasta, escolha Codex ou Claude e envie o pedido. Trocar
de agente mantém a conversa no Alvis e leva um contexto curto ao provedor escolhido.
Cadastre pastas adicionais no projeto e escolha a pasta ao abrir a conversa.
Use o checkpoint para preservar decisões, arquivos, verificações e pendências.
Selecione o modelo adequado à tarefa.
O aplicativo usa os logins locais dos provedores. Os chats e checkpoints pertencem
a cada agente e podem ser consultados junto do Markdown **Contexto do agente**.

## Dashboard e agente principal

O Alvis é o agente principal: um só para todos os perfis, com conversas e memória próprias, fora da lista de agentes.
Ele responde por escrito ou por voz e passa as tarefas para os agentes. A primeira tela, **Dashboard**, traz o pedido para
ele e um painel com as conversas que esperam resposta, o que está em andamento, os perfis com seus agentes, as últimas
conversas, a cota de cada provedor e os pedidos dos últimos 14 dias. O pet no centro da tela acompanha a voz e o
trabalho do Alvis. Clique nele para falar. Ao falar por aqui, o pet cresce e a
conversa aparece logo abaixo dele. Esc encerra.

O Alvis conversa e não altera arquivos. Quando a pessoa pede uma tarefa, ele escreve o pedido e pergunta **Qual agente
deve fazer?**. Se ela já disse o agente ou o perfil, só eles são oferecidos; um agente único de somente leitura recebe a
tarefa direto, e um que altera arquivos espera um sim. A tarefa abre uma conversa nova com o agente, com a permissão
padrão dele. Sem resposta, a escolha continua disponível na conversa do Alvis.

## Tarefas

A aba **Tarefas** passa um pedido direto para qualquer agente, de qualquer perfil, por texto ou ditado e com até 5
arquivos. O pedido espera 6 segundos antes do envio e pode ser desfeito. Cada tarefa é uma conversa própria; as que o
Alvis passa também entram na lista, agrupadas em **Precisa de você**, **Trabalhando**, **Na fila**, **Vistas** e
**Arquivadas**. Clique em uma para ler a resposta ao lado, responder uma pergunta, continuar ou abrir a conversa inteira.

## Ideias

A aba **Ideias** mostra o que os agentes podem fazer pela pessoa, por tema. As primeiras vêm do que já existe no
aplicativo e não usam cota. **Pensar em novas** pede ao Alvis até oito ideias, com títulos de conversas, workflows e notas,
Sobre você e trechos dos últimos pedidos, sem os privados nem a pasta Pessoal. Clique em uma para ver como funciona,
escolher o agente, editar o pedido e confirmar em **Vamos lá**: ela vira uma tarefa, um workflow com a agenda pausada ou
uma conversa. O menu **…** pede mais como aquela, copia ou dispensa. No menu da página, a pessoa liga a renovação diária,
que só roda ao abrir a aba, e traz de volta as dispensadas.

## Espaços

**Criar um espaço**, no fim da barra lateral, faz um site com os dados da pessoa, que abre dentro do aplicativo. Ela descreve o
que quer, ou começa por uma das seis sugestões, e escolhe o provedor, o modelo e o esforço ao lado de enviar. Um pedido aberto
recebe uma pergunta com opções; **Decida por mim** segue sem responder. A conversa mostra o andamento e, no fim, o cartão que abre
o site. Cada pedido usa a cota do provedor escolhido. Com o site aberto, **Pedir mudança** abre a conversa ao lado, para pedidos
como “inclua estes três clientes”, e **Desfazer** volta a última. Quando o site mostra dados da internet, o cabeçalho diz a hora
da última atualização e tem **Atualizar os dados**; o menu **…** traz as fontes e **Abrir no navegador**. Os sites ficam neste
computador e funcionam enquanto o Alvis estiver aberto.

## Conectores

Em **Configurações → Conectores**, a pessoa liga serviços como Notion, Canva, Google Agenda e GitHub. **Conectar** abre o login no
navegador, e uma conexão vale para todos os agentes, no Codex e no Claude. Gmail, Agenda e Drive pedem um Client ID e um Client
Secret criados no Google Cloud, com os passos na página, e o GitHub pede uma chave. **Adicionar por endereço** aceita outro
serviço com servidor MCP. Não peça senhas nem chaves no chat: elas são digitadas só nessa página.

Consultar começa permitido e alterar começa em **Perguntar antes**: o pedido espera no chat, com o que será enviado, por
**Permitir**, **Permitir sempre** ou **Recusar**. A página muda a regra geral, a de cada ação e os agentes que podem usar.
Em serviços que envolvem dinheiro, toda mudança pede confirmação. **Desconectar** apaga o acesso guardado neste computador.
A cópia de segurança não leva os acessos: depois de restaurar em outro computador, reconecte.

## Cérebro

A aba **Cérebro** mostra as notas do Second Brain como pontos dentro de um cérebro, com uma linha para cada `[[ligação]]`
entre elas. As cores separam os assuntos, que saem das ligações e das etiquetas. Arraste para girar, use a roda do mouse
para aproximar, passe o mouse para ver o nome e as notas ligadas e clique para ler. Um assunto, uma seção ou uma busca
deixa só as suas notas em destaque. No fim de cada nota, **Notas ligadas** leva às vizinhas.

## Biblioteca

A aba **Biblioteca** reúne os anexos enviados pela pessoa e os arquivos que os agentes criaram ou alteraram, lidos dos
pedidos já concluídos. A pasta de um agente pessoal entra inteira; nos projetos, entra só o que os agentes fizeram, e o
código fica em **Código**. Busque, ordene, veja em mosaico, grade ou lista, crie pastas e marque favoritos. Nada disso move
os arquivos no computador. **Tirar da Biblioteca** pode ser desfeito; **Excluir arquivo** pede confirmação e usa a Lixeira
do Windows. **Arquivos do sistema** mostra, só para leitura e sem itens ocultos, as pastas de trabalho, o Cérebro e o
contexto dos agentes.

## Voz

A aba **Seu Alvis** personaliza o Alvis. Em **Assistente** a pessoa escolhe o nome, que também vira o chamado (“Hey, Jarvis”),
como ele a chama, o jeito de falar, o tamanho das respostas, outras instruções, o provedor e o modelo. Em **Atividade**
ficam as tarefas passadas e as conversas. Em **Microfone e leitura**, o chamado, a tecla para falar, o microfone e a
leitura em voz alta. Em **Personalizar pet**, escolha o pelo, o acessório e o jeito de se mover. Você também pode escrever ou falar um pedido
como “deixe o pet azul” ou “leia mais devagar”. O aplicativo aplica as opções disponíveis e oferece **Desfazer**.

O chamado começa desligado e pede um download único de 190 MB. O chamado só vale depois de ser confirmado por duas leituras da fala. O áudio é entendido neste computador e não é gravado;
só o texto do pedido vai para o provedor. Fora do Dashboard, a faixa no topo mostra o pet, as ondas da voz e **Encerrar**.
Ela se expande para mostrar a resposta ou pedir confirmação. Em **Seu Alvis → Popup de voz → Testar**, você pode ver a sequência sem ligar o microfone. Funciona com a janela fechada se **Continuar em segundo plano** estiver ligado.
Precisa do reconhecimento de fala em inglês do Windows. Chamar de novo em até 10 minutos continua a conversa.
Um segundo download, de 575 MB, erra menos palavras e só funciona com placa de vídeo. Se ela não der conta, o menor assume.

“Abre o Chrome” ou “abre o YouTube” é atendido na hora pelo aplicativo, sem IA e sem aprovação. Vale só para programas do
menu Iniciar e sites, e também abre a busca em “abre o Chrome e pesquisa passagem” ou “procura jazz no YouTube”. Cliques, digitação e pedidos
com mais de uma ação são feitos pelo próprio Alvis com o **Controle do PC**, com uma aprovação por pedido e outra antes do que pode enviar, apagar ou comprar. Desligado, ele oferece o botão para ligar.

A tecla **Ctrl + Alt + O** vale em qualquer programa, mesmo com o chamado desligado: segure, fale e solte para enviar, ou
toque uma vez e a pausa encerra o pedido. Enquanto o Alvis pensa ou lê, ela interrompe e o próximo pedido continua a mesma
conversa. O provedor abre enquanto a pessoa fala, e cada frase da resposta aparece e é lida assim que fica pronta.

O Alvis pesquisa na internet, pelo Claude ou pelo Codex, o que precisar para responder. Quando o pedido fala de câmbio, clima, notícias ou do andamento dos agentes, o aplicativo busca os dados antes de o Alvis
responder. Para o clima, vale a cidade dita no pedido ou **Sua cidade**, em **Assistente**. Só o nome da cidade sai do
computador, para o Open-Meteo; as cotações vêm da AwesomeAPI e as notícias, da Agência Brasil. **Pesquisar na internet**
desliga tudo isso. Pedidos privados nunca pesquisam.

A leitura em voz alta troca senhas, chaves, códigos, documentos, cartões, telefones, e-mails e links por uma descrição. O
texto completo continua na tela. A voz é baixada uma vez (400 MB), roda neste computador
e não envia o texto para nenhum serviço. Sem o download, as respostas aparecem só na tela.

Na pergunta de quem faz a tarefa, a resposta pode ser falada ou clicada, e o nome de um perfil também vale. O pet avisa
quando a tarefa termina.

## Configurações

A engrenagem lateral abre as configurações em três grupos. **Você**: Conta, Sobre você, Aparência, Conversas, Notificações e
Atalhos. **Agentes**: Provedores de IA, Conectores, Uso e limites, Permissões, Skills e integrações. **Este computador**: Funcionamento,
Dados, Atualizações e Lixeira. A busca no alto acha cada opção pelo nome ou pelo assunto (“não perturbe”, “backup”),
abre a seção, rola até a opção e a destaca por um instante. O Ctrl+K encontra as mesmas opções.
O botão Voltar retorna à área anterior e preserva o rascunho da conversa.

Em **Configurações → Conta**, a parte **Alvis** é a conta do próprio aplicativo: criar e entrar por e-mail ou por
outro login, nome, aparelhos e a aparência, que acompanha a conta. Ela é opcional e ainda não sincroniza conversas, agentes ou notas. O serviço vem nomeado em
`assets/opus-account.json`; com os campos vazios, a tela aparece e avisa que as contas ainda não foram abertas.
`docs/conta-opus.md`, no repositório, explica o serviço. Nunca peça a chave secreta do projeto.

Em **Configurações → Provedores de IA**, selecione um provedor ou use **Adicionar provedor**. A pessoa vê o e-mail, o plano, a validade e a cota de cada login do Claude e do Codex, troca
de conta ou entra em outra. O login é no site do provedor; nunca peça senha, código ou token no chat. Aparelhos conectados
e verificação em duas etapas abrem no site de cada provedor, porque o aplicativo não recebe esses dados.

Em **Sobre você** a pessoa escreve quem é e como prefere as respostas. O texto é de cada perfil e vai em todos
os pedidos dos agentes dele, depois das instruções do agente, que prevalecem. Uma mudança vale a partir do
próximo pedido, inclusive em conversas abertas. Também se chega lá pelo menu do perfil.

Se a conta não aceita o modelo que está nas configurações do Codex, o pedido segue com o modelo padrão da conta e a
troca aparece nas etapas da conversa. Um modelo escolhido no agente nunca é trocado; a conversa mostra o motivo.

Em **Aparência** ficam o tema, o tamanho do texto (de 90% a 125%, com botões e ícones
acompanhando) e a fonte usada em códigos e comandos, entre as instaladas no computador.
Em **Atalhos** está a lista das teclas do aplicativo; a de enviar segue a escolha feita em Conversas.

Em **Funcionamento**, tudo começa desligado: abrir com o Windows, continuar em segundo plano ao fechar a
janela, reabrir na última conversa, ligar o agendador automaticamente e manter o computador acordado na
tomada. Em segundo plano, abrir o atalho mostra a janela que já existe; **Sair**, no ícone ao lado do
relógio ou no menu do aplicativo, encerra de verdade.

Em **Uso e limites** ficam a cota do Claude e do Codex, o aviso quando ela estiver acabando, quantas leituras
rodam juntas por projeto e o que fazer quando a cota acaba: perguntar antes de trocar ou continuar sozinho com
o outro provedor, com a mesma permissão de arquivos. A troca automática acontece uma vez por pedido e não
retoma pedidos parados há mais de uma hora.

**Dados** guarda em um arquivo .zip os perfis, agentes, conversas, anexos, memórias, workflows e automações, e restaura esse
arquivo depois. Projetos, notas, logins e preferências do aplicativo ficam de fora. Antes de restaurar, o estado
atual vai para outro arquivo; pedidos que esperavam na fila voltam pausados.

**Permissões** reúne, de todos os perfis, o que cada agente e cada automação pode fazer: somente leitura ou
alterar arquivos. Ali também fica a permissão com que novos agentes e automações começam. Pedidos já enviados
mantêm a deles.

O clique direito ou o botão **…** de cada agente reúne suas ações. O painel à direita
abre as **Configurações do agente** em uma página só, com o nome e quatro grupos: **Cérebro** (modelo e esforço),
**Sabe** (instruções, memórias, contexto compartilhado e arquivos), **Faz** (rotinas e uso) e **Regras** (permissão
padrão, pastas e avisos). Cada escolha é salva na hora; só as instruções têm um botão para salvar.
As instruções e o modelo padrão valem para os próximos pedidos. O pedido em andamento
mantém sua configuração. Abrir o painel preserva o chat e o rascunho. Em **Uso**,
consulte a cota do login do CLI, compartilhada pelos agentes, e os horários de renovação.
A leitura é separada da janela de contexto e respeita os limites de consulta do provedor.
Salvar usa a revisão original para impedir que uma edição
sobrescreva alterações de outra janela. A permissão de alterar arquivos continua explícita
em cada pedido.

No chat, Enter envia o pedido e Shift+Enter insere uma nova linha. A resposta mostra o texto do agente e, entre um
texto e outro, uma linha cinza com o que ele fez; clique nela para ver os passos. Em trabalhos com várias etapas,
aparece também a lista de tarefas. O botão **+** anexa arquivos.
Abaixo do campo ficam sempre à vista a pasta, o computador, a branch (em pastas com Git) e a permissão do próximo
pedido; à direita, o modelo com o esforço e um medidor do contexto. Clique no modelo para trocar de provedor, modelo,
esforço e, no Codex, velocidade. Clique no medidor para ver o que ocupa o contexto e escolher quando ele é resumido.

## Fila, conhecimento e perguntas

Durante uma resposta, **Adicionar à fila** guarda o próximo pedido com o provedor,
modelo e permissão escolhidos. A fila persiste após fechar o aplicativo. Você pode
pausar, editar, reordenar ou cancelar os pedidos que ainda não iniciaram. Pausar a fila não
interrompe a tarefa atual.

Até três pedidos **Somente leitura** rodam ao mesmo tempo em um projeto, em conversas diferentes. Um pedido
que pode alterar arquivos roda sozinho: espera as leituras em andamento, e os seguintes esperam por ele.
Cada conversa responde um pedido por vez. A fila mostra o que cada pedido espera.

Use **Enviar agora** em um pedido da fila, ou Ctrl+Shift+Enter no campo, para parar o agente e
enviar o pedido na hora. O novo pedido recebe os últimos passos e o texto da resposta interrompida.
Em **Configurações → Conversas** ficam a tecla que envia (Enter ou Ctrl+Enter), o que acontece com uma
mensagem enviada durante o trabalho (esperar na fila ou parar e enviar agora) e os passos abertos em cada
resposta. Ctrl+Shift+Enter faz o contrário da escolha feita para mensagens durante o trabalho.

Quando a cota do Codex ou do Claude acaba no meio de uma resposta, a conversa oferece **Continuar com** o
outro provedor. O mesmo pedido segue com as instruções do agente e o que já foi feito; a troca só acontece
depois do clique, e os pedidos que esperavam na fila vão junto.

Em **Configurações do agente**, as preferências definem a permissão com que cada conversa abre, o esforço
do modelo e os avisos do Windows. **Duplicar agente** cria outro com a mesma configuração, sem levar
conversas, memórias ou fila.

**Ctrl+K** abre a busca em tudo: agentes, conversas, projetos, notas e configurações de todos os perfis. Pedidos
privados e itens da Lixeira ficam fora. No pedido, cole uma imagem com Ctrl+V ou arraste arquivos para a
conversa (até cinco, de 8 MB cada).

Na aba **Sabe**, adicione decisões e fixe apenas o essencial. As memórias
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

Anexe até cinco arquivos de até 8 MB por pedido. O aplicativo guarda
uma cópia para a conversa, sem modificar o original. No alto da janela, o botão **Painel da conversa**
mostra o ambiente, o contexto usado, a cota, as ferramentas, os arquivos criados na conversa e as alterações do Git
na pasta, com **Ver as diferenças**. A divisão do contexto em partes é uma estimativa; o total vem do provedor. Em **Configurações → Notificações**, escolha entre
perguntas, conclusões, falhas e automações, desligue o som ou o trecho da mensagem, silencie por um tempo ou
em um horário fixo e envie um aviso de teste. Os avisos aparecem perto do relógio quando a janela não está em uso
e abrem a conversa ao clicar; uma pergunta aparece mesmo com a janela em uso, se a conversa dela não estiver aberta.
O sino, no alto da janela (Ctrl+Shift+A), guarda os avisos por 14 dias, inclusive os que chegaram em silêncio, no
Não incomodar do Windows ou com o aplicativo fechado.

## Skills independentes

- **Alvis Memory** organiza as notas do Obsidian, acessíveis em **Cérebro**.
  Use a skill para consultar o vault. O comando `brain.py` encaminha as consultas.

Em **Configurações → Skills e integrações**, veja a instalação no Codex e no Claude Code e instale ou
atualize os pacotes administrados pelo editor. Cópias mantidas em checkouts locais usam
o Git do próprio checkout.

A configuração de primeiro uso usa a Alvis Memory se disponível. Sem o hook do plugin,
rode `scripts/brain.py install --no-desktop` para configurar as rotas globais.
Consulte a skill Alvis Memory para usar o vault.

## Workflows

A aba **Workflows** é um quadro com blocos ligados: **Gatilho** (manual ou com horário), **Texto**, **Agente**,
**Condição** (Sim ou Não, por um trecho ou pela resposta de um agente), **Aprovação**, **Saída** (aviso do Windows ou nota
no Second Brain) e **Nota**. A pessoa começa por um modelo ou pelo quadro vazio, e tudo é salvo sozinho. O que um bloco
responde chega aos seguintes. Dá para executar o workflow inteiro, um bloco só ou dali em diante, e abrir as execuções
anteriores. Cada bloco de agente começa com somente leitura, e a permissão dele fica no próprio bloco. Um workflow com
horário começa pausado e depende do agendador local.

## Automações

Para um pedido só, abra **Workflows** → menu do nome → **Automações simples** e escolha quem executa, o pedido e o
horário. Com um agente, a automação usa as instruções e a pasta dele e a resposta fica nas conversas dele; sem agente,
escolha o provedor e as pastas.
O agendador local funciona em segundo plano enquanto estiver ligado. Para opções de agenda, histórico
e CLI, leia [references/automations.md](references/automations.md). Crie ou altere
automações só a pedido.

## Documentação de bibliotecas

Em **Configurações → Skills e integrações** do editor, configure o Context7 por cliente. Para dúvidas concretas
de API, migração ou configuração, confirme a versão instalada e, se o MCP Context7 estiver
disponível, use-o para buscar apenas o trecho necessário. Envie só a biblioteca, a versão
e a dúvida técnica genérica.

## Alvis Pratiques

Quando o pedido trouxer “Alvis Pratiques” ou solicitar um modo de trabalho, use as práticas pertinentes de [Alvis Pratiques](references/alvis-pratiques.md). O aplicativo já seleciona orientações por pedido. Respeite as permissões vigentes e evite carregar guias adicionais para tarefas simples.

## Comandos

Use `/coding` no Claude Code, `$coding` no Codex ou peça em texto.

| Pedido | Ação |
| --- | --- |
| Tarefa comum ou `econômico` | Resolver com a IA atual e verificações locais |
| `segunda opinião <tarefa>` | Revisão delimitada com um subagente do cliente |
| `onde`, `consultar`, `registrar` | Usar a Alvis Memory |
| `setup` | Configurar o vault com a Alvis Memory e registrar as rotas globais |
| `editor` | Rodar `scripts/editor_server.py --launch` com o Python da skill. No Windows, abre o aplicativo |
| `ajuda` | Mostrar os comandos desta tabela |

No Windows, use `py -3` se disponível ou o caminho absoluto do Python 3.9+. Se o servidor local
for bloqueado, informe o erro. A autorização para delegar não inclui publicar conteúdo, instalar
outra integração ou mudar de conta. Respeite os limites de ferramenta do cliente.
