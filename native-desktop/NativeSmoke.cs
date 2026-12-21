using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Test-only workflow: the fixture marker is required before any mutation.
 async Task ExerciseNotebook()
 {
  if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("O exercício só pode usar o serviço de teste isolado.");
  await InvokeNativeButton(navigationButtons["Anotações"]);
  if(route!="Anotações"||notebook is null||page.Content!=notebook.Layout)throw new IOException("A aba Anotações não abriu.");
  notebook.title.Text="Revisão da entrega";
  notebook.body.Text="Validar a entrega";
  notebook.Prefix("- [ ] ");
  await Navigate("Agentes");
  notebook=null;
  await Navigate("Anotações");
  if(notebook?.title.Text!="Revisão da entrega"||notebook.body.Text!="- [ ] Validar a entrega")
   throw new IOException("A anotação não voltou do Cérebro.");
  if(args.Contains("--exercise-notebook")){
   var book=notebook;
   book.Prefix("- [ ] ");
   if(book.body.Text!="- [x] Validar a entrega")throw new IOException("O item da lista não foi marcado.");
   book.body.Text="Planejamento";
   book.Prefix("## ");
   if(book.body.Text!="## Planejamento")throw new IOException("Cabeçalho inválido: "+book.body.Text);
   book.body.TableAction("insert");
   if(!book.body.InTable)throw new IOException("A tabela não recebeu o cursor.");
   book.body.Selection.Text="Etapa";
   book.body.TableAction("row");book.body.TableAction("col");
   var table=book.body.Text;
   if(!table.Contains("| --- | --- | --- |")||!table.Contains("Etapa"))throw new IOException("Tabela inválida: "+table);
   book.body.Text=table;
   if(!book.body.Document.Blocks.OfType<System.Windows.Documents.Table>().Any())throw new IOException("A tabela não reabriu.");
   const string formatted="| Item | Data |\n| :--- | ---: |\n| A | B |\nTexto";
   book.body.Text=formatted;
   var last=book.body.Document.Blocks.LastBlock!;
   book.body.Selection.Select(last.ContentStart,last.ContentEnd);
   book.body.Format(System.Windows.Documents.EditingCommands.ToggleBold);
   if(book.body.Text!=formatted.Replace("Texto","**Texto**"))throw new IOException("A edição alterou a tabela ou perdeu o negrito: "+book.body.Text);
   book.body.Text="- [x] Validar a entrega";
   await book.SavePending();
   async Task<string> Folder(string name,string parent="")=>S(await Workspace("notebook",new{op="create-folder",name,parent}),"id");
   await Folder("Pessoal");string references=await Folder("Referências");
   string project=await Folder("Projetos");
   await Folder("Pesquisa",project);string meetings=await Folder("Reuniões",project);
   string plan=await Folder("Planejamento",project);await Folder("Ideias",plan);
   await Folder("Roteiros",project);
   async Task Example(string title,string text,string folder)=>await Workspace("notebook",new{
    op="record",id=Guid.NewGuid().ToString("N")+".md",title,text,folder});
   await Example("Identidade visual","Tipografia, ícones e referências de cor",references);
   await Example("Reunião de produto","A equipe aprovou a primeira versão.",meetings);
   await book.Start();
   var folderButton=Descendants<Button>(book.Layout).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Planejamento");
   await InvokeNativeButton(folderButton);await book.SavePending();
   book.title.Text="Plano de lançamento";
   book.body.Text="O que queremos mostrar na primeira apresentação?\n1. A ideia do projeto e o público que queremos alcançar.\n2. Uma demonstração curta, do início ao fim.\n3. Os próximos passos para o lançamento.\n\n## Preparação\n\nReunir a equipe para um ensaio na quinta-feira, às 15h.\n\n- [x] Escolher os exemplos da apresentação\n- [ ] Revisar o roteiro com a equipe\n- [ ] Reservar a sala\n\n## Cronograma\n\n| Etapa | Data |\n| --- | --- |\n| Revisão | Quinta-feira |\n| Apresentação | Sexta-feira |\n";
   await book.SavePending();await book.Start();
   var result=await Workspace("notebook",new{op="list",folder=plan});
   if(Whole(result,"total")!=1||!book.body.Text.Contains("Cronograma"))throw new IOException("A nota não ficou na pasta escolhida.");
   // A palette change without a mode change must also refresh the editor.
   string settings=NativeTheme.AppearanceFile,temporary=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");
   try{
    NativeTheme.AppearanceFile=temporary;
    string initial=NativeTheme.Palette.Key;
    foreach(var palette in new[]{initial=="neutral"?"black":"neutral",initial}){
     NativeTheme.Save("palette",palette);
     await OpenNotebook();book=notebook!;
     if(book.Layout.Background!=Tone("Surface")||book.body.Foreground!=Tone("Ink")||
        book.body.CaretBrush!=Tone("Accent")||book.title.Text!="Plano de lançamento"||
        !book.body.Text.Contains("Cronograma")||book.Pending)
      throw new IOException("A troca de fundo não preservou a aparência e a nota aberta.");
    }
   }finally{NativeTheme.AppearanceFile=settings;File.Delete(temporary);}
   async Task Press(string name){
    var control=Descendants<Button>(book.Layout).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name);
    await InvokeNativeButton(control);await book.SavePending();
   }
   await Press("Todas as notas");
   await Screenshot("--notebook-screenshot");
   await Press("Planejamento");
   await Press("Arquivar nota");await Press("Arquivadas");
   if(!book.body.IsReadOnly||!book.body.Text.Contains("Cronograma"))throw new IOException("A nota arquivada sumiu ou continuou editável.");
   await Press("Restaurar nota");await Press("Planejamento");
   if(book.body.IsReadOnly||!book.body.Text.Contains("Cronograma"))throw new IOException("Não foi possível restaurar a nota.");
   var original=Rows(await Workspace("notebook",new{op="list",folder=plan}),"entries").Single();
   string key=S(original,"id");
   await Workspace("notebook",new{op="update",id=key,title="Edição do celular",text="Outra versão",revision=S(original,"revision"),folder=plan});
   book.title.Text="Versão do PC";await book.SavePending();
   if(!book.Pending)throw new IOException("A revisão anterior foi sobrescrita.");
   await Press("Salvar uma cópia");
   if(book.Pending||Whole(await Workspace("notebook",new{op="list",folder=plan}),"total")!=2||
      S(await Workspace("notebook",new{op="read",id=key}),"text")!="Outra versão")
    throw new IOException("O conflito não preservou as duas versões.");
  }
  await Navigate("Agentes");
 }
 async Task Exercise()
 {
  await ExerciseNotebook();
  var createdWorkspace=await Workspace("add-workspace",new{name="Native integration test"});workspace=S(createdWorkspace,"id");
  var created=await Workspace("add-agent",new{name="Native test agent",provider="codex",request=Guid.NewGuid().ToString(),path=""});
  await Agents();
  var bot=Rows(catalog,"bots").Single(x=>S(x,"id")==S(created,"id"));await OpenAgent(bot);
  prompt!.Text="Native context marker :render-native-layout:";await Send();await WaitForFakeTurn();
  var copyCode=Descendants<Button>(root).FirstOrDefault(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Copiar código");
  if(copyCode is null)throw new IOException("O bloco de código deve permitir copiar seu conteúdo.");
  copyCode.BringIntoView();await Screenshot("--rich-chat-screenshot");
  var originalChat=chat;
  var alternate=Rows(projectData,"profiles").Single(x=>S(x,"provider")=="claude");
  await SelectProviderWithAutomation(S(alternate,"id"));
  prompt.Text="Continue with Claude";await Send();await WaitForFakeTurn();
  var history=await Workspace("chat",new{chat});
  if(chat!=originalChat||Rows(history,"turns").Count()!=2)throw new IOException("Trocar de provedor alterou a identidade do chat.");
  await Workspace("checkpoint",new{chat,fields=new{decisions="Native checkpoint marker"}});
  var context=await Workspace("agent-context",new{agent});
  if(!S(context,"markdown").Contains("Native checkpoint marker"))throw new IOException("Checkpoint ausente no contexto.");
  chat="";newChatRequest=Guid.NewGuid().ToString();activeRequest="";await ChatScreen();
  prompt!.Text="Continue in a second chat";await Send();await WaitForFakeTurn();
  context=await Workspace("agent-context",new{agent});
  if(!S(context,"markdown").Contains("Native context marker")||!S(context,"markdown").Contains("Continue in a second chat"))throw new IOException("Contexto compartilhado incompleto.");
  bool Invites()=>Descendants<TextBlock>(page).Any(t=>t.IsVisible&&t.Text is "Iniciar conversa" or "Trabalhando…");
  for(int i=0;i<100&&Invites();i++)await Task.Delay(50);if(Invites())throw new IOException("A lista não acompanhou a primeira mensagem.");
  await Screenshot("--chat-screenshot");
  historyScroll?.ScrollToHome();await Screenshot("--chat-start-screenshot");historyScroll?.ScrollToEnd();
  await ToggleContext();await Screenshot("--context-screenshot");await ToggleContext();
  await ExerciseToasts();await ExerciseSwitching();
  await ExerciseSettingsNavigation();
  await ExerciseActivity();await ExerciseAgentImprovements();await ExerciseConversationOptions();await ExerciseShortcuts(agent,chat);await ExerciseVoice(agent,chat);await ExerciseData();
  var oldProject=project;var oldChat=chat;
  prompt!.Text="simulate streaming — native isolation test";await Send();await RefreshChat();var oldRequest=activeRequest;
  static string Written(TextBlock t)=>new System.Windows.Documents.TextRange(t.ContentStart,t.ContentEnd).Text;
  bool Runs()=>Descendants<TextBlock>(messages!).Any(t=>Written(t)=="Executando python -m unittest discover -s tests");
  for(var attempt=0;attempt<100&&!Runs();attempt++){await Task.Delay(50);await RefreshChat();}
  if(!Runs())throw new IOException("O passo em andamento não apareceu na conversa.");
  if(Descendants<Expander>(messages!).Any(e=>System.Windows.Automation.AutomationProperties.GetName(e).Contains("Editou contexto.py, executou 1 comando")))throw new IOException("O trecho em andamento já virou resumo.");
  var finished=Descendants<Expander>(messages!).LastOrDefault(e=>System.Windows.Automation.AutomationProperties.GetName(e)=="Passos do agente: Leu arquitetura.md, fez uma busca")??throw new IOException("O resumo dos passos não apareceu na conversa.");
  finished.IsExpanded=true;lastTurns="";await RefreshChat();historyScroll?.ScrollToEnd();
  bool StepShown()=>Descendants<Expander>(messages!).Any(e=>e.IsExpanded&&Descendants<TextBlock>(e).Any(t=>new System.Windows.Documents.TextRange(t.ContentStart,t.ContentEnd).Text=="Leu docs/arquitetura.md"));
  for(var attempt=0;attempt<40&&!StepShown();attempt++)await Task.Delay(50); // the steps join the tree on the next layout
  if(!StepShown())throw new IOException("Os passos concluídos não ficaram abertos na conversa.");
  // What it said stays between the two groups, with the list of tasks and nothing about folder, model or ideas.
  var told=Descendants<System.Windows.FrameworkElement>(turnCards[oldRequest]).Select(e=>e is TextBlock t?new System.Windows.Documents.TextRange(t.ContentStart,t.ContentEnd).Text:e is TextBox b?b.Text:e is RichTextBox r?new System.Windows.Documents.TextRange(r.Document.ContentStart,r.Document.ContentEnd).Text:System.Windows.Automation.AutomationProperties.GetName(e)).ToList();
  int At(string part)=>told.FindIndex(t=>t.Contains(part));int before=At("Leu arquitetura.md, fez uma busca"),between=At("Encontrei o contexto em"),plan=At("Tarefas do agente: 1 de 3"),live=At("Editou src/contexto.py");
  if(before<0||between<before||plan<between||live<plan||Descendants<TextBlock>(turnCards[oldRequest]).All(t=>System.Windows.Automation.AutomationProperties.GetName(t)!="Ajustar e conferir, em andamento")||At("Sem ideias?")>=0||At("Extensions")>=0)throw new IOException("A resposta não foi contada na ordem: "+string.Join(" | ",told.Where(t=>t!="")));
  await Screenshot("--running-screenshot");
  var other=await Workspace("add-agent",new{name="Independent agent",provider="codex",request=Guid.NewGuid().ToString(),path=""});
  await Agents();await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(other,"id")));
  if(activeRequest!="")throw new IOException("Estado de execução vazou para outro agente.");
  prompt!.Text="Independent request";await Send();await WaitForFakeTurn();
  await Workspace("stop",new{project=oldProject,chat=oldChat,request=oldRequest});
  await api.Call("/api/native-test/history",new{project,chat});lastTurns="";await RefreshChat();await LoadEarlier();await LoadEarlier();
  if(earlierTurns.Count!=35||earlierHasOlder)throw new IOException("Paginação nativa não alcançou as 65 mensagens de teste.");
  earlierTurns.Clear();await ChatScreen();await RevealTurn("history-3");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  if(!turnCards.TryGetValue("history-3",out var old)||Math.Abs(old.TranslatePoint(new System.Windows.Point(),historyScroll!).Y)>40)throw new IOException("A busca não chegou a uma mensagem antiga da conversa: "+(old is null?"não carregada":old.TranslatePoint(new System.Windows.Point(),historyScroll!).Y+" / "+historyScroll!.VerticalOffset));
  await api.Call("/api/native-test/history",new{project,chat="fixture-finished"});
  for(int i=0;i<35;i++)await Workspace("new-chat",new{agent,request=Guid.NewGuid().ToString()});
  projectData=await Workspace("project");await ChatScreen();
  await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  if(chatRail!.Parent!=null)throw new IOException("Histórico aberto por padrão.");
  showPrevious=true;updateRoster?.Invoke();
  if(chatRail!.ActualHeight>220||historyScroll!.ViewportHeight<50)throw new IOException("A lista de conversas ocupou a altura do histórico.");
  agentRosterOpen=true;ArrangeChat();
  await InvokeNativeButton(ChatButtons().First());
  await InvokeNativeButton(ChatButtons().Last());
  await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  agentRosterOpen=true;ArrangeChat();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);selectedChatTab!.BringIntoView();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var selectedBounds=selectedChatTab!.TransformToAncestor(chatRail).TransformBounds(new System.Windows.Rect(selectedChatTab.RenderSize));
  if(selectedBounds.Top< -1||selectedBounds.Bottom>chatRail.ViewportHeight+2)throw new IOException("A conversa ativa ficou fora da lista visível.");
  await Screenshot("--many-chats-screenshot");
  await ExerciseChats();
  showPrevious=false;await ExerciseRoster();await ExerciseHome();
  await ExerciseAttachments();
  await ExerciseSearch();
  await ExerciseTrash();
  await ExerciseChatPanel();
  await ExerciseSpaces();
  await ExerciseConnectors();
  await ExerciseAccounts();
  await ExerciseComputerPages();
  await ExerciseOpus();
 }
 async Task WaitForFakeTurn()
 {
  for(var attempt=0;attempt<100;attempt++) { await RefreshChat();if(activeRequest=="") { var state=await Workspace("chat",new{chat});if(S(Rows(state,"turns").LastOrDefault(),"state")!="succeeded")throw new IOException("Execução de teste falhou.");return; } await Task.Delay(100); }
  throw new IOException("O executor de teste não concluiu.");
 }
 // The home composer continues the direct conversation in read-only mode and keeps the agent's unsent draft.
 async Task NewAgentChat(){if(!LeaveAgentSettings())return;RememberComposer();agentRosterOpen=false;chat="";newChatRequest=Guid.NewGuid().ToString();activeRequest="";await ChatScreen();}
 async Task ExerciseHome()
 {
  await OpenAgent(Rows(catalog,"bots").First(b=>S(b,"id")==agent));var original=chat;prompt!.Text="Rascunho da nova conversa";
  // Under the message everything is in sight: permission, folder, provider and model, and the context once there is a conversation.
  Button Said(string name)=>Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name);
  foreach(var name in new[]{"Anexar arquivos","Permissões do agente","Pasta da conversa","Onde a conversa roda","Modelo do próximo pedido","Contexto da conversa"})if(!Said(name).IsVisible)throw new IOException("Não aparece no campo: "+name);
  var options=Said("Permissões do agente");string Allowed()=>System.Windows.Automation.AutomationProperties.GetHelpText(options);if(Allowed()!="Pedir aprovação")throw new IOException("A permissão não aparece abaixo do campo.");
  for(int i=0;i<5&&droppedMenu?.IsOpen!=true;i++){Activate();await InvokeNativeButton(Said("Pasta da conversa"));await Task.Delay(150);}
  if(droppedMenu?.IsOpen!=true)throw new IOException("O menu da pasta não abriu.");await Screenshot("--composer-menu-screenshot",droppedMenu);
  var line=string.Join(", ",droppedMenu.Items.OfType<MenuItem>().Select(System.Windows.Automation.AutomationProperties.GetName));if(line!="Mostrar no Explorer, Copiar caminho, Alterar pasta…, Adicionar pasta…, Abrir no terminal")throw new IOException("Opções da pasta: "+line);
  droppedMenu.IsOpen=false;
  await InvokeNativeButton(options);if(!agentSettingsOpen||settingsSection!="rules")throw new IOException("O atalho não abriu as permissões.");
  await CloseAgentSettings();
  droppedMenu.IsOpen=false;var target=agent;var draftKey=DraftKey;
  // Another area and back: the agent that was open, in the same conversation and with its draft.
  var talk=chat;await Navigate("Biblioteca");await InvokeNavigation("Agentes");
  if(agent!=target||chat!=talk||prompt?.Text!="Rascunho da nova conversa")throw new IOException("Agentes não voltou ao último agente aberto: "+prompt?.Text);
  prompt.Text="Pedido ao voltar";write!.IsChecked=false;await Send();await WaitForFakeTurn();
  var turn=Rows(await Workspace("chat",new{chat}),"turns").Last();
  if(original!=""&&chat!=original)throw new IOException("O pedido abriu outra conversa.");
  if(!Said("Contexto da conversa").IsVisible)throw new IOException("O contexto não aparece abaixo do campo.");
  if(agent!=target||S(turn,"prompt")!="Pedido ao voltar"||S(turn,"mode")=="write"||write!.IsChecked==true)throw new IOException("O pedido não saiu somente leitura com o agente aberto.");
  prompt.Clear();
 }
}
