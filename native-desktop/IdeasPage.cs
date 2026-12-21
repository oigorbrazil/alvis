using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;
// Ideias: what the agents could do next. A click shows how it works, and only "Vamos lá" sends something.
public partial class MainWindow
{
 const int IdeasShort=3; // lines of a theme before "Ver mais"
 JsonNode ideaData=new JsonObject();string ideasShown="",ideaReason="";JsonNode? ideaGone;int ideaPlace;
 readonly HashSet<string> wholeIdeas=[];StackPanel? ideaList;ContentControl? ideaHead;Grid? ideaLayer,ideaHost;Action? closeIdea;

 string ideaScope="personal",ideaFocus="";
 string IdeaFilter=>ideaScope=="personal"?"":ideaFocus;
 JsonNode? IdeaPerson(string id)=>IdeaTeam.FirstOrDefault(a=>S(a,"id")==id);
 bool IdeaVisible(JsonNode idea){
  string scope=S(idea,"scope"),owner=S(idea,"agent"),reviewer=S(idea,"reviewer");
  if(IdeaFilter!=""&&owner!=IdeaFilter&&reviewer!=IdeaFilter)return false;
  return ideaScope switch{"team"=>scope=="team","agent"=>scope!="team"&&owner!="",_=>scope is "" or "personal"};
 }
 void ChooseIdeas(string scope,string focus){
  ideaScope=scope;ideaFocus=focus;ideaGone=null;wholeIdeas.Clear();ideasShown="";PaintIdeas();
  if(ideaHost?.Children[0] is ScrollViewer list)list.ScrollToTop();
 }
 bool IdeasThinking=>True(ideaData,"thinking");
 IEnumerable<JsonNode> IdeaTeam=>Rows(ideaData,"agents");
 string IdeaOpus=>S(ideaData["opus"],"name");
 Task<JsonNode> Idea(string operation,string id="",JsonObject? extras=null){var call=extras??new();call["operation"]=operation;if(id!="")call["id"]=id;return Workspace("idea",call);}
 static string ThemeOf(JsonNode idea)=>True(idea,"featured")?"":S(idea,"group");

 async Task IdeasPage()
 {
  var data=await Workspace("ideas");if(route!="Ideias")return;
  // Coming back to the same ideas keeps the page that is already there: one drawn again would show its letters half done for a moment.
  if(ideaHost is not null&&page.Content==ideaHost&&ideaGone is null&&wholeIdeas.Count==0&&closeIdea is null&&ideaData.ToJsonString()==data.ToJsonString()){LearnCrew(IdeaTeam);Show(ideaHost);return;}
  ideaGone=null;wholeIdeas.Clear();ideasShown="";closeIdea=null;ideaData=data;LearnCrew(IdeaTeam);
  ideaHead=new(){Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch};ideaList=new();
  var column=Stack(ideaHead,ideaList);column.MaxWidth=760;
  ideaLayer=new(){Visibility=Visibility.Collapsed};KeyboardNavigation.SetTabNavigation(ideaLayer,KeyboardNavigationMode.Cycle);
  var host=new Grid{Background=Tone("Surface")};host.Children.Add(new ScrollViewer{Content=new Border{Padding=new Thickness(24,24,24,32),Child=column}});host.Children.Add(ideaLayer);
  ideaHost=host;PaintIdeas();Show(host);
 }
 // While Alvis thinks, the page follows it. What is open in front stays.
 async Task RefreshIdeas()
 {
  if(!IdeasThinking)return;var data=await Workspace("ideas");if(route=="Ideias"&&ideaList is not null)TakeIdeas(data);
 }
 void TakeIdeas(JsonNode data){ideaData=data;LearnCrew(IdeaTeam);PaintIdeas();}

