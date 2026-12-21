using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Alvis.Native;
// How the app starts, stays open and keeps this computer awake. Everything is off until the person turns it on.
public partial class MainWindow
{
 static readonly string[] restorable=["Início","Agentes","Anotações","Second Brain","Automações","Tarefas","Voz"];
 string behaviorFile=Path.Combine(AppFolder.Home,"behavior.json");
 JsonObject behavior=new();
 bool quitting,awake,connectionLost;
 DateTime nextAwakeCheck=DateTime.MinValue,nextReconnect=DateTime.MinValue;
 bool Smoke=>args.Contains("--smoke");
 bool Prefers(string key)=>True(behavior,key);
 void LoadBehavior(){try{behavior=JsonNode.Parse(File.ReadAllText(behaviorFile)) as JsonObject??new();}catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){behavior=new();}}
 void SaveBehavior(string key,JsonNode? value)
 {
  var next=(JsonObject)behavior.DeepClone();next[key]=value;Directory.CreateDirectory(Path.GetDirectoryName(behaviorFile)!);
  var draft=behaviorFile+".new";File.WriteAllText(draft,next.ToJsonString());File.Move(draft,behaviorFile,true);behavior=next;
 }

 // Checked and Unchecked also answer a screen reader, which switches the box without a click.
 CheckBox Option(string title,string detail,bool on,Func<bool,Task> change)
 {
  var text=Muted(detail,13.5);text.Margin=new Thickness(0,4,0,0);bool undoing=false;
  var box=new CheckBox{Style=SwitchStyle,Content=Stack(Label(title,14),text),IsChecked=on,Margin=new Thickness(0),Padding=new Thickness(0,12,0,12),BorderThickness=new Thickness(0,0,0,1)};AutomationProperties.SetName(box,title);AutomationProperties.SetHelpText(box,detail);
  async void Apply(object _,RoutedEventArgs __){if(undoing)return;await Run(async()=>{try{await change(box.IsChecked==true);Told(title+(box.IsChecked==true?": ligado.":": desligado."));}catch{undoing=true;box.IsChecked=!box.IsChecked;undoing=false;throw;}});}
  box.Checked+=Apply;box.Unchecked+=Apply;return box;
 }
 UIElement BehaviorOptions()
 {
  Task Keep(string key,bool on){SaveBehavior(key,on);return Task.CompletedTask;}
  var start=SettingGroup("Abrir e fechar",Stack(
   Option("Abrir com o Windows","O Alvis inicia sem abrir a janela quando você entra no computador.",StartupEntry.Enabled(),on=>{StartupEntry.Set(on);return Task.CompletedTask;}),
   Option("Continuar em segundo plano","Ao fechar a janela, o aplicativo fica ao lado do relógio. Para encerrar, use Sair no ícone ou no menu.",Prefers("background"),on=>{SaveBehavior("background",on);ArrangeTray();return Task.CompletedTask;}),
   Option("Reabrir onde parei","Volta ao último agente e à última conversa ao abrir o aplicativo.",Prefers("reopen"),async on=>{await Keep("reopen",on);if(on)RememberPlace();})));
  var work=SettingGroup("Workflows",Stack(
   Option("Ligar o agendador automaticamente","Liga quando o aplicativo abre ou quando você ativa um workflow.",Prefers("scheduler"),async on=>{await Keep("scheduler",on);await EnsureScheduler();}),
   Option("Manter o computador acordado","Só na tomada, com o aplicativo aberto, o agendador ligado e um workflow com horário. A tela pode apagar.",Prefers("awake"),async on=>{await Keep("awake",on);nextAwakeCheck=DateTime.MinValue;await CheckAwake();})));
  return Stack(start,work);
 }

 Forms.NotifyIcon Tray()
 {
  if(notificationIcon is not null)return notificationIcon;
  notificationImage=Environment.ProcessPath is string executable?System.Drawing.Icon.ExtractAssociatedIcon(executable):null;
  var menu=new Forms.ContextMenuStrip();FillTrayMenu(menu);menu.Opening+=(_,_)=>FillTrayMenu(menu);
  notificationIcon=new Forms.NotifyIcon{Text=TrayText,Icon=notificationImage??System.Drawing.SystemIcons.Application,ContextMenuStrip=menu,Visible=true};
  notificationIcon.BalloonTipClicked+=(_,_)=>Reveal();notificationIcon.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Reveal();};
  return notificationIcon;
 }
 void FillTrayMenu(Forms.ContextMenuStrip menu)
 {
  menu.Items.Clear();void Add(string title,Action action)=>menu.Items.Add(title,null,(_,_)=>action());int unread=UnreadNotices;
  Add("Abrir Alvis",Reveal);Add(unread==0?"Ver avisos":$"Ver avisos ({unread})",()=>{Reveal();if(!NoticesOpen)OpenNotices();});
  menu.Items.Add(new Forms.ToolStripSeparator());
  if(SilencedUntil is DateTime until)Add($"Voltar a avisar (em silêncio até {Clock(until)})",async()=>await Silence(null));
  else{Add("Silenciar por 1 hora",async()=>await Silence(SilenceEnd("1")));Add("Silenciar até amanhã às 8h",async()=>await Silence(SilenceEnd("tomorrow")));}
  menu.Items.Add(new Forms.ToolStripSeparator());Add("Sair",Quit);
 }
 void RemoveTray(){notificationIcon?.ContextMenuStrip?.Dispose();notificationIcon?.Dispose();notificationImage?.Dispose();notificationIcon=null;notificationImage=null;}
 void ArrangeTray(){if(Prefers("background"))Tray();else RemoveTray();}
 internal void Reveal()
 {
  ShowInTaskbar=true;Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();
 }
 internal void Conceal()
 {
  var icon=Tray();Hide();if(Prefers("explained")||Smoke)return;
  icon.ShowBalloonTip(5000,"O Alvis continua aberto","Clique no ícone ao lado do relógio para voltar. Para encerrar, escolha Sair.",Forms.ToolTipIcon.Info);
  try{SaveBehavior("explained",true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
 internal void Quit(){if(!IsVisible&&NoteDirty)Reveal();quitting=true;Close();}
 // A newer version was opened. This one only gives way if nobody would lose sight of it or of unfinished text.
 internal void GiveWay(){if(!IsVisible&&!NoteDirty&&agentDraft?.Dirty!=true&&drafts.Values.All(string.IsNullOrWhiteSpace)&&attachmentDrafts.Values.All(files=>files.Count==0)&&heldTask is null&&string.IsNullOrWhiteSpace(taskDraft)&&taskFiles.Count==0&&taskReplies.Values.All(r=>string.IsNullOrWhiteSpace(r.Text)))Quit();}
 internal void LetGo(){endingSession=true;quitting=true;}
 enum AfterWave { None, Hide, Exit }
 AfterWave afterWave;
 bool endingSession;
 OpeningScreen? farewell;
 // Defer only a visible, user-initiated close. Keep shutdown and hidden tray exits immediate.
 bool WaveBeforeClosing(AfterWave action)
 {
  if(afterWave!=AfterWave.None||endingSession||starting||!IsVisible||WindowState==WindowState.Minimized||
     !SystemParameters.ClientAreaAnimation||Dispatcher.HasShutdownStarted||Smoke&&!testingFarewell)return false;
  var pet=new PetView(AssistantLook,()=>PetMood.Idle){Farewell=true,Greet=true};
  var view=farewell=new OpeningScreen(pet,"Até logo!");
  Panel.SetZIndex(view,int.MaxValue);stage.Children.Add(view);
  SetShellReady(false);CoverSite();
  _=CompleteAfterWave(view,action);
  return true;
 }
 async Task CompleteAfterWave(OpeningScreen view,AfterWave action)
 {
  // Return from Closing first. The second Close follows the normal tray/save path.
  await Task.Delay(PetView.FarewellMs);
  if(!IsLoaded||endingSession||farewell!=view)return;
  afterWave=action;
  try{Close();}
  finally{
   afterWave=AfterWave.None;
   farewell=null;stage.Children.Remove(view);
   if(IsLoaded){SetShellReady(true);CoverSite();}
  }
 }
 internal bool StartsHidden=>args.Contains("--background");
 internal bool StaysInBackground=>Prefers("background");
 void UseBehavior()
 {
  if(RunningCopy.TestFile(args) is string file){behaviorFile=file;notificationFile=Path.Combine(Path.GetDirectoryName(file)!,"notifications.json");}
  // A check never writes over the choices of the person who runs it.
  else if(Smoke){var trial=Path.Combine(Path.GetTempPath(),"alvis-smoke-"+Guid.NewGuid().ToString("N"));behaviorFile=Path.Combine(trial,"behavior.json");Closed+=(_,_)=>{try{Directory.Delete(trial,true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}};}
  if(!Smoke){LoadBehavior();LoadNotices();}
  Closing+=(_,e)=>{
   if(farewell!=null&&!endingSession){
    if(afterWave==AfterWave.None){e.Cancel=true;return;}
    // Discard/save prompts were already accepted. A tray close upgraded to Quit
    // still goes through those checks below because it never asked them.
    if(afterWave==AfterWave.Exit){RememberPlace();return;}
   }
   if(!quitting&&StaysInBackground){e.Cancel=true;if(!WaveBeforeClosing(AfterWave.Hide))Conceal();return;}
   if(notebook?.Pending==true){e.Cancel=true;_=CloseAfterNote();return;}
   if(NoteDirty&&!LeaveNote()||!LeaveAgentSettings()){e.Cancel=true;quitting=false;return;}
   // A task still in its pause goes before the app does.
   if(heldTask is not null){e.Cancel=true;_=CloseAfterTask();return;}
   if(FlowDirty){e.Cancel=true;_=CloseAfterFlow();return;}
   if(!endingSession&&splits.Count>0){e.Cancel=true;_=ExitWithSplits();return;}
   if(WaveBeforeClosing(AfterWave.Exit)){e.Cancel=true;return;}
   RememberPlace();
  };
  Closed+=(_,_)=>{KeepAwake(false);RemoveTray();SaveNotices();cardStack?.Close();pcControl?.Dispose();var pcNotice=pcWindow;pcWindow=null;pcNotice?.Close();};
  // The last letters typed on the board wait a moment before they are saved.
  async Task CloseAfterNote(){await Task.Yield();if(await LeaveNotebook())Close();else{quitting=false;Reveal();}}
  async Task CloseAfterFlow(){try{await SaveFlow();Close();}catch(Exception e)when(Expected(e)){flowKept=flowChange;quitting=false;Reveal();Warn("As últimas mudanças do workflow não foram salvas. "+e.Message);}}
  async Task CloseAfterTask(){if(await SendHeld())Close();else{quitting=false;Reveal();await Run(()=>Navigate("Tarefas"));}}
  if(!StartsHidden||Smoke){if(!Smoke)ArrangeTray();return;}
  WindowState=WindowState.Minimized;ShowActivated=false;ShowInTaskbar=!StaysInBackground;ArrangeTray();
  Loaded+=(_,_)=>{if(StaysInBackground)Hide();};
 }

 // Settings are a detour: coming back there would not be where the work stopped.
 void RememberPlace()
 {
  if(!Prefers("reopen")||!restorable.Contains(route))return;var here=Here();
  var saved=new JsonObject{["route"]=here.Route,["workspace"]=here.Workspace,["project"]=here.Project,["agent"]=here.Agent,["chat"]=here.Chat};
  if(behavior["place"]?.ToJsonString()==saved.ToJsonString())return;
  try{SaveBehavior("place",saved);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
 async Task Reopen()
 {
  if(!Prefers("reopen")||behavior["place"] is not JsonObject saved||!restorable.Contains(S(saved,"route")))return;
  var target=new Place(S(saved,"route"),S(saved,"workspace"),S(saved,"project"),S(saved,"agent"),S(saved,"chat"),"");
  if(target.Route=="Início"&&route=="Início")return;
  if(target.Route!="Agentes"){await Navigate(target.Route);return;}
  // The profile chosen last wins, and a deleted agent or conversation leaves the usual first page.
  if(target.Agent==""){await Navigate("Agentes");return;}
  if(target.Workspace!=workspace||!Rows(catalog,"bots").Any(b=>S(b,"id")==target.Agent))return;
  var first=project;project=target.Project;
  try{projectData=await Workspace("project");}catch(IOException){project=first;return;}
  var known=Rows(projectData,"chats").Any(c=>S(c,"id")==target.Chat);
  await ShowConversation(target.Agent,known?target.Chat:"");RecordPlace();
 }

 // Context7 comes ready: once per client, on the first open where the client and Node are there. A setup already present is left as it is.
 async Task DefaultContext7(){try{await api.Call("/api/integrations/context7",new{action="default"});}catch(Exception e)when(e is System.IO.IOException or System.Net.Http.HttpRequestException or TaskCanceledException){}}
 static bool WaitsForTime(JsonNode data)=>Rows(data,"automations").Any(a=>True(a,"enabled"))||Whole(data,"workflows")>0;
 async Task EnsureScheduler()
 {
  if(!Prefers("scheduler"))return;var data=await api.Call("/api/automations");
  if(!True(data,"running")&&WaitsForTime(data))await api.Call("/api/automations",new{action="start-scheduler"});
 }
 // The workflow is already saved here: an error would invite saving it twice, and the board shows the scheduler off.
 async Task FollowSavedFlow(){try{await EnsureScheduler();}catch(IOException){}}
 async Task CheckAwake()
 {
  if(DateTime.UtcNow<nextAwakeCheck)return;nextAwakeCheck=DateTime.UtcNow.AddSeconds(30);
  if(!Prefers("awake")||Forms.SystemInformation.PowerStatus.PowerLineStatus==Forms.PowerLineStatus.Offline){KeepAwake(false);return;}
  var data=await api.Call("/api/automations");KeepAwake(True(data,"running")&&WaitsForTime(data));
 }
 void KeepAwake(bool on){const uint Continuous=0x80000000,System=1;if(on==awake)return;SetThreadExecutionState(on?Continuous|System:Continuous);awake=on;}
 [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);

 string Launcher(){var index=Array.IndexOf(args,"--launcher");return index>=0&&index+1<args.Length?args[index+1]:Path.Combine(AppContext.BaseDirectory,"launcher.json");}
 // Right after signing in, the computer may still be too busy for the local service to answer in time.
 async Task ConnectService()
 {
  for(int attempt=0;;attempt++)try{await api.Connect(Launcher());return;}catch(IOException)when(StartsHidden&&attempt<3){await Task.Delay(TimeSpan.FromSeconds(20));}
 }
 // Open for days, the app outlives the local service, for example after the computer sleeps.
 async Task KeepConnected()
 {
  try{await api.Call("/api/ping");}
  catch(System.Net.Http.HttpRequestException)when(!Smoke&&File.Exists(Launcher())&&DateTime.UtcNow>=nextReconnect){
   nextReconnect=DateTime.UtcNow.AddSeconds(15);connectionLost=true;await api.Connect(Launcher());
  }
  if(connectionLost){connectionLost=false;status.Text="";}
 }
}

// Where the window keeps its choices. It was called Opus Agent: the installer copies it and writes .pronto at the end (state_home.py).
internal static class AppFolder
{
 internal static readonly string Home=Find(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
 internal static string Find(string local){string now=Path.Combine(local,"Alvis"),before=Path.Combine(local,"Opus Agent");return Directory.Exists(before)&&!File.Exists(Path.Combine(now,".pronto"))?before:now;}
}
internal static class StartupEntry
{
 const string Name="Alvis",Root=@"Software\Microsoft\Windows\CurrentVersion\";
 internal static string Run=Root+"Run",Approved=Root+@"Explorer\StartupApproved\Run";
 static string Command=>$"\"{Environment.ProcessPath}\" --background";
 internal static bool Enabled()
 {
  using var run=Registry.CurrentUser.OpenSubKey(Run);if(run?.GetValue(Name) is not string)return false;
  // The Task Manager turns an entry off with an odd first byte here and leaves the entry itself.
  using var approved=Registry.CurrentUser.OpenSubKey(Approved);return approved?.GetValue(Name) is not byte[]{Length:>0} mark||(mark[0]&1)==0;
 }
 internal static void Set(bool on)
 {
  using var run=Registry.CurrentUser.CreateSubKey(Run);if(!on){run.DeleteValue(Name,false);return;}
  run.SetValue(Name,Command);using var approved=Registry.CurrentUser.OpenSubKey(Approved,true);approved?.DeleteValue(Name,false);
 }
 // Every update installs into a folder of its own.
 internal static void Follow()
 {
  if(!string.Equals(Path.GetFileName(Environment.ProcessPath),"Alvis.exe",StringComparison.OrdinalIgnoreCase))return;
  using var run=Registry.CurrentUser.OpenSubKey(Run,true);
  if(run is null)return;
  const string previous="Opus Agent";
  if(run.GetValue(previous) is string old && old.Contains("Opus Agent.exe",StringComparison.OrdinalIgnoreCase)){
   if(run.GetValue(Name) is null){
    using var approved=Registry.CurrentUser.OpenSubKey(Approved,true);
    if(approved?.GetValue(previous) is byte[] status)approved.SetValue(Name,status);
    run.SetValue(Name,Command);
   }
   run.DeleteValue(previous,false);
  }
  if(run.GetValue(Name) is string saved&&saved!=Command)run.SetValue(Name,Command);
 }
}

// One window per installed version: opening the app again brings back the one that may be hidden.
internal static class RunningCopy
{
 static string leaveName=@"Local\OpusAgent.Leave";
 static EventWaitHandle? show,leave;
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
 // Tests pass a preferences file of their own, which also keeps their signals away from the installed app.
 internal static string? TestFile(string[] args){var index=Array.IndexOf(args,"--behavior-file");return index>=0&&index+1<args.Length?args[index+1]:null;}
 static string Named(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.ToLowerInvariant())))[..16];
 internal static bool Answered(string[] args)
 {
  bool quietly=args.Contains("--background");if(TestFile(args) is string test)leaveName+="."+Named(test);
  show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\OpusAgent.Show."+Named(Environment.ProcessPath??""),out bool first);
  if(!first){if(!quietly){AllowSetForegroundWindow(-1);show.Set();}return true;}
  if(EventWaitHandle.TryOpenExisting(leaveName,out var older)){older.Set();older.Dispose();}
  return false;
 }
 internal static void Listen(MainWindow window)
 {
  if(show is null)return;leave=new EventWaitHandle(false,EventResetMode.AutoReset,leaveName);
  void On(EventWaitHandle signal,Action action)=>ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>window.Dispatcher.BeginInvoke(action),null,Timeout.Infinite,false);
  On(show,window.Reveal);On(leave,window.GiveWay);
 }
 internal static void Stop(){show?.Dispose();leave?.Dispose();show=leave=null;}
}
