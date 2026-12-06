# Coding Opus
![skill](https://img.shields.io/badge/skill-v37-1f6feb) ![license](https://img.shields.io/badge/license-MIT-555)

Aplicativo local para configurar as skills do Opus, acompanhar contas e cotas e gerenciar
automações e integrações no Claude Code e no Codex.

- [Memory Opus](https://github.com/oigorbrazil/memory-opus) cuida do vault Obsidian,
  do MCPVault e da memória de conversas. **Continuar em** prepara o prompt para outra IA.
- [Orchestration Opus](https://github.com/oigorbrazil/orchestration-opus) cuida de execução,
  revisão e delegação. Tarefas comuns ficam com a IA da sessão.

## Instalação

Requer Python 3.9 ou mais novo.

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

Abra o editor com **/coding editor** e entre em **Integrações → Skills**. Ali o Coding Opus
detecta as skills existentes e instala ou atualiza as cópias gerenciadas pelo app em cada cliente.
O editor usa o Git para baixar as duas skills públicas. Cópias ligadas a um checkout local
acompanham o próprio checkout.

Com a Memory Opus instalada, o primeiro uso reaproveita o vault existente ou prepara o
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
| **Second Brain** | Navega, busca e cria notas |
| **Memória** | Mostra conversas e checkpoints e prepara contexto para continuar em outra IA |
| **Automações** | Agenda pedidos individuais a um agente e mostra o histórico |
| **Contas** | Gerencia contas locais e consulta cota |
| **Integrações** | Instala e atualiza as skills e configura o Context7 e o RTK por cliente |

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
| contas, cota, configurações, histórico e automações | `%USERPROFILE%\.coding-opus` no Windows, fora do AppData, que o app Claude para Windows virtualiza; `~/.config/coding-opus` no macOS e no Linux |

## Estrutura

```text
skills/coding/
├── SKILL.md            ponto de entrada da skill (pt-BR)
├── references/         guias de memória, chats e automações
├── scripts/
│   ├── opus_components.py  instalação das skills independentes
│   ├── brain.py e chat_memory.py  atalhos compatíveis para a Memory Opus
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