 void PaintIdeas()
 {
  if(ideaFocus!=""&&IdeaPerson(ideaFocus)==null)ideaFocus="";
  var now=ideaScope+ideaFocus+ideaData.ToJsonString()+S(ideaGone,"id")+ideaReason+string.Join(",",wholeIdeas);if(now==ideasShown||ideaList is null)return;ideasShown=now;
  PaintIdeaHead();ideaList.Children.Clear();var ideas=Rows(ideaData,"ideas").Where(IdeaVisible).ToList();
  var themes=Rows(ideaData,"groups").Select(g=>(Id:S(g,"id"),Name:S(g,"name"))).Prepend((Id:"",Name:""));
  foreach(var (id,name) in themes){
   var here=ideas.Where(i=>ThemeOf(i)==id).ToList();bool gone=ideaGone is not null&&ThemeOf(ideaGone)==id;if(here.Count==0&&!gone)continue;
   var block=new StackPanel{Margin=new Thickness(0,id==""?10:30,0,0)};
   if(name!=""){var title=Label(name,15,true);title.Margin=new Thickness(12,0,0,6);AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level2);block.Children.Add(title);}
   var lines=(id==""||wholeIdeas.Contains(id)?here:here.Take(IdeasShort)).Select(i=>(UIElement)IdeaRow(i)).ToList();
   if(gone)lines.Insert(Math.Min(ideaPlace,lines.Count),GoneIdea());foreach(var line in lines)block.Children.Add(line);
   if(id!=""&&here.Count>IdeasShort){bool whole=wholeIdeas.Contains(id);var more=Plain(Muted(whole?"Ver menos":$"Ver mais {here.Count-IdeasShort}",13),(whole?"Ver menos em ":"Ver mais em ")+name,()=>{if(!wholeIdeas.Remove(id))wholeIdeas.Add(id);PaintIdeas();return Task.CompletedTask;});more.HorizontalAlignment=HorizontalAlignment.Left;more.Padding=new Thickness(12,6,12,6);block.Children.Add(more);}
   ideaList.Children.Add(block);
  }
  if(ideas.Count==0&&ideaGone is null&&ideaScope!="personal"){
   bool missing=IdeaTeam.Count()<(ideaScope=="team"?2:1);
   var message=missing?(ideaScope=="team"?"Crie pelo menos dois agentes para trabalhar em dupla.":"Crie um agente para receber sugestões personalizadas."):
    IdeasThinking?"As sugestões vão aparecer aqui assim que estiverem prontas.":"Use “Pensar em novas” ou escolha outro agente no filtro.";
   ideaList.Children.Add(EmptyPanel("bulb",missing?"Faltam agentes":IdeasThinking?"Pensando em ideias":"Nenhuma ideia neste filtro",message,missing?Button("Abrir Agentes",()=>Navigate("Agentes")):null));
  }else if(ideas.Count==0&&ideaGone is null){var empty=EmptyPanel("bulb",IdeasThinking?"As ideias estão a caminho":"Nenhuma ideia por aqui",IdeasThinking?"Elas aparecem nesta página assim que a resposta chegar.":"Novas ideias surgem conforme você conversa com seus agentes. Você também pode pedir algumas agora.");empty.Margin=new Thickness(12,26,12,0);ideaList.Children.Add(empty);}
 }
 void PaintIdeaHead()
 {
  var title=Label("Ideias",22,true);AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);
  Button options=null!;options=IconButton("more","Opções das ideias",()=>{IdeaOptions(options);return Task.CompletedTask;},34);options.Margin=new Thickness(4,0,0,0);
  FrameworkElement ask;
  if(IdeasThinking){var mark=ActivityPet(AssistantPet,32,()=>PetMood.Thinking);var words=OneLine(Label("Pensando em ideias…",13));words.Margin=new Thickness(8,0,8,0);AutomationProperties.SetLiveSetting(words,AutomationLiveSetting.Polite);ask=Across(mark,words,Button("Parar",async()=>TakeIdeas(await Idea("stop"))));}
  else{var go=ActionButton("Pensar em novas","sparkles",()=>ThinkIdeas());go.Margin=new Thickness(0);go.IsEnabled=ideaScope=="personal"||IdeaTeam.Count()>=(ideaScope=="team"?2:1);go.ToolTip=$"{IdeaOpus} pensa em ideias para a seleção atual. Usa um pedido da sua cota do {ProviderName(S(ideaData["opus"],"provider"))}.";ask=go;}
  var side=Across(ask,options);side.VerticalAlignment=VerticalAlignment.Center;
  var top=new DockPanel();DockPanel.SetDock(side,Dock.Right);top.Children.Add(side);top.Children.Add(title);
  var tabs=new WrapPanel{Margin=new Thickness(0,16,0,4)};
  foreach(var (scope,label) in new[]{("personal","Para você"),("agent","Por agente"),("team","Em equipe")}){
   var tab=ViewTab(label,label,()=>{ChooseIdeas(scope,ideaFocus);return Task.CompletedTask;});
   PaintTab(tab,ideaScope==scope);tab.VerticalAlignment=VerticalAlignment.Center;
   AutomationProperties.SetItemStatus(tab,ideaScope==scope?"Selecionada":"");tabs.Children.Add(tab);
  }
  if(ideaScope!="personal"){
   var filter=new ComboBox{Width=206,MinHeight=30,Margin=new Thickness(8,0,0,0),IsEnabled=IdeaTeam.Any()};
   AutomationProperties.SetName(filter,"Filtrar por agente");
   filter.Items.Add(new ComboBoxItem{Content="Todos os agentes",Tag=""});filter.SelectedIndex=0;
   var members=IdeaTeam.ToList();
   foreach(var person in members){
    string id=S(person,"id"),label=TeamName(person,members);var name=OneLine(Label(label,13));name.MaxWidth=148;name.Margin=new Thickness(6,0,0,0);name.VerticalAlignment=VerticalAlignment.Center;
    var item=new ComboBoxItem{Content=Across(CustomFace(id,23,PetMood.Idle),name),Tag=id,ToolTip=label+" · "+S(person,"profile")};
    AutomationProperties.SetName(item,label);filter.Items.Add(item);if(id==ideaFocus)filter.SelectedItem=item;
   }
   filter.SelectionChanged+=(_,_)=>{if(filter.SelectedItem is ComboBoxItem{Tag:string key}&&key!=ideaFocus)ChooseIdeas(ideaScope,key);};
   tabs.Children.Add(filter);
  }
  var about=Muted(ideaScope switch{
   "agent"=>"Ao pedir novas ideias, o Alvis considera o projeto, as conversas recentes e as memórias essenciais de cada agente.",
   "team"=>"Um agente prepara a entrega e o outro revisa. Você confere os pedidos e decide quando executar o fluxo.",
   _=>"Separei o que seus agentes podem adiantar para você. O mais útil agora vem primeiro."},14.5);about.Margin=new Thickness(0,6,0,0);about.LineHeight=21;
  string when=ideaScope=="personal"?S(ideaData,"updated"):S(Rows(ideaData,"ideas").FirstOrDefault(i=>True(i,"by_opus")&&IdeaVisible(i)),"created");
  var note=Muted(when!=""?"Últimas ideias em "+DateLabel(when,true):"Sugestões locais. Pensar em novas usa um pedido da sua cota.",12.5);note.Margin=new Thickness(0,8,0,0);
  var head=Stack(top,tabs,about,note);head.Margin=new Thickness(12,0,0,14);
  if(S(ideaData,"problem") is {Length:>0} problem){var words=Label(problem,13);words.Foreground=Tone("Warn");words.Margin=new Thickness(0,10,0,0);AutomationProperties.SetLiveSetting(words,AutomationLiveSetting.Polite);head.Children.Add(words);}
  ideaHead!.Content=head;
 }
 static void Breathe(FrameworkElement mark)
 {
  if(SystemParameters.ClientAreaAnimation&&!Environment.GetCommandLineArgs().Contains("--smoke"))mark.BeginAnimation(OpacityProperty,new DoubleAnimation(1,.35,TimeSpan.FromMilliseconds(900)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase()});
 }
 async Task ThinkIdeas(string like="")=>TakeIdeas(await Idea("think","",new(){["request"]=Guid.NewGuid().ToString(),["like"]=like,["scope"]=ideaScope,["focus"]=IdeaFilter}));
 static MenuItem Choice(string title,string icon,Func<Task> action,Func<Func<Task>,Task> run){var item=new MenuItem{Header=title,Icon=Symbol(icon,15)};AutomationProperties.SetName(item,title);item.Click+=async(_,_)=>await run(action);return item;}
 void IdeaOptions(Button from)
 {
  var menu=new ContextMenu{PlacementTarget=from,Placement=PlacementMode.Bottom};bool auto=True(ideaData,"auto");
  var daily=new MenuItem{Header="Renovar Para você uma vez por dia ao abrir",Icon=Symbol("clock",15),IsCheckable=true,IsChecked=auto,ToolTip="Usa um pedido da sua cota por dia, só quando você abre esta página."};AutomationProperties.SetName(daily,"Pensar uma vez por dia ao abrir");
  daily.Click+=async(_,_)=>await Run(async()=>TakeIdeas(await Idea("auto","",new(){["enabled"]=!auto})));menu.Items.Add(daily);
  var back=Choice("Trazer de volta as dispensadas","undo",async()=>{ideaGone=null;TakeIdeas(await Idea("reset"));},Run);back.IsEnabled=Whole(ideaData,"dismissed")>0;menu.Items.Add(back);menu.IsOpen=true;
 }

 // Unassigned ideas belong to Alvis. A pair is shown in execution order.
 FrameworkElement IdeaTile(JsonNode idea,int size)
 {
  var pets=Across();string owner=S(idea,"agent"),reviewer=S(idea,"reviewer");
  var first=CustomFace(owner==""?AssistantPet:owner,size,PetMood.Idle);pets.Children.Add(first);
  if(reviewer!=""){
   var second=CustomFace(reviewer,size,PetMood.Idle);second.Margin=new Thickness(-size*.18,0,0,0);pets.Children.Add(second);
  }
  return pets;
 }
 UIElement IdeaRow(JsonNode idea)
 {
  string id=S(idea,"id"),title=S(idea,"title");
  var name=Label(title,14.5,true);name.TextWrapping=TextWrapping.Wrap;var about=Muted(S(idea,"text"),13.5);about.LineHeight=20;about.MaxHeight=60;about.TextTrimming=TextTrimming.CharacterEllipsis;about.Margin=new Thickness(0,3,0,0);
  var people=Stack();
  if(IdeaPerson(S(idea,"agent")) is {} owner){
   var members=IdeaTeam.ToList();
   string names=TeamName(owner,members);
   if(IdeaPerson(S(idea,"reviewer")) is {} reviewer)names+="  →  "+TeamName(reviewer,members);
   var by=OneLine(Muted(names,12.5));by.Foreground=Tone("Accent");by.Margin=new Thickness(0,0,0,3);people.Children.Add(by);
  }
  var words=Stack(people,name,about);words.Margin=new Thickness(14,0,44,0);words.VerticalAlignment=VerticalAlignment.Center;
  var line=new Grid();line.ColumnDefinitions.Add(new(){Width=GridLength.Auto});line.ColumnDefinitions.Add(new());line.Children.Add(IdeaTile(idea,40));Grid.SetColumn(words,1);line.Children.Add(words);
  Button open=null!;open=Plain(line,"Ver a ideia: "+title,()=>{OpenIdea(idea,open);return Task.CompletedTask;});open.Padding=new Thickness(12,11,12,11);open.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(open,new CornerRadius(12));AutomationProperties.SetHelpText(open,S(idea,"text"));
  ContextMenu Menu(){
   var menu=new ContextMenu();menu.Items.Add(Choice("Vamos lá","check",()=>{OpenIdea(idea,open);return Task.CompletedTask;},Run));
   var like=Choice("Mais como esta","sparkles",()=>ThinkIdeas(id),Run);like.IsEnabled=!IdeasThinking;like.ToolTip="Usa um pedido da sua cota.";menu.Items.Add(like);
   menu.Items.Add(Choice("Copiar","copy",()=>{Clipboard.SetText(string.Join("\n\n",new[]{title,S(idea,"text"),S(idea,"prompt"),S(idea,"review")}.Where(t=>t!="")));return Task.CompletedTask;},Run));
   menu.Items.Add(new Separator());menu.Items.Add(Choice("Não me interessa","close",()=>DismissIdea(idea),Run));return menu;
  }
  Button more=null!;more=IconButton("more","Ações da ideia "+title,()=>{var menu=Menu();menu.PlacementTarget=more;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;return Task.CompletedTask;},30);more.ToolTip="Ações da ideia";
  more.HorizontalAlignment=HorizontalAlignment.Right;more.VerticalAlignment=VerticalAlignment.Center;more.Margin=new Thickness(0,0,10,0);
  open.MouseRightButtonUp+=(_,e)=>{e.Handled=true;var menu=Menu();menu.PlacementTarget=open;menu.IsOpen=true;};
  var row=new Grid{Margin=new Thickness(0,2,0,2)};row.Children.Add(open);row.Children.Add(more);return row;
 }

 // The line gives its place to the way back and to one optional question. The answer reaches the next round.
 async Task DismissIdea(JsonNode idea)
 {
  int place=Rows(ideaData,"ideas").Where(IdeaVisible).Where(i=>ThemeOf(i)==ThemeOf(idea)).Select(i=>S(i,"id")).ToList().IndexOf(S(idea,"id"));
  var data=await Idea("dismiss",S(idea,"id"));closeIdea?.Invoke();ideaGone=idea.DeepClone();ideaPlace=Math.Max(0,place);ideaReason="";TakeIdeas(data);
 }
 UIElement GoneIdea()
 {
  var idea=ideaGone!;string id=S(idea,"id");var words=OneLine(Muted(ideaReason==""?"Ideia dispensada. Por quê?":"Anotado. As próximas levam isso em conta.",13));words.VerticalAlignment=VerticalAlignment.Center;AutomationProperties.SetLiveSetting(words,AutomationLiveSetting.Polite);
  var undo=Button("Desfazer",async()=>{var data=await Idea("restore",id);ideaGone=null;TakeIdeas(data);});undo.Margin=new Thickness(12,0,0,0);undo.Padding=new Thickness(11,4,11,4);AutomationProperties.SetName(undo,"Desfazer: "+S(idea,"title"));
  var top=new DockPanel();DockPanel.SetDock(undo,Dock.Right);top.Children.Add(undo);top.Children.Add(words);var body=Stack(top);
  if(ideaReason==""){
   var chips=new WrapPanel{Margin=new Thickness(0,8,0,-6)};
   foreach(var reason in Rows(ideaData,"reasons")){var name=S(reason,"name");var chip=Plain(Label(name,12.5),"Motivo: "+name,async()=>{var data=await Idea("reason",id,new(){["reason"]=S(reason,"id")});ideaReason=S(reason,"id");TakeIdeas(data);});chip.HorizontalAlignment=HorizontalAlignment.Left;chip.Background=Tone("Selection");chip.Padding=new Thickness(11,5,11,5);chip.Margin=new Thickness(0,0,6,6);Corner.SetRadius(chip,new CornerRadius(13));chips.Children.Add(chip);}
   body.Children.Add(chips);
  }
  return new Border{Child=body,Background=Tone("Pane"),CornerRadius=new CornerRadius(12),Padding=new Thickness(14,11,12,11),Margin=new Thickness(0,4,0,4)};
 }

 // Everything that will happen, before it happens: the steps, what is created, who does it and the exact request.
 void OpenIdea(JsonNode idea,UIElement? from)
 {
  string id=S(idea,"id"),kind=S(idea,"kind"),title=S(idea,"title");bool works=kind is "task" or "routine" or "workflow",asks=S(idea,"prompt")!="",edits=S(idea,"mode")=="write";
  var chosen=IdeaTeam.FirstOrDefault(a=>S(a,"id")==S(idea,"agent"))??LastUsed(IdeaTeam);
  string chat=Guid.NewGuid().ToString(),request=Guid.NewGuid().ToString();var problem=Label("",13);problem.Foreground=Tone("Danger");problem.Margin=new Thickness(0,12,0,0);problem.Visibility=Visibility.Collapsed;AutomationProperties.SetLiveSetting(problem,AutomationLiveSetting.Assertive);
  void Close(){if(closeIdea!=Close)return;closeIdea=null;ideaLayer!.Visibility=Visibility.Collapsed;ideaLayer.Children.Clear();if(from is {IsVisible:true})from.Focus();}
  static TextBlock Heading(string text){var head=Label(text,13.5,true);head.Margin=new Thickness(0,20,0,8);return head;}
  static Grid Line(UIElement mark,UIElement content){var line=new Grid{Margin=new Thickness(0,0,0,9)};line.ColumnDefinitions.Add(new(){Width=new GridLength(32)});line.ColumnDefinitions.Add(new());((FrameworkElement)mark).HorizontalAlignment=HorizontalAlignment.Left;line.Children.Add(mark);((FrameworkElement)content).VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(content,1);line.Children.Add(content);return line;}
  static TextBlock Words(string text){var words=Label(text,13.5);words.LineHeight=20;words.TextWrapping=TextWrapping.Wrap;words.Margin=new Thickness(0,2,0,0);return words;}

  var name=Label(title,18,true);name.TextWrapping=TextWrapping.Wrap;name.LineHeight=26;var about=Muted(S(idea,"text"),14);about.LineHeight=21;about.Margin=new Thickness(0,8,0,0);
  var tile=IdeaTile(idea,48);tile.HorizontalAlignment=HorizontalAlignment.Left;tile.Margin=new Thickness(0,0,0,14);var body=Stack(tile,name,about);
  var steps=idea["steps"] as JsonArray;if(steps?.Count>0){body.Children.Add(Heading("Como funciona"));int number=0;foreach(var step in steps){var count=Label((++number).ToString(),12,true);count.HorizontalAlignment=HorizontalAlignment.Center;count.VerticalAlignment=VerticalAlignment.Center;body.Children.Add(Line(new Border{Width=22,Height=22,CornerRadius=new CornerRadius(11),Background=Tone("Selection"),Child=count,VerticalAlignment=VerticalAlignment.Top},Words(step!.ToString())));}}
  body.Children.Add(Heading("O que está incluído"));void Holds(string icon,string text)=>body.Children.Add(Line(Symbol(icon,18),Words(text)));
  if(kind=="team")Holds("flow","Fluxo manual de duas etapas, somente leitura. A resposta do primeiro agente será enviada ao segundo quando você executar o fluxo.");
  else if(kind=="task")Holds("tasks","Uma tarefa, que você acompanha em Tarefas");
  else if(kind=="routine")Holds("flow",$"Um workflow: {S(idea,"schedule").ToLowerInvariant()}, com aviso no Windows. A agenda fica pausada até você ativar.");
  else if(kind=="workflow")Holds("flow","Um workflow pronto para ajustar, com a agenda pausada");
  else if(kind=="chat")Holds("chat","A conversa que já existe, com tudo o que foi dito nela");
  else if(kind=="talk")Holds("mark","Uma conversa nova com "+IdeaOpus);
  else Holds("mark","A página Seu Alvis");

  Button go=null!;TextBox? field=null;string draft=S(idea,"prompt"),review=S(idea,"review");bool blank=!True(idea,"by_opus")&&draft.Contains('[');var hint=Muted("",12.5);hint.TextWrapping=TextWrapping.Wrap;hint.VerticalAlignment=VerticalAlignment.Center;hint.Margin=new Thickness(0,0,12,0);
  void Ready(){var missing=kind=="team"&&review.Trim()==""?"Escreva o pedido de revisão.":works&&chosen is null?"Crie um agente para usar esta ideia.":blank&&Regex.IsMatch(draft,@"\[[^\]]*\]")?"Complete o trecho entre colchetes.":asks&&draft.Trim()==""?"Escreva o pedido.":"";hint.Text=missing;go.IsEnabled=missing=="";}
  if(works){
   var face=new ContentControl{Focusable=false};Button who=null!;void Face(){var label=OneLine(Label(chosen is null?"Nenhum agente ainda":TeamName(chosen,IdeaTeam),13.5));label.Margin=new Thickness(9,0,7,0);label.MaxWidth=230;face.Content=chosen is null?label:Across(Avatar(chosen,24),label);AutomationProperties.SetName(who,"Escolher o agente: "+S(chosen,"name"));}
   who=Plain(Across(face,Symbol("chevron-down",11)),"Escolher o agente",()=>{OpenTaskTeam(who,S(chosen,"id"),a=>{chosen=a;edits=edits&&S(a,"mode")=="write";Face();Ready();},team:IdeaTeam);return Task.CompletedTask;});who.Padding=new Thickness(7,5,9,5);who.HorizontalAlignment=HorizontalAlignment.Left;who.IsEnabled=chosen is not null;Face();
   var choices=new WrapPanel{Margin=new Thickness(-7,0,0,0)};choices.Children.Add(who);if(kind=="task")choices.Children.Add(TaskPermission(()=>edits,on=>edits=on));body.Children.Add(Heading("Quem faz"));body.Children.Add(choices);
  }
  string StageName(string key)=>IdeaPerson(S(idea,key)) is {} member?TeamName(member,IdeaTeam):"Agente indisponível";
  if(asks){
   field=new TextBox{Text=draft,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=76,MaxHeight=200,FontSize=14,Margin=new Thickness(0),Padding=new Thickness(10,8,10,8),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};AutomationProperties.SetName(field,"Pedido da ideia");
   field.TextChanged+=(_,_)=>{draft=field.Text;Ready();};body.Children.Add(Heading(kind=="team"?"1. "+StageName("agent")+" · Preparação":kind=="chat"?"Pedido que vai para o campo":"Pedido, do jeito que será enviado"));body.Children.Add(field);
  }
  if(kind=="team"){
   var second=new TextBox{Text=review,MaxLength=4000,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=76,MaxHeight=180,FontSize=14,Padding=new Thickness(10,8,10,8),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   AutomationProperties.SetName(second,"Pedido de revisão");second.TextChanged+=(_,_)=>{review=second.Text;Ready();};
   body.Children.Add(Heading("2. "+StageName("reviewer")+" · Revisão"));body.Children.Add(second);
  }
  body.Children.Add(problem);

  async Task Begin(){
   problem.Visibility=Visibility.Collapsed;
   try{await BeginIdea(idea,S(chosen,"id"),draft.Trim(),edits,chat,request,review.Trim());}
   catch(Exception e)when(Expected(e)){problem.Text=e.Message;problem.Visibility=Visibility.Visible;problem.BringIntoView();}
  }
  go=Button(kind=="team"?"Criar fluxo":"Vamos lá",Begin,true);go.Margin=new Thickness(0);go.Padding=new Thickness(18,8,18,8);go.Tag=(Action)Ready;
  var no=Button("Não me interessa",()=>DismissIdea(idea));no.Background=Brushes.Transparent;no.BorderThickness=new Thickness(0);no.Margin=new Thickness(0,0,6,0);
  var buttons=Across(no,go);var foot=new DockPanel{Margin=new Thickness(20,12,20,16)};DockPanel.SetDock(buttons,Dock.Right);foot.Children.Add(buttons);foot.Children.Add(hint);
  var close=IconButton("close","Fechar a ideia",()=>{Close();return Task.CompletedTask;},32);close.HorizontalAlignment=HorizontalAlignment.Right;close.VerticalAlignment=VerticalAlignment.Top;close.Margin=new Thickness(0,14,14,0);
  var inside=new DockPanel();var line=new Border{BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Child=foot};DockPanel.SetDock(line,Dock.Bottom);inside.Children.Add(line);inside.Children.Add(new ScrollViewer{Content=new Border{Padding=new Thickness(20,18,20,14),Child=body},VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var whole=new Grid();whole.Children.Add(inside);whole.Children.Add(close);
  var card=new Border{Child=whole,MaxWidth=560,Margin=new Thickness(20),Background=Tone("Surface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  AutomationProperties.SetName(card,title);var shade=new Border{Background=new SolidColorBrush(Colors.Black){Opacity=.45}};shade.MouseLeftButtonDown+=(_,_)=>Close();
  ideaLayer!.Children.Clear();ideaLayer.Children.Add(shade);ideaLayer.Children.Add(card);ideaLayer.Visibility=Visibility.Visible;closeIdea=Close;Ready();
  card.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
  // The page was disabled during the click, so the focus moves after it.
  _=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(closeIdea!=Close)return;if(blank&&field is not null){var gap=Regex.Match(field.Text,@"\[[^\]]*\]");field.Focus();field.Select(gap.Index,gap.Length);}else if(go.IsEnabled)go.Focus();else close.Focus();});
 }
 async Task BeginIdea(JsonNode idea,string who,string text,bool edits,string talk,string request,string review)
 {
  string id=S(idea,"id");
  switch(S(idea,"kind")){
   case "task":
    await Idea("start",id,new(){["agent"]=who,["prompt"]=text,["mode"]=edits?"write":"read-only",["chat"]=talk,["request"]=request});
    await Navigate("Tarefas");if(route=="Tarefas")await OpenTask(talk);break;
   case "team":
    await Idea("start",id,new(){["workflow"]=talk,["agent"]=S(idea,"agent"),["reviewer"]=S(idea,"reviewer"),["prompt"]=text,["review"]=review});
    await OpenFlowPage(talk);break;
   case "routine" or "workflow":
    await Idea("start",id,new(){["workflow"]=talk,["agent"]=who,["prompt"]=text});await OpenFlowPage(talk);break;
   case "talk":
    await Workspace("voice-send",new{chat=talk,request,prompt=text});askedOpus.Add(request);await Idea("used",id);await OpenOpus(ideaData["opus"]!,talk);break;
   case "chat":
    var place=idea["place"];await OpenFoundChat(new JsonObject{["workspace"]=S(place,"workspace"),["project"]=S(place,"project"),["agent"]=S(place,"agent"),["id"]=S(place,"chat")});
    if(chat!=S(place,"chat"))return;if(prompt is not null&&prompt.Text.Trim()==""){prompt.Text=text;prompt.CaretIndex=text.Length;}await Idea("used",id);break;
   default:
    await Idea("used",id);await Navigate("Voz");break;
  }
 }
}
