using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ExercisePermissions(string originalAgent,string originalChat)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  ComboBox Box(string name)=>Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)==name);
  async Task<string?> Pick(string name,string mode){await Idle();var box=Box(name);box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==mode);await Idle();return lastActionError;}
  string Saved(System.Text.Json.Nodes.JsonNode data)=>S(Rows(data,"agents").Single(a=>S(a,"id")==originalAgent),"approval");
  // The conversation was left with its own permission chosen: a later decision here replaces it.
  await ShowConversation(originalAgent,originalChat);write!.IsChecked=true;
  var first=await Workspace("permissions");var name="Permissão de "+S(Rows(first,"agents").Single(a=>S(a,"id")==originalAgent),"name");
  try{
   await Navigate("Voz");await VoicePage("access");await Idle();await Screenshot("--permissions-screenshot");
   Check(Descendants<ComboBox>(root).Count(b=>AutomationProperties.GetName(b).StartsWith("Permissão de "))==Rows(first,"agents").Count(),"Faltam agentes na lista de permissões.");
   Check(await Pick(name,"auto") is null&&Saved(await Workspace("permissions"))=="auto","A permissão do agente não foi guardada.");
   Check(await Pick(name,"ask") is null&&Saved(await Workspace("permissions"))=="ask","O agente não voltou para somente leitura.");
   await ShowConversation(originalAgent,originalChat);await Idle();Check(chat==originalChat&&write!.IsChecked==false,"A conversa aberta manteve a permissão antiga.");
  }finally{
   await Workspace("permissions",new{agent=originalAgent,approval=Saved(first)});lastActionError=null;
  }
  await ShowConversation(originalAgent,originalChat);
 }
}
