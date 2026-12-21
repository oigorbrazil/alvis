<img src="mobile/android/res/drawable/alvis.png" alt="" width="80" align="right">

# Alvis
![skill](https://img.shields.io/badge/skill-v63-1f6feb) ![license](https://img.shields.io/badge/license-MIT-555)

Aplicativo para trabalhar em projetos com Codex e Claude. Cada projeto tem agentes,
instruções e conversas próprias. Escolha outro agente ao enviar uma mensagem e continue
no mesmo chat. O agente executa no computador que contém os arquivos do projeto.

- [Alvis no VPS](vps/README.md) mantém agentes e rotinas no Linux com o PC desligado. Exporte o instalador em **Configurações → VPS** e autorize projetos de qualquer perfil no servidor.
- [Alvis para Android](mobile/README.md) lista os computadores da conta e conecta o celular a um projeto autorizado pela internet. O aplicativo permite enviar pedidos em modo de leitura, consultar conversas, acompanhar tarefas e usar modelos de criação.
- [Alvis para macOS](mac-desktop/README.md) traz Dispositivos, agentes remotos do Windows, chat, Tarefas, Anotações, Biblioteca e Configurações, com o mesmo serviço local. Os outros recursos continuam só no Windows por enquanto.
- [Alvis Memory](https://github.com/oigorbrazil/alvis-memory) cuida do vault Obsidian e
  do MCPVault. **Cérebro** reúne as notas.

## Computadores

Abra **Computadores** na barra lateral ou pelo notebook no topo do chat. Mantenha o Alvis atualizado e aberto nos dois PCs Windows.

1. Seus PCs aparecem automaticamente ao entrar com a mesma conta. Só os PCs da sua própria conta aparecem.
2. No PC de origem, abra **Permissões** no cartão do computador que receberá acesso. Habilite apenas os recursos necessários e salve. A tela é autorizada uma vez, com aviso visível e **Parar** a cada sessão. Uma permissão antiga que exigia confirmação precisa ser concedida novamente.
3. No outro PC, escolha **Conectar**, **Arquivos** ou **Agente**. As sessões abrem em abas. Ao sair de uma aba de tela, o compartilhamento de área de transferência e a reprodução de áudio são desativados.
4. Use a estrela para fixar um favorito. **Histórico** mostra até 100 eventos locais da conta. A lista inclui nomes, identificadores, datas e horários, sem textos de tarefas nem capturas de tela.

Para tarefas remotas, selecione um projeto em **Permissões → Agente remoto**. O primeiro agente Codex disponível nele executa uma tarefa separada em modo de leitura. O pedido usa a cota da origem e pode revelar informações acessíveis ao agente. Autorize apenas pessoas de confiança. O canal envia até 16 mil caracteres de resposta, admite uma tarefa por par de PCs e solicita interrupção ao parar, perder a conexão ou atingir 20 minutos.

As permissões são individuais e valem em uma direção. Para revogar, desmarque as opções e salve no PC de origem. **Remover** desvincula o outro PC.

### Arrastar pela tela ao vivo

Na origem, habilite **Ver a tela** e **Transferir arquivos** para o mesmo PC e escolha a pasta autorizada. Conecte pela conta em **Computadores → Conectar**. Para escolher itens remotamente com o mouse, habilite também o controle do mouse.

- **Enviar** — arraste arquivos ou pastas de uma mesma pasta local e solte na imagem da janela do Explorador remoto. O destino é a pasta aberta nessa janela. Se o Alvis não reconhecer uma pasta autorizada, ele oferece a raiz compartilhada para confirmação.
- **Receber** — selecione os itens no Explorador remoto, marque **Arrastar da tela** e arraste de dentro dessa janela até uma janela do Explorador local ou até a área de trabalho local. A opção desliga após soltar. Use uma janela do Explorador com uma só aba em cada PC.

Confira os nomes e o destino antes de confirmar. O Alvis copia os arquivos por blocos. A cópia inclui subpastas e itens ocultos. Nomes repetidos são ignorados e os originais são mantidos. **Cancelar cópia** interrompe a transferência e mantém itens já concluídos. Encerrar a tela também interrompe a cópia iniciada por arraste. A permissão de área de transferência é independente.

### Copiar e colar entre computadores

No PC de origem, em **Computadores → Permissões**, marque **Ver a tela** e **Compartilhar área de transferência** para o aparelho escolhido. Salve. No segundo PC, conecte-se pela conta em **Computadores → Conectar** e ative **Área de transferência** na barra da sessão. A opção começa desligada a cada conexão. A barra da origem indica quando está ativa.

Pressione **Ctrl+C** em um dos computadores. Aguarde **Pronto para colar** e pressione **Ctrl+V** no aplicativo de destino ou no Explorador de Arquivos do outro PC. Para digitar os atalhos diretamente na tela remota, autorize e ative também **Teclado** e clique na imagem. O compartilhamento da área de transferência funciona nos dois sentidos sem exigir sincronização ou acesso a uma pasta.

Enquanto a opção estiver ativa, novas cópias substituem a área de transferência do outro PC, inclusive ao alternar de aplicativo. O conteúdo anterior à ativação fica de fora. Evite copiar dados confidenciais. A seleção pode incluir pastas inteiras e arquivos ocultos, inclusive fora da pasta de transferência. Desmarque **Área de transferência** para interromper a troca ou clique em **Parar** na origem para encerrar a sessão.

- Texto simples de até 2 MiB em UTF-8 e imagens de até 128 MiB em pixels RGB.
- Atualize os dois PCs. No Explorador, selecione arquivos locais ou pastas inteiras. A transferência começa com **Ctrl+C** e usa blocos, sem o limite anterior de 32 arquivos ou 32 MiB. A hierarquia e as pastas vazias são preservadas. Cada nível precisa ter nomes distintos. Links, junções, pastas de rede e seleções com mais de 256 níveis de subpastas não são aceitos.
- A cópia temporária precisa de espaço livre no disco do Windows. Reserve espaço também no destino da colagem. Aguarde a conclusão no Explorador antes de copiar outro item ou encerrar a sessão. Outra cópia cancela o envio em curso e substitui a seleção anterior. Desativar o compartilhamento descarta os arquivos temporários.
- Uma sessão por vez. Conteúdo sinalizado como privado, links, junções e caminhos de rede ficam de fora.

### Transferir arquivos sem sincronizar

No PC que disponibiliza os arquivos, escolha **Computadores → Permissões → Transferir arquivos**. Selecione uma subpasta dedicada e salve. Essa permissão permite ao computador escolhido navegar, ler e adicionar cópias na pasta e suas subpastas, incluindo itens ocultos. Ela independe de tela, controle remoto e sincronização. A barra na origem permite encerrar o acesso atual com **Parar**.

No outro PC, clique no notebook do chat e escolha **Arquivos** no cartão do computador de origem. À esquerda, use **Escolher** para definir a pasta local. À direita, abra a pasta de destino dentro da área autorizada. Dois cliques ou Enter abrem uma subpasta. A seta ou Backspace volta um nível. Segure Ctrl ou Shift para selecionar vários itens.

- **Enviar →** copia a seleção da esquerda para a pasta aberta à direita.
- **← Receber** copia a seleção da direita para a pasta aberta à esquerda.

Pastas selecionadas incluem seu conteúdo. Se o nome já existir, o item inteiro é ignorado, inclusive quando é uma pasta. O Alvis não substitui originais nem acompanha alterações futuras. Links, junções, itens internos de sincronização e alguns arquivos de sistema ficam de fora. **Cancelar** encerra a conexão, descarta o arquivo em andamento e mantém as cópias já concluídas. Para refazer uma cópia parcial de pasta, abra a subpasta e selecione os itens restantes.

### Mouse, teclado e áudio entre PCs Windows

Atualize os dois computadores. No PC de origem, abra **Computadores → Permissões** no computador desejado. Marque **Ver a tela** e escolha separadamente **Controlar o mouse**, **Usar o teclado** e **Ouvir o áudio do computador**. As três opções começam desligadas. Salve as permissões. O PC autorizado pode usar os recursos marcados em sessões futuras. Autorize apenas computadores de confiança. Com o controle, alguém pode agir em seu nome, abrir programas e alterar arquivos. O teclado atua na janela em foco, inclusive em outro monitor.

No segundo PC, abra **Computadores → Conectar**. Após conectar, ative os controles desejados na barra do visualizador. Clique na imagem para dar foco. O mouse permite mover, clicar, arrastar e rolar. **Esc** sai do controle e **Parar** na origem encerra a sessão. A troca de foco libera as teclas e os botões mantidos pressionados. Um computador por vez pode controlar a origem.

**Áudio** reproduz a saída padrão do Windows, inclusive notificações e chamadas. A transmissão usa áudio mono e não abre o microfone. A rede pode introduzir atraso. Convites locais continuam restritos à visualização. O Alvis não controla a tela de bloqueio ou a área de trabalho segura do Windows. Alguns atalhos do sistema ficam no PC local.

Durante a visualização, escolha a qualidade automática, econômica, equilibrada ou alta definição e ajuste o limite de FPS. A taxa efetiva depende da rede e das mudanças na tela. Use **Ajustar**, zoom ou **Tela cheia** (Esc para voltar). **Salvar PNG** grava o quadro atual neste PC. A barra **Parar** na origem permite trocar o monitor da sessão se houver mais de um. Na próxima conexão pela conta, volta a aparecer o principal.

Para trocar o monitor à distância, ative **Trocar de monitor à distância** em Permissões no PC de origem. Deixe desmarcado para restringir a seleção à barra local. Quando houver várias telas e a permissão estiver ativa, clique em **Monitor 1/2 →** no visualizador para avançar.

## Instalação

**Aplicativo para Windows x64.** Execute `Alvis-Setup-x64.exe`. O instalador inclui
o Python, oferece instalar a Alvis Memory e abre o aplicativo na conclusão.
A interface é nativa em WPF e o .NET está incluído. Veja como [gerar o instalador](windows-editor/README.md).

O código e os testes da interface nativa estão em [native-desktop](native-desktop/README.md).

Para instalar como plugin ou skill, use Python 3.9 ou mais novo.

**Como plugin do Claude Code** (inclui os hooks):

```sh
/plugin marketplace add oigorbrazil/alvis
/plugin install coding@coding
```

**Como skill** (Claude Code ou Codex):

```sh
npx skills add oigorbrazil/alvis --skill coding -g
```

Ou copie `skills/coding` para `~/.claude/skills/` (Claude Code) ou `~/.agents/skills/` (Codex).
No ChatGPT e no Codex, a skill aparece como **Alvis**; o nome interno e o comando continuam `coding`.

### Primeiro uso

Abra o aplicativo com **/coding editor**. O instalador do Windows oferece a Alvis Memory para o Codex e o Claude Code, e o
aplicativo configura o Context7 em cada cliente ao abrir, quando o cliente e o Node existem. Cópias ligadas a um
checkout local acompanham o próprio checkout.

Com a Alvis Memory instalada, o primeiro uso reaproveita o vault existente ou prepara o
Second Brain em Documentos e grava as rotas em blocos gerenciados das regras globais. Os chats
não são gravados nele automaticamente. Para configurar as rotas manualmente, use **/coding setup**.

| Para | Faça |
| --- | --- |
| usar outro local para o second brain | defina `CODING_OPUS_BRAIN` antes do primeiro uso |
| não configurar sozinha | defina `CODING_OPUS_AUTO_SETUP=0` |
| refazer a configuração ou registrar o MCP `second-brain` (requer Node.js) | peça em texto, por exemplo "refaça a configuração da Alvis" |

## Aplicativo

No Windows, `/coding editor` ou o atalho no menu Iniciar abrem o aplicativo. O [aplicativo para macOS](mac-desktop/README.md) é
instalado à parte e tem as áreas principais. No Linux, a skill funciona no Claude Code e no Codex, sem o aplicativo.
As abas abaixo são as do Windows.

| Aba | O que faz |
| --- | --- |
| **Dashboard** | Fale com o Alvis, o agente principal de todos os perfis, e veja em um painel o que espera resposta, o que está em andamento, os agentes, a cota e os pedidos por dia |
| **Agentes** | Reúne perfis, projetos, agentes, chats, fila, contexto compartilhado e alterações do Git. Passe o mouse em uma mensagem para copiar, continuar em outra conversa, voltar até ela, fixar, ouvir ou perguntar sobre a resposta |
| **Cérebro** | Veja suas notas e as ligações entre elas como um cérebro, separadas por assunto. Gire, aproxime e clique em um ponto para ler a nota. A lista ao lado navega, busca e cria notas |
| **Workflows** | Ligue agentes, condições, aprovações e avisos em um quadro. Ele roda quando você quiser ou no horário que escolher, mostra a resposta de cada bloco e guarda as últimas 30 execuções. |
| **Ideias** | Veja o que seus agentes podem adiantar, por tema, com a explicação de como funciona. Uma ideia vira tarefa, workflow ou conversa quando você confirma, e o Alvis pensa em novas quando você pedir |
| **Tarefas** | Passe um pedido para qualquer agente, com arquivos ou por voz, e acompanhe em uma lista o que precisa de você, o que está em andamento e o que já foi visto. A resposta abre ao lado, onde você responde perguntas e continua a tarefa |
| **Biblioteca** | Encontre em um só lugar os arquivos que você enviou e os que os agentes criaram, em pastas de cada agente, e filtre por tipo. Leia documentos, planilhas, imagens e código sem sair do aplicativo, volte à conversa de cada um e veja as pastas de trabalho em Arquivos do sistema |
| **Seu Alvis** | Diga “Hey, Alvis” ou segure Ctrl + Alt + O e fale. Você escolhe o nome, o tom e as instruções dele; ele consulta dólar, clima e notícias quando você pergunta e, quando você pede uma tarefa, passa para o agente que você disser ou pergunta qual vai fazer |
| **Criar um espaço** | Descreva o que quer organizar ou acompanhar, como clientes, gastos ou a economia do Brasil. A IA que você escolher faz uma pergunta quando o pedido é aberto, cria um site e avisa na conversa quando ele fica pronto. O site abre dentro do aplicativo, com os seus dados e, quando o assunto pede, dados públicos da internet. Peça mudanças em texto, ao lado do site, ou abra no navegador |
| **Configurações** | A engrenagem reúne as opções em três grupos: Você (conta, sobre você, aparência, conversas, notificações, atalhos), Agentes (conectores, uso e limites, permissões, skills e integrações) e Este computador (funcionamento, dados, atualizações, Lixeira). A busca acha cada opção pelo nome ou pelo assunto e leva direto a ela; o Ctrl + K também |
| **Configurações → Conta** | Veja a sua atividade neste computador no último ano: tokens, mensagens, dias seguidos, dia de pico, agentes e modelos mais usados e o custo estimado. **Compartilhar** gera uma imagem com os números, sem conversas nem nomes de agentes. Na mesma página, crie a sua conta do Alvis ou entre nela por e-mail ou com um login que você já tem, como o do Google, sem criar senha. Mude o seu nome, veja os aparelhos conectados e saia deles. Com a conta, o tema, a cor, o tamanho do texto e a fonte do código acompanham você em outro computador. O serviço das contas vem com o aplicativo ([como ele funciona](docs/conta-opus.md)). A conta é opcional. Conversas, agentes e notas ficam só no computador |
| **Configurações → Armazenamento** | Veja quanto o Alvis ocupa no computador, por agente e por conversa, e libere o espaço das versões e cópias antigas. Nada é apagado sem confirmação |
| **Configurações → Provedores de IA** | Escolha com qual provedor os novos agentes começam e atualize o Claude Code e o Codex quando houver versão nova. Selecione um provedor para ver o e-mail, o plano, a organização, a validade e a cota de cada login do Claude e do Codex. Use **Adicionar provedor** para entrar em outra conta. O login acontece no site do provedor e a senha não passa pelo aplicativo. A lista de aparelhos e a verificação em duas etapas abrem no site de cada um. |
| **Configurações → Conectores** | Ligue serviços como Notion, Canva, Google Agenda, GitHub e Todoist, ou outro pelo endereço MCP dele. O login é no site do serviço e uma conexão vale para o Codex e para o Claude. Mudanças esperam a sua confirmação no chat, e você escolhe a permissão de cada ação e os agentes que podem usar |
| **Agente → Configurações** | Uma página com o nome e quatro grupos: Cérebro (modelo e esforço), Sabe (instruções, memórias, contexto e arquivos), Faz (rotinas e uso) e Regras (permissão, pastas e avisos). Cada escolha é salva na hora |

## Conversas e tarefas

Escolha a pasta de trabalho ao criar a conversa. No campo de mensagem, o provedor fica à
esquerda e o modelo dele à direita, cada um com o seu menu. Trocar o provedor mantém o agente, com as instruções e a memória dele. Um checkpoint reúne objetivo, decisões, arquivos, verificações
e pendências. Campos que você edita são preservados nas próximas atualizações.
Em **Tarefas**, cada pedido vira uma conversa própria. Você tem 6 segundos para desfazer antes do envio.
Os pedidos que o Alvis passa para os agentes também aparecem lá.
Em **Ideias**, as primeiras sugestões vêm do que já existe no aplicativo e não usam cota. **Pensar em novas** faz um
pedido ao Alvis com títulos de conversas, workflows e notas e trechos curtos dos últimos pedidos.
Ficam de fora os pedidos privados e as notas da pasta Pessoal. A renovação diária começa desligada.
Em **Criar um espaço**, o Codex ou o Claude escreve o site em uma pasta só dele, e cada pedido usa a cota do provedor escolhido.
Vão para ele o pedido e, em uma mudança, os arquivos e os dados do espaço. Um pedido curto
usa mais uma execução, só de leitura, para fazer a pergunta. O site fica neste computador e abre dentro do aplicativo ou em um
endereço como `http://clientes.localhost:47821`, enquanto o Alvis estiver aberto. A página não acessa a internet nem os
outros espaços: quando precisa de dados públicos, como a Selic ou a previsão do tempo, o serviço do Alvis busca só os
endereços `https` que a IA declarou, sem enviar seus dados nem usar chaves, e entrega à página. Ele atualiza esses dados enquanto
o aplicativo está aberto, e o menu do espaço lista as fontes. Se uma fonte falhar logo depois da criação, a IA recebe um pedido
automático para corrigir. **Desfazer** volta a última mudança sem perder o que você digitou no site depois dela.
Em **Conectores**, o Alvis fala com o servidor MCP oficial de cada serviço. O agente pede uma ação pelo nome e recebe a resposta; a chave
de acesso fica neste computador, protegida pelo Windows, e não é entregue a ele nem entra na cópia de segurança. O que o agente envia e o
que o serviço responde passam pelo provedor do agente. Gmail, Agenda e Drive pedem um cliente OAuth criado por você no Google Cloud, o
GitHub pede uma chave, e um serviço pode recusar aplicativos que ainda não aprovou.
Em **Biblioteca**, os arquivos continuam no lugar deles no computador: pastas, favoritos e **Tirar da Biblioteca** só mudam a
organização da página. **Excluir arquivo** pede confirmação e manda para a Lixeira do Windows. O código dos projetos fica em
**Código**, e os arquivos de pedidos privados não ganham ligação com a conversa.
Em **Workflows**, a resposta de um bloco segue para os próximos. Um bloco de agente começa só com leitura, e o de
aprovação espera você decidir. Um workflow com horário começa pausado: ative a agenda quando ele estiver pronto.
Use o botão **Concluir tarefa** após revisar o resultado.

Em **Seu Alvis → Microfone e leitura**, ative a leitura das respostas em voz alta. A voz roda neste computador, sem internet e sem custo,
depois de um download de 400 MB. São 10 vozes, com um efeito metálico opcional, e ela lê valores, datas e horários por extenso.

Com placa de vídeo, baixe também o reconhecimento mais preciso (575 MB) na mesma tela: ele erra menos palavras do que o menor.
Diga ou escreva “abre o Chrome” para o Alvis para abrir na hora um programa do menu Iniciar ou um site conhecido, sem pedir aprovação.
“Abre o Chrome e pesquisa passagem para Belém” abre a busca direto. Ele também pesquisa na internet para responder; desligue em **Seu Alvis → Assistente**.
Para mudar o jeito dele, escreva ou fale no campo de personalização do pet, em **Seu Alvis**: a IA lê o pedido e ajusta as opções.

Em **Seu Alvis → Acesso ao PC → Controle do PC**, você pode deixar o Alvis e os agentes usarem os programas abertos no Windows. A opção
começa desligada. Ler a tela e rolar não pedem confirmação; abrir, clicar, digitar e apertar teclas pedem uma aprovação, que vale até o fim do pedido.
O que pode enviar, apagar, instalar ou comprar pergunta de novo a cada vez.
Para não confirmar nada, ligue **Usar sem pedir confirmação**, logo abaixo. Ela começa desligada. Com ela, um erro do agente ou um texto enganoso em um site
também passa sem pergunta. **Esc** continua parando, e as senhas continuam sendo só suas.
Abrir só pelo nome, com o seu próprio pedido ao Alvis, não depende desta opção.
**Esc** para o pedido, e sem resposta em 2 minutos a ação é recusada. Os nomes dos botões e os textos da janela lida vão para o
provedor do agente, e campos de senha não são preenchidos. Pedidos feitos pelo celular não usam o controle.

Uma mensagem enviada enquanto o agente trabalha entra no pedido em andamento, sem parar nada. Ela aparece na conversa
no ponto em que o agente a leu, e a resposta já a leva em conta. Se ele terminar antes de ler, a mensagem vira o próximo pedido.
Anexos, outro modelo ou outra permissão esperam na fila. Em **Configurações → Mensagens** você escolhe entre orientar,
esperar na fila ou parar e enviar agora; na fila, o botão **Orientar** entrega um pedido que já estava esperando.

A fila é persistente. Edite, cancele,
reordene ou pause os pedidos antes de iniciarem. Pedidos somente leitura de conversas diferentes
rodam ao mesmo tempo, três por projeto ou quantas você escolher; alterações rodam sozinhas. A aba **Sabe** do agente separa decisões
essenciais (até 8 KB) do histórico pesquisável. O `context.md` contém um resumo atualizado;
as conversas completas continuam no agente. Perguntas da IA aparecem no próprio chat.

O contexto mostra a medição que o provedor disponibiliza. O Codex pode compactar a sessão
após a resposta quando chega a 80% da janela informada. As ferramentas de histórico e
memória são descobertas sob demanda. Nas automações, verificações locais de Git ou scripts
podem dispensar a chamada ao modelo quando não há trabalho novo.

O chat aceita anexos, oferece um painel com ambiente, contexto, cota, arquivos criados e alterações do Git, e pode notificar
conclusões ou perguntas em segundo plano. O sino, no alto da janela, guarda os avisos por 14 dias, inclusive os que chegaram em silêncio ou com o aplicativo fechado. Na engrenagem lateral, escolha quais avisos receber, o som, se o trecho da mensagem aparece e quando silenciar.

## Comandos

| Pedido | O que faz |
| --- | --- |
| `/coding <tarefa>` | Usa uma IA e as verificações locais do projeto |
| `/coding segunda opinião <tarefa>` | Pede uma revisão somente leitura a um subagente do cliente |
| `/coding consultar <termos>` | Busca notas e cita os caminhos |
| `/coding registrar <título>` | Prepara uma nota para registrar a pedido |
| `/coding onde` | Mostra onde fica o second brain |
| `/coding editor` | Abre o aplicativo |
| `/coding setup` | Configura o Second Brain e as regras globais |

No Codex, use `$coding`. O plugin do Claude Code também pode mostrar `/coding:coding`.

A execução por playbooks foi aposentada. Arquivos de configurações antigas e histórico ficam no
disco. O aplicativo usa as abas acima na próxima abertura.

## Onde ficam os dados

| O quê | Onde |
| --- | --- |
| notas | `Documentos/second brain` (ou `CODING_OPUS_BRAIN`) |
| projetos, contas, cota, configurações, histórico e automações | `%USERPROFILE%\.alvis` no Windows e `~/.config/coding-opus` no macOS e Linux. O caminho anterior preserva os dados de instalações existentes. |

## Estrutura

```text
skills/coding/
├── SKILL.md            ponto de entrada da skill (pt-BR)
├── references/         guias de memória, chats e automações
├── scripts/
│   ├── opus_components.py  instalação das skills independentes
│   ├── brain.py e chat_memory.py  atalhos compatíveis para a Alvis Memory
│   ├── editor_server.py  serviço local do aplicativo
│   └── ...             hook, automações e integração da interface
├── assets/             aplicativo do Windows e modelo de relatório
├── playbooks.yaml, prices.json, schemas/
└── licenses/           avisos de licença de terceiros
```

```sh
py scripts/brain.py where
py scripts/brain.py find exportacao csv --route 30-Projetos
py scripts/brain.py record --title "Auditoria final" --folder 30-Projetos --write
```

## Licença

[MIT](LICENSE). Partes de código de terceiros, também sob MIT, mantêm os avisos de copyright
originais em `skills/coding/licenses/`.
O controle do PC foi escrito para o Alvis a partir de uma ideia do Pilot, do Open Ultron (Apache 2.0).
O reconhecimento da fala usa o Whisper, da OpenAI (MIT), pelo whisper.cpp.
A voz natural usa o modelo Supertonic 3, da Supertone (OpenRAIL-M), que cada pessoa baixa do Hugging Face. O efeito metálico
segue a ideia da voz do Open Ultron.
