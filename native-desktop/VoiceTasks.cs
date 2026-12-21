using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Alvis.Native;
// Work asked by voice: the assistant only talks, so the person says which agent does it and the island tells how it ended.
public partial class MainWindow
{
 TaskCompletionSource<(float[] Audio,bool Spoke)>? voiceReply; // the island asked something and the next speech is the answer
 readonly Queue<string> voiceScript=new(); // in the window tests there is no microphone: what the person would say
 // Null when nobody can be heard, "" when nobody spoke.
 async Task<string?> HearReply(int step,string names="")
 {
  if(Smoke){while(step==voiceStep){if(voiceScript.TryDequeue(out var line))return line;await Task.Delay(40);}return null;}
  while(readingNow>0){await Task.Delay(100);if(step!=voiceStep)return null;}
  await Task.Delay(250);if(step!=voiceStep||ears is not VoiceEars open)return null; // the echo of the readingNow fades first
  var mine=voiceReply=new(TaskCreationOptions.RunContinuationsAsynchronously);open.Begin();
  while(!mine.Task.IsCompleted){await Task.Delay(60);if(step==voiceStep&&ears==open)continue;if(voiceReply==mine){voiceReply=null;open.Cancel();}return null;}
  var (audio,spoke)=await mine.Task;if(!spoke)return "";
  try{return VoiceWords.Request(await transcriber!.Write(audio,names),false)??"";}
  catch(Exception e)when(e is IOException or InvalidOperationException or Whisper.net.WhisperModelLoadException or DllNotFoundException){return null;}
 }
 // After a question of the assistant, the answer does not need a new call.
 async Task KeepTalking(int step,Panel row)
 {
  var bars=voiceBars=new(IslandAccent,false){Margin=new Thickness(6,0,0,0)};row.Children.Add(bars);
  var heard=await HearReply(step);if(step!=voiceStep)return;if(heard is {Length:>0})await VoiceHeard(heard,false);else row.Children.Remove(bars);
 }

 static string TeamNames(IReadOnlyList<JsonNode> team)=>team.Count==1?S(team[0],"name"):string.Join(", ",team.SkipLast(1).Select(a=>TeamName(a,team)))+" ou "+TeamName(team[^1],team);
 async Task AskWho(string place,JsonNode from,IEnumerable<JsonNode> agents,string said,string task,string turn)
 {
  int step=++voiceStep;voiceBars=null;
  // The one used last comes first, where the hand and the ear look first.
  var team=agents.OrderByDescending(a=>Moment(S(a,"latest_updated"))??DateTimeOffset.MinValue).ToList();
  if(team.Count==0){ShowVoiceAnswer(from,S(from,"name"),"Para fazer tarefas, crie primeiro um agente.",0,("Criar agente",async()=>{voiceStep++;Island().Leave();Reveal();await Run(async()=>{await Navigate("Agentes");await CreateAgent();});}));return;}
  var question=team.Count==1?$"Posso passar para {S(team[0],"name")}?":"Qual agente deve fazer?";
  var hint=IslandText(ears is null&&!Smoke?"Toque no agente":team.Count==1?"Diga sim ou não":"Diga o nome ou toque",12.5,IslandWindow.Soft);
  Task Leave(){voiceStep++;Hush();Island().Leave();return Task.CompletedTask;}
  async Task Choose(JsonNode to,bool wait){if(step!=voiceStep)return;int mine=++voiceStep;Hush();await PassTask(place,to,task,turn,mine,wait);}

  var close=IslandButton("Agora não",Leave,"close");var head=new DockPanel();DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);head.Children.Add(Who(from,S(from,"name")));
  var order=Label(task,13);order.Foreground=IslandWindow.Ink;order.LineHeight=19;
  var paper=new Border{Background=IslandWindow.Raised,CornerRadius=new CornerRadius(12),Padding=new Thickness(13,10,13,11),Margin=new Thickness(0,12,0,0),Child=new ScrollViewer{Content=order,MaxHeight=78,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false}};
  var ask=IslandText(question,14.5,IslandWindow.Ink,true);ask.Margin=new Thickness(0,16,0,0);
  var names=new WrapPanel{Margin=new Thickness(0,10,0,0)};
  foreach(var agent in team){
   var face=Across(Avatar(agent,22),IslandText(TeamName(agent,team),13,IslandWindow.Ink,true));((TextBlock)face.Children[1]).Margin=new Thickness(8,0,0,0);((TextBlock)face.Children[1]).MaxWidth=170;
   bool edits=S(agent,"mode")=="write";if(edits){var mark=Symbol("pencil",12,IslandWindow.Soft);mark.Margin=new Thickness(7,0,0,0);face.Children.Add(mark);}
   var button=IslandButton(TeamName(agent,team),()=>Choose(agent,false));button.Content=face;button.Height=36;button.Padding=new Thickness(8,0,13,0);button.Margin=new Thickness(0,0,8,8);button.ToolTip=S(agent,"profile")+" · "+(edits?"Pode alterar arquivos":"Somente leitura");names.Children.Add(button);
  }
  var foot=new DockPanel{Margin=new Thickness(0,8,0,0)};if(ears is not null||Smoke){voiceBars=new(IslandAccent,false);DockPanel.SetDock(voiceBars,Dock.Right);foot.Children.Add(voiceBars);}foot.Children.Add(hint);
  var parts=new List<UIElement>();if(said!="")parts.Add(Words(said,14.5,90));parts.AddRange([paper,ask,new ScrollViewer{Content=names,MaxHeight=134,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false},foot]);
  Island().Present(CardFor(from,S(from,"name"),false,head,[..parts]),IslandWindow.CardWidth,null,$"{said} {question} {TeamNames(team)}");
  // What the assistant said was already read while it was written.
  if(True(voice,"speak"))Speak((turn==""&&said!=""?said+" ":"")+(team.Count is > 1 and < 5?$"Quem deve fazer: {TeamNames(team)}?":question),turn!="");
  _=LeaveLater(step,TimeSpan.FromSeconds(30));

