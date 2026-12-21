using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // The tools of each message, over a conversation of this test with the pretend provider.
 async Task ExerciseMessageTools()
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Ações da mensagem: "+message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  async Task Until(Func<bool> ready,string message){for(int i=0;i<200&&!ready();i++)await Task.Delay(50);await Idle();Check(ready(),message+" "+lastActionError);}
  List<Button> All(string name)=>Descendants<Button>(messages!).Where(b=>AutomationProperties.GetName(b)==name).ToList();
  async Task Press(Button button){await Idle();button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();}
  async Task Say(string text){prompt!.Text=text;int before=turnCards.Count;await Send();for(int i=0;i<200&&(turnCards.Count<=before||activeRequest!="");i++){await Task.Delay(50);await RefreshChat();}await Idle();Check(activeRequest==""&&turnCards.Count==before+1,"a resposta não chegou.");}
  bool Poll(Func<bool> ready){if(ready())return true;_=RefreshChat();return ready();}
  // The person's pointer can be resting over the test window.
  bool Out(Button b)=>b.Opacity==0||b.Parent is FrameworkElement{Parent:FrameworkElement{IsMouseOver:true}};

  var now=new DateTimeOffset(2026,12,20,12,0,0,TimeSpan.Zero);string Ago(double minutes)=>TimeAgo(now.AddMinutes(-minutes),now);
  Check(Ago(.5)=="Agora"&&Ago(1)=="Há 1 minuto"&&Ago(23)=="Há 23 minutos"&&Ago(61)=="Há 1 hora"&&Ago(60*30)=="Há 1 dia"&&Ago(60*24*3)=="Há 3 dias"&&Ago(60*24*10).StartsWith("10 de dez"),"o tempo saiu errado.");
  var parts=ReadingParts(string.Join(" ",Enumerable.Repeat("Uma frase de teste bem comum.",90)));Check(parts.Count>2&&parts.All(p=>p.Length<=800)&&string.Join(" ",parts).Length==90*30-1,"a leitura perdeu texto.");

  var made=await Workspace("add-agent",new{name="Ana",provider="codex",path="",request=Guid.NewGuid().ToString("N")});catalog=await Workspace("projects");
  await Navigate("Agentes");await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(made,"id")));await Idle();
  foreach(var text in new[]{"Qual é a primeira etapa?","E a segunda?","E a última?"})await Say(text);
  foreach(var name in new[]{"Copiar resposta","Continuar daqui em outra conversa","Fixar resposta","Ler em voz alta","Perguntar sobre esta resposta","Reescrever em outra conversa","Voltar a conversa até aqui","Copiar mensagem"})
   Check(All(name).Count==3&&All(name).All(Out),"falta ou já aparece sem o mouse: "+name+" "+All(name).Count);
  double tall=messages!.ActualHeight;var row=(StackPanel)All("Copiar resposta")[2].Parent;
  if(IsActive||Activate()){All("Copiar resposta")[2].Focus();await Idle();if(All("Copiar resposta")[2].IsKeyboardFocused){Check(row.Children.OfType<Button>().All(b=>b.Opacity==1)&&row.Children.OfType<TextBlock>().Single() is {Opacity:1,Text:"Agora"},"as ações não apareceram com o teclado.");Check(messages.ActualHeight==tall,"as ações moveram a conversa.");await Screenshot("--message-answer-screenshot");
   All("Copiar mensagem")[2].Focus();await Idle();Check(Out(All("Copiar resposta")[2]),"as ações da resposta não saíram.");await Screenshot("--message-request-screenshot");}}

  // Pin: stays on the answer and at the top, and the line goes to it.
  await Press(All("Fixar resposta")[0]);await Until(()=>pinLine is {IsVisible:true}&&All("Desafixar resposta").Count==1,"a resposta não foi fixada.");
  Check(All("Desafixar resposta")[0].Opacity>0,"o alfinete sumiu.");await Screenshot("--message-pin-screenshot");
  historyScroll!.ScrollToEnd();await Idle();await Press(Descendants<Button>(pinLine!).Single());Check(historyScroll.VerticalOffset<historyScroll.ScrollableHeight||historyScroll.ScrollableHeight==0,"a linha não levou à resposta.");

  // Reading: the same button stops it, and it comes back by itself at the end.
  var wait=new TaskCompletionSource();readingFetch=wait.Task;
  try{
   readAloud.Clear();await Press(All("Ler em voz alta")[1]);Check(All("Parar de ler").Count==1&&readingTurn!="","a leitura não começou.");await Press(All("Parar de ler")[0]);Check(All("Parar de ler").Count==0&&readingTurn==""&&readingNow==0,"a leitura não parou.");
   wait.SetResult();await Press(All("Ler em voz alta")[1]);await Until(()=>readAloud.Count>0&&readingTurn==""&&All("Parar de ler").Count==0,"o botão não voltou no fim da leitura.");
  }finally{wait.TrySetResult();Hush();readAloud.Clear();}

  await Press(All("Perguntar sobre esta resposta")[2]);Check(prompt!.Text.StartsWith("> ")&&prompt.Text.EndsWith("\n\n"),"a citação não foi para o campo.");prompt.Clear();

  // Going back keeps what was typed, and Undo puts everything in place again.
  prompt.Text="rascunho";await Press(All("Voltar a conversa até aqui")[1]);await Until(()=>turnCards.Count==1,"a conversa não voltou.");
  Check(prompt.Text=="E a segunda?\n\nrascunho"&&undoBar.IsVisible,"a mensagem não voltou ao campo ou faltou Desfazer.");await Screenshot("--message-back-screenshot");
  await InvokeNativeButton(undoButton!);await Until(()=>turnCards.Count==3,"Desfazer não devolveu as mensagens.");Check(prompt.Text=="rascunho","Desfazer não devolveu o rascunho.");prompt.Clear();

  // A message during the work joins it: it shows where the agent read it, and the same answer goes on.
  var usual=behavior;behavior=new();
  try{
   prompt.Text=":guided: ajuste o contexto";await Send();await Until(()=>Poll(()=>Guides),"o agente não passou a receber mensagens.");
   Check(AutomationProperties.GetName(send!)=="Orientar o agente","o botão não avisou que a mensagem vai junto: "+AutomationProperties.GetName(send!));string running=activeRequest;
   bool Heard()=>Descendants<Border>(messages!).Any(b=>AutomationProperties.GetName(b)=="Sua mensagem durante o trabalho");
   prompt.Text="Use também o prazo novo.";await Deliver();await Until(()=>Poll(Heard),"a mensagem não entrou na resposta.");
   Check(activeRequest==running&&turnCards.Count==4&&queuePanel!.Children.Count==0&&prompt.Text=="","a mensagem parou o agente ou ficou na fila.");await Screenshot("--message-steer-screenshot");
   behavior=new(){["during"]="queue"};prompt.Text="Depois, resuma.";await Deliver();await Until(()=>Poll(()=>queuePanel!.Children.Count==1),"a mensagem não ficou na fila.");await Screenshot("--message-queue-screenshot");
   await Press(Descendants<Button>(queuePanel!).Single(b=>AutomationProperties.GetName(b)=="Orientar"));await Until(()=>Poll(()=>Descendants<Border>(messages!).Count(b=>AutomationProperties.GetName(b)=="Sua mensagem durante o trabalho")==2&&queuePanel!.Children.Count==0),"a fila não entregou a mensagem.");
   await Press(stopButton!);await Until(()=>Poll(()=>activeRequest==""),"o agente não parou.");
  }finally{behavior=usual;}

  string first=chat;await Press(All("Continuar daqui em outra conversa")[1]);await Until(()=>chat!=first&&turnCards.Count==2,"a conversa nova não abriu com as duas primeiras respostas.");
  await Say("Outro caminho");Check(turnCards.Count==3,"a conversa nova não continuou.");
  string second=chat;await Press(All("Reescrever em outra conversa")[1]);await Until(()=>chat!=second&&turnCards.Count==1,"a mensagem não abriu em outra conversa.");Check(prompt!.Text=="E a segunda?","a mensagem não veio para o campo.");
  await SelectAgentChat(first);await Idle();Check(turnCards.Count==4&&pinLine is {IsVisible:true},"a conversa original mudou.");
 }
}
