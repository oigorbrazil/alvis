using System.Windows;
using System.Windows.Input;

namespace Alvis.Native;
// Configurações → Conversas: the key that sends, what a message does while the agent works, and the steps of an answer.
public partial class MainWindow
{
 bool SendsWithCtrl=>S(behavior,"sendWith")=="ctrl";
 string SendKey=>SendsWithCtrl?"Ctrl+Enter":"Enter";
 bool Interrupts=>activeRequest!=""&&S(behavior,"during")=="now";
 // The message joins the request that is running. What cannot go along, such as a file or another model, waits in the queue.
 bool takesMessages;
 bool Guides=>takesMessages&&activeRequest!=""&&S(behavior,"during")==""&&selectedAttachments.Count==0;
 // Ctrl+Enter sends either way, so changing the choice never breaks the habit.
 bool SendsMessage(KeyEventArgs e)=>e.Key==Key.Enter&&(Keyboard.Modifiers==ModifierKeys.Control||Keyboard.Modifiers==ModifierKeys.None&&!SendsWithCtrl);
 // Ctrl+Shift+Enter always does the opposite of the usual way to send while the agent works.
 Task Deliver(bool other=false)=>Interrupts!=other?SendWithoutWaiting():Send(!other&&Guides);
 UIElement ConversationOptions()
 {
  Func<string,Task> Keep(string key)=>value=>{SaveBehavior(key,value);return Task.CompletedTask;};
  return Stack(
   SettingLine("Tecla para enviar","Vale para a conversa e a tela inicial.",
    SavedChoice("Tecla para enviar",[("","Enviar com Enter"),("ctrl","Enviar com Ctrl+Enter")],S(behavior,"sendWith"),Keep("sendWith")),
    "Com Enter, use Shift+Enter para quebrar a linha. Com Ctrl+Enter, o Enter sozinho quebra a linha."),
   SettingLine("Mensagem enviada durante o trabalho","",
    SavedChoice("Mensagem enviada durante o trabalho",[("","Orientar o agente"),("queue","Esperar na fila"),("now","Parar e enviar agora")],S(behavior,"during"),Keep("during")),
    "Ao orientar, a mensagem entra no trabalho em andamento, sem parar o agente. Com anexo, outro modelo ou outra permissão, ela espera na fila. "+(S(behavior,"during")=="now"?"Ctrl+Shift+Enter põe na fila.":"Ctrl+Shift+Enter para o agente e envia na hora.")),
   Option("Mostrar os passos abertos","Deixa à vista o que o agente leu, alterou e executou em cada resposta. Durante o trabalho, os passos recentes sempre aparecem.",Prefers("openSteps"),on=>{SaveBehavior("openSteps",on);toggledChatActivities.Clear();return Task.CompletedTask;}));
 }
}