  bool hearing=false;
  // The key answers the question, even after the island gave up listening.
  voiceAgain=(step,()=>{
   if(voiceReply is not null){ears?.Begin();return;}if(hearing)return;
   if(ears is null)StartListening(VoiceOn&&WakeWord.Available);
   hint.Text="Diga o nome ou toque";if(voiceBars is not null)voiceBars.Visibility=Visibility.Visible;_=Hear();
  });
  await Hear();
  async Task Hear(){
  hearing=true;
  for(int round=0;round<4;round++){
   var heard=await HearReply(step,TeamNames(team));if(step!=voiceStep)return;if(heard is null)break;if(heard=="")continue;
   var pick=VoiceWords.Pick(heard,team.Select(a=>(S(a,"id"),S(a,"name"),S(a,"provider"))).ToList());
   if(pick==""){await VoiceSay("Certo, não enviei para ninguém.");return;}
   // Heard, not clicked: there is still time to stop a name that was misheard.
   if(pick is not null){await Choose(team.First(a=>S(a,"id")==pick),true);return;}
   // The name of a profile, or a name that two profiles have, leaves fewer to choose from.
   var fewer=VoiceWords.Narrow(heard,team.Select(a=>(S(a,"id"),S(a,"name"),S(a,"profile"))).ToList());
   if(fewer.Count==1){await Choose(team.First(a=>S(a,"id")==fewer[0]),true);return;}
   if(fewer.Count>1&&fewer.Count<team.Count){await AskWho(place,from,team.Where(a=>fewer.Contains(S(a,"id"))).ToList(),"",task,turn);return;}
   hint.Text="Não entendi. Diga o nome ou toque.";Island().Announce(hint.Text);
  }
  hearing=false;if(step==voiceStep){hint.Text="Toque no agente";if(voiceBars is not null)voiceBars.Visibility=Visibility.Collapsed;}
  }
 }
 async Task PassTask(string place,JsonNode to,string task,string turn,int step,bool wait)
 {
  var name=S(to,"name");
  if(wait){
   // Two seconds to stop a request that was misheard.
   var line=new Border{Height=2,Background=IslandAccent,CornerRadius=new CornerRadius(1),Margin=new Thickness(0,14,0,0),RenderTransform=new ScaleTransform(1,1)};
   var cancel=IslandButton("Cancelar",()=>{voiceStep++;Island().Leave();return Task.CompletedTask;});cancel.Margin=new Thickness(14,0,0,0);
   var head=new DockPanel();DockPanel.SetDock(cancel,Dock.Right);head.Children.Add(cancel);head.Children.Add(Who(to,"Enviando para "+name));voiceBars=null;
   Island().Present(CardFor(to,"Enviando para "+name,false,head,Words(task,14.5,112),line),IslandWindow.CardWidth,null,$"Enviando para {name}: {task}");
   ((ScaleTransform)line.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(1,0,TimeSpan.FromSeconds(2)));
   await Task.Delay(2000);if(step!=voiceStep)return;
  }
  string request=Guid.NewGuid().ToString(),talk=Guid.NewGuid().ToString(),home;voiceTurns.Add(request);
  try{home=S(await Workspace("delegate",new{workspace=place,agent=S(to,"id"),prompt=task,turn,chat=talk,request}),"project");}
  catch(Exception e)when(e is IOException or HttpRequestException){voiceTurns.Remove(request);if(step==voiceStep)await VoiceSay(Reason(e));return;}
  var open=OpenTalk(S(to,"workspace"),home,S(to,"id"),talk);_=RefreshRoster();_=FollowTask(home,to,talk,request,open);if(step!=voiceStep)return;
  ShowVoiceAnswer(to,"Enviado para "+name,S(to,"mode")=="write"?"Ele pode alterar arquivos. Aviso quando terminar.":"Aviso quando terminar.",5,("Abrir conversa",open));
  if(True(voice,"speak"))Speak($"Enviado para {name}.");
 }
 Func<Task> OpenTalk(string place,string home,string who,string talk)=>()=>{voiceStep++;Island().Leave();Hush();Reveal();return Run(()=>OpenFoundChat(new JsonObject{["workspace"]=place,["project"]=home,["agent"]=who,["id"]=talk}));};
 static bool Underway(string state)=>state is "" or "pending" or "queued" or "starting" or "running" or "stopping";
 async Task FollowTask(string home,JsonNode to,string talk,string request,Func<Task> open)
 {
  JsonNode? turn;int lost=0;
  for(var started=DateTime.UtcNow;;){
   await Task.Delay(Smoke?300:DateTime.UtcNow-started<TimeSpan.FromMinutes(1)?1500:6000);
   try{turn=Rows(await Workspace("chat",new{workspace=S(to,"workspace"),project=home,chat=talk}),"turns").FirstOrDefault(t=>S(t,"id")==request);lost=0;}
   catch(Exception e)when(e is IOException or HttpRequestException){if(++lost<20)continue;voiceTurns.Remove(request);return;} // deleted, or the service is gone
   if(turn is not null&&!Underway(S(turn,"state")))break;
  }
  string name=S(to,"name"),state=S(turn,"state"),answer=PlainWords(S(turn,"result"));bool asks=state=="needs_input",limited=turn["limit"] is not null;
  var question=PendingQuestion(turn);
  var (title,text)=limited?("Cota acabou","O limite do provedor acabou. Abra a conversa para continuar com outro."):asks?(name+" tem uma pergunta",question??"O agente precisa da sua resposta."):
   answer==""?(name+" não concluiu",S(turn,"error") is {Length:>0} error?error:"A tarefa terminou sem resposta."):(name+" terminou",answer);
  void Keep()=>Tell([new(request+":"+state,asks?"questions":state=="succeeded"?"finished":"failures",title,text,state=="failed","",new(){["type"]="chat",["workspace"]=S(to,"workspace"),["project"]=home,["agent"]=S(to,"id"),["id"]=talk})]);
  // Another request may be on the screen: it goes first, and after a while the usual notice tells.
  for(var since=DateTime.UtcNow;VoiceOpen||readingNow>0;){await Task.Delay(400);if(DateTime.UtcNow-since<TimeSpan.FromMinutes(2))continue;Keep();Later();return;}
  Later();if(Silent(asks?"questions":"finished")||VoiceAtHome&&opusDraft.Trim()!=""){Keep();return;} // a request being written is not taken away
  int step=++voiceStep;var view=Island();
  view.Fall(()=>{if(step!=voiceStep)return;ShowVoiceAnswer(to,title,text,0,(asks?"Responder":"Abrir conversa",open));if(True(voice,"speak"))Speak(title+". "+(text.Length>400?text[..400]+"… O resto está na conversa.":text));});
  // What comes after the answer to a question is told by the usual notices.
  async void Later(){if(!asks)return;await Task.Delay(TimeSpan.FromSeconds(20));voiceTurns.Remove(request);}
 }

 bool VoiceChat=>route=="Agentes"&&True(Rows(projectData,"profiles").FirstOrDefault(p=>S(p,"id")==agent),"voice");
 // In the conversation of the assistant: the same choice, for whoever did not answer on the island.
 UIElement TaskCard(JsonNode turn)
 {
  var handed=turn["handed"];var task=ReadableText(S(turn,"task"));task.FontSize=14;task.Margin=new Thickness(-2,8,0,14);
  if(handed is not null)return Card(Stack(Label("Tarefa enviada para "+S(handed,"name"),13.5,true),task,ActionButton("Abrir conversa","chat",()=>OpenFoundChat(new JsonObject{["workspace"]=S(handed,"workspace"),["project"]=S(handed,"project"),["agent"]=S(handed,"agent"),["id"]=S(handed,"chat")}))),"Pane",14,12);
  var team=new WrapPanel();string talk=Guid.NewGuid().ToString(),request=Guid.NewGuid().ToString();
  var named=crew.Where(a=>Named(turn).Contains(S(a,"id"))).ToList();
  void Offer(List<JsonNode> bots)
  {
   team.Children.Clear();foreach(var bot in bots){
   var line=Across(Avatar(bot,22),Label(TeamName(bot,crew),13,true));((TextBlock)line.Children[1]).Margin=new Thickness(8,0,0,0);
   var choose=Button("Passar para "+S(bot,"name"),()=>PassWritten(turn,bot,talk,request));choose.ToolTip=S(bot,"profile")+" · "+(S(bot,"mode")=="write"?"Pode alterar arquivos":"Somente leitura");
   choose.Content=line;choose.Margin=new Thickness(0,0,8,8);AutomationProperties.SetName(choose,"Passar para "+S(bot,"name"));team.Children.Add(choose);
   }
   if(bots.Count<crew.Count){var all=Button("Escolher outro",()=>{Offer(crew);return Task.CompletedTask;});all.Margin=new Thickness(0,0,8,8);team.Children.Add(all);}
  }
  Offer(named.Count>0?named:crew);
  if(team.Children.Count==0)team.Children.Add(Muted("Crie um agente para passar a tarefa.",13));
  return Card(Stack(Label(named is [var sure]?$"Posso passar para {S(sure,"name")}?":"Qual agente deve fazer?",13.5,true),task,team),"Pane",14,12);
 }
}
