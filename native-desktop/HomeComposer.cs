using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
// The request of the first page. Alvis speaks first, with what is going on, and plays on the edge of the field. An agent named in the request gets the task.
public partial class MainWindow
{
 // The effort is for the requests of this page. The model is the one of “Seu Alvis”.
 string homeEffort="",homeFresh="";readonly PetGame homeGame=new();PetPlay? homePlay;readonly List<string> homeFiles=[];Action? paintHomeFiles;Func<Task>? homeNews;
 static string Greeting(DateTime now,string call)=>(now.Hour is >=5 and <12?"Bom dia":now.Hour is >=12 and <18?"Boa tarde":"Boa noite")+(call==""?".":", "+call+".");

 // What Alvis says under the greeting. A question of an agent opens its conversation.
 void PaintHomeNews(List<JsonNode> waiting,List<JsonNode> running)
 {
  if(homeState is null)return;
  static string[] Who(List<JsonNode> rows)=>[..rows.Select(r=>S(r,"name")).Distinct()];var asking=Who(waiting);var busy=Who(running);homeNews=null;
  if(asking.Length>0){
   homeState.Text=asking.Length==1?asking[0]+" tem uma pergunta para você":$"{asking.Length} agentes têm perguntas para você";var first=waiting[0];
   homeNews=()=>OpenFoundChat(new JsonObject{["workspace"]=S(first,"workspace"),["project"]=S(first,"project"),["agent"]=S(first,"agent"),["id"]=S(first,"chat")});
  }else homeState.Text=busy.Length switch{0=>VoiceModel.Ready||Smoke?"Escreva aqui ou clique em mim para falar.":"Escreva aqui o que você precisa.",1=>busy[0]+" está trabalhando agora.",2=>$"{busy[0]} e {busy[1]} estão trabalhando agora.",_=>busy.Length+" agentes estão trabalhando agora."};
  homeState.Foreground=Tone(homeNews is null?"Muted":"Warn");
  if(homeState.Parent is DockPanel{Parent:Button news} line){line.Children[0].Visibility=homeNews is null?Visibility.Collapsed:Visibility.Visible;news.IsHitTestVisible=news.Focusable=homeNews is not null;AutomationProperties.SetName(news,homeState.Text);}
 }
 StackPanel HomeRequest(JsonNode me)
 {
  string name=S(me,"name");
  var title=OneLine(Label(Greeting(DateTime.Now,S(me,"call")),28,true));title.HorizontalAlignment=HorizontalAlignment.Center;AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);
  homeState=OneLine(Muted("",14.5));var arrow=Symbol("chevron",13,Tone("Warn"));arrow.Margin=new Thickness(6,1,0,0);arrow.Visibility=Visibility.Collapsed;var said=new DockPanel();DockPanel.SetDock(arrow,Dock.Right);said.Children.Add(arrow);said.Children.Add(homeState);
  var news=Plain(said,"Novidades",()=>homeNews?.Invoke()??Task.CompletedTask);news.HorizontalAlignment=HorizontalAlignment.Center;news.Padding=new Thickness(10,4,10,4);news.Margin=new Thickness(0,3,0,0);Corner.SetRadius(news,new CornerRadius(8));PaintHomeNews([],[]);
  var head=Stack(title,news);head.Margin=new Thickness(0,4,0,20);

