using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpusAgent.Native;
public partial class MainWindow
{
 TextBlock? chatAgentTitle;
 bool agentRosterOpen;
 Button? rosterBackButton;
 string agentChatQuery="";
 ContextMenu AgentMenu(JsonNode bot)
 {
  var menu=new ContextMenu();
  void Add(string title,Func<Task> action){var item=new MenuItem{Header=title};System.Windows.Automation.AutomationProperties.SetName(item,title);item.Click+=async(_,_)=>await Run(action);menu.Items.Add(item);}
  async Task Select(){if(S(bot,"id")!=agent||messages is null)await OpenAgent(bot);}
  async Task Settings(string section){await Select();if(S(bot,"id")==agent&&messages is not null)await OpenAgentSettings(section);}
  Add("Nova conversa",async()=>{await Select();if(S(bot,"id")==agent)await NewAgentChat();});
  menu.Items.Add(new Separator());
  Add("Configurações do agente",()=>Settings("agent"));
  Add("Conhecimento e histórico",()=>Settings("knowledge"));
  Add("Contexto .md",()=>Settings("context"));
  Add("Pastas e permissões",()=>Settings("access"));
  Add("Uso restante",()=>Settings("usage"));
  if(S(bot,"id")==agent&&chat!=""){
   menu.Items.Add(new Separator());Add("Checkpoint da conversa",Checkpoint);
   Add("Arquivos alterados e diff",async()=>{var review=await Workspace("review",new{folder=(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??""});ReadDocument("Revisão do projeto",S(review,"status")+"\n"+S(review,"diff"));});
   Add(completed?"Reabrir tarefa":"Concluir tarefa",async()=>{await Workspace("task-status",new{chat,closed=!completed});await RefreshChat();});
  }
  return menu;
 }
 async Task NewAgentChat(){if(!LeaveAgentSettings())return;RememberComposer();agentRosterOpen=false;chat="";newChatRequest=Guid.NewGuid().ToString();activeRequest="";await ChatScreen();}
 async Task SelectAgentChat(string identity){if(!LeaveAgentSettings())return;RememberComposer();agentRosterOpen=false;chat=identity;await ChatScreen();}
 UIElement ThreadList()
 {
  var panel=new StackPanel{Margin=new Thickness(26,2,0,12)};
  var create=IconButton("plus","Novo chat",NewAgentChat,26);var heading=new DockPanel{Margin=new Thickness(10,0,4,2)};DockPanel.SetDock(create,Dock.Right);heading.Children.Add(create);heading.Children.Add(Muted("Conversas",12));panel.Children.Add(heading);
  if(agentChatQuery!=""||Rows(projectData,"chats").Count(x=>S(x,"agent_id")==agent)>8){var (search,input)=SearchBox("Buscar conversas...");search.Margin=new Thickness(0,2,0,6);input.Text=agentChatQuery;input.TextChanged+=(_,_)=>{agentChatQuery=input.Text;UpdateChatTabs();};panel.Children.Add(search);}
  if(chatRail!.Parent is Panel parent)parent.Children.Remove(chatRail);panel.Children.Add(chatRail);return panel;
 }
 Button ProfilePicker()
 {
  var current=Rows(catalog,"workspaces").FirstOrDefault(w=>S(w,"id")==workspace);
  var line=new StackPanel{Orientation=Orientation.Horizontal};var name=OneLine(Label(S(current,"name"),15,true));name.MaxWidth=190;line.Children.Add(name);var arrow=Symbol("chevron-down",13);arrow.Margin=new Thickness(6,1,0,0);line.Children.Add(arrow);
  var button=Plain(line,"Perfil · "+S(current,"name"),()=>Task.CompletedTask);button.Padding=new Thickness(9,6,9,6);button.HorizontalAlignment=HorizontalAlignment.Left;button.ToolTip="Trocar de perfil";
  button.Click+=(_,_)=>{
   var menu=new ContextMenu();
   void Add(string title,Func<Task> action){var item=new MenuItem{Header=title};item.Click+=async(_,_)=>await Run(action);menu.Items.Add(item);}
   foreach(var item in Rows(catalog,"workspaces")){var entry=new MenuItem{Header=S(item,"name"),IsChecked=S(item,"id")==workspace};entry.Click+=async(_,_)=>await Run(()=>SelectProfile(S(item,"id")));menu.Items.Add(entry);}
   menu.Items.Add(new Separator());
   Add("Novo perfil",()=>Form("Novo perfil",[new("name","Nome")],async v=>{var result=await Workspace("add-workspace",v);await SelectProfile(S(result,"id"));}));
   Add("Renomear perfil",()=>Form("Renomear perfil",[new("name","Nome",S(current,"name"))],async v=>{await Workspace("rename-workspace",v);if(LeaveAgentSettings()){RememberComposer();await Agents();}}));
   menu.PlacementTarget=button;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;
  };return button;
 }
 async Task SelectProfile(string identity)
 {
  if(!LeaveAgentSettings())return;RememberComposer();workspace=identity;
  Directory.CreateDirectory(Path.GetDirectoryName(preferences)!);await File.WriteAllTextAsync(preferences,new JsonObject{["workspace"]=workspace}.ToJsonString());
  await Agents();
 }
 void BuildAgentSettingsPane()
 {
  var panel=new DockPanel();var heading=new DockPanel();var close=IconButton("close","Fechar configurações do agente",CloseAgentSettings,30);DockPanel.SetDock(close,Dock.Right);heading.Children.Add(close);heading.Children.Add(Label("Configurações do agente",15,true));heading.Margin=new Thickness(0,0,0,14);DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);
  var sections=new WrapPanel{Margin=new Thickness(0,0,0,14)};foreach(var entry in agentSettingsSections){var tab=Button(entry.Name,()=>OpenAgentSettings(entry.Id));tab.FontSize=12;tab.Padding=new Thickness(9,5,9,5);tab.Margin=new Thickness(0,0,2,4);tab.BorderThickness=new Thickness(0);tab.Background=entry.Id==settingsSection?Tone("Selection"):Brushes.Transparent;tab.Foreground=entry.Id==settingsSection?Tone("Ink"):Tone("Muted");sections.Children.Add(tab);}DockPanel.SetDock(sections,Dock.Top);panel.Children.Add(sections);
  settingsDetail=new ContentControl();panel.Children.Add(settingsDetail);
  contextPane!.Content=new Border{Child=panel,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1,0,0,0),Padding=new Thickness(20,12,16,0)};contextOpen=true;ArrangeChat();
 }
}
