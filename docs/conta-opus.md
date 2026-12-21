# Conta do Alvis

A conta do Alvis identifica a pessoa no aplicativo. Ela é separada dos logins do Claude e do Codex e é opcional.
Hoje ela guarda o e-mail, o nome, os aparelhos conectados e a aparência.

Quem usa o aplicativo só cria a conta ou entra nela. O serviço é um projeto do [Supabase](https://supabase.com), único para
todas as pessoas, e vem nomeado no aplicativo. Esta página é para quem mantém o Alvis ou uma cópia dele.

## Equipes (sem tela no Windows)

A aba Equipes saiu do aplicativo em 20/12/2026. O serviço no Supabase e as equipes já criadas continuam, mas o aplicativo do PC não usa mais nada delas: **Computadores** mostra só os PCs da própria conta, e um PC que ainda estava exibido em uma equipe deixa de ser exibido. Os passos abaixo descrevem o que o serviço ainda faz e valem para quem usa uma versão anterior.

Depois de configurar a conta, execute [teams.sql](../skills/coding/assets/teams.sql) no SQL Editor do mesmo projeto Supabase. O script é transacional e pode ser executado de novo. Ele cria tabelas privadas com RLS e a função pública `alvis_teams` para contas autenticadas. Sem essa etapa o cliente informa que o recurso precisa de ativação.

1. Em **Equipes → Nova equipe**, escolha um nome. Em **Convidar**, digite o e-mail da conta Alvis. O convite fica em **Equipes** por 14 dias e pode ser cancelado em **Pessoas**. Não há envio SMTP. A pessoa deve entrar com a conta do endereço confirmado e atualizar Equipes para aceitar ou recusar. Os participantes veem os e-mails uns dos outros.
2. Em **Revisar compartilhamento**, o administrador confere a quantidade de notas e digita COMPARTILHAR. Revise dados confidenciais primeiro. A cópia inclui título, conteúdo e caminho relativo das notas Markdown listadas no Cérebro. Não inclui cabeçalhos internos, anexos, diretórios ocultos ou o arquivo de conversas de memory. As notas podem conter informações privadas no próprio texto.
3. Cada equipe admite uma importação completa. A publicação acontece após conferir o número de notas transferidas. Uma interrupção pode deixar um lote oculto no servidor até a próxima tentativa ou exclusão da equipe. A cópia é independente e não escreve no cofre original. Qualquer participante pode criar ou editar as notas e buscar pelo título ou pasta. Use Atualizar para obter alterações. Se outra pessoa salvou antes, copie sua edição e reabra a nota antes de tentar de novo.
4. Em **Pessoas**, o administrador pode remover participantes e excluir a equipe com suas notas. Os demais podem sair. A revogação impede novas leituras e gravações no servidor. Uma pessoa pode conservar dados já lidos.

Para testar o banco sem credenciais ou dados reais, na raiz do projeto rode `npm install --prefix dist/team-sql-test --no-save --ignore-scripts @electric-sql/pglite@0.6.3` e `node tests/team_database.mjs`.

## Abrir o serviço

1. Crie um projeto no Supabase.
2. No **SQL Editor**, rode o conteúdo de [`opus-account.sql`](../skills/coding/assets/opus-account.sql). Ele cria a lista de
   aparelhos e a de aparência; cada conta só lê e muda as próprias linhas. Rodar o arquivo de novo não apaga nada.
3. Em **Project Settings → API Keys**, copie a chave pública (`sb_publishable_…`).
4. Preencha [`opus-account.json`](../skills/coding/assets/opus-account.json) com o endereço do projeto e a chave pública.

Com os campos vazios, a tela aparece, mas avisa que as contas ainda não foram abertas.

A chave pública pode ficar no repositório: quem protege os dados são as regras do banco. A chave secreta (`sb_secret_…` ou
`service_role`) dá acesso a todas as contas. Ela não pode ir para o repositório, e o aplicativo não a usa.

## E-mail

A pessoa recebe um link, abre no mesmo computador e volta ao aplicativo. O link vale uma hora e só funciona enquanto o pedido
estiver aberto. Se o modelo do e-mail tiver `{{ .Token }}`, o código também pode ser digitado. Em **Entrar**, um e-mail sem conta
é recusado; em **Criar conta**, a conta é criada.

Conferido na documentação em 14/12/2026:

- Com o envio que vem com o Supabase, só recebem e-mail os endereços da equipe do projeto, com limite de 2 por hora. Para outras
  pessoas, configure um servidor de e-mail próprio em **Authentication → SMTP**.
- Projetos gratuitos novos só podem mudar o modelo do e-mail com um servidor próprio.
- Projetos gratuitos são pausados depois de uma semana sem uso.

## Outros logins

A tela mostra só os logins ligados em **Authentication → Sign In / Providers**: Google, Microsoft (Azure), GitHub, Apple e
Discord. Cada um pede um cadastro no site do provedor, com o endereço de retorno que o Supabase mostra nessa página.

- **Google:** um cliente OAuth do tipo **Web application** no Google Cloud, com os escopos `openid`, `email` e `profile`.
  Enquanto o app do Google estiver em teste, só entram as contas da lista de usuários de teste. Uma chave secreta nova pode levar
  alguns minutos para valer; se o registro do Supabase mostrar `invalid_client`, confira a chave e espere antes de tentar de novo.
  Quem já tem conta com o mesmo e-mail entra na mesma conta pelo Google.
- **Apple:** a chave precisa ser trocada a cada 6 meses.

## Aparelhos

Para computadores de equipes, aplique [computers.sql](../skills/coding/assets/computers.sql) depois de teams.sql. O diretório usa a tabela privada computers com RLS, a função alvis_computers para contas autenticadas e um gatilho que remove os vínculos de participantes que saem. Exibir um computador na equipe é opcional. As [permissões de acesso](../README.md#computadores) são locais e começam desativadas.

O [Android](../mobile/README.md) usa a mesma conta. As permissões dos celulares são independentes das dos computadores. O campo `system` mantém a identificação do PC e a chave pública temporária para conexões de celulares. As mensagens são cifradas antes de atravessar o Realtime.

**Sair dos outros aparelhos** encerra as outras sessões. Um aparelho encerrado pode levar até uma hora para pedir um novo login,
que é a validade da chave em uso. Sem internet, o aplicativo mantém a conta e mostra os últimos dados.

## Aparência

O tema, a cor, o tamanho do texto e a fonte do código acompanham a conta. O resto de Aparência e os outros ajustes, como o
microfone, ficam em cada computador. Vale a escolha mais recente: a deste computador ou a da conta. O aplicativo confere ao abrir,
ao entrar na conta e a cada mudança. Uma mudança feita sem internet sobe na próxima vez.

A aparência da conta só muda a janela em dois momentos, para não tirar a pessoa do que está fazendo: na abertura, se a resposta
chegar em até 3 segundos, e quando a tela de login fecha. Fora disso, fica para a próxima abertura.

## Antes de abrir para outras pessoas

Faltam excluir a conta pelo aplicativo, uma política de privacidade, termos de uso e um servidor de e-mail próprio.
