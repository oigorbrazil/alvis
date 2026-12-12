# Opus Agent — Windows nativo

Interface WPF em C# e .NET 10. Não usa WebView2, Electron, HTML ou JavaScript para renderizar as telas. O serviço Python local continua responsável pelos provedores, SQLite, contexto dos agentes, notas e automações. A comunicação usa HTTP autenticado restrito a `127.0.0.1`; o token não é registrado em logs.

Os dados permanecem nos caminhos usados pela versão anterior. Não existe importação ou criação de cópias de chats durante a instalação.

## Compilar e testar

```powershell
dotnet build native-desktop/OpusAgent.csproj -c Release
py -3 -m unittest discover -s tests -p test_native_desktop.py -v
./native-desktop/build.ps1
./windows-editor/build-installer.ps1 -InnoCompiler 'C:/caminho/ISCC.exe'
```

`build.ps1` publica um executável Windows x64 com o .NET incluído e gera `skills/coding/assets/native-editor.zip`. O instalador usa esse pacote quando presente e não instala WebView2. O pacote antigo continua aceito para compatibilidade.

Para execução de desenvolvimento, passe `--launcher <caminho/launcher.json>`. Esse arquivo contém os caminhos de Python, `editor_server.py` e política. `--smoke` verifica as seis páginas sem executar pedidos nos provedores. O teste `--exercise` exige um servidor que declare `nativeTestFixture` e usa exclusivamente dados temporários e um executor fictício.

## Organização

- `LocalApi.cs` inicia e autentica a conexão com o serviço local.
- `MainWindow.cs` coordena navegação, execução, chats, checkpoints e contexto Markdown. `ChatPresentation.cs` define mensagens, respostas e compositor, com a permissão do pedido sempre visível.
- `ChatQueue.cs`, `ChatQuestions.cs` e `ChatAttachments.cs` mantêm fila persistente, perguntas respondíveis e cópias de anexos no chat. `AgentKnowledge.cs` oferece memórias essenciais, busca de histórico e edição protegida por revisão. `AgentNotifications.cs` avisa em segundo plano, conforme a preferência local e as configurações do Windows.
- `SettingsNavigation.cs`, `AppSettingsPage.cs` e `AgentSettingsPage.cs` separam preferências do aplicativo das configurações de cada agente. A navegação mantém o chat e o rascunho; as edições do agente usam revisão e pedem confirmação antes de descartar mudanças não salvas. `--settings` abre o aplicativo diretamente na página da engrenagem.
- `NotesPage.cs` implementa seções, busca, paginação, leitura Markdown e edição de notas no painel. O salvamento usa a revisão do arquivo e preserva o rascunho se houver conflito. Sair com alterações pendentes pede confirmação.
- `AutomationsPage.cs`, `AccountsPage.cs`, `IntegrationsPage.cs`, `DevicesPage.cs` e `ProjectSettingsPage.cs` usam os mesmos títulos, ações e superfícies do restante do aplicativo.
- `Dialogs.cs` mantém os formulários, os seletores de pastas e as janelas de leitura com a mesma tipografia e paleta.
- `App.xaml` e `NativeTheme.cs` definem os controles e a paleta descritos em `DESIGN.md`. `AppShell.cs` monta a barra de ícones com a cota dos provedores e as telas em colunas; `Controls.cs` reúne ícones, rostos e linhas de agente; `WorkspaceOverview.cs` traz a lista de agentes e a tela inicial. Configurações oferece as sete seções gerais, busca e seleção visível. O tema claro é o padrão, com escuro e acompanhar Windows disponíveis. Movimento reduzido segue a preferência do sistema.
- `Fonts/` contém instâncias estáticas da Inter usada pela interface web e sua licença OFL. A fonte é incorporada ao executável; não há instalação de fontes no Windows.
- `MarkdownView.cs` renderiza texto, títulos, negrito, listas, links, tabelas e blocos de código usando documentos WPF. Imagens têm uma ação explícita para abrir; imagens locais são exibidas por um visualizador nativo.

O teste nativo usa AutomationPeers para acionar navegação, seletores, abas e notas. Também verifica busca, seções, paginação, edição, conflito de revisão, contexto entre chats, perguntas, envio durante execução, cancelamento na fila e memórias essenciais. As notas de teste ficam no serviço isolado; o vault do usuário não é alterado pelos testes. O executor de teste não chama provedores reais nem mostra notificações do Windows.

Esta migração é específica do Windows. Os launchers macOS/Linux e a interface móvel continuam usando a interface web existente. Imagens remotas e referências HTTPS são abertas no navegador a partir de um clique do usuário.
