using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
// The conversations of the open agent: pinned first, archived folded at the end.
public partial class MainWindow
{
 bool archivedOpen;
 // The agent can answer more than one conversation; each one that is working carries a dot.
 readonly Dictionary<string,(FrameworkElement Dot,Button Row)> chatDots=new();
 HashSet<string> workingChats=[];
 void UpdateWorking(JsonNode? list)
 {
  workingChats=list is JsonArray ids?ids.Select(i=>i?.ToString()??"").ToHashSet():[];
  foreach(var (id,row) in chatDots){bool on=workingChats.Contains(id);row.Dot.Visibility=on?Visibility.Visible:Visibility.Collapsed;AutomationProperties.SetHelpText(row.Row,on?"Respondendo":"");}
 }
 IEnumerable<JsonNode> AgentChats(bool archived)=>Rows(projectData,"chats").Where(c=>S(c,"agent_id")==agent&&True(c,"archived")==archived);
 void UpdateChatTabs()
 {
  PaintChatTitle();if(chatTabs is null)return;chatTabs.Children.Clear();chatDots.Clear();selectedChatTab=null;
  bool Found(JsonNode c)=>S(c,"title").Contains(agentChatQuery,StringComparison.OrdinalIgnoreCase);
  foreach(var c in AgentChats(false).Where(Found))chatTabs.Children.Add(ChatRow(c));
  var archived=AgentChats(true).Where(Found).ToList();
  if(archived.Count>0){
   // A search or an open archived conversation shows them without another click.
   bool open=archivedOpen||agentChatQuery!=""||archived.Any(c=>S(c,"id")==chat);
   var line=new StackPanel{Orientation=Orientation.Horizontal};line.Children.Add(Symbol(open?"chevron-down":"chevron",11));var label=Muted($"Arquivadas · {archived.Count}",12);label.Margin=new Thickness(7,0,0,0);line.Children.Add(label);
   var toggle=Plain(line,(open?"Recolher":"Mostrar")+" conversas arquivadas",()=>{archivedOpen=!open;UpdateChatTabs();return Task.CompletedTask;});toggle.Padding=new Thickness(10,6,10,6);toggle.HorizontalContentAlignment=HorizontalAlignment.Left;
   chatTabs.Children.Add(toggle);if(open)foreach(var c in archived)chatTabs.Children.Add(ChatRow(c));
  }
  if(chatTabs.Children.Count==0&&agentChatQuery!=""){var none=Muted("Nenhuma conversa encontrada.",12);none.Margin=new Thickness(10,6,10,6);chatTabs.Children.Add(none);}
  RevealSelectedChat();
 }
 Grid ChatRow(JsonNode item)
 {
  var id=S(item,"id");var name=S(item,"title");bool active=id==chat,pinned=True(item,"pinned");
  var title=OneLine(Label(name,13,active));if(!active)title.Foreground=Tone("Muted");
  var content=new DockPanel();var pin=Symbol("pin",12);pin.Margin=new Thickness(6,0,0,0);if(pinned){DockPanel.SetDock(pin,Dock.Right);content.Children.Add(pin);}
  var dot=new System.Windows.Shapes.Ellipse{Width=7,Height=7,Fill=AgentMark(agent),Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,ToolTip="Respondendo",Visibility=workingChats.Contains(id)?Visibility.Visible:Visibility.Collapsed};DockPanel.SetDock(dot,Dock.Left);content.Children.Add(dot);content.Children.Add(title);
  var tab=Plain(content,name+(pinned?", fixada":""),()=>SelectAgentChat(id));tab.ToolTip=name;tab.HorizontalContentAlignment=HorizontalAlignment.Stretch;tab.Padding=new Thickness(10,6,10,6);tab.Background=active?AgentSelection(agent):Brushes.Transparent;if(active)selectedChatTab=tab;chatDots[id]=(dot,tab);AutomationProperties.SetHelpText(tab,workingChats.Contains(id)?"Respondendo":"");
  tab.ContextMenu=ChatMenu(item);
  tab.PreviewKeyDown+=async(_,e)=>{if(Keyboard.Modifiers!=ModifierKeys.None||e.Key is not(Key.F2 or Key.Delete))return;e.Handled=true;if(!e.IsRepeat)await Run(()=>e.Key==Key.F2?RenameChat(item):DeleteChat(item));};
  var more=IconButton("more","Ações da conversa "+name,()=>Task.CompletedTask,22);more.ToolTip="Ações da conversa";more.HorizontalAlignment=HorizontalAlignment.Right;more.Margin=new Thickness(0,0,5,0);
  more.Click+=(_,_)=>{var menu=ChatMenu(item);menu.PlacementTarget=more;menu.IsOpen=true;};
  var row=new Grid();row.Children.Add(tab);row.Children.Add(more);
  void Reveal(){bool shown=row.IsMouseOver||row.IsKeyboardFocusWithin;more.Opacity=shown?1:0;pin.Visibility=shown?Visibility.Collapsed:Visibility.Visible;title.Margin=new Thickness(0,0,shown?22:0,0);}
  row.MouseEnter+=(_,_)=>Reveal();row.MouseLeave+=(_,_)=>Reveal();row.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();return row;
 }
 ContextMenu ChatMenu(JsonNode item)
 {
  var menu=new ContextMenu();bool pinned=True(item,"pinned"),archived=True(item,"archived");
  void Add(string title,Func<Task> action){var entry=new MenuItem{Header=title};AutomationProperties.SetName(entry,title);entry.Click+=async(_,_)=>await Run(action);menu.Items.Add(entry);}
  Add("Renomear",()=>RenameChat(item));
  if(!archived)Add(pinned?"Desafixar":"Fixar no topo",async()=>{await Workspace("pin-chat",new{chat=S(item,"id"),pinned=!pinned});await ReloadChats();});
  Add(archived?"Desarquivar":"Arquivar",()=>archived?ReturnChat(item):ArchiveChat(item));
  menu.Items.Add(new Separator());Add("Excluir conversa",()=>DeleteChat(item));return menu;
 }
 async Task ReloadChats()
 {
  projectData=await Workspace("project");catalog=await Workspace("projects");
  if(updateRoster is not null)updateRoster();UpdateChatTabs();
 }
 Task RenameChat(JsonNode item)=>Form("Renomear conversa",[new("title","Título",S(item,"title"),Hint:"Aparece na lista de conversas e na busca.")],async values=>{
  var title=values["title"].ToString()!.Trim();if(title.Length is 0 or >80)throw new ArgumentException("Escreva um título de até 80 caracteres.");
  await Workspace("rename-chat",new{chat=S(item,"id"),title});await ReloadChats();},"Renomear","",290);
 async Task ReturnChat(JsonNode item){await Workspace("archive-chat",new{chat=S(item,"id"),archived=false});await ReloadChats();}
 Task ArchiveChat(JsonNode item)
 {
  // Undo may come after changing profile or agent.
  var (id,place,home,pinned)=(S(item,"id"),workspace,project,True(item,"pinned"));
  return RemoveChat(item,()=>Workspace("archive-chat",new{chat=id,archived=true}),$"“{S(item,"title")}” foi arquivada.",async()=>{
   await Workspace("archive-chat",new{chat=id,workspace=place,project=home,archived=false});if(pinned)await Workspace("pin-chat",new{chat=id,workspace=place,project=home,pinned=true});});
 }
 Task DeleteChat(JsonNode item)
 {
  var id=S(item,"id");
  return RemoveChat(item,async()=>{await Workspace("trash-chat",new{chat=id});ForgetPlaces(p=>p.Chat==id);},$"“{S(item,"title")}” foi para a Lixeira.",()=>Workspace("restore",new{id}));
 }
 // The open conversation gives way to the latest one; any other leaves the screen and its draft as they are.
 async Task RemoveChat(JsonNode item,Func<Task> remove,string notice,Func<Task> restore)
 {
  var id=S(item,"id");var owner=agent;bool open=chat==id;
  if(open&&!LeaveAgentSettings())return;
  await remove();
  if(open){
   RememberComposer();projectData=await Workspace("project");catalog=await Workspace("projects");
   chat=S(AgentChats(false).MaxBy(c=>S(c,"updated"),StringComparer.Ordinal),"id");if(chat=="")newChatRequest=Guid.NewGuid().ToString();await ChatScreen();
  }else await ReloadChats();
  OfferUndo(notice,async()=>{
   await restore();
   if(messages is null||agent!=owner){await ReloadAgents();return;}
   await ReloadChats();if(open)await SelectAgentChat(id);
  });
 }
}
