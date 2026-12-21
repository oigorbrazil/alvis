using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 bool rosterProjects;
 Action? updateRoster;
 async Task Agents()
 {
  if(!LeaveAgentSettings())return;settingsDetail=null;
  catalog=await Workspace("projects");
  if(!Rows(catalog,"workspaces").Any(x=>S(x,"id")==workspace)){workspace=S(Rows(catalog,"workspaces").FirstOrDefault(),"id");catalog=await Workspace("projects");}
  if(!Rows(catalog,"bots").Any()){Vacate();ShowAgentStart(null);RecordPlace();return;} // nothing to list yet: start by making one
  bool projects=rosterProjects;var last=behavior["lastTalk"]?[workspace];string id=S(last,"id");
  try{
   if(Rows(catalog,"groups").Any(t=>S(t,"id")==id))await OpenTeam(id);
   else await OpenAgent(Rows(catalog,"bots").FirstOrDefault(b=>S(b,"id")==id)??Rows(catalog,"bots").MaxBy(b=>Moment(S(b,"latest_updated"))??DateTimeOffset.MinValue)!,S(last,"chat"));
  }catch(IOException e){
   // Whatever happened to this one, the others are still in the list.
   Vacate();Show(SplitPage(Roster(),EmptyPanel("bot","Escolha um agente na lista","Não foi possível abrir o último agente.")));Warn(e.Message);
  }
  if(projects){rosterProjects=true;updateRoster?.Invoke();}
  RecordPlace();
  void Vacate(){generation++;chat="";activeRequest="";messages=null;historyScroll=null;contextOpen=false;}
 }
 // Each profile comes back to what was open in it.
 void RememberTalk(string id,string talk)
 {
  if(behavior["lastTalk"]?[workspace] is {} last&&S(last,"id")==id&&S(last,"chat")==talk)return;
  var all=behavior["lastTalk"]?.DeepClone() as JsonObject??[];all[workspace]=new JsonObject{["id"]=id,["chat"]=talk};Remember("lastTalk",all);
 }
 FrameworkElement Roster(string selected="")
 {
  AssignFaces(Rows(catalog,"bots"));paintComposer?.Invoke();
  var panel=new DockPanel();
  if(selected!=""&&messages is not null){rosterBackButton=ActionButton("Voltar à conversa","back",()=>{agentRosterOpen=false;ArrangeChat();return Task.CompletedTask;});rosterBackButton.Margin=new Thickness(0,0,0,10);DockPanel.SetDock(rosterBackButton,Dock.Top);panel.Children.Add(rosterBackButton);}
  var footer=ProfileFooter();DockPanel.SetDock(footer,Dock.Bottom);panel.Children.Add(footer);
  var tools=new DockPanel{Margin=new Thickness(0,8,0,0)};var add=IconButton("plus",rosterProjects?"Criar projeto":"Criar agente, grupo ou pasta",()=>rosterProjects?CreateProject():Task.CompletedTask,32);
  if(!rosterProjects)add.Click+=(_,_)=>DropEnd(RosterMenu(),add);
  add.Content=Symbol("plus",18,Tone("Surface"));add.Background=Tone("Ink");add.Margin=new Thickness(8,0,0,0);Corner.SetRadius(add,new CornerRadius(17));DockPanel.SetDock(add,Dock.Right);tools.Children.Add(add);
  var (search,input)=SearchBox("Buscar",round:true);tools.Margin=new Thickness(0,0,0,rosterProjects?8:4);tools.Children.Add(search);DockPanel.SetDock(tools,Dock.Top);panel.Children.Add(tools);
  var filter=IconButton("filter","Filtrar conversas",()=>Task.CompletedTask,26);filter.Click+=(_,_)=>DropEnd(RosterFilterMenu(),filter);
  filter.HorizontalAlignment=HorizontalAlignment.Right;filter.Margin=new Thickness(0,0,5,0);Corner.SetRadius(filter,new CornerRadius(13));search.Children.Add(filter);
  var tabs=new StackPanel{Orientation=Orientation.Horizontal};var edit=IconButton("settings","Escolher abas",()=>Task.CompletedTask,28);edit.Content=Symbol("settings",15);edit.Click+=(_,_)=>DropEnd(RosterTabsMenu(),edit);
  var strip=new DockPanel{Height=34};DockPanel.SetDock(edit,Dock.Right);strip.Children.Add(edit);var track=new ScrollViewer{Content=tabs,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};strip.Children.Add(track);
  track.PreviewMouseWheel+=(_,e)=>{if(track.ScrollableWidth<=0)return;track.ScrollToHorizontalOffset(track.HorizontalOffset-e.Delta);e.Handled=true;};
  var views=new Border{Child=strip,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1),Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(views,Dock.Top);panel.Children.Add(views);
  var rows=new StackPanel{Margin=new Thickness(0,0,0,12)};var scroll=new ScrollViewer{Content=rows};
  // The layer over the list holds the copy of a row being dragged.
  var layer=new Canvas{IsHitTestVisible=false};var host=new Grid();host.Children.Add(scroll);host.Children.Add(layer);panel.Children.Add(host);
  scroll.Background=Brushes.Transparent;rosterScroll=scroll;rosterLayer=layer;
  void Populate() {
   // A row being dragged keeps the list as it is; it is drawn again once the row lands.
   if(moving is not null){rosterWaiting=true;return;}
   ((TextBlock)input.Tag).Text=rosterProjects?"Buscar projetos":"Buscar";filter.Visibility=views.Visibility=rosterProjects?Visibility.Collapsed:Visibility.Visible;PaintRosterTabs(tabs);filter.Content=FilterFace(RosterFiltered);AutomationProperties.SetHelpText(filter,RosterFiltered?"Filtro ligado":"");System.Windows.Automation.AutomationProperties.SetName(input,((TextBlock)input.Tag).Text);
   if(chatRail?.Parent is Panel threadParent)threadParent.Children.Remove(chatRail);rows.Children.Clear();
   if(rosterProjects){foreach(var p in Rows(catalog,"projects").Where(p=>!True(p,"personal")&&S(p,"name").Contains(input.Text,StringComparison.OrdinalIgnoreCase)))rows.Children.Add(ProjectRow(p));}
   else {
    PopulateRoster(rows,selected,input.Text.Trim());
    AddHostedRows(rows,selected,input.Text.Trim());
    scroll.ContextMenu=RosterBackground();
   }
   if(rows.Children.Count==0){var empty=(FrameworkElement)(rosterProjects?Muted(input.Text==""?"Nenhum projeto neste perfil. Use + para vincular uma pasta.":"Nenhum resultado."):RosterEmpty(input.Text.Trim()));empty.Margin=new Thickness(9,10,9,0);rows.Children.Add(empty);}
  }
  updateRoster=()=>{AssignFaces(Rows(catalog,"bots"));Populate();paintComposer?.Invoke();};input.TextChanged+=(_,_)=>Populate();Populate();return panel;
 }
 Task CreateProject()=>Form("Adicionar projeto",[new("name","Nome"),new("path","Pasta","",null,true,Hint:"Opcional. Com uma pasta, os agentes do projeto podem ler os arquivos dela.")],async v=>{await Workspace("add-project",v);await Agents();});
 Button ProjectRow(JsonNode p)
 {
  var grid=new Grid{Height=30};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(24)});grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(20)});grid.Children.Add(Symbol("folder",16));var title=Label(S(p,"name"));title.TextTrimming=TextTrimming.CharacterEllipsis;title.TextWrapping=TextWrapping.NoWrap;Grid.SetColumn(title,1);grid.Children.Add(title);var arrow=Symbol("chevron",12);Grid.SetColumn(arrow,2);grid.Children.Add(arrow);var button=Plain(grid,S(p,"name"),()=>ProjectSettings(p));button.Padding=new Thickness(10,5,10,5);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.ToolTip="Pastas e agentes do projeto";return button;
 }
}
