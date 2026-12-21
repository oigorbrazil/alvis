using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// What can be done with one message. It shows up under the pointer or with the keyboard, in a room that is always there, so nothing moves.
public partial class MainWindow
{
 static string TimeAgo(DateTimeOffset when,DateTimeOffset now)
 {
  var gone=now-when;static string Many(double many,string one,string more)=>$"Há {(int)many} {((int)many==1?one:more)}";
  return gone.TotalMinutes<1?"Agora":gone.TotalHours<1?Many(gone.TotalMinutes,"minuto","minutos"):gone.TotalDays<1?Many(gone.TotalHours,"hora","horas"):gone.TotalDays<7?Many(gone.TotalDays,"dia","dias"):when.ToLocalTime().ToString(when.ToLocalTime().Year==now.ToLocalTime().Year?"d 'de' MMM":"d 'de' MMM 'de' yyyy",CultureInfo.GetCultureInfo("pt-BR"));
 }
 Button MessageTool(string icon,string name,Func<Task> action)
 {
  var button=IconButton(icon,name,action,26);button.Content=Symbol(icon,15,Tone("Muted"));button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);button.Margin=new Thickness(0,0,2,0);return button;
 }
 // The tools stay out of sight until the pointer is on the message. One that is on, like a pin, is always seen.
 StackPanel ToolRow(JsonNode turn,FrameworkElement area,bool mine,string detail,params Button[] tools)
 {
  var time=Muted("",12);time.VerticalAlignment=VerticalAlignment.Center;time.Margin=new Thickness(mine?0:6,0,mine?6:0,0);time.ToolTip=detail;bool dated=DateTimeOffset.TryParse(S(turn,"created"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var when);
  var row=new StackPanel{Orientation=Orientation.Horizontal,Height=26,HorizontalAlignment=mine?HorizontalAlignment.Right:HorizontalAlignment.Left,Margin=mine?new Thickness(0,4,-5,0):new Thickness(-5,0,0,0)};
  if(mine)row.Children.Add(time);foreach(var tool in tools)row.Children.Add(tool);if(!mine)row.Children.Add(time);
  void Reveal()
  {
   bool shown=area.IsMouseOver||row.IsKeyboardFocusWithin;if(shown&&dated)time.Text=TimeAgo(when,DateTimeOffset.Now);
   time.Opacity=shown?1:0;foreach(var tool in tools)tool.Opacity=shown||tool.Tag is "on"?1:0;
  }
  area.MouseEnter+=(_,_)=>Reveal();area.MouseLeave+=(_,_)=>Reveal();row.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();row.Tag="message-tools";return row;
 }
 UIElement AnswerTools(JsonNode turn,FrameworkElement area)
 {
  string id=S(turn,"id"),text=SaidIn(turn);bool pinned=True(turn,"pinned");
  var detail=string.Join(" · ",new[]{S(turn,"profile")==""?ProviderName(S(turn,"provider")):S(turn,"profile"),S(turn,"model")==""?"":ModelName(S(turn,"provider"),S(turn,"model")),DateLabel(S(turn,"created"),true)}.Where(w=>w!=""));
  var tools=new List<Button>();
  if(text!="")tools.Add(MessageTool("copy","Copiar resposta",()=>{Clipboard.SetText(text);status.Text="Resposta copiada.";return Task.CompletedTask;}));
  tools.Add(MessageTool("fork","Continuar daqui em outra conversa",()=>ForkChat(id,false)));
  if(text!=""){
   var pin=MessageTool("pin",pinned?"Desafixar resposta":"Fixar resposta",async()=>{await Workspace("pin-message",new{chat,turn=id,pinned=!pinned});await RefreshChat();status.Text=pinned?"Resposta desafixada.":"Resposta fixada no topo da conversa.";});
   if(pinned){pin.Tag="on";pin.Content=Symbol("pin",15,AgentMark(agent));}tools.Add(pin);
   Button read=null!;read=MessageTool("speaker","Ler em voz alta",()=>ReadMessage(id,text,read));if(readingTurn==id)PaintReading(read,true);tools.Add(read);
   tools.Add(MessageTool("ask","Perguntar sobre esta resposta",()=>{AskAbout(area,text);return Task.CompletedTask;}));
  }
  return ToolRow(turn,area,false,detail,[..tools]);
 }
 UIElement RequestTools(JsonNode turn,FrameworkElement area)
 {
  string id=S(turn,"id"),text=S(turn,"prompt");
  return ToolRow(turn,area,true,DateLabel(S(turn,"created"),true),
   MessageTool("fork","Reescrever em outra conversa",()=>ForkChat(id,true)),
   MessageTool("undo","Voltar a conversa até aqui",()=>RewindChat(id)),
   MessageTool("copy","Copiar mensagem",()=>{Clipboard.SetText(text);status.Text="Mensagem copiada.";return Task.CompletedTask;}));
 }
 // The original stays as it is. Before one of the person's messages, the message itself comes to the field to be written again.
 async Task ForkChat(string turn,bool before)
 {
  if(!LeaveAgentSettings())return;
  RememberComposer();var settings=composerSettings.TryGetValue(DraftKey,out var kept);bool direct=directComposer;
  var made=await Workspace("fork-chat",new{chat,turn,before});projectData=await Workspace("project");catalog=await Workspace("projects");chat=S(made,"id");
  if(settings)composerSettings[DraftKey]=kept;drafts[DraftKey]=S(made,"draft");attachmentDrafts[DraftKey]=Rows(made,"attachments").ToList();
  await ChatScreen();directComposer=direct;prompt?.Focus();if(prompt is not null)prompt.CaretIndex=prompt.Text.Length;status.Text="Conversa nova. A anterior continua no histórico.";
 }
 async Task RewindChat(string turn)
 {
  string talk=chat,owner=agent,place=workspace,home=project;
  var back=await Workspace("rewind-chat",new{chat,turn});if(prompt is null||chat!=talk)return;
  var gone=Rows(back,"turns").Select(t=>t.ToString()).ToHashSet();string draft=S(back,"draft"),typed=prompt.Text;
  async Task Redraw(){earlierTurns.RemoveAll(t=>gone.Contains(S(t,"id")));lastTurns="";projectData=await Workspace("project");UpdateChatTabs();await RefreshChat();}
  prompt.Text=typed.Trim()==""?draft:draft+"\n\n"+typed;prompt.CaretIndex=prompt.Text.Length;selectedAttachments.AddRange(Rows(back,"attachments").Take(Math.Max(0,5-selectedAttachments.Count)));UpdateAttachmentChips();await Redraw();prompt?.Focus();
  OfferUndo("A conversa voltou. Os arquivos que o agente mudou continuam como estão.",async()=>{
   await Workspace("rejoin-chat",new{chat=talk,workspace=place,project=home,aside=S(back,"aside"),mark=(int)back["mark"]!});
   if(messages is null||agent!=owner||chat!=talk)return;
   if(prompt is not null&&prompt.Text.StartsWith(draft,StringComparison.Ordinal)){prompt.Text=typed;foreach(var file in Rows(back,"attachments"))selectedAttachments.RemoveAll(a=>S(a,"id")==S(file,"id"));UpdateAttachmentChips();}
   await Redraw();});
 }
 string readingTurn="";Button? readingButton;int readingSerial;
 static void PaintReading(Button button,bool on)
 {
  button.Tag=on?"on":null;button.Content=Symbol(on?"stop":"speaker",on?13:15,Tone(on?"Ink":"Muted"));var name=on?"Parar de ler":"Ler em voz alta";button.ToolTip=name;AutomationProperties.SetName(button,name);if(on)button.Opacity=1;
 }
 async Task ReadMessage(string turn,string text,Button button)
 {
  if(readingTurn==turn){readingSerial++;Hush();EndReading();return;}
  if(!CanRead&&!Smoke){voiceTab="audio";await Navigate("Voz");return;}
  EndReading();readingTurn=turn;readingButton=button;PaintReading(button,true);
  Hush();foreach(var part in ReadingParts(PlainWords(text)))Speak(part,true,agent);_=WatchReading(++readingSerial,readingPlay);
 }
 // The whole answer, since the person asked for it. Each reading takes up to 900 letters.
 static List<string> ReadingParts(string text)
 {
  var parts=new List<string>();var part="";
  foreach(var piece in System.Text.RegularExpressions.Regex.Split(text,@"(?<=[.!?…:;])\s+|\n+").Select(p=>p.Trim()).Where(p=>p!=""))
   for(var rest=piece;rest!="";){
    var take=rest.Length<=800?rest:rest[..(rest.LastIndexOf(' ',800) is >0 and var at?at:800)];rest=rest[take.Length..].Trim();
    if(part!=""&&part.Length+take.Length>800){parts.Add(part);part="";}part=part==""?take:part+" "+take;
   }
  if(part!="")parts.Add(part);return parts;
 }
 async Task WatchReading(int serial,Task playing)
 {
  var stop=readingStop;await playing;if(serial!=readingSerial)return;
  EndReading();if(readingProblem!=""&&stop is not null&&readingFailed==stop)Warn("Não deu para ler: "+readingProblem);
 }
 void EndReading()
 {
  var button=readingButton;readingButton=null;var turn=readingTurn;readingTurn="";if(button is null)return;
  // The conversation may have been drawn again meanwhile.
  var now=button.IsLoaded?button:turnCards.TryGetValue(turn,out var card)?Descendants<Button>(card).FirstOrDefault(b=>AutomationProperties.GetName(b)=="Parar de ler"):null;if(now is null)return;
  PaintReading(now,false);now.Opacity=now.IsMouseOver||now.Parent is StackPanel{Parent:FrameworkElement{IsMouseOver:true}}?1:0;
 }
 // What is selected in the answer, or its beginning, goes to the field as a quote.
 void AskAbout(FrameworkElement answer,string text)
 {
  if(prompt is null)return;
  var chosen=Descendants<TextBoxBase>(answer).Select(b=>b switch{TextBox t=>t.SelectedText,RichTextBox r=>r.Selection.Text,_=>""}).FirstOrDefault(t=>t.Trim()!="")??"";
  var quote=System.Text.RegularExpressions.Regex.Replace(chosen==""?PlainWords(text):chosen,@"\s+"," ").Trim();int limit=chosen==""?220:1200;if(quote.Length>limit)quote=quote[..(quote.LastIndexOf(' ',limit) is >0 and var at?at:limit)]+"…";
  prompt.Text="> "+quote+"\n\n"+prompt.Text.TrimStart();prompt.Focus();prompt.CaretIndex=prompt.Text.Length;
 }
 Border? pinLine;string pinsShown="";int pinAt;
 // The pinned answers stay within reach at the top. A click goes to one, and again to the next.
 void PaintPins(IEnumerable<JsonNode> found)
 {
  var pins=found.ToList();var key=string.Join("|",pins.Select(p=>S(p,"id")));if(pinLine is null||key==pinsShown)return;pinsShown=key;pinAt=0;
  pinLine.Visibility=pins.Count>0?Visibility.Visible:Visibility.Collapsed;pinLine.Child=null;if(pins.Count==0)return;
  var words=OneLine(Muted("",13));words.VerticalAlignment=VerticalAlignment.Center;var many=Muted("",12);many.VerticalAlignment=VerticalAlignment.Center;many.Margin=new Thickness(10,0,0,0);
  var mark=Symbol("pin",14,AgentMark(agent));mark.Margin=new Thickness(0,0,8,0);mark.VerticalAlignment=VerticalAlignment.Center;
  var line=new DockPanel();DockPanel.SetDock(mark,Dock.Left);DockPanel.SetDock(many,Dock.Right);line.Children.Add(mark);line.Children.Add(many);line.Children.Add(words);
  void Paint(){var text=System.Text.RegularExpressions.Regex.Replace(PlainWords(S(pins[pinAt],"text")),@"\s+"," ");words.Text=text==""?"Resposta fixada":text;many.Text=pins.Count>1?$"{pinAt+1} de {pins.Count}":"";}
  var open=Plain(line,"Ir para a resposta fixada",async()=>{var id=S(pins[pinAt],"id");pinAt=(pinAt+1)%pins.Count;Paint();await GoToTurn(id);});
  open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.Padding=new Thickness(12,7,12,7);open.ToolTip="Ir para a resposta fixada";
  pinLine.Child=new Border{Child=open,MaxWidth=732,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Margin=new Thickness(32,10,32,0)};Paint();
 }
 async Task GoToTurn(string id)
 {
  var talk=chat;for(int i=0;i<40&&chat==talk&&!turnCards.ContainsKey(id)&&earlierMessages;i++)await LoadEarlier();
  if(chat!=talk||historyScroll is null||messages is null||!turnCards.TryGetValue(id,out var card))return;
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Loaded);var answer=card is Panel{Children.Count:>1} both?both.Children[1]:card;
  historyScroll.ScrollToVerticalOffset(answer.TranslatePoint(new Point(0,0),messages).Y+messages.Margin.Top-16);
 }
}
