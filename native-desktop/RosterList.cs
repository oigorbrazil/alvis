using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Alvis.Native;
// The list of conversations, in the model of OpenBot: tabs and filters on top, and one row for each agent or group.
public partial class MainWindow
{
 static readonly (string Id,string Name)[] rosterKinds=[("all","Todas as conversas"),("agents","Agentes"),("teams","Grupos")];
 static readonly (string Id,string Name)[] rosterOrders=[("manual","Ordem de criação"),("recent","Atividade recente"),("unread","Não lidas primeiro")];
 string rosterTab="all",rosterKind="all",rosterNewsShown="";bool rosterUnread,rosterWorking;
 // A request sent or finished in the open conversation also changes its row.
 string rosterTalk="";bool rosterStale;
 string rosterHeld=""; // just read from "Não lidas": it stays there while it is open, instead of leaving under the pointer
 readonly HashSet<string> rosterFolders=[]; // "" is what sits outside the folders
 bool RosterFiltered=>rosterKind!="all"||rosterUnread||rosterWorking||rosterFolders.Count>0;
 string RosterOrder=>S(behavior,"rosterOrder") is {Length:>0} order?order:"manual";
 HashSet<string> RosterTabsChosen()=>[..(behavior["rosterTabs"] is null?"unread":S(behavior,"rosterTabs")).Split(',',StringSplitOptions.RemoveEmptyEntries)];
 void ClearRosterFilter(){rosterKind="all";rosterUnread=rosterWorking=false;rosterFolders.Clear();}

 IEnumerable<Notice> RosterNotices(string id)=>notices.Where(n=>!n.Read&&S(n.To,"type")=="chat"&&S(n.To,"agent")==id);
 int RosterNews(string id)=>RosterNotices(id).Count();
 // A notice that arrives or is read changes the marks on the faces and the count of the tab.
 void RosterNewsChanged()
 {
  var now=string.Join(',',notices.Where(n=>!n.Read&&S(n.To,"type")=="chat").Select(n=>S(n.To,"agent")).Order(StringComparer.Ordinal));
  if(now==rosterNewsShown)return;rosterNewsShown=now;if(route=="Agentes"&&!rosterProjects)updateRoster?.Invoke();
 }
 // The answer may be in another conversation of this agent: that is the one to open.
 async Task OpenFromRoster(JsonNode bot)
 {
  var news=RosterNotices(S(bot,"id")).ToList();rosterHeld=S(bot,"id");
  if(news.Count==0||news.Any(n=>S(n.To,"id")==S(bot,"latest_chat")))await OpenAgent(bot);else await OpenFoundChat(news[0].To!);
  ReadNotices(OnScreen);
 }

