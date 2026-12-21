using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ExerciseShortcuts(string owner,string talk)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  string[] Listed()=>Descendants<TextBlock>(page).Select(AutomationProperties.GetName).Where(n=>n.Contains(": ")).ToArray();
  var saved=behavior;behavior=new();
  try{
   await OpenAppSettings("shortcuts");await Idle();await Screenshot("--shortcuts-screenshot");
   var listed=Listed();Check(listed.Length==ShortcutGroups().Sum(g=>g.Keys.Length),"A lista de atalhos ficou incompleta.");
   Check(listed.Any(n=>n.EndsWith(": Ctrl+Alt+O")),"Falta a tecla para falar.");
   Check(listed.Contains("Enviar a mensagem: Enter")&&listed.Contains("Quebrar a linha: Shift+Enter")&&listed.Contains("Parar o agente e enviar a mensagem agora: Ctrl+Shift+Enter"),"Os atalhos não seguiram a escolha padrão.");
   // The names shown on the buttons and the list come from different places.
   foreach(var (button,keys) in new[]{(barSidebar!,"Ctrl+B"),(barBack!,"Alt+←"),(barForward!,"Alt+→")})Check(AutomationProperties.GetName(button).Contains(keys)&&listed.Any(n=>n.EndsWith(": "+keys)),"Falta o atalho "+keys+".");
   behavior=new(){["sendWith"]="ctrl",["during"]="now"};await OpenAppSettings("shortcuts");await Idle();listed=Listed();
   Check(listed.Contains("Enviar a mensagem: Ctrl+Enter")&&listed.Contains("Quebrar a linha: Enter")&&listed.Contains("Pôr a mensagem na fila enquanto o agente trabalha: Ctrl+Shift+Enter"),"Os atalhos não seguiram as escolhas de Conversas.");
   await SettingsButtonNamed("Mudar a tecla de enviar");Check(settingsSection=="conversations","O botão não abriu Conversas.");
  }finally{behavior=saved;}
  await ShowConversation(owner,talk);await Idle();
  showPrevious=true;updateRoster?.Invoke();await Idle();
  void Press(Key key)=>selectedChatTab!.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(selectedChatTab)!,0,key){RoutedEvent=Keyboard.PreviewKeyDownEvent});
  string opened="";formOpened=window=>{opened=window.Title;window.Close();};
  try{Press(Key.F2);await Idle();}finally{formOpened=null;}Check(opened=="Renomear conversa","F2 não abriu a troca de nome.");
  Press(Key.Delete);await Idle();Check(undoBar.IsVisible&&!Rows(projectData,"chats").Any(c=>S(c,"id")==talk),"Delete não mandou a conversa para a Lixeira.");
  await InvokeNativeButton(undoButton!);await Idle();Check(Rows(projectData,"chats").Any(c=>S(c,"id")==talk),"Desfazer não devolveu a conversa.");
  showPrevious=false;await ShowConversation(owner,talk);await Idle();
 }
}
