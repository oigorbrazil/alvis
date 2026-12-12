using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpusAgent.Native;
public partial class MainWindow
{
 static IEnumerable<T> Descendants<T>(DependencyObject node) where T:DependencyObject
 {
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){var child=VisualTreeHelper.GetChild(node,i);if(child is T match)yield return match;foreach(var nested in Descendants<T>(child))yield return nested;}
 }
 async Task ExerciseAgentImprovements()
 {
  prompt!.Text=":ask-native:";await Send();
  for(int i=0;i<100;i++){await RefreshChat();if(activeRequest!=""&&Descendants<Button>(root).Any(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Responder"))break;await Task.Delay(30);}
  await Screenshot("--question-screenshot");
  var respond=Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Responder");
  ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(respond)!.GetPattern(PatternInterface.Invoke)!).Invoke();
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var dialog=OwnedWindows.Cast<Window>().Single(w=>w.Title=="Resposta ao agente");
  var answer=Descendants<ComboBox>(dialog).Single();
  ((IValueProvider)UIElementAutomationPeer.CreatePeerForElement(answer)!.GetPattern(PatternInterface.Value)!).SetValue("SQLite");
  var save=Descendants<Button>(dialog).Single(b=>b.Content?.ToString()=="Salvar");
  ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(save)!.GetPattern(PatternInterface.Invoke)!).Invoke();
  for(int i=0;i<100&&operations>0;i++)await Task.Delay(30);
  if(operations>0||lastActionError is not null)throw new IOException("A resposta à pergunta não foi enviada.");
  await WaitForFakeTurn();
  var answered=await Workspace("chat",new{chat});if(!S(Rows(answered,"turns").Last(),"result").Contains("SQLite"))throw new IOException("A resposta não voltou ao agente.");
  prompt!.Text="simulate streaming :queue-ui:";await Send();var running=activeRequest;
  prompt.Text="Próximo pedido na fila";await Send();
  var queued=await Workspace("chat",new{chat});if(Rows(queued["queue"],"items").Count()!=1)throw new IOException("O pedido durante execução não entrou na fila.");
  var expander=Descendants<Expander>(root).Single(e=>e.Header?.ToString()?.StartsWith("Fila ·")==true);
  ((IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(expander)!.GetPattern(PatternInterface.ExpandCollapse)!).Expand();
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await Screenshot("--queue-screenshot");
  await InvokeNativeButton(Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Cancelar pedido na fila"));
  await Workspace("stop",new{chat,request=running});for(int i=0;i<100;i++){await RefreshChat();if(activeRequest=="")break;await Task.Delay(30);}
  if(activeRequest!="")throw new IOException("A execução de teste não confirmou a interrupção.");
  await Workspace("memory",new{agent,chat,operation="save",text="SQLite: decisões do teste nativo",inclusion="essential"});
  await AgentKnowledge("SQLite");await Screenshot("--knowledge-screenshot");
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await InvokeNativeButton(Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Desafixar"));
  var memories=await Workspace("memory",new{agent});if(Rows(memories,"memories").Any(m=>S(m,"inclusion")=="essential"))throw new IOException("Desafixar não atualizou o contexto.");
  await ChatScreen();
 }
}
