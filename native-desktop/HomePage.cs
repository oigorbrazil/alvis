using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Alvis.Native;
// The first page: Alvis, the agent of every profile, and under it what the profiles, the agents and the quotas are doing.
public partial class MainWindow
{
 const double HomeWide=816;
 string opusDraft="",homeShown="";Grid? homePanels;TextBlock? homeState;DateTime nextHome=DateTime.MinValue;
 async Task HomePage()
 {
  if(!Rows(catalog,"workspaces").Any(w=>S(w,"id")==workspace)){
   catalog=await Workspace("projects");
   if(!Rows(catalog,"workspaces").Any(w=>S(w,"id")==workspace)){workspace=S(Rows(catalog,"workspaces").FirstOrDefault(),"id");catalog=await Workspace("projects");}
  }
  var data=await Workspace("dashboard");if(route!="Início")return;
  LearnTeam(data["assistant"]!,Rows(data,"profiles").SelectMany(p=>Rows(p,"agents")));homeShown="";homePanels=new Grid();
  homePanels.SizeChanged+=(_,e)=>{if(e.WidthChanged)ArrangeHome();};
  var view=new ScrollViewer();var opus=OpusPanel(data,view);PaintHome(data);
  view.Content=new Border{MaxWidth=1120,Padding=new Thickness(24,20,24,32),Child=Stack(opus,homePanels)};Show(new Border{Background=Tone("Surface"),Child=view});
  _=RefreshAgentQuota();
 }
 // Only what is under the request is drawn again, so whatever is being written stays.
 async Task RefreshHome()
 {
  if(DateTime.UtcNow<nextHome)return;nextHome=DateTime.UtcNow.AddSeconds(Smoke?0:5);
  var data=await Workspace("dashboard");if(route!="Início"||homePanels is null)return;PaintHome(data);_=RefreshAgentQuota();
 }
 void PaintHome(JsonNode data)
 {
  var shown=data.ToJsonString()+agentQuota?.ToJsonString()+quotaBusy;if(shown==homeShown||homePanels is null)return;homeShown=shown;
  List<JsonNode> waiting=[..Rows(data,"waiting")],running=[..Rows(data,"running")],recent=[..Rows(data,"recent")];
  opusBusy=running.Any(r=>S(r,"agent")==mainAgent);
  PaintHomeNews(waiting,running);
  var left=new StackPanel();var right=new StackPanel();
  if(waiting.Count>0)left.Children.Add(HomePanel("Precisa de você",Stack([..waiting.Select(WorkRow)])));
  if(running.Count>0)left.Children.Add(HomePanel("Trabalhando agora",Stack([..running.Select(WorkRow)])));
  left.Children.Add(HomePanel("Perfis e agentes",ProfileRows([..Rows(data,"profiles")]),HomeLink("Novo agente","plus",async()=>{await Navigate("Agentes");if(route=="Agentes")await CreateAgent();})));
  if(recent.Count>0)left.Children.Add(HomePanel("Últimas conversas",Stack([..recent.Select(WorkRow)])));
  right.Children.Add(HomePanel("Cota restante",HomeQuota(),HomeLink("Limites","settings",()=>OpenAppSettings("limits","Cota restante"))));
  right.Children.Add(HomePanel("Pedidos por dia",RequestChart([..Rows(data,"days")])));
  homePanels.Children.Clear();homePanels.Children.Add(left);homePanels.Children.Add(right);ArrangeHome();
 }
 void ArrangeHome()
 {
  if(homePanels is null||homePanels.Children.Count<2)return;bool wide=homePanels.ActualWidth==0||homePanels.ActualWidth>=HomeWide;
  var right=(FrameworkElement)homePanels.Children[1];homePanels.ColumnDefinitions.Clear();homePanels.RowDefinitions.Clear();
  homePanels.ColumnDefinitions.Add(new(){Width=new GridLength(1.7,GridUnitType.Star)});if(wide)homePanels.ColumnDefinitions.Add(new());
  homePanels.RowDefinitions.Add(new(){Height=GridLength.Auto});homePanels.RowDefinitions.Add(new(){Height=GridLength.Auto});
  Grid.SetColumn(right,wide?1:0);Grid.SetRow(right,wide?0:1);right.Margin=new Thickness(wide?18:0,0,0,0);
 }
 static Border HomePanel(string title,UIElement body,UIElement? action=null)
 {
  var head=new DockPanel{Margin=new Thickness(0,0,0,10),MinHeight=26};if(action is not null){DockPanel.SetDock(action,Dock.Right);head.Children.Add(action);}
  var name=Label(title,15,true);name.VerticalAlignment=VerticalAlignment.Center;AutomationProperties.SetHeadingLevel(name,AutomationHeadingLevel.Level2);head.Children.Add(name);
  var card=Card(Stack(head,body),"Pane",16,14);card.Margin=new Thickness(0,0,0,14);return card;
 }
 Button HomeLink(string title,string icon,Func<Task> action)
 {
  var text=Muted(title,12.5);text.Margin=new Thickness(7,0,0,0);var button=Plain(Across(Symbol(icon,13),text),title,action);button.HorizontalAlignment=HorizontalAlignment.Right;button.Padding=new Thickness(8,4,8,4);button.Margin=new Thickness(0,0,-8,0);return button;
 }

