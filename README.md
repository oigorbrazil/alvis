# Opus Agent
![skill](https://img.shields.io/badge/skill-v62-1f6feb) ![license](https://img.shields.io/badge/license-MIT-555)

Aplicativo para trabalhar em projetos com Codex e Claude. Cada projeto tem agentes,
instruções e conversas próprias. Escolha outro agente ao enviar uma mensagem e continue
no mesmo chat. O agente executa no computador que contém os arquivos do projeto.

- [Alvis Memory](https://github.com/oigorbrazil/alvis-memory) cuida do vault Obsidian e
  do MCPVault. **Second Brain** reúne as notas.
- [Orchestration Opus](https://github.com/oigorbrazil/orchestration-opus) cuida de execução,
  revisão e delegação. Tarefas comuns ficam com a IA da sessão.

## Instalação

**Aplicativo para Windows x64.** Execute `Opus-Agent-Setup-x64.exe`. O instalador inclui
o Python, oferece instalar Alvis Memory e Orchestration Opus e abre o editor na conclusão.
No Windows, a interface é nativa em WPF e o .NET está incluído. O pacote nativo não precisa de WebView2. Veja como
[gerar o instalador](windows-editor/README.md#instalador).

O código e os testes da interface nativa estão em [native-desktop](native-desktop/README.md).

Para instalar como plugin ou skill, use Python 3.9 ou mais novo.

**Como plugin do Claude Code** (inclui os hooks):

```sh
/plugin marketplace add oigorbrazil/coding-opus
/plugin install coding@coding
```

**Como skill** (Claude Code ou Codex):

```sh
npx skills add oigorbrazil/coding-opus --skill coding -g
```

Ou copie `skills/coding` para `~/.claude/skills/` (Claude Code) ou `~/.agents/skills/` (Codex).

### Primeiro uso

Abra o editor com **/coding editor** e entre em **Configurações → Skills e integrações**. Ali o Coding Opus
detecta as skills existentes e instala ou atualiza as cópias gerenciadas pelo app em cada cliente.
O editor usa o Git para baixar as duas skills públicas. Cópias ligadas a um checkout local
acompanham o próprio checkout.

Com a Alvis Memory instalada, o primeiro uso reaproveita o vault existente ou prepara o
Second Brain em Documentos e grava as rotas em blocos gerenciados das regras globais. A captura
de conversas segue a configuração já autorizada. Para configurar as rotas manualmente, use
**/coding setup**.

| Para | Faça |
| --- | --- |
| usar outro local para o second brain | defina `CODING_OPUS_BRAIN` antes do primeiro uso |
| não configurar sozinha | defina `CODING_OPUS_AUTO_SETUP=0` |
| refazer a configuração ou registrar o MCP `second-brain` (requer Node.js) | peça em texto, por exemplo "refaça a configuração da Coding Opus" |

## Aplicativo local

`/coding editor` abre o aplicativo local. No Windows há um atalho no menu Iniciar.
No macOS e no Linux, o atalho abre uma janela do navegador compatível.

| Aba | O que faz |
| --- | --- |
| **Agentes** | Reúne perfis, projetos, agentes, chats, fila, contexto compartilhado e alterações do Git |
| **Second Brain** | Navega, busca e cria notas |
| **Automações** | Agenda pedidos individuais a um agente e mostra o histórico |
| **Configurações** | A engrenagem reúne aparência, notificações, contas/modelos, skills/integrações, dispositivos e atualizações |
| **Agente → Configurações** | Edita nome, modelo e instruções; reúne conhecimento, contexto e permissões do projeto |

## Conversas e tarefas

Escolha a pasta de trabalho ao criar a conversa. O seletor pode alternar o agente ou o
modelo dentro do chat. Um checkpoint reúne objetivo, decisões, arquivos, verificações
e pendências. Campos que você edita são preservados nas próximas atualizações.
**Tarefas** agrupa as conversas em andamento, aguardando você e concluídas.
Use o botão **Concluir tarefa** após revisar o resultado.

Enquanto o agente responde, envie outros pedidos para a fila persistente. Edite, cancele,
reordene ou pause os pedidos antes de iniciarem. **Conhecimento do agente** separa decisões
essenciais (até 8 KB) do histórico pesquisável. O `context.md` contém um resumo atualizado;
as conversas completas continuam no agente. Perguntas da IA aparecem no próprio chat.

O contexto mostra a medição que o provedor disponibiliza. O Codex pode compactar a sessão
após a resposta quando chega a 80% da janela informada. As ferramentas de histórico e
memória são descobertas sob demanda. Nas automações, verificações locais de Git ou scripts
podem dispensar a chamada ao modelo quando não há trabalho novo.

No Windows nativo, o chat aceita anexos, oferece a revisão do diff e pode notificar
conclusões ou perguntas em segundo plano. A configuração de notificações fica na engrenagem lateral.

## Acesso pelo celular

O site móvel pode ser instalado pela opção **Adicionar à tela inicial** do navegador.
Entre por código enviado ao e-mail e use **Vincular computador** para gerar um código
de uso único. No desktop, insira o endereço do site e o código na aba **Dispositivos**.
Em cada projeto, escolha se ele aparece no celular e se pode receber pedidos de edição.
Ative **Iniciar com o Windows** para que o computador vinculado reconecte ao entrar na sua sessão.
O serviço continua conectado com a janela fechada. Se o celular perder o sinal, o chat busca as
atualizações desde a última leitura. As pastas e o modo de edição são liberados separadamente.

Para hospedar o serviço de acesso, configure `OPUS_AGENT_SMTP_HOST`,
`OPUS_AGENT_SMTP_FROM` e, conforme o serviço de e-mail, `OPUS_AGENT_SMTP_PORT`,
`OPUS_AGENT_SMTP_USER` e `OPUS_AGENT_SMTP_PASSWORD`. O envio usa TLS.

```powershell
py -3 skills/coding/scripts/agent_relay.py --home ./relay-state --port 8094 --origin https://opus.exemplo.com
```

Sirva a origem configurada com HTTPS e encaminhe o tráfego para `127.0.0.1:8094`.
Mantenha uma instância do serviço por banco. O servidor guarda contas verificadas
e dispositivos em SQLite. As solicitações e respostas passam pelo serviço em
memória durante a conexão. Arquivos, credenciais dos provedores e histórico
permanecem no computador. Para um teste no mesmo computador, omita `--origin`
e use `http://127.0.0.1:8094/mobile`.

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
| projetos, contas, cota, configurações, histórico e automações | `%USERPROFILE%\.coding-opus` no Windows e `~/.config/coding-opus` no macOS e Linux. O caminho anterior preserva os dados de instalações existentes. |

## Estrutura

```text
skills/coding/
├── SKILL.md            ponto de entrada da skill (pt-BR)
├── references/         guias de memória, chats e automações
├── scripts/
│   ├── opus_components.py  instalação das skills independentes
│   ├── brain.py e chat_memory.py  atalhos compatíveis para a Alvis Memory
│   ├── editor_server.py  aplicativo local
│   └── ...             hook, automações e integração da interface
├── assets/             app web e pacote do Windows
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
