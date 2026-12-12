using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;

namespace OpusAgent.Native;
public partial class MainWindow
{
 // Test-only workflow: the fixture marker is required before any mutation.
 async Task Exercise()
 {
  if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("O exercício só pode usar o serviço de teste isolado.");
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
  await Screenshot("--chat-screenshot");
  historyScroll?.ScrollToHome();await Screenshot("--chat-start-screenshot");historyScroll?.ScrollToEnd();
  await ToggleContext();await Screenshot("--context-screenshot");await ToggleContext();
  await ExerciseSettingsNavigation();
  await ExerciseAgentImprovements();
  var oldProject=project;var oldChat=chat;
  prompt!.Text="simulate streaming — native isolation test";await Send();await RefreshChat();var oldRequest=activeRequest;
  await Screenshot("--running-screenshot");
  var other=await Workspace("add-agent",new{name="Independent agent",provider="codex",request=Guid.NewGuid().ToString(),path=""});
  await Agents();await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(other,"id")));
  if(activeRequest!="")throw new IOException("Estado de execução vazou para outro agente.");
  prompt!.Text="Independent request";await Send();await WaitForFakeTurn();
  await Workspace("stop",new{project=oldProject,chat=oldChat,request=oldRequest});
  await api.Call("/api/native-test/history",new{project,chat});lastTurns="";await RefreshChat();await LoadEarlier();await LoadEarlier();
  if(earlierTurns.Count!=35||earlierHasOlder)throw new IOException("Paginação nativa não alcançou as 65 mensagens de teste.");
  for(int i=0;i<35;i++)await Workspace("new-chat",new{agent,request=Guid.NewGuid().ToString()});
  projectData=await Workspace("project");await ChatScreen();
  await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  if(chatRail!.ActualHeight>220||historyScroll!.ViewportHeight<50)throw new IOException("A lista de conversas ocupou a altura do histórico.");
  agentRosterOpen=true;ArrangeChat();
  await InvokeNativeButton(chatTabs!.Children.OfType<Button>().First());
  await InvokeNativeButton(chatTabs.Children.OfType<Button>().Last());
  await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  agentRosterOpen=true;ArrangeChat();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);selectedChatTab!.BringIntoView();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var selectedBounds=selectedChatTab!.TransformToAncestor(chatRail).TransformBounds(new System.Windows.Rect(selectedChatTab.RenderSize));
  if(selectedBounds.Top< -1||selectedBounds.Bottom>chatRail.ViewportHeight+2)throw new IOException("A conversa ativa ficou fora da lista visível.");
  await Screenshot("--many-chats-screenshot");
  await ExerciseHome();
 }
 async Task WaitForFakeTurn()
 {
  for(var attempt=0;attempt<100;attempt++) { await RefreshChat();if(activeRequest=="") { var state=await Workspace("chat",new{chat});if(S(Rows(state,"turns").LastOrDefault(),"state")!="succeeded")throw new IOException("Execução de teste falhou.");return; } await Task.Delay(100); }
  throw new IOException("O executor de teste não concluiu.");
 }
 // The home composer starts a new read-only conversation and keeps the agent's unsent draft.
 async Task ExerciseHome()
 {
  await NewAgentChat();prompt!.Text="Rascunho da nova conversa";
  var options=Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Permissão do próximo pedido");
  await InvokeNativeButton(options);
  if(!composerOptionsPopup!.IsOpen)throw new IOException("O seletor de permissão não abriu.");
  write!.IsChecked=true;if(System.Windows.Automation.AutomationProperties.GetHelpText(options)!="Pode alterar arquivos")throw new IOException("A permissão escolhida não aparece no compositor.");
  composerOptionsPopup.IsOpen=false;var target=agent;var draftKey=DraftKey;
  await Navigate("Agentes");homeAgent=target;homeDraft="Pedido pela tela inicial";await StartFromHome();await WaitForFakeTurn();
  var turn=Rows(await Workspace("chat",new{chat}),"turns").Single();
  if(agent!=target||S(turn,"prompt")!="Pedido pela tela inicial"||S(turn,"mode")=="write"||write!.IsChecked==true)throw new IOException("A tela inicial não abriu uma conversa somente leitura com o agente escolhido.");
  if(drafts.GetValueOrDefault(draftKey,"")!="Rascunho da nova conversa"||homeDraft!="")throw new IOException("O envio pela tela inicial perdeu um rascunho.");
 }
}
