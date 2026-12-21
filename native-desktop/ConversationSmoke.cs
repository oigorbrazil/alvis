using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Runs after the steps of a finished answer were shown, so the conversation already has some to open.
 async Task ExerciseConversationOptions()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  async Task Pick(string name,string value){await Idle();var box=Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)==name);box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==value);await Idle();Check(lastActionError is null,name+": "+lastActionError);}
  bool Enter(TextBox field){var press=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(field)!,0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent};field.RaiseEvent(press);return press.Handled;}
  async Task<bool> StepsOpen(){lastTurns="";await RefreshChat();await Idle();return Descendants<Expander>(messages!).Last(e=>AutomationProperties.GetName(e).StartsWith("Passos do agente")).IsExpanded;}
  var file=behaviorFile;var saved=behavior;string owner=agent,talk=chat;
  behaviorFile=Path.Combine(Path.GetTempPath(),"alvis-conversations-"+Guid.NewGuid().ToString("N"),"behavior.json");behavior=new();
  try{
   toggledChatActivities.Clear();Check(!await StepsOpen(),"Os passos devem começar fechados.");prompt!.Clear();Check(Enter(prompt),"Enter deve enviar por padrão.");await Idle();
   await OpenAppSettings("conversations");await Idle();await Screenshot("--conversations-screenshot");
   await Pick("Tecla para enviar","ctrl");await Pick("Mensagem enviada durante o trabalho","now");await ToggleOption("Mostrar os passos abertos");
   LoadBehavior();Check(SendsWithCtrl&&S(behavior,"during")=="now"&&Prefers("openSteps"),"As escolhas de Conversas não foram guardadas.");
   await ShowConversation(owner,talk);Check(await StepsOpen(),"Os passos não abriram com a preferência ligada.");
   Descendants<Expander>(messages!).Last(e=>AutomationProperties.GetName(e).StartsWith("Passos do agente")).IsExpanded=false;Check(!await StepsOpen(),"Os passos fechados à mão voltaram a abrir.");
   // The key alone breaks the line now, here and on the home screen.
   prompt!.Text="Linha";Check(!Enter(prompt)&&prompt.Text!="","Enter não deve enviar quando a escolha é Ctrl+Enter.");
   Check(send!.ToolTip?.ToString()=="Enviar · Ctrl+Enter","O botão de enviar não mostrou a tecla escolhida.");
   // The button follows the choice: the agent stops and this request goes first. The shortcut still queues.
   prompt.Text="simulate streaming :interrupted:";await Send();var halted=activeRequest;Check(halted!=""&&AutomationProperties.GetName(send)=="Parar e enviar agora","O botão não avisou que vai parar o agente.");
   prompt.Text="simulate streaming :urgent:";await Deliver(true);Check(activeRequest==halted&&Rows((await Workspace("chat",new{chat}))["queue"],"items").Count()==1,"O atalho deveria pôr o pedido na fila.");
   await InvokeNativeButton(Descendants<Button>(queuePanel!).Single(b=>AutomationProperties.GetName(b)=="Cancelar pedido na fila"));
   prompt.Text="Direto pelo botão";await InvokeNativeButton(send);for(int i=0;i<150&&activeRequest==halted;i++){await RefreshChat();await Task.Delay(30);}await WaitForFakeTurn();
   Check(S(Rows(await Workspace("chat",new{chat}),"turns").Last(),"prompt")=="Direto pelo botão","O botão não parou o agente para enviar o pedido.");
  }finally{var folder=Path.GetDirectoryName(behaviorFile)!;if(Directory.Exists(folder))Directory.Delete(folder,true);behaviorFile=file;behavior=saved;toggledChatActivities.Clear();prompt?.Clear();}
  await ShowConversation(owner,talk);
 }
}
