using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Alvis.Native;
public partial class MainWindow
{
 ContextMenu RosterMenu()
 {
  var menu=new ContextMenu{MinWidth=180};
  menu.Items.Add(Choice("Novo agente","bot",CreateAgent,Run));
  menu.Items.Add(Choice("Novo grupo","team",()=>EditTeam(null),Run));
  menu.Items.Add(Choice("Nova pasta","folder-plus",()=>EditSection(null),Run));
  if(OpusIn&&computers.Any(p=>S(p,"scope")==""))menu.Items.Add(MachineDestinations("Buscar agentes em outra máquina",FindHosted));
  return menu;
 }
 async Task Organize(object data)
 {
  await Workspace("group",data);
  catalog=await Workspace("projects");updateRoster?.Invoke();
 }
 Task EditSection(JsonNode? folder,string parent="")=>Form(folder==null?"Criar pasta":"Renomear pasta",
  [new("name","Nome da pasta",S(folder,"name"))],
  v=>Organize(new{op="folder",parent,id=S(folder,"id"),name=v["name"]}),
  note:"Organize agentes e grupos neste perfil. As pastas de projeto e as permissões continuam iguais.",height:320);

 string SectionOf(string id)=>S(Rows(catalog,"placements").FirstOrDefault(x=>S(x,"item")==id),"folder");
 void AddPlacement(ContextMenu menu,string id)
 {
  var move=new MenuItem{Header="Mover para pasta",Icon=Symbol("folder",15)};
  var current=SectionOf(id);
  void Destination(string folder,string label){
   var entry=Choice(label,"folder",()=>Organize(new{op="move",id,folder}),Run);
   entry.IsEnabled=current!=folder;move.Items.Add(entry);
  }
  if(current!="")Destination("","Fora das pastas");
  var children=Rows(catalog,"sections").ToLookup(s=>S(s,"parent"));
  void ListFolders(string parent,string prefix){
   foreach(var section in children[parent]){
    var path=prefix+S(section,"name");var target=S(section,"id");
    Destination(target,path);ListFolders(target,path+" / ");
   }
  }
  ListFolders("","");
  move.Items.Add(Choice("Nova pasta…","plus",()=>Form("Nova pasta",[new("name","Nome da pasta",Hint:"Junta agentes e grupos na lista lateral. Nada muda nas pastas do computador.")],async v=>{
   var made=await Workspace("group",new{op="folder",name=v["name"]});
   await Organize(new{op="move",id,folder=S(made,"id")});
  },height:320),Run));
  menu.Items.Add(move);
 }
 List<JsonNode> TeamMembers(JsonNode team)
 {
  var ids=Rows(team,"members").Select(n=>n.ToString()).ToList();
  return Rows(catalog,"bots").Where(b=>ids.Contains(S(b,"id")))
   .OrderByDescending(b=>S(b,"id")==S(team,"leader")).ThenBy(b=>ids.IndexOf(S(b,"id"))).ToList();
 }
 void PopulateRoster(StackPanel rows,string selected,string query)
 {
  bool Match(JsonNode x)=>(S(x,"name")+" "+S(x,"project_name")).Contains(query,StringComparison.OrdinalIgnoreCase);
  void Items(StackPanel target,string folder,bool all){
   bool InFolder(JsonNode x)=>SectionOf(S(x,"id"))==folder&&(all||Match(x));
   var found=Rows(catalog,"groups").Where(InFolder).Select(x=>(Item:x,Team:true)).Concat(Rows(catalog,"bots").Where(InFolder).Select(x=>(Item:x,Team:false))).Where(x=>RosterShows(x.Item,x.Team,folder,S(x.Item,"id")==selected));
   foreach(var (item,team) in RosterOrder switch{"recent"=>found.OrderByDescending(x=>Moment(S(x.Item,"latest_updated"))??DateTimeOffset.MinValue),"unread"=>found.OrderByDescending(x=>RosterNews(S(x.Item,"id"))>0),_=>found.OrderBy(x=>RosterPosition(S(x.Item,"id")))}){
    bool active=S(item,"id")==selected;
    var row=team?TeamRow(item,active):AgentRow(item,active);target.Children.Add(row);rosterSpots.Add(new(row,"item",S(item,"id"),folder));
    if(active&&!team&&showPrevious&&chatRail!=null){var rail=ThreadList();target.Children.Add(rail);if(rail is FrameworkElement shown)rosterSpots.Add(new(shown,"extra","",folder));}
   }
  }
  // A tab other than "Todos" already says what is in it: the rows come without the folders around them.
  rosterSpots.Clear();rosterBlocks.Clear();rosterFolderBlocks.Clear();rosterRows=rows;bool searching=query!=""||RosterFiltered;
  // Dragging places rows by hand: only in the whole list, unsorted and unfiltered.
  rosterDraggable=rosterTab=="all"&&!searching&&RosterOrder=="manual";
  if(rosterTab!="all"){foreach(var folder in Rows(catalog,"sections").Select(f=>S(f,"id")).Append(""))Items(rows,folder,false);return;}
  var sections=Rows(catalog,"sections").ToList();
  var children=sections.ToLookup(f=>S(f,"parent"));
  var visible=new List<(JsonNode Folder,int Depth)>();
  void Visit(string parent,int depth){
   foreach(var entry in children[parent]){
    visible.Add((entry,depth));
    if(searching||!True(entry,"folded"))Visit(S(entry,"id"),depth+1);
   }
  }
  Visit("",0);
  if(sections.Count==0){Items(rows,"",false);return;}
  // As in OpenBot: what is outside the folders first, under its own name, and each folder after it. Everything moves by dragging.
  var loose=new StackPanel();
  var title=Muted("Sem pasta",12.5);title.Margin=new Thickness(10,4,0,6);rosterSpots.Add(new(title,"title","",""));
  Items(loose,"",false);
  if(loose.Children.Count>0){var outside=Block(Stack(title,loose));rosterBlocks[""]=outside;rows.Children.Add(outside);}
  else rosterSpots.RemoveAll(s=>s.Element==title);
  foreach(var (folder,depth) in visible){
   var id=S(folder,"id");bool folded=True(folder,"folded")&&!searching;
   var items=new StackPanel{Margin=new Thickness(0,0,0,4)};
   int spots=rosterSpots.Count;
   if(!folded)Items(items,id,Match(folder));
   if(items.Children.Count==0&&searching)continue;
   if(!folded&&items.Children.Count==0&&!children.Contains(id)){var empty=Muted("Arraste agentes ou grupos para cá.",12.5);empty.Margin=new Thickness(12,2,10,8);items.Children.Add(empty);rosterSpots.Add(new(empty,"hint","",id));}
   ContextMenu Actions()=>FolderActions(folder,sections);
   // As in OpenBot: the name in bold, how many items it holds, and the folder on the right, open or closed.
   var name=OneLine(Label(S(folder,"name"),13,true));name.Margin=new Thickness(3,0,0,0);
   int count=Rows(catalog,"placements").Count(p=>S(p,"folder")==id)+children[id].Count();var many=Muted(count==0?"":count.ToString(),12.5);many.Margin=new Thickness(7,0,0,0);many.VerticalAlignment=VerticalAlignment.Center;
   var shut=Symbol(folded||count==0?"folder":"folder-open",16,Tone("Muted"));shut.Margin=new Thickness(8,0,2,0);
   var inside=new DockPanel();DockPanel.SetDock(shut,Dock.Right);inside.Children.Add(shut);inside.Children.Add(Across(name,many));
   var head=Plain(inside,S(folder,"name"),()=>{rosterOpened=folded?id:"";return Organize(new{op="fold",id});});head.Height=32;
   var line=new Border{Child=RosterActions(head,Actions,S(folder,"name")),Tag=id};Draggable(head,line,DragFolder,id);
   var block=Block(Stack(line));block.Tag=id;if(!folded)((StackPanel)block.Child).Children.Add(items);block.Margin=new Thickness(Math.Min(depth,6)*14,0,0,4);rows.Children.Add(block);
   rosterBlocks[id]=block;rosterFolderBlocks.Add(block);rosterSpots.Insert(spots,new(line,"head",id,id));
   // A folder that was just opened shows its rows coming down into place.
   if(rosterOpened==id&&!Smoke&&SystemParameters.ClientAreaAnimation){
    rosterOpened="";var fall=new TranslateTransform(0,-6);items.RenderTransform=fall;items.Opacity=0;
    var time=new Duration(TimeSpan.FromMilliseconds(170));var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
    items.BeginAnimation(OpacityProperty,new DoubleAnimation(1,time){EasingFunction=ease});fall.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,time){EasingFunction=ease});
   }
  }
 }
 // A part of the list that lights up when a row is dragged over it.
 static Border Block(UIElement child)=>new(){Child=child,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),BorderBrush=Brushes.Transparent,Background=Brushes.Transparent,Margin=new Thickness(0,0,0,4)};
 FrameworkElement RosterActions(Button button,Func<ContextMenu> actions,string title)
 {
  var row=new DockPanel{Margin=new Thickness(0,2,0,2),Background=Brushes.Transparent};
  Button more=null!;void Reveal()=>more.Opacity=row.IsMouseOver||row.IsKeyboardFocusWithin||more.Tag is not null?1:0;
  more=RowActions(title,actions,Reveal);more.Margin=new Thickness(4,0,8,0);
  row.MouseEnter+=(_,_)=>Reveal();row.MouseLeave+=(_,_)=>Reveal();row.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();
  more.ContextMenu=actions();row.ContextMenu=more.ContextMenu;DockPanel.SetDock(more,Dock.Right);row.Children.Add(more);
  button.ContextMenu=more.ContextMenu;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  button.Padding=new Thickness(7,6,6,6);row.Children.Add(button);return row;
 }
 Task RenameRosterItem(JsonNode item,bool group)
 {
  var id=S(item,"id");var previous=S(item,"name");
  return Form(group?"Renomear grupo":"Renomear agente",[new("name",group?"Nome do grupo":"Nome do agente",previous)],async values=>{
   var name=values["name"].ToString()!.Trim();
   if(name==previous)return;
   await Organize(new{op=group?"rename":"rename-agent",id,name,previous});
   if(group){
    if(openTeam==id)renameOpenTeam?.Invoke(name);
   }else if(project==S(item,"project_id")){
    var current=project;var fresh=await Workspace("project");
    if(project!=current)return;
    projectData=fresh;
    if(agent==id){
     if(agentDraft!=null&&ProfileOf(id) is {} saved)agentDraft.Original=saved.DeepClone();
     if(agentHeader!=null)agentHeader.Text=name;
     if(prompt?.Parent is Grid field&&field.Children.OfType<TextBlock>().FirstOrDefault() is {} hint)
      hint.Text="Mensagem para "+name;
     PaintChatTitle();paintComposer?.Invoke();PaintPanel();
    }
   }
  },height:300);
 }
 ContextMenu TeamMenu(JsonNode team)
 {
  var id=S(team,"id");var name=S(team,"name");
  var menu=new ContextMenu{MinWidth=210};
  menu.Items.Add(Choice("Editar grupo","team",()=>EditTeam(team),Run));
  menu.Items.Add(new Separator());
  menu.Items.Add(Choice("Renomear grupo","pencil",()=>RenameRosterItem(team,true),Run));
  menu.Items.Add(Choice("Duplicar grupo","copy",async()=>{
   var copy=await Workspace("group",new{op="duplicate",id});
   catalog=await Workspace("projects");updateRoster?.Invoke();
   Told($"“{S(copy,"name")}” criado com os mesmos participantes e histórico vazio.");
  },Run));
  AddPlacement(menu,id);menu.Items.Add(new Separator());
  var remove=Choice("Excluir grupo","trash",async()=>{
   if(InApp.Show(this,"Mover “"+name+"” para Grupos excluídos? Você poderá restaurar o grupo e seu histórico.","Excluir grupo",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   await Organize(new{op="archive",id});if(openTeam==id)await Agents();
  },Run);
  remove.Foreground=Tone("Danger");remove.Icon=Symbol("trash",15,Tone("Danger"));menu.Items.Add(remove);
  return menu;
 }
 FrameworkElement TeamRow(JsonNode team,bool selected)
 {
  var id=S(team,"id");var members=TeamMembers(team);
  var who=string.Join(", ",members.Select(m=>S(m,"name")));
  return RosterRow(team,TeamFace(members),S(team,"latest_preview"),()=>OpenTeam(id),()=>TeamMenu(team),who==""?"Grupo sem agentes":"Grupo · "+who,selected,Tone("Selection"));
 }
 async Task EditTeam(JsonNode? team)
 {
  var bots=Rows(catalog,"bots").ToList();
  if(bots.Count==0){Warn("Crie um agente antes de formar um grupo.");return;}
  var title=team==null?"Criar grupo":"Editar grupo";
  var window=DialogWindow(title,540);
  var name=new TextBox{Text=S(team,"name"),MaxLength=80,MinHeight=38};AutomationProperties.SetName(name,"Nome do grupo");
  var leader=new ComboBox{MinHeight=38,Margin=new Thickness(0)};AutomationProperties.SetName(leader,"Líder");
  var search=SearchBox("Buscar agentes…");var list=new StackPanel();var none=Muted("Nenhum agente com esse nome.",13);none.Margin=new Thickness(4,10,0,6);none.Visibility=Visibility.Collapsed;
  var chosen=Rows(team,"members").Select(n=>n.ToString()).ToHashSet();
  var entries=new List<(CheckBox Box,string Label)>();var count=Muted("",12.5);
  void RefreshLeader(){
   var before=(leader.SelectedItem as ComboBoxItem)?.Tag?.ToString()??S(team,"leader");
   leader.Items.Clear();
   foreach(var bot in bots.Where(b=>chosen.Contains(S(b,"id")))){
    var option=new ComboBoxItem{Tag=S(bot,"id"),Content=S(bot,"name")+" · "+S(bot,"project_name")};leader.Items.Add(option);
    if(S(bot,"id")==before)leader.SelectedItem=option;
   }
   if(leader.SelectedIndex<0&&leader.Items.Count>0)leader.SelectedIndex=0;leader.IsEnabled=leader.Items.Count>0;
   count.Text=chosen.Count==0?"Nenhum escolhido":chosen.Count==1?"1 escolhido":$"{chosen.Count} escolhidos";
  }
  // Each agent with its face, its AI and its project, so two with the same name are told apart.
  foreach(var bot in bots){
   var id=S(bot,"id");var label=S(bot,"name")+" · "+S(bot,"project_name");
   var who=OneLine(Label(S(bot,"name"),13.5));var about=OneLine(Muted(string.Join(" · ",new[]{OptionLabel(S(bot,"provider")),S(bot,"project_name")}.Where(p=>p!="")),12));var words=Stack(who,about);words.Margin=new Thickness(10,0,0,0);words.VerticalAlignment=VerticalAlignment.Center;
   var box=new CheckBox{Content=Across(Avatar(bot,28),words),IsChecked=chosen.Contains(id),Padding=new Thickness(10,0,0,0),Margin=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center};AutomationProperties.SetName(box,label);
   var row=new Border{Child=box,Padding=new Thickness(10,7,10,7),CornerRadius=new CornerRadius(10),Background=Brushes.Transparent};row.MouseEnter+=(_,_)=>row.Background=Tone("Selection");row.MouseLeave+=(_,_)=>row.Background=Brushes.Transparent;
   box.Click+=(_,_)=>{if(box.IsChecked==true)chosen.Add(id);else chosen.Remove(id);RefreshLeader();};
   list.Children.Add(row);entries.Add((box,label));
  }
  RefreshLeader();search.Item2.TextChanged+=(_,_)=>{foreach(var entry in entries)((FrameworkElement)entry.Box.Parent).Visibility=entry.Label.Contains(search.Item2.Text,StringComparison.OrdinalIgnoreCase)?Visibility.Visible:Visibility.Collapsed;none.Visibility=entries.Any(e=>((FrameworkElement)e.Box.Parent).Visibility==Visibility.Visible)?Visibility.Collapsed:Visibility.Visible;};
  var people=new DockPanel();DockPanel.SetDock(count,Dock.Right);count.VerticalAlignment=VerticalAlignment.Bottom;count.Margin=new Thickness(0,0,0,7);people.Children.Add(count);people.Children.Add(FieldHead("Participantes","Quem recebe as mensagens do grupo."));
  var picks=new Border{Child=new ScrollViewer{Content=Stack(list,none),MaxHeight=260,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(4),Margin=new Thickness(0,8,0,18)};
  var body=Stack(FieldHead("Nome do grupo"),name,new Border{Height=18},people,search.Item1,picks,FieldHead("Líder","Responde primeiro e organiza a conversa."),leader);
  var issue=Muted("",13);string saved="";
  var ok=DialogButton("Salvar",main:true);var cancel=DialogButton("Cancelar",cancel:true);
  ok.Click+=async(_,_)=>{
   var members=bots.Select(b=>S(b,"id")).Where(chosen.Contains).ToArray();
   if(name.Text.Trim()==""||members.Length==0){issue.Text="Escolha um nome e pelo menos um agente.";return;}
   ok.IsEnabled=false;
   try{
    var result=await Workspace("group",new{op="save",id=S(team,"id"),name=name.Text,members,leader=(leader.SelectedItem as ComboBoxItem)?.Tag});
    saved=S(result,"id");if(window.IsVisible)window.DialogResult=true;
   }catch(Exception ex){issue.Text=ex.Message;ok.IsEnabled=true;}
  };
  window.Content=(DialogLayout("team",title,"Os participantes recebem o histórico recente do grupo. Cada resposta usa a conta do agente.",body,issue,DialogActions(cancel,ok)));
  window.Shown+=(_,_)=>{name.Focus();formOpened?.Invoke(window);};
  Open(window);if(await window.Answer==true)await OpenTeam(saved);
 }
}
