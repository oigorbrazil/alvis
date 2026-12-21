# Automações do Alvis

Na aba **Automações**, escolha um pedido, agente (Codex ou Claude), uma ou mais
pastas e um horário. **Ligar agendador** inicia o serviço local em segundo plano.
Ele continua rodando após fechar o aplicativo. Depois de reiniciar o computador,
ligue-o novamente ou use **Configurações → Funcionamento** para abrir o aplicativo com o Windows e ligar
o agendador automaticamente. O serviço usa as pastas autorizadas na própria automação.

O histórico e os cadastros existentes continuam no mesmo banco de dados.
Agendas antigas que usavam o nome do projeto continuam resolvendo sua pasta
e passam a guardar o caminho na próxima edição. Uma agenda antiga com playbook segue
com o agente e o pedido que ela já tinha, em uma sessão nova.

## Automações de um agente

Em **Quem executa**, escolha um agente do Alvis ou um provedor sem agente. O menu do agente também
tem **Agendar um pedido**. Com um agente:

- O pedido usa as instruções, o modelo, o esforço, a memória e a pasta atuais do agente. A permissão é
  a da automação, que começa em somente leitura.
- A resposta fica em uma conversa do agente: sempre a mesma ou uma nova por execução. Se a conversa for
  para a Lixeira, a próxima execução abre outra.
- O pedido entra na fila do agente e segue as regras dela: leituras em paralelo, alterações sozinhas,
  fila pausada e espera pela cota. `waiting` indica que ele ainda está na fila.
- Se a execução anterior ainda não terminou, a nova registra `skipped_busy`. Com o agente na Lixeira ou
  excluído, registra `skipped_agent`.
- Uma pergunta do agente espera sua resposta no chat. Worktree por execução vale só sem agente.

```text
python scripts/automations.py agents
python scripts/automations.py create --name "Resumo" --prompt "Resuma as mudanças" --agent-id <id> --trigger daily --time 09:00 --reuse-session
```

## Regras das execuções

- **Pré-checagem:** comando de uma linha rodado na pasta antes das execuções agendadas. Código 0
  segue; outro código, erro ou tempo esgotado (padrão 60 s, até 600) registra `skipped_precheck`.
  **Rodar agora** ignora a pré-checagem.
- **Execução perdida:** se o serviço estava desligado no horário, roda uma vez ao voltar dentro
  da tolerância (padrão 60 min, até 1440); fora dela registra `skipped_missed`.
- **Indisponível:** pasta inexistente ou outra tarefa em andamento na pasta registram
  `skipped_unavailable`; erro ao iniciar registra `dispatch_failed`.
- **Várias pastas:** cada horário inicia uma tarefa por pasta, com uma linha própria no
  histórico; uma pasta ocupada ou indisponível pula só ela.
- **Opções:** modo só leitura ou escrita, modelo, worktree nova por execução (só
  escrita) ou continuar a sessão da execução anterior (só com uma pasta; cai para sessão nova se
  ela sumiu).
- **Histórico:** `queued`, `dispatching`, depois o estado da tarefa (`running`, `needs_input`,
  `completed`, `failed`, `stopped`) ou o motivo do pulo. Guarda as 200 últimas por automação;
  excluir a automação apaga o histórico.

## Verificações antes de chamar a IA

Ao criar ou editar, escolha **Sempre executar**, **Somente se o Git mudou** ou
**Script local**. Essas verificações não usam modelo. **Executar agora** ignora as
verificações; as opções abaixo valem para os horários agendados.

- **Git mudou** (`check_mode: git_changes`): a primeira execução estabelece a referência
  e chama o agente. Depois, compara HEAD, estado dos arquivos e tamanho/data de alteração
  dos arquivos modificados ou novos. Sem mudanças, registra `skipped_no_changes`.
  Alterar o pedido, agente ou verificação reinicia essa referência.
- **Script local** (`check_mode: script`): informe em `check_script` um caminho relativo
  ao projeto, com extensão `.py` ou `.ps1`. O script roda localmente sem shell intermediário,
  na pasta autorizada, com entrada fechada, saída limitada e prazo máximo de 60 segundos.
  Cadastre somente scripts cuja execução você deseja autorizar.

O script pode escrever logs e terminar com uma linha JSON:

```json
{"wakeAgent": false}
```

`false` dispensa a chamada e registra `skipped_no_changes`; `true` chama o agente.
Se o Git ou script falhar, ultrapassar o prazo ou produzir uma resposta inválida, o agente
é chamado normalmente e o motivo fica no histórico. A pré-checagem legada acima mantém
seu comportamento antigo, não pode ser combinada com estas opções e não é criada pelo formulário.

```text
python scripts/automations.py create --name "Revisar mudanças" --prompt "Revise as mudanças" --agent codex --project C:/projetos/app --trigger daily --time 09:00 --check-mode git_changes
python scripts/automations.py edit <id> --check-mode script --check-script scripts/check-updates.py
```

```text
python scripts/automations.py create --name "Revisão" --prompt "Revise as mudanças" --agent codex --project C:/projetos/app --project C:/projetos/site --trigger weekdays --time 09:00
python scripts/automations.py list
python scripts/automations.py run <id>        # coloca o pedido na fila
python scripts/automations.py runs --id <id>
```

Crie, altere ou execute automações apenas a pedido do usuário.
