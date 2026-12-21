using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 static IEnumerable<T> Descendants<T>(DependencyObject node) where T:DependencyObject
 {
  if(node is ContentControl{Tag:Leaves,Visibility:not System.Windows.Visibility.Visible})yield break; // the screen that just left
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){var child=VisualTreeHelper.GetChild(node,i);if(child is T match)yield return match;foreach(var nested in Descendants<T>(child))yield return nested;}
 }
 async Task ExerciseQuotaQueue()
 {
  // The quota ends in the middle of an answer; the conversation goes on with the other provider.
  prompt!.Text=":limit-codex: Recalcule o frete quando o endereço mudar";await Send();
  for(int i=0;i<150&&limitNote is null;i++){await RefreshChat();await Task.Delay(30);}
  if(limitNote is null||!limitNote.Text.Contains("O Claude pode continuar"))throw new IOException("O fim da cota não ofereceu o outro provedor.");
  var spent=agentQuota!["providers"]!["codex"]!;spent["remainingPercent"]=0;spent["windows"]![0]!["remainingPercent"]=0;UpdateQuotaButton();
  if(!limitNote.Text.Contains("Renova em"))throw new IOException("A renovação da cota não apareceu.");
  var prior=await Workspace("chat",new{chat});
  var late=new TaskCompletionSource<System.Text.Json.Nodes.JsonNode>();
  var pending=ReadChat(late.Task);
  prompt!.Text="Depois, confira o prazo de entrega.";await Deliver();
  prompt.Text="Resuma as mudanças.";await Deliver();
  // A background poll taken before the two sends finishes only now.
  late.SetResult(prior);await pending;
  if(queuePanel!.Children.Count==0)throw new IOException("Uma leitura antiga apagou os pedidos da fila na tela.");
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var waitingForQuota=Rows((await Workspace("chat",new{chat}))["queue"],"items").ToList();
  queuePanel.UpdateLayout();
  if(!waitingForQuota.Select(i=>S(i,"prompt")).SequenceEqual(new[]{"Depois, confira o prazo de entrega.","Resuma as mudanças."})||
     waitingForQuota.Any(i=>S(i,"limit")!="codex")||!prompt.IsEnabled||!send!.IsEnabled||
     Descendants<TextBlock>(queuePanel!).Count(t=>t.Text.StartsWith("Aguardando cota do Codex"))!=2)
   throw new IOException($"A fila não recebeu os novos pedidos enquanto a cota estava esgotada. Itens={waitingForQuota.Count}, limites={string.Join(",",waitingForQuota.Select(i=>S(i,"limit")))}, campo={prompt.IsEnabled}, envio={send?.IsEnabled}, operações={operations}, aberta={queueOpen}, avisos={Descendants<TextBlock>(queuePanel!).Count(t=>t.Text.Contains("Aguardando cota"))}, linhas={queuePanel!.Children.Count}.");
  if(!limitNote.Text.Contains("continuar de onde parei"))throw new IOException("Faltou a retomada automática antes da fila.");
  await Screenshot("--limit-screenshot");
  await InvokeNativeButton(Descendants<Button>(messages!).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Cancelar retomada"));
  if(!limitNote!.Text.Contains("manualmente")||Rows((await Workspace("chat",new{chat}))["queue"],"items").Count()!=2)
   throw new IOException("Cancelar a retomada alterou a fila ou não desativou a retomada automática.");
  foreach(var item in waitingForQuota)await QueueAction(new{chat,operation="cancel",delivery=S(item,"id")});
  await InvokeNativeButton(Descendants<Button>(messages!).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Continuar com Claude"));await WaitForFakeTurn();
  var carried=Rows(await Workspace("chat",new{chat}),"turns").Last();
  if(S(carried,"continued")==""||S(carried,"provider")!="claude"||SelectedQuotaProvider()!="claude")throw new IOException("A conversa não continuou no outro provedor.");
  await RefreshChat();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Screenshot("--continued-screenshot");
 }
 async Task ExerciseAgentImprovements()
 {
  prompt!.Text=":ask-native:";await Send();
  for(int i=0;i<100;i++){await RefreshChat();if(activeRequest!=""&&Descendants<Button>(root).Any(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Responder"))break;await Task.Delay(30);}
  await Screenshot("--question-screenshot");
  var respond=Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Responder");
  ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(respond)!.GetPattern(PatternInterface.Invoke)!).Invoke();
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var dialog=sheets.Single(w=>w.Title=="Resposta ao agente");
  var answer=Descendants<ComboBox>(dialog).Single();
  ((IValueProvider)UIElementAutomationPeer.CreatePeerForElement(answer)!.GetPattern(PatternInterface.Value)!).SetValue("SQLite");
  var save=Descendants<Button>(dialog).Single(b=>b.Content?.ToString()=="Salvar");
  ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(save)!.GetPattern(PatternInterface.Invoke)!).Invoke();
  for(int i=0;i<100&&operations>0;i++)await Task.Delay(30);
  if(operations>0||lastActionError is not null)throw new IOException("A resposta à pergunta não foi enviada. "+lastActionError);
  await WaitForFakeTurn();
  var answered=await Workspace("chat",new{chat});if(!S(Rows(answered,"turns").Last(),"result").Contains("SQLite"))throw new IOException("A resposta não voltou ao agente.");
  // Stop the agent and send one queued request at once; then the same from the composer.
  async Task Settled(string request){for(int i=0;i<150;i++){await RefreshChat();if(activeRequest!=request)return;await Task.Delay(30);}throw new IOException("O pedido anterior não parou.");}
  prompt!.Text="simulate streaming :interrupted:";await Send();var halted=activeRequest;prompt.Text="Depois deste";await Send();prompt.Text="simulate streaming :urgent:";await Send();
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await InvokeNativeButton(Descendants<Button>(queuePanel!).Last(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Enviar agora"));await Settled(halted);
  var jumped=await Workspace("chat",new{chat});var second=S(Rows(jumped,"turns").Last(),"id");
  if(S(Rows(jumped,"turns").Last(),"prompt")!="simulate streaming :urgent:"||Rows(jumped["queue"],"items").Count()!=1)throw new IOException("Enviar agora não passou o pedido na frente.");
  prompt.Text="Direto do campo";await SendWithoutWaiting();await Settled(second);await WaitForFakeTurn();
  jumped=await Workspace("chat",new{chat});if(!Rows(jumped,"turns").TakeLast(2).Any(t=>S(t,"prompt")=="Direto do campo"))throw new IOException("O atalho não enviou o pedido na hora.");
  for(int i=0;i<150&&Rows((await Workspace("chat",new{chat}))["queue"],"items").Any();i++)await Task.Delay(30);await WaitForFakeTurn();
  prompt!.Text="simulate streaming :queue-ui:";await Send();var running=activeRequest;
  prompt.Text="Próximo pedido na fila";await Send();prompt.Text="Conferir também o cálculo do frete quando o endereço muda no meio da compra";await Send();
  var queued=await Workspace("chat",new{chat});if(Rows(queued["queue"],"items").Count()!=2)throw new IOException("O pedido durante execução não entrou na fila.");
  var expander=Descendants<Expander>(root).Single(e=>e.Header?.ToString()?.StartsWith("Fila ·")==true);
  if(!expander.IsExpanded)throw new IOException("A fila não mostrou o pedido que espera.");
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await Screenshot("--queue-screenshot");
  for(int left=2;left>0;left--)await InvokeNativeButton(Descendants<Button>(root).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Cancelar pedido na fila"));
  await Workspace("stop",new{chat,request=running});for(int i=0;i<100;i++){await RefreshChat();if(activeRequest=="")break;await Task.Delay(30);}
  if(activeRequest!="")throw new IOException("A execução de teste não confirmou a interrupção.");
  // Two conversations read at the same time; a change waits for both.
  var reader=chat;prompt!.Text="simulate streaming :leitura-um:";await Send();var firstRead=activeRequest;
  await NewAgentChat();prompt!.Text="simulate streaming :leitura-dois:";await Send();var companion=chat;var secondRead=activeRequest;
  if(firstRead==""||secondRead=="")throw new IOException("A segunda leitura não começou junto com a primeira.");
  await NewAgentChat();write!.IsChecked=true;prompt!.Text="Corrija o cálculo do frete";await Send();var editor=chat;
  var held=Rows((await Workspace("chat",new{chat}))["queue"],"items").Single();if(S(held,"waits")!="reads"||Rows(held,"stops").Count()!=2)throw new IOException("A alteração não esperou as leituras.");
  if(chatDots.Count(d=>d.Value.Dot.Visibility==Visibility.Visible)!=2)throw new IOException("A lista não mostrou as duas conversas respondendo.");
  if(!Descendants<TextBlock>(queuePanel!).Any(t=>t.Text.Contains("espera as leituras em andamento")))throw new IOException("A fila não explicou por que o pedido espera.");
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);agentRosterOpen=true;ArrangeChat();await Screenshot("--parallel-screenshot");agentRosterOpen=false;ArrangeChat();
  await Workspace("queue",new{chat,operation="cancel",delivery=S(held,"id")});
  await Workspace("stop",new{chat=reader,request=firstRead});await Workspace("stop",new{chat=companion,request=secondRead});
  for(int i=0;i<150&&chatDots.Any(d=>d.Value.Dot.Visibility==Visibility.Visible);i++){await Task.Delay(30);await RefreshChat();}
  if(chatDots.Any(d=>d.Value.Dot.Visibility==Visibility.Visible))throw new IOException("As conversas continuaram marcadas depois de parar.");
  await SelectAgentChat(reader);foreach(var extra in new[]{companion,editor})await Workspace("trash-chat",new{chat=extra});foreach(var extra in new[]{companion,editor})await Workspace("purge",new{id=extra});
  projectData=await Workspace("project");await SelectAgentChat(reader);await RefreshChat();
  await ExerciseQuotaQueue();
  await Workspace("memory",new{agent,chat,operation="save",text="SQLite: decisões do teste nativo",inclusion="essential"});
  await AgentKnowledge("SQLite");await Screenshot("--knowledge-screenshot");
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await InvokeNativeButton(Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Desafixar"));
  var memories=await Workspace("memory",new{agent});if(Rows(memories,"memories").Any(m=>S(m,"inclusion")=="essential"))throw new IOException("Desafixar não atualizou o contexto.");
  await ChatScreen();
 }
}
