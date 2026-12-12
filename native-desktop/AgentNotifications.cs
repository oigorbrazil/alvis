using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using System.Windows.Input;
using Forms=System.Windows.Forms;

namespace OpusAgent.Native;
public partial class MainWindow
{
 readonly Dictionary<string,string> knownActivity=new();
 DateTime nextActivityPoll=DateTime.MinValue;
 bool activityBaseline;
 Forms.NotifyIcon? notificationIcon;
 System.Drawing.Icon? notificationImage;
 static string NotificationPreferences=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Opus Agent","notifications.json");
 static bool NotificationsEnabled(){try{return JsonNode.Parse(File.ReadAllText(NotificationPreferences))?["enabled"]?.ToString()!="false";}catch(Exception e)when(e is IOException or System.Text.Json.JsonException){return true;}}
 static void SaveNotifications(bool enabled){Directory.CreateDirectory(Path.GetDirectoryName(NotificationPreferences)!);File.WriteAllText(NotificationPreferences,new JsonObject{["enabled"]=enabled}.ToJsonString());}
 async Task PollAgentNotifications()
 {
  if(args.Contains("--smoke")||DateTime.UtcNow<nextActivityPoll)return;
  nextActivityPoll=DateTime.UtcNow.AddSeconds(8);
  var data=await api.Call("/api/agent-workspace",new{action="activity"});
  bool changed=false;
  foreach(var item in Rows(data,"activities")){
   var id=S(item,"id");var state=S(item,"state");knownActivity.TryGetValue(id,out var previous);knownActivity[id]=state;changed|=previous!=state;
   if(!activityBaseline||previous==state||IsActive||OwnedWindows.Cast<System.Windows.Window>().Any(w=>w.IsActive)||!NotificationsEnabled())continue;
   if(state is not("succeeded" or "failed" or "needs_input"))continue;
   if(previous is null&&(!DateTimeOffset.TryParse(S(item,"created"),out var created)||created.UtcDateTime<DateTime.UtcNow.AddMinutes(-1)))continue;
   if(notificationIcon is null){notificationImage=Environment.ProcessPath is string executable?System.Drawing.Icon.ExtractAssociatedIcon(executable):null;notificationIcon=new Forms.NotifyIcon{Text="Opus Agent",Icon=notificationImage??System.Drawing.SystemIcons.Application,Visible=true};notificationIcon.BalloonTipClicked+=(_,_)=>{Show();if(WindowState==System.Windows.WindowState.Minimized)WindowState=System.Windows.WindowState.Normal;Activate();};}
   notificationIcon.ShowBalloonTip(5000,S(item,"agent_name"),StateName(state),state=="failed"?Forms.ToolTipIcon.Warning:Forms.ToolTipIcon.Info);
  }
  if(changed&&activityBaseline)await RefreshRoster();
  activityBaseline=true;
 }
 // Previews and the "Trabalhando…" state follow the agents. Typing in the side list is never interrupted.
 async Task RefreshRoster()
 {
  if(route!="Agentes"||operations>0||Keyboard.FocusedElement is TextBox field&&field!=prompt)return;
  var epoch=generation;var profile=workspace;var latest=await Workspace("projects");
  if(epoch!=generation||profile!=workspace||route!="Agentes")return;
  catalog=latest;updateRoster?.Invoke();
 }
}