 // Alvis: its pet, the request, and what is going on.
 UIElement OpusPanel(JsonNode data,ScrollViewer view)
 {
  var me=data["assistant"]!;string name=S(me,"name");
  async Task Talk(){if(VoiceModel.Ready)ListenNow();else{voiceTab="audio";await Navigate("Voz");}}
  var panel=HomeRequest(me);
  // The pet leads the page: as large as the window allows, with the request and the first panels still in sight.
  var ball=PetButton(name,Talk);
  if(opening!=null){opening.Destination=ball;ball.Content=null;}
  var below=homePanels!;HomeVoice? voiceHere=null;
  // Talking, it grows and everything else steps back.
  void Arrange(bool moves){bool talking=voiceHere?.Open==true;SizePet(ball,talking?Math.Min(Math.Min(view.ActualHeight*.6,view.ActualWidth*.72),620):Math.Min(Math.Min(view.ActualHeight*.42,view.ActualWidth*.6),440),moves);}
  var stage=voiceHere=HomeTalk(talking=>{
   voiceHere!.View.MinHeight=talking?panel.ActualHeight:0;panel.Visibility=talking?Visibility.Collapsed:Visibility.Visible;if(talking)view.ScrollToTop();Arrange(true);
   double far=talking?.22:1;if(SystemParameters.ClientAreaAnimation&&!Smoke)below.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(far,TimeSpan.FromMilliseconds(320)));else below.Opacity=far;
  },view);
  var whole=Stack(ball,panel,stage.View);whole.Margin=new Thickness(0,0,0,18);
  view.SizeChanged+=(_,_)=>Arrange(false);Arrange(false);view.ScrollChanged+=(_,_)=>{if(ball.Content is PetView pet)pet.Away=view.VerticalOffset>ball.ActualHeight;if(homePlay is {} play)play.Away=view.VerticalOffset>ball.ActualHeight+panel.ActualHeight/2;};return whole;
 }
 Task OpenOpus(JsonNode me,string talk)=>OpenFoundChat(new JsonObject{["workspace"]=workspace,["project"]=S(me,"project_id"),["agent"]=S(me,"id"),["id"]=talk});

 Button WorkRow(JsonNode work)
 {
  string state=S(work,"state"),name=S(work,"name");bool asks=state=="needs_input",busy=!asks&&Underway(state);
  var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  var detail=OneLine(Muted("",12.5));detail.Margin=new Thickness(0,2,0,0);
  if(state!="succeeded")detail.Inlines.Add(new Run(asks?"Tem uma pergunta":busy?"Trabalhando…":StateName(state)){Foreground=Tone(asks?"Warn":busy?"Accent":state=="failed"?"Danger":"Muted")});
  foreach(var part in new[]{name,S(work,"profile"),True(work,"by_opus")?"a pedido de "+CallName:"",S(work,"preview")}.Where(p=>p!=""))detail.Inlines.Add(new Run((detail.Inlines.Count>0?" · ":"")+part));
  var text=Stack(OneLine(Label(S(work,"title"),14)),detail);text.Margin=new Thickness(12,0,12,0);text.VerticalAlignment=VerticalAlignment.Center;var time=Muted(ShortTime(S(work,"when")),12);
  Grid.SetColumn(text,1);Grid.SetColumn(time,2);grid.Children.Add(Avatar(new JsonObject{["id"]=S(work,"agent")},32));grid.Children.Add(text);grid.Children.Add(time);
  var row=Plain(grid,$"Abrir {S(work,"title")}, de {name}",()=>OpenFoundChat(new JsonObject{["workspace"]=S(work,"workspace"),["project"]=S(work,"project"),["agent"]=S(work,"agent"),["id"]=S(work,"chat")}));
  row.Padding=new Thickness(10,8,10,8);row.Margin=new Thickness(-10,0,-10,0);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(row,new CornerRadius(10));return row;
 }
 StackPanel ProfileRows(List<JsonNode> profiles)
 {
  var body=new StackPanel();
  foreach(var profile in profiles){
   var agents=Rows(profile,"agents").ToList();bool current=S(profile,"id")==workspace;
   var name=OneLine(Label(S(profile,"name"),14,true));name.Margin=new Thickness(10,0,8,0);name.MaxWidth=260;var count=Muted((agents.Count==0?"nenhum agente":agents.Count==1?"1 agente":$"{agents.Count} agentes")+(current?" · perfil atual":""),12.5);
   var open=Plain(Across(ProfileFace(profile,26),name,count),"Abrir o perfil "+S(profile,"name"),()=>OpenProfile(S(profile,"id")));open.HorizontalAlignment=HorizontalAlignment.Left;open.Padding=new Thickness(8,5,10,5);open.Margin=new Thickness(-8,0,0,0);
   var team=new WrapPanel{Margin=new Thickness(0,6,0,0)};
   foreach(var agent in agents){
    var label=OneLine(Label(S(agent,"name"),13));label.Margin=new Thickness(8,0,0,0);label.MaxWidth=170;var line=Across(Avatar(agent,24),label);
    if(True(agent,"working")){var doing=Muted("trabalhando…",12);doing.Foreground=Tone("Accent");doing.Margin=new Thickness(8,0,0,0);line.Children.Add(doing);}
    var chip=Plain(line,"Abrir "+S(agent,"name"),()=>OpenFoundAgent(agent));chip.HorizontalAlignment=HorizontalAlignment.Left;chip.Background=Tone("Surface");chip.BorderBrush=Tone("Edge");chip.BorderThickness=new Thickness(1);chip.Padding=new Thickness(6,5,12,5);chip.Margin=new Thickness(0,0,8,8);
    chip.ToolTip=string.Join(" · ",new[]{OptionLabel(S(agent,"provider")),S(agent,"project_name"),S(agent,"mode")=="write"?"Pode alterar arquivos":"Somente leitura"}.Where(p=>p!=""));Corner.SetRadius(chip,new CornerRadius(10));team.Children.Add(chip);
   }
   if(agents.Count==0){var none=Muted("Crie um agente neste perfil para dar tarefas a ele.",13);none.Margin=new Thickness(0,0,0,8);team.Children.Add(none);}
   var part=Stack(open,team);body.Children.Add(body.Children.Count==0?part:new Border{Child=part,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,10,0,0),Margin=new Thickness(0,6,0,0)});
  }
  return body;
 }
 async Task OpenProfile(string identity){route="Agentes";UpdateNavigation();rosterProjects=false;await SelectProfile(identity);}

 StackPanel HomeQuota()
 {
  var body=new StackPanel();
  foreach(var name in QuotaProviders){
   var entry=agentQuota?["providers"]?[name];var part=Stack(WithIcon(ProviderIcon(name),ProviderName(name),Tone("Ink")));part.Margin=new Thickness(0,body.Children.Count==0?0:18,0,0);
   var windows=Rows(entry,"windows").Where(w=>S(w,"id")!="opus"&&w["remainingPercent"] is not null).ToList();
   foreach(var window in windows){
    if(!double.TryParse(S(window,"remainingPercent"),NumberStyles.Float,CultureInfo.InvariantCulture,out var left))continue;
    var line=new DockPanel{Margin=new Thickness(0,9,0,5)};var value=Label(Percent(window["remainingPercent"]),12.5,true);value.Margin=new Thickness(8,0,0,0);if(left<=10)value.Foreground=Tone("Danger");DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
    var period=OneLine(Muted(S(window,"label"),12.5));if(S(window,"resetsAt")!="")period.ToolTip="Renova em "+DateLabel(S(window,"resetsAt"),true);line.Children.Add(period);
    var bar=new ProgressBar{Maximum=100,Value=left,Height=5,BorderThickness=new Thickness(0),Foreground=Tone(left<=10?"Danger":left<=30?"Warn":"Good"),Background=Tone("Selection")};AutomationProperties.SetName(bar,$"{ProviderName(name)}, {S(window,"label")}: {Percent(window["remainingPercent"])} restante");
    part.Children.Add(line);part.Children.Add(bar);
   }
   if(windows.Count==0){var none=Muted(quotaBusy?"Consultando…":S(entry,"message")==""?"Sem leitura agora.":S(entry,"message"),12.5);none.Margin=new Thickness(0,6,0,0);part.Children.Add(none);}
   body.Children.Add(part);
  }
  return body;
 }
 // Two weeks of requests, one bar a day. The providers keep their colour whatever the accent of the app.
 static StackPanel RequestChart(List<JsonNode> days)
 {
  var culture=CultureInfo.GetCultureInfo("pt-BR");string[] names=["claude","codex","agy"];
  int Of(JsonNode day,string name)=>int.TryParse(S(day,name),out var n)?n:0;int Day(JsonNode day)=>names.Sum(n=>Of(day,n));DateTime Date(JsonNode day)=>DateTime.Parse(S(day,"day"),CultureInfo.InvariantCulture);
  static string Count(int n)=>n==1?"1 pedido":$"{n} pedidos";
  int total=days.Sum(Day),top=Math.Max(1,days.Select(Day).DefaultIfEmpty(0).Max());const double tall=104;
  var head=new TextBlock{FontSize=12.5,Foreground=Tone("Muted"),Margin=new Thickness(0,0,0,14)};head.Inlines.Add(new Run(total.ToString(culture)){FontSize=24,FontWeight=FontWeights.SemiBold,Foreground=Tone("Ink")});head.Inlines.Add(new Run((total==1?"  pedido":"  pedidos")+" em 14 dias"));
  var plot=new Grid{Height=tall+1};var bars=new Grid();
  for(int i=0;i<days.Count;i++){
   bars.ColumnDefinitions.Add(new());var day=days[i];var pile=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,MaxWidth=20,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(2,0,2,0)};
   var parts=names.Where(n=>Of(day,n)>0).ToList(); // the first one is on top
   for(int p=0;p<parts.Count;p++)pile.Children.Add(new Border{Height=Math.Max(3,(tall-2)*Of(day,parts[p])/top),Background=Series(parts[p]),CornerRadius=p==0?new CornerRadius(4,4,0,0):new CornerRadius(0),Margin=new Thickness(0,p==0?0:2,0,0)});
   // The whole column answers to the pointer, also on a day without requests.
   var words=Date(day).ToString("ddd, d 'de' MMM",culture).Replace(".","")+" · "+(Day(day)==0?"nenhum pedido":Count(Day(day))+" ("+string.Join(", ",parts.Select(n=>$"{ProviderName(n)} {Of(day,n)}"))+")");
   var column=new Border{Background=Brushes.Transparent,Child=pile,ToolTip=words};ToolTipService.SetInitialShowDelay(column,80);AutomationProperties.SetName(column,words);column.MouseEnter+=(_,_)=>column.Background=Tone("Selection");column.MouseLeave+=(_,_)=>column.Background=Brushes.Transparent;
   Grid.SetColumn(column,i);bars.Children.Add(column);
  }
  plot.Children.Add(bars);plot.Children.Add(new Border{Height=1,Background=Tone("Edge"),VerticalAlignment=VerticalAlignment.Bottom});AutomationProperties.SetName(plot,$"{Count(total)} nos últimos 14 dias");
  var ends=new DockPanel{Margin=new Thickness(0,6,0,0)};var today=Muted("hoje",11.5);DockPanel.SetDock(today,Dock.Right);ends.Children.Add(today);ends.Children.Add(Muted(days.Count==0?"":Date(days[0]).ToString("d 'de' MMM",culture).Replace(".",""),11.5));
  var legend=new WrapPanel{Margin=new Thickness(0,12,0,0)};foreach(var name in names.Where(n=>n!="agy"||days.Any(d=>Of(d,n)>0))){var text=Muted($"{ProviderName(name)} · {days.Sum(d=>Of(d,name))}",12.5);text.Margin=new Thickness(7,0,18,0);legend.Children.Add(Across(new Border{Width=10,Height=10,CornerRadius=new CornerRadius(3),Background=Series(name),VerticalAlignment=VerticalAlignment.Center},text));}
  return Stack(head,plot,ends,legend);
 }
 // Checked for colour blindness and for contrast with the panel of each theme.
 static SolidColorBrush Series(string provider)=>NativeTheme.Follow(Brush(provider switch{"claude"=>NativeTheme.Dark?"#D9785A":"#C2613F","agy"=>NativeTheme.Dark?"#C27BB0":"#A0528C",_=>NativeTheme.Dark?"#5B93D6":"#3D7DC4"}),()=>Series(provider));

 // Alvis and everyone who can receive a task, from any profile.
 List<JsonNode> crew=[];readonly HashSet<string> askedOpus=[];
 string CallName=>VoiceWords.Callable(S(voice,"name"));
 void LearnCrew(IEnumerable<JsonNode> agents){crew=[..agents.Select(a=>a.DeepClone())];foreach(var profile in crew.GroupBy(a=>S(a,"workspace")))AssignFaces(profile);}
 void LearnTeam(JsonNode me,IEnumerable<JsonNode> agents)
 {
  mainAgent=S(me,"id");LearnCrew(agents);
  if(S(me,"name") is not {Length:>0} name||name==S(voice,"name"))return;
  // The call follows the name. A window test never touches the choices of this computer.
  if(Smoke)voice["name"]=name;else try{SaveVoice("name",name);}catch(Exception e)when(e is System.IO.IOException or UnauthorizedAccessException){voice["name"]=name;}
 }
 // Two agents may have the same name in different profiles.
 static string TeamName(JsonNode agent,IEnumerable<JsonNode> team)=>team.Count(a=>S(a,"name").Equals(S(agent,"name"),StringComparison.CurrentCultureIgnoreCase))>1?$"{S(agent,"name")} ({S(agent,"profile")})":S(agent,"name");
 static List<string> Named(JsonNode? turn)=>turn?["to"] is JsonArray to?[..to.Select(x=>x?.ToString()??"")]:[];
 // Written here, with the name of who does it: the task goes on by itself. An agent that changes files still waits for a click.
 async Task HandOver(JsonNode? turn)
 {
  if(turn is null||Underway(S(turn,"state"))||!askedOpus.Remove(S(turn,"id"))||S(turn,"task")==""||turn["handed"] is not null)return;
  if(Named(turn) is not [var only]||crew.FirstOrDefault(a=>S(a,"id")==only) is not JsonNode to||S(to,"mode")=="write")return;
  await PassWritten(turn,to,Guid.NewGuid().ToString(),Guid.NewGuid().ToString());
 }
 async Task PassWritten(JsonNode turn,JsonNode to,string talk,string request)
 {
  await Workspace("delegate",new{agent=S(to,"id"),prompt=S(turn,"task"),turn=S(turn,"id"),chat=talk,request});if(chat!="")await RefreshChat();status.Text=$"Tarefa enviada para {S(to,"name")}.";
 }
}