 List<(string Id,string Name)> RosterTabs()
 {
  var chosen=RosterTabsChosen();var tabs=new List<(string,string)>{("all","Todos")};if(chosen.Contains("unread"))tabs.Add(("unread","Não lidas"));
  foreach(var folder in Rows(catalog,"sections"))if(chosen.Contains("folder:"+S(folder,"id")))tabs.Add(("folder:"+S(folder,"id"),S(folder,"name")));
  return tabs;
 }
 void PaintRosterTabs(StackPanel host)
 {
  var tabs=RosterTabs();if(tabs.All(t=>t.Id!=rosterTab))rosterTab="all";host.Children.Clear();
  foreach(var (id,name) in tabs){
   bool on=id==rosterTab;var text=Label(name,13,true);text.TextWrapping=TextWrapping.NoWrap;text.Foreground=on?Tone("Ink"):Tone("Muted");
   var face=new StackPanel{Orientation=Orientation.Horizontal};face.Children.Add(text);
   int news=id=="all"?0:Rows(catalog,"bots").Where(b=>id=="unread"||SectionOf(S(b,"id"))==id[7..]).Count(b=>RosterNews(S(b,"id"))>0);
   if(news>0){var count=NewsCount(news);count.Margin=new Thickness(5,0,0,0);face.Children.Add(count);}
   var tab=Plain(face,name,()=>{rosterTab=id;rosterHeld="";ClearRosterFilter();updateRoster?.Invoke();return Task.CompletedTask;});tab.Padding=new Thickness(7,6,7,6);
   AutomationProperties.SetHelpText(tab,(on?"Aba atual":"")+(news>0?(on?". ":"")+Counted(news,"conversa")+" com novidade":""));
   host.Children.Add(new Border{Child=tab,BorderBrush=on?Tone("Ink"):Brushes.Transparent,BorderThickness=new Thickness(0,0,0,2)});
  }
 }
 static Border NewsCount(int count)=>new(){MinWidth=18,Height=18,Padding=new Thickness(4,0,4,0),CornerRadius=new CornerRadius(9),Background=Tone("Primary"),VerticalAlignment=VerticalAlignment.Center,
  Child=new TextBlock{Text=count>9?"9+":count.ToString(),FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=Tone("PrimaryText"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
 static UIElement FilterFace(bool on)
 {
  var face=new Grid{Width=24,Height=24};face.Children.Add(Symbol("filter",15,on?Tone("Ink"):Tone("Muted")));
  if(on)face.Children.Add(new Border{Width=7,Height=7,CornerRadius=new CornerRadius(4),Background=Tone("Primary"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,2,1,0)});
  return face;
 }
 // Every choice stays on the open menu, so more than one can be combined.
 sealed class ChoiceMenu:ContextMenu
 {
  readonly List<Action> marks=[];readonly Action changed;
  // The look of the app is given to the plain menu, and a kind of its own has to ask for it.
  public ChoiceMenu(Action changed){this.changed=changed;MinWidth=230;SetResourceReference(StyleProperty,typeof(ContextMenu));}
  public void Refresh(){foreach(var mark in marks)mark();}
  public void Add(ItemsControl into,string title,Func<bool> on,Action pick,int? count=null)
  {
   var mark=new Border{Width=17,Height=17,CornerRadius=new CornerRadius(9)};
   var item=new MenuItem{Header=title,Icon=mark,Tag="ring",InputGestureText=count?.ToString()??"",IsCheckable=true,StaysOpenOnClick=true};AutomationProperties.SetName(item,title);
   marks.Add(()=>{bool now=item.IsChecked=on();mark.Background=now?Tone("Ink"):Brushes.Transparent;mark.BorderBrush=Tone("Muted");mark.BorderThickness=new Thickness(now?0:1);mark.Opacity=now?1:.6;mark.Child=now?Symbol("check",11,Tone("Popup")):null;});item.Click+=(_,_)=>{pick();changed();Refresh();};into.Items.Add(item);
  }
  public MenuItem Group(string title,string icon){var item=new MenuItem{Header=title,Icon=Symbol(icon,17)};AutomationProperties.SetName(item,title);Items.Add(item);return item;}
 }
 ContextMenu RosterFilterMenu()
 {
  var menu=new ChoiceMenu(()=>updateRoster?.Invoke());
  var bots=Rows(catalog,"bots").ToList();var teams=Rows(catalog,"groups").ToList();var all=bots.Concat(teams).ToList();
  // The first one brings everything back.
  foreach(var (id,name) in rosterKinds)menu.Add(menu,name,()=>id=="all"?!RosterFiltered:rosterKind==id,()=>{if(id=="all")ClearRosterFilter();else rosterKind=id;},id=="all"?all.Count:id=="agents"?bots.Count:teams.Count);
  menu.Items.Add(new Separator());
  menu.Add(menu,"Não lidas",()=>rosterUnread,()=>rosterUnread=!rosterUnread,all.Count(x=>RosterNews(S(x,"id"))>0));menu.Add(menu,"Trabalhando",()=>rosterWorking,()=>rosterWorking=!rosterWorking,all.Count(x=>True(x,"latest_active")));
  menu.Items.Add(new Separator());
  if(Rows(catalog,"sections").Any()){
   var folders=menu.Group("Pastas","folder");menu.Add(folders,"Todas as pastas",()=>rosterFolders.Count==0,rosterFolders.Clear);
   foreach(var (id,name) in Rows(catalog,"sections").Select(f=>(S(f,"id"),S(f,"name"))).Append(("","Fora das pastas")))menu.Add(folders,name,()=>rosterFolders.Contains(id),()=>{if(!rosterFolders.Remove(id))rosterFolders.Add(id);});
  }
  var order=menu.Group("Ordenar conversas","sort");foreach(var (id,name) in rosterOrders)menu.Add(order,name,()=>RosterOrder==id,()=>Remember("rosterOrder",id));
  menu.Refresh();return menu;
 }
 ContextMenu RosterTabsMenu()
 {
  var menu=new ChoiceMenu(()=>updateRoster?.Invoke());
  void Tab(string id,string name)=>menu.Add(menu,name,()=>RosterTabsChosen().Contains(id),()=>{var chosen=RosterTabsChosen();if(!chosen.Remove(id))chosen.Add(id);Remember("rosterTabs",string.Join(',',chosen));});
  Tab("unread","Não lidas");var folders=Rows(catalog,"sections").ToList();menu.Items.Add(new Separator());
  foreach(var folder in folders)Tab("folder:"+S(folder,"id"),S(folder,"name"));
  if(folders.Count==0)menu.Items.Add(Choice("Criar pasta…","folder",()=>EditSection(null),Run));
  menu.Refresh();return menu;
 }
 bool RosterShows(JsonNode item,bool team,string folder,bool open)
 {
  bool news=RosterNews(S(item,"id"))>0;
  if(rosterTab=="unread"&&!news&&!(open&&S(item,"id")==rosterHeld)||rosterTab.StartsWith("folder:")&&folder!=rosterTab[7..])return false;
  if(rosterKind=="agents"&&team||rosterKind=="teams"&&!team)return false;
  if((rosterUnread||rosterWorking)&&!(rosterUnread&&news||rosterWorking&&True(item,"latest_active")))return false;
  return rosterFolders.Count==0||rosterFolders.Contains(folder);
 }
 UIElement RosterEmpty(string query)
 {
  if(RosterFiltered){
   var clear=Button("Limpar filtros",()=>{ClearRosterFilter();updateRoster?.Invoke();return Task.CompletedTask;});clear.HorizontalAlignment=HorizontalAlignment.Left;clear.Margin=new Thickness(0,12,0,0);
   return Stack(Muted("Nenhuma conversa corresponde a esses filtros."),clear);
  }
  return Muted(query!=""?"Nenhum resultado.":rosterTab=="unread"?"Nenhuma mensagem não lida.":rosterTab!="all"?"Nenhuma conversa nesta pasta.":"Nenhum agente neste perfil ainda.");
 }

 FrameworkElement AgentRow(JsonNode bot,bool selected=false)
 {
  // Without messages the row invites to the first one, instead of repeating the name of the project.
  string project=S(bot,"project_name"),said=new[]{S(bot,"latest_preview"),S(bot,"latest_title")}.FirstOrDefault(x=>x!="")??"";
  var hint=True(bot,"personal")||project==""||project==S(bot,"name")?null:project;
  var face=Avatar(bot,46);
  var row=RosterRow(bot,face,said,()=>OpenFromRoster(bot),()=>AgentMenu(bot),hint,selected,AgentSelection(S(bot,"id")));
  if(face.Child is PetView pet){
   row.MouseEnter+=(_,_)=>pet.Hover(true);
   row.MouseLeave+=(_,_)=>pet.Hover(false);
  }
  return row;
 }
 FrameworkElement RosterRow(JsonNode item,FrameworkElement face,string said,Func<Task> open,Func<ContextMenu> actions,string? hint,bool selected,Brush selection)
 {
  string name=S(item,"name");int news=RosterNews(S(item,"id"));bool working=True(item,"latest_active");
  if(news>0){
   var count=NewsCount(news);count.HorizontalAlignment=HorizontalAlignment.Right;count.VerticalAlignment=VerticalAlignment.Bottom;count.Margin=new Thickness(0,0,-5,-4);
   var both=new Grid{Width=46,Height=46};both.Children.Add(face);both.Children.Add(count);face=both;
  }
  var time=Muted(ShortTime(S(item,"latest_updated")),12.5);time.Margin=new Thickness(8,0,0,0);
  var head=new DockPanel();DockPanel.SetDock(time,Dock.Right);head.Children.Add(time);head.Children.Add(OneLine(Label(name,15,true)));
  var preview=OneLine(Muted(working?"Trabalhando…":said!=""?said:"Iniciar conversa",13.5));preview.Margin=new Thickness(0,2,0,0);if(working||news>0)preview.Foreground=Tone("Ink");
  var labels=Stack(head,preview);labels.VerticalAlignment=VerticalAlignment.Center;labels.Margin=new Thickness(10,0,0,0);
  var line=new DockPanel();DockPanel.SetDock(face,Dock.Left);line.Children.Add(face);line.Children.Add(labels);
  var button=Plain(line,name,open);button.Height=62;button.Padding=new Thickness(8);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(button,new CornerRadius(10));
  if(selected)button.Background=selection;button.ToolTip=hint;button.ContextMenu=actions();AutomationProperties.SetHelpText(button,(news>0?Counted(news,"conversa")+" com novidade. ":"")+preview.Text);
  // The actions take the place of the time only under the mouse or the keyboard, and stay while their menu is open.
  var row=new Grid{Margin=new Thickness(0,0,0,4)};var under=new SolidColorBrush(Tone("Ink").Color){Opacity=.055};Button more=null!;
  if(S(item,"id")!="")Draggable(button,row,DragItem,S(item,"id"));
  more=RowActions(name,actions,Reveal);more.ContextMenu=button.ContextMenu;more.HorizontalAlignment=HorizontalAlignment.Right;more.VerticalAlignment=VerticalAlignment.Center;more.Margin=new Thickness(0,0,8,0);
  row.Children.Add(button);row.Children.Add(more);
  void Reveal()
  {
   bool shown=row.IsMouseOver||row.IsKeyboardFocusWithin||more.Tag is not null;more.Opacity=shown?1:0;time.Opacity=shown?0:1;labels.Margin=new Thickness(10,0,shown?34:0,0);
   // The row stays lit with the pointer on the dots, which are beside it and not in it.
   if(!selected)button.Background=shown&&!button.IsMouseOver&&(more.IsMouseOver||more.Tag is not null)?under:Brushes.Transparent;
  }
  more.MouseEnter+=(_,_)=>Reveal();more.MouseLeave+=(_,_)=>Reveal();button.MouseEnter+=(_,_)=>Reveal();button.MouseLeave+=(_,_)=>Reveal();
  row.MouseEnter+=(_,_)=>Reveal();row.MouseLeave+=(_,_)=>Reveal();row.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();return row;
 }
 // The three dots of a row. They carry their menu while it is open.
 Button RowActions(string name,Func<ContextMenu> actions,Action changed)
 {
  var more=IconButton("more","Ações de "+name,()=>Task.CompletedTask,28);more.Content=Symbol("more",18,Tone("Ink"));more.ToolTip=null;Corner.SetRadius(more,new CornerRadius(8));
  more.Click+=(_,_)=>{var menu=actions();more.Tag=menu;more.Background=Tone("Selection");menu.Closed+=(_,_)=>{if(more.Tag!=menu)return;more.Tag=null;more.Background=Brushes.Transparent;changed();};DropEnd(menu,more);changed();};
  return more;
 }
 // Two of its members together, with the leader in front.
 FrameworkElement TeamFace(List<JsonNode> members)
 {
  var both=new Grid{Width=46,Height=46};
  if(members.Count==0){both.Children.Add(new Border{CornerRadius=new CornerRadius(14),Background=Tone("Selection"),Child=Symbol("team",22,Tone("Ink"))});return both;}
  if(members.Count==1){both.Children.Add(Avatar(members[0],46));return both;}
  var back=Avatar(members[1],30);back.HorizontalAlignment=HorizontalAlignment.Left;back.VerticalAlignment=VerticalAlignment.Top;both.Children.Add(back);
  both.Children.Add(new Border{Child=Avatar(members[0],30),Background=Tone("Pane"),CornerRadius=new CornerRadius(11),Padding=new Thickness(2),Margin=new Thickness(0,0,-2,-2),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom});
  return both;
 }
}
