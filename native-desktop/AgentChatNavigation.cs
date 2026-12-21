using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 bool agentRosterOpen;
 Button? rosterBackButton;
 string agentChatQuery="";
 ContextMenu AgentMenu(JsonNode bot)
 {
  var menu=new ContextMenu{MinWidth=210};string id=S(bot,"id");
  MenuItem Add(ItemsControl into,string icon,string title,Func<Task> action){var item=Choice(title,icon,action,Run);into.Items.Add(item);return item;}
  async Task<bool> Select(){if(id!=agent||messages is null)await OpenAgent(bot);return id==agent&&messages is not null;}
  if(RosterNews(id)>0){Add(menu,"check","Marcar como lida",()=>{ReadNotices(n=>S(n.To,"type")=="chat"&&S(n.To,"agent")==id);return Task.CompletedTask;});menu.Items.Add(new Separator());}
  Add(menu,"split-chat","Repartir chat",async()=>{if(await Select()){agentRosterOpen=false;AddSplit();}});
  Add(menu,"plus","Nova conversa",async()=>{if(await Select())await NewAgentChat();});
  Add(menu,"clock","Histórico anterior",async()=>{await Select();showPrevious=!showPrevious;agentRosterOpen=true;updateRoster?.Invoke();ArrangeChat();});
  if(id==agent&&chat!=""){
   var talk=new MenuItem{Header="Esta conversa",Icon=Symbol("chat",15)};System.Windows.Automation.AutomationProperties.SetName(talk,"Esta conversa");menu.Items.Add(talk);
   Add(talk,"check",completed?"Reabrir tarefa":"Concluir tarefa",async()=>{await Workspace("task-status",new{chat,closed=!completed});await RefreshChat();});
   Add(talk,"file","Arquivos alterados",()=>ReviewChanges());Add(talk,"pin","Checkpoint",Checkpoint);
  }
  menu.Items.Add(new Separator());
  Add(menu,"sparkles","Evoluir",async()=>{if(await Select())await OpenGrowth();});
  menu.Items.Add(new Separator());
  Add(menu,"settings","Configurações do agente",async()=>{if(await Select())await OpenAgentSettings();});
  Add(menu,"pencil","Renomear agente",()=>RenameRosterItem(bot,false));
  Add(menu,"copy","Duplicar agente",()=>DuplicateAgent(bot));AddPlacement(menu,id);
  menu.Items.Add(MachineDestinations("Transferir para outra máquina",pc=>TransferHosted(bot,pc)));
  if(True(bot,"transferred"))Add(menu,"clock","Conversas transferidas",async()=>{var data=await Workspace("machine-export",new{project=S(bot,"project_id"),agent=id,historyOnly=true});ReadDocument("Conversas transferidas",S(data,"history"));});
  menu.Items.Add(new Separator());var gone=Add(menu,"trash","Excluir agente",()=>DeleteAgent(bot));gone.Icon=Symbol("trash",15,Tone("Danger"));gone.Foreground=Tone("Danger");
  return menu;
 }
 async Task ReviewChanges(string path="")
 {
  var review=await Workspace("review",new{folder=(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"",path});
  if(path=="")ReadDocument("Revisão do projeto",S(review,"status")+"\n"+S(review,"diff"));else ReadDocument("Revisão de "+path.Split('/')[^1],S(review,"diff"),path);
 }
 bool showPrevious;
 async Task SelectAgentChat(string identity){if(!LeaveAgentSettings())return;RememberComposer();agentRosterOpen=false;chat=identity;await ChatScreen();}
 UIElement ThreadList()
 {
  var panel=new StackPanel{Margin=new Thickness(26,2,0,12)};
  panel.Children.Add(Muted("Histórico anterior",12));
  if(agentChatQuery!=""||Rows(projectData,"chats").Count(x=>S(x,"agent_id")==agent)>8){var (search,input)=SearchBox("Buscar no histórico...");search.Margin=new Thickness(0,2,0,6);input.Text=agentChatQuery;input.TextChanged+=(_,_)=>{agentChatQuery=input.Text;UpdateChatTabs();};panel.Children.Add(search);}
  if(chatRail!.Parent is Panel parent)parent.Children.Remove(chatRail);panel.Children.Add(chatRail);return panel;
 }
}