  var input=new TextBox{Text=opusDraft,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=58,MaxHeight=220,FontSize=15,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};AutomationProperties.SetName(input,"Pedido para "+name);
  var field=PromptField(input,"Peça algo, pergunte ou passe uma tarefa",15);((TextBlock)field.Children[1]).Margin=new Thickness(9,5,0,0);
  Task Ask()=>AskOpus(me);
  var play=homePlay=new PetPlay(NewPet(AssistantLook,()=>PetMood.Idle),homeGame,stage){Margin=new Thickness(8,0,8,0)};
  var attach=IconButton("plus","Anexar arquivos",()=>{AddHomeFiles(PickFiles());return Task.CompletedTask;},32);attach.Content=Symbol("plus",18);attach.ToolTip="Até 5 arquivos de 8 MB. Também dá para colar ou arrastar.";
  var (dictate,bars)=DictateButton(input,"Ditar o pedido");var go=SendButton("Enviar para "+name,Ask);go.Margin=new Thickness(4,2,2,2);go.ToolTip=$"Enviar para {name} · {SendKey}";PaintSend(go,"");
  var files=new WrapPanel{Margin=new Thickness(6,0,0,0)};
  void Ready()=>go.IsEnabled=opusDraft.Trim()!="";
  paintHomeFiles=()=>{files.Children.Clear();foreach(var path in homeFiles)files.Children.Add(FileLine(path,()=>{homeFiles.Remove(path);DropPasted([path]);paintHomeFiles?.Invoke();}));Ready();};
  input.TextChanged+=(_,_)=>{opusDraft=input.Text;Ready();var at=input.GetRectFromCharacterIndex(input.CaretIndex);play.Watch(at.IsEmpty?0:at.X);};
  input.PreviewKeyDown+=async(_,e)=>{if(!SendsMessage(e))return;e.Handled=true;if(!e.IsRepeat&&opusDraft.Trim()!="")await Run(Ask);};
  AcceptPaste(input,AttachToHome);

  var tools=new DockPanel{LastChildFill=false};var side=Across(bars,dictate,go);DockPanel.SetDock(side,Dock.Right);DockPanel.SetDock(attach,Dock.Left);tools.Children.Add(side);tools.Children.Add(attach);
  var card=ComposerCard(Stack(files,field,tools));card.CornerRadius=new CornerRadius(16);card.Padding=new Thickness(9,11,9,8);
  var place=new Grid{Background=Brushes.Transparent};place.Children.Add(card);place.Children.Add(AcceptDrop(place,AttachToHome));

