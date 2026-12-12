using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpusAgent.Native;
public partial class MainWindow
{
 bool rosterProjects;
 Action? updateRoster;
 async Task Agents()
 {
  if(!LeaveAgentSettings())return;settingsDetail=null;
  generation++;chat="";activeRequest="";messages=null;historyScroll=null;contextOpen=false;
  catalog=await Workspace("projects");
  if(!Rows(catalog,"workspaces").Any(x=>S(x,"id")==workspace)){workspace=S(Rows(catalog,"workspaces").FirstOrDefault(),"id");catalog=await Workspace("projects");}
  var roster=Roster();Show(SplitPage(roster,Overview()));
 }
 FrameworkElement Roster(string selected="")
 {
  AssignFaces(Rows(catalog,"bots"));
  var panel=new DockPanel();
  if(selected!=""){rosterBackButton=ActionButton("Voltar à conversa","back",()=>{agentRosterOpen=false;ArrangeChat();return Task.CompletedTask;});rosterBackButton.Margin=new Thickness(0,0,0,10);DockPanel.SetDock(rosterBackButton,Dock.Top);panel.Children.Add(rosterBackButton);}
  var picker=ProfilePicker();DockPanel.SetDock(picker,Dock.Top);panel.Children.Add(picker);
  var tools=new DockPanel{Margin=new Thickness(0,8,0,0)};var add=IconButton("plus","Criar agente ou projeto",()=>rosterProjects?CreateProject():CreateAgent(),34);add.Content=Symbol("plus",17,Tone("Surface"));add.Background=Tone("Ink");add.Margin=new Thickness(8,0,0,0);Corner.SetRadius(add,new CornerRadius(17));DockPanel.SetDock(add,Dock.Right);tools.Children.Add(add);
  var (search,input)=SearchBox("Buscar agentes...");tools.Children.Add(search);DockPanel.SetDock(tools,Dock.Top);panel.Children.Add(tools);
  var tabs=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,8)};
  var agents=ViewTab("Agentes","Mostrar agentes",()=>{rosterProjects=false;updateRoster?.Invoke();return Task.CompletedTask;});var projects=ViewTab("Projetos","Mostrar projetos",()=>{rosterProjects=true;updateRoster?.Invoke();return Task.CompletedTask;});
  tabs.Children.Add(agents);tabs.Children.Add(projects);DockPanel.SetDock(tabs,Dock.Top);panel.Children.Add(tabs);
  var rows=new StackPanel{Margin=new Thickness(0,0,0,12)};panel.Children.Add(new ScrollViewer{Content=rows});
  void Populate() {
   PaintTab(agents,!rosterProjects);PaintTab(projects,rosterProjects);
   if(chatRail?.Parent is Panel threadParent)threadParent.Children.Remove(chatRail);rows.Children.Clear();
   if(rosterProjects){foreach(var p in Rows(catalog,"projects").Where(p=>!True(p,"personal")&&S(p,"name").Contains(input.Text,StringComparison.OrdinalIgnoreCase)))rows.Children.Add(ProjectRow(p));}
   else{foreach(var b in Rows(catalog,"bots").Where(b=>(S(b,"name")+S(b,"project_name")).Contains(input.Text,StringComparison.OrdinalIgnoreCase))){rows.Children.Add(AgentRow(b,S(b,"id")==selected));if(S(b,"id")==selected&&chatRail is not null)rows.Children.Add(ThreadList());}}
   if(rows.Children.Count==0){var empty=Muted(input.Text==""?rosterProjects?"Nenhum projeto neste perfil. Use + para vincular uma pasta.":"Nenhum agente neste perfil. Use + para criar o primeiro.":"Nenhum resultado.");empty.Margin=new Thickness(9,10,9,0);rows.Children.Add(empty);}
  }
  updateRoster=()=>{AssignFaces(Rows(catalog,"bots"));Populate();};input.TextChanged+=(_,_)=>Populate();Populate();return panel;
 }
 Button ViewTab(string text,string name,Func<Task> action)
 {
  var button=Plain(Label(text,12.5,true),name,action);button.Padding=new Thickness(10,5,10,5);button.Margin=new Thickness(0,0,2,0);return button;
 }
 static void PaintTab(Button tab,bool active)
 {
  tab.Background=active?Tone("Selection"):Brushes.Transparent;((TextBlock)tab.Content).Foreground=active?Tone("Ink"):Tone("Muted");
 }
 Task CreateAgent()
 {
  var identity=Guid.NewGuid().ToString();return Form("Criar agente",[new("name","Nome"),new("provider","Provedor","codex",["codex","claude"]),new("path","Pasta do projeto (opcional)","",null,true),new("instructions","Instruções","",null,false,true)],async v=>{v["request"]=identity;var result=await Workspace("add-agent",v);catalog=await Workspace("projects");await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(result,"id")));});
 }
 Task CreateProject()=>Form("Adicionar projeto",[new("name","Nome"),new("path","Pasta","",null,true)],async v=>{await Workspace("add-project",v);await Agents();});
 Button ProjectRow(JsonNode p)
 {
  var grid=new Grid{Height=30};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(24)});grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(20)});grid.Children.Add(Symbol("folder",16));var title=Label(S(p,"name"));title.TextTrimming=TextTrimming.CharacterEllipsis;title.TextWrapping=TextWrapping.NoWrap;Grid.SetColumn(title,1);grid.Children.Add(title);var arrow=Symbol("chevron",12);Grid.SetColumn(arrow,2);grid.Children.Add(arrow);var button=Plain(grid,S(p,"name"),()=>ProjectSettings(p));button.Padding=new Thickness(10,5,10,5);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.ToolTip="Pastas e permissões do projeto";return button;
 }
 string homeDraft="",homeAgent="";
 // Home: write first, then choose who answers. Below it, the latest conversation of each agent.
 UIElement Overview()
 {
  var bots=Rows(catalog,"bots").ToList();var content=new StackPanel{MaxWidth=680,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(32,32,32,56)};
  if(bots.Count==0){
   var start=ActionButton("Criar agente","plus",CreateAgent,true);start.HorizontalAlignment=HorizontalAlignment.Center;start.Margin=new Thickness(0,20,0,0);
   var crew=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,20)};foreach(var sample in new[]{"e","a","n"}){var member=Avatar(new JsonObject{["id"]=sample},52);member.Margin=new Thickness(4,0,4,0);crew.Children.Add(member);}
   var first=Label("Crie seu primeiro agente",28,true);first.TextAlignment=TextAlignment.Center;var help=Muted("Cada agente tem instruções, conversas e contexto próprios. Você pode vincular uma pasta de projeto agora ou depois.",14);help.TextAlignment=TextAlignment.Center;help.MaxWidth=440;help.Margin=new Thickness(0,10,0,0);
   content.Children.Add(crew);content.Children.Add(first);content.Children.Add(help);content.Children.Add(start);return new ScrollViewer{Content=content};
  }
  var recentChat=S(catalog["recent"],"chat");
  var ordered=bots.OrderByDescending(b=>S(b,"latest_chat")==recentChat&&recentChat!="").ThenByDescending(b=>Moment(S(b,"latest_updated"))??DateTimeOffset.MinValue).ToList();
  if(!bots.Any(b=>S(b,"id")==homeAgent))homeAgent=S(ordered[0],"id");
  var title=Label("No que vamos trabalhar?",30,true);title.TextAlignment=TextAlignment.Center;title.Margin=new Thickness(0,0,0,24);content.Children.Add(title);

  var input=new TextBox{Text=homeDraft,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=58,MaxHeight=200,FontSize=15,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  System.Windows.Automation.AutomationProperties.SetName(input,"Novo pedido");
  var face=new ContentControl{Focusable=false,Margin=new Thickness(0,0,2,0),VerticalAlignment=VerticalAlignment.Center};
  var who=new ComboBox{MaxWidth=260};System.Windows.Automation.AutomationProperties.SetName(who,"Agente que vai responder");GhostSelect(who);
  foreach(var bot in bots)who.Items.Add(new ComboBoxItem{Content=S(bot,"name"),Tag=S(bot,"id")});
  void Pick(){homeAgent=(who.SelectedItem as ComboBoxItem)?.Tag?.ToString()??homeAgent;face.Content=Avatar(bots.First(b=>S(b,"id")==homeAgent),24);}
  who.SelectionChanged+=(_,_)=>Pick();who.SelectedItem=who.Items.Cast<ComboBoxItem>().First(i=>i.Tag?.ToString()==homeAgent);Pick();
  var go=SendButton("Enviar em uma nova conversa",StartFromHome);go.IsEnabled=homeDraft.Trim()!="";
  input.TextChanged+=(_,_)=>{homeDraft=input.Text;go.IsEnabled=homeDraft.Trim()!="";};
  input.PreviewKeyDown+=async(_,e)=>{if(e.Key!=Key.Enter||Keyboard.Modifiers is not(ModifierKeys.None or ModifierKeys.Control))return;e.Handled=true;if(!e.IsRepeat&&homeDraft.Trim()!="")await Run(StartFromHome);};
  var bar=new DockPanel{LastChildFill=false};DockPanel.SetDock(go,Dock.Right);bar.Children.Add(go);bar.Children.Add(face);bar.Children.Add(who);
  content.Children.Add(ComposerCard(Stack(PromptField(input,"Descreva o pedido"),bar)));

  var started=ordered.Where(b=>S(b,"latest_chat")!="").Take(4).ToList();
  if(started.Count>0){
   var heading=Muted("Retomar conversa",12.5);heading.FontWeight=FontWeights.SemiBold;heading.Margin=new Thickness(10,30,0,6);content.Children.Add(heading);
   foreach(var bot in started)content.Children.Add(RecentRow(bot));
  }
  return new ScrollViewer{Content=content};
 }
 Button RecentRow(JsonNode bot)
 {
  var line=new Grid();line.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});line.ColumnDefinitions.Add(new ColumnDefinition());line.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  line.Children.Add(Avatar(bot,28));var topic=OneLine(Label(S(bot,"latest_title")==""?S(bot,"name"):S(bot,"latest_title"),14));topic.Margin=new Thickness(11,0,12,0);Grid.SetColumn(topic,1);line.Children.Add(topic);
  var meta=Muted(S(bot,"name")+" · "+ShortTime(S(bot,"latest_updated")),12);meta.TextWrapping=TextWrapping.NoWrap;Grid.SetColumn(meta,2);line.Children.Add(meta);
  var button=Plain(line,"Retomar "+S(bot,"latest_title"),()=>OpenAgent(bot));button.Padding=new Thickness(10,8,10,8);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(button,new CornerRadius(10));return button;
 }
 async Task StartFromHome()
 {
  var text=homeDraft.Trim();if(text=="")return;
  var bot=Rows(catalog,"bots").First(b=>S(b,"id")==homeAgent);
  await OpenAgent(bot);if(chat!="")await NewAgentChat();
  // Keep an unsent draft of this agent, and start read-only: the home composer shows no permission.
  var draftKey=DraftKey;var pending=prompt!.Text;
  write!.IsChecked=false;reset!.IsChecked=false;prompt.Text=text;await Send();homeDraft="";drafts[draftKey]=pending;
 }
}