  var line=new DockPanel{LastChildFill=false,Margin=new Thickness(4,8,4,0),MinHeight=32};
  void Put(FrameworkElement part,Dock dock){DockPanel.SetDock(part,dock);line.Children.Add(part);}
  Put(HomeModel(me),Dock.Right);FrameworkElement? shownLast=null;var hint=(TextBlock)field.Children[1];
  void PaintLast(){if(shownLast is not null)line.Children.Remove(shownLast);shownLast=HomeLast(me,()=>{PaintLast();input.Focus();});if(shownLast is not null)Put(shownLast,Dock.Left);hint.Text=homeFresh!=""&&homeFresh==S(me,"continues")?"Comece uma nova conversa":"Peça algo, pergunte ou passe uma tarefa";}PaintLast();
  paintHomeFiles();var all=Stack(head,play,place,line);all.MaxWidth=720;return all;
 }
 // A request goes on in the last conversation while it is recent, until the person asks for a new one.
 string Continues(JsonNode me)=>S(me,"continues") is var talk&&talk!=homeFresh?talk:"";
 // The last conversation with Alvis is one click away, and the others are beside it.
 FrameworkElement? HomeLast(JsonNode me,Action repaint)
 {
  var talks=Rows(me,"talks").ToList();if(talks.Count==0)return null;
  bool goes=Continues(me)!="";var text=OneLine(Label((goes?"Continuando “":"Continuar “")+S(talks[0],"title")+"”",13.5));text.MaxWidth=goes?230:300;text.Margin=new Thickness(8,0,0,0);var last=Plain(Across(Symbol("chat",15),text),"Continuar a última conversa",()=>OpenOpus(me,S(talks[0],"id")));
  last.Padding=new Thickness(8,6,8,6);last.ToolTip=DateLabel(S(talks[0],"updated"));Corner.SetRadius(last,new CornerRadius(8));
  var row=new List<FrameworkElement>{last};
  if(talks.Count>1){Button more=null!;more=IconButton("chevron-down","Outras conversas",()=>{DropMenu(HomeTalks(me),more);return Task.CompletedTask;},28);more.Content=Symbol("chevron-down",12,Tone("Muted"));row.Add(more);}
  if(goes){
   var label=Muted("Nova conversa",13.5);label.Margin=new Thickness(6,0,0,0);var begin=Plain(Across(Symbol("plus",14,Tone("Muted")),label),"Nova conversa",()=>{homeFresh=S(me,"continues");repaint();return Task.CompletedTask;});
   begin.Padding=new Thickness(8,6,8,6);begin.ToolTip="O próximo pedido começa do zero";Corner.SetRadius(begin,new CornerRadius(8));row.Add(begin);
  }
  return Across([..row]);
 }
 ContextMenu HomeTalks(JsonNode me)
 {
  var menu=new ContextMenu{MinWidth=240};
  foreach(var talk in Rows(me,"talks").Skip(1)){
   string title=S(talk,"title");var item=AddItem(menu,title,"chat",()=>OpenOpus(me,S(talk,"id")));
   var words=(TextBlock)((Panel)item.Header).Children[1];words.MaxWidth=300;words.TextTrimming=TextTrimming.CharacterEllipsis;item.ToolTip=DateLabel(S(talk,"updated"));
  }
  return menu;
 }
 FrameworkElement HomeModel(JsonNode me)
 {
  AiView view=null!;
  void Paint(){view.Paint();var row=(Panel)((Button)view.View).Content;foreach(var text in row.Children.OfType<TextBlock>())text.FontSize=13.5;var mark=Symbol(ProviderIcon(S(me,"provider")),15);mark.Margin=new Thickness(0,0,7,0);row.Children.Insert(0,mark);}
  async Task Keep(){await Workspace("voice",new{fields=new{provider=S(me,"provider"),model=S(me,"model")}});if(voiceDraft is {Dirty:false})voiceDraft=null;}
  view=AiPicker(new AiPick("de quem responde",false,()=>new(){["provider"]=S(me,"provider"),["model"]=S(me,"model"),["effort"]=homeEffort},
   provider=>{if(S(me,"provider")!=provider){me["provider"]=provider;me["model"]="";}Paint();},model=>{me["model"]=model.Trim();Paint();_=Run(Keep);},effort=>{homeEffort=effort;Paint();},Types:true));Paint();
  if(!Rows(Ais,"ais").Any())_=Names();async Task Names(){await LoadSpaces();if(route=="Início")Paint();}
  return view.View;
 }
 void AddHomeFiles(IReadOnlyList<string> paths)
 {
  var added=paths.Where(p=>!homeFiles.Contains(p)).ToList();if(added.Count==0)return;CheckFiles(added,homeFiles.Count);homeFiles.AddRange(added);paintHomeFiles?.Invoke();
 }
 Task AttachToHome(IDataObject data){KeepOffered(data,AddHomeFiles);return Task.CompletedTask;}

 async Task AskOpus(JsonNode me)
 {
  var text=opusDraft.Trim();if(text=="")return;
  void Sent(){opusDraft="";DropPasted(homeFiles);homeFiles.Clear();}
  if(await FileRequest(text,[..homeFiles.Select(p=>(JsonNode)new JsonObject{["localSource"]=p})]))return;
  string talk=Continues(me) is {Length:>0} last?last:Guid.NewGuid().ToString(),request=Guid.NewGuid().ToString();
  if(homeFiles.Count==0&&(VoiceWords.Searches(text) is {} search&&await OpenResults(search)||VoiceWords.Opens(text) is string wanted&&await OpenNamed(wanted))){opusDraft="";if(route=="Início")await Navigate("Início");return;}
  await Workspace("voice-send",new{chat=talk,request,prompt=text,files=homeFiles,effort=homeEffort});askedOpus.Add(request);Sent();await OpenOpus(me,talk);
 }
}
