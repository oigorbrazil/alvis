using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Alvis.Native;
public partial class MainWindow : Window
{
 readonly LocalApi api = new();
 readonly DockPanel root = new(), work = new();
 // Two places for the screen, one over the other: the next one is drawn in the second before the first is emptied.
 ContentControl page = new(){Tag=Leaves}, cover = new(){Tag=Leaves,IsHitTestVisible=false,Visibility=Visibility.Hidden};
 const string Leaves="screen";
 readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
 readonly string[] args;
 int operations;
 string? lastActionError;
 readonly Dictionary<string,string> drafts = new();
 readonly Dictionary<string,Button> navigationButtons = new();
 string workspace = "", project = "", agent = "", chat = "", activeRequest = "", route = "Agentes";
 JsonNode catalog = new JsonObject(), projectData = new JsonObject();
 StackPanel? messages;
 TextBox? prompt;
 CheckBox? write;
 Button? send;
 bool refreshing, sending;
 int generation;
 string lastTurns = "";
 string newChatRequest = Guid.NewGuid().ToString(), sendRequest = "", sendSignature = "", lastSent = "";
 bool completed;
 CheckBox? reset;
 ComboBox? folderPicker;
 StackPanel? chatTabs;
 ScrollViewer? chatRail;
 Button? selectedChatTab;
 ScrollViewer? historyScroll;
 Button? stopButton, completionButton;
 Grid? chatGrid;
 ContentControl? contextPane;
 bool contextOpen;
 string renderedChat="";
 readonly List<JsonNode> earlierTurns=[];
 bool earlierHasOlder, earlierMessages, loadingEarlier;
 string firstTurn="";
 readonly string preferences = Path.Combine(AppFolder.Home,"native-preferences.json");
 static string S(JsonNode? n, string key) => n?[key]?.ToString() ?? "";
 static bool True(JsonNode? n,string key)=>S(n,key) is "true" or "1";
 static string StateName(string value)=>value switch {"succeeded" or "complete" or "completed"=>"Concluído","running"=>"Em andamento","starting"=>"Iniciando","stopping"=>"Interrompendo","needs_input"=>"Aguardando sua resposta","failed" or "error"=>"Falhou","cancelled"=>"Cancelado","pending"=>"Aguardando autenticação","skipped_no_changes"=>"Sem novidades · nenhuma chamada à IA","skipped_precheck"=>"Não executada pela pré-checagem","skipped_unavailable"=>"Pasta indisponível ou ocupada","skipped_missed"=>"Horário perdido","skipped_busy"=>"Pulada · a anterior não terminou","skipped_agent"=>"Agente indisponível","queued" or "dispatching" or "dispatched"=>"Iniciando","waiting"=>"Na fila do agente","stopped"=>"Interrompido","removed"=>"Conversa excluída","dispatch_failed"=>"Falha ao iniciar",_=>value};
 static IEnumerable<JsonNode> Rows(JsonNode? n, string key) => n?[key] is JsonArray a ? a.OfType<JsonNode>() : [];
 static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
 static TextBlock Text(string value, double size = 14) => new() { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
 static StackPanel Stack(params UIElement[] children) { var p = new StackPanel(); foreach(var c in children) p.Children.Add(c); return p; }
 static WrapPanel Row(params UIElement[] children) { var p = new WrapPanel{Margin=new Thickness(0,8,0,0)}; foreach(var c in children){ if(c is Button { Margin.Bottom: 0 } icon)icon.Margin=new Thickness(0,0,4,8);if(c is Button button)button.VerticalAlignment=VerticalAlignment.Center; p.Children.Add(c);} return p; }
 // A quiet bar instead of a page of text. The words stay for screen readers.
 static Border LoadingPage(string text)
 {
  var bar=new ProgressBar{IsIndeterminate=true,Width=120,Height=3,Foreground=Tone("Muted"),Background=Tone("Edge"),BorderThickness=new Thickness(0),Focusable=false,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  System.Windows.Automation.AutomationProperties.SetName(bar,text);return new Border{Background=Tone("Surface"),Child=bar};
 }
 // The screen on view stays until the next one is ready; only a slow load shows the bar.
 async Task LoadingLater(string text)
 {
  int turn=generation;page.IsHitTestVisible=false;if(page.IsKeyboardFocusWithin)Keyboard.ClearFocus();var shown=page.Content;
  await Task.Delay(500);
  if(turn==generation&&page.Content==shown)Show(LoadingPage(text));
 }
 // A picture of the screen on view: it looks the same, but nothing in it reacts or reads the state that is changing.
 UIElement? Snapshot(ContentControl? view=null)
 {
  view??=page;
  if(view.ActualWidth<1||view.ActualHeight<1||view.Content is null)return null;
  var dpi=VisualTreeHelper.GetDpi(view);
  var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*dpi.DpiScaleX),(int)Math.Ceiling(view.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
  // Drawn through a brush, so the picture starts at the view's own corner and not at its place in the window.
  // The brush shows exactly the view's area, which it places at the view's offset (its margin): by default it would stretch the drawn content to fill it.
  var drawing=new DrawingVisual();using(var pen=drawing.RenderOpen()){var area=new Rect(0,0,view.ActualWidth,view.ActualHeight);var offset=VisualTreeHelper.GetOffset(view);pen.DrawRectangle(new VisualBrush(view){Viewbox=new Rect(offset.X,offset.Y,area.Width,area.Height),ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.None},null,area);}
  bitmap.Render(drawing);bitmap.Freeze();
  return new Border{Background=Tone("Surface"),IsHitTestVisible=false,Child=new Image{Source=bitmap,Stretch=Stretch.None,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top}};
 }
 Button Button(string title, Func<Task> action, bool primary = false)
 {
  var b = new Button { Content = new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},FontSize=13,HorizontalAlignment=HorizontalAlignment.Left };
  System.Windows.Automation.AutomationProperties.SetName(b,title);
  if (primary) { b.Background = Tone("Primary"); b.Foreground = Tone("PrimaryText");b.BorderBrush=Tone("Primary"); }
  // One action at a time, and the button keeps its look: faded and back, it would blink on every click.
  bool busy=false;b.Click += async (_, _) => { if(busy)return;busy=true; try { await Run(action); } finally { busy=false;if(b.Tag is Action settle)settle(); } };
  return b;
 }
 // Clicks wait for the action, and the window keeps its look. A slow action shows in the pointer and holds the keys too.
 async Task Run(Func<Task> action) { operations++;work.IsHitTestVisible=false;int turn=++runTurn;_=WaitWhenSlow(turn);try { lastActionError=null;status.Text = "";if(operations==1)told=""; await action();if(operations==1)TellChange(); } catch(Exception e) { lastActionError=e.Message;Warn(e.Message); } finally { operations--;if(operations==0){work.IsHitTestVisible=true;slowWork=false;Cursor=null;}PaintTitleBar(); } }
 int runTurn;bool slowWork;void HoldKeys(object sender,KeyEventArgs e){if(slowWork)e.Handled=true;}
 async Task WaitWhenSlow(int turn){await Task.Delay(600);if(operations>0&&turn==runTurn){slowWork=true;Cursor=Cursors.AppStarting;}}
 // With hold, what was on view stays in front, as it is, until the new screen has its content: one change instead of an empty screen in between.
 void Show(UIElement content,bool hold=false)
 {
  if(SearchOpen){searchReturn=null;CloseSearch();}if(NoticesOpen){noticeReturn=null;CloseNotices();}if(LoginOpen)_=CloseLogin();
  if(content!=page.Content)leaveTeam?.Invoke();
  if(settingsBehind is not null&&content!=settingsScene&&content!=page.Content)ReleaseSettingsBehind();
  if(content!=page.Content){
   // WPF takes an element off the screen at once, but draws its replacement only later: with the pet moving, the empty moment in between was seen.
   // So the screen that leaves is only hidden, which waits for the same drawing that brings the next one, and it is let go afterwards.
   if(cover.Visibility!=Visibility.Visible&&page.Content is not null){
    (page,cover)=(cover,page);page.Visibility=Visibility.Visible;cover.IsHitTestVisible=false;Panel.SetZIndex(page,0);Panel.SetZIndex(cover,1);
    if(!hold||cover.Content is Border{Child:ProgressBar})cover.Visibility=Visibility.Hidden;
   }
   if(cover.Content==content)cover.Content=null;
   page.Content=content;if(hold&&cover.Visibility==Visibility.Visible)_=UncoverLater(++coverTurn);else Uncover();
  }else if(!hold)Uncover();
  page.IsHitTestVisible=true;
  if(returning is {} places){
   returning=null;page.UpdateLayout();var views=Descendants<ScrollViewer>(page).ToList();
   if(views.Count==places.Count){for(int i=0;i<views.Count;i++)views[i].ScrollToVerticalOffset(places[i]);page.UpdateLayout();}
  }
  pageSidebar=(content as FrameworkElement)?.Tag as PageSidebar;
  if(content!=chatGrid){SetTitle();if(pageSidebar is null)AlignTitleBar(0);}pageSidebar?.Arrange();PaintTitleBar();
  }
 int coverTurn;List<double>? returning;
 void Uncover()
 {
  int turn=++coverTurn,drawn=0;cover.Visibility=Visibility.Hidden;if(cover.Content is null)return;
  void Release(object? sender,EventArgs e){if(turn==coverTurn&&++drawn<4)return;CompositionTarget.Rendering-=Release;if(turn==coverTurn)cover.Content=null;}
  CompositionTarget.Rendering+=Release;
 }
 async Task UncoverLater(int turn){await Task.Delay(700);if(turn==coverTurn)Uncover();}
 async Task<JsonNode> Workspace(string action, object? extras = null)
 {
  var data = extras is null ? new JsonObject() : System.Text.Json.JsonSerializer.SerializeToNode(extras)!.AsObject();
  data["action"] = action;
  if (!data.ContainsKey("workspace")) data["workspace"] = workspace;
  if (!data.ContainsKey("project")) data["project"] = project;
  // A new chat, task, request, workflow, run or round of ideas carries its own id and "stop" names one request, and "limits", "permissions", "about" and "voice" store the value they carry,
  // so repeating any of these after a dropped local connection is safe.
  string change=Change(action,data);var answer=await api.Call("/api/agent-workspace", data,retryRead:action is "split" or "usage" or "growth" or "search" or "project" or "projects" or "chat" or "agent-context" or "new-chat" or "stop" or "trash" or "limits" or "permissions" or "data" or "history" or "about" or "voice" or "voice-tune" or "delegate" or "dashboard" or "tasks" or "start-task" or "send" or "workflows" or "workflow" or "ideas" or "idea" or "files" or "file" or "spaces" or "space" or "connectors" or "connector"||action=="memory"&&!data.ContainsKey("operation")); if(change!="")Told(change);return answer;
 }
 public MainWindow(string[] arguments)
 {
  args = arguments;
  Style = (Style)Application.Current.FindResource(typeof(Window));
  Title = "Alvis"; Width = 1360; Height = 900; MinWidth = 860; MinHeight = 600; WindowStartupLocation = WindowStartupLocation.CenterScreen;
  UseTitleBar();UseBehavior();UseVoice();flowTimer.Tick+=FlowPause;SourceInitialized+=(_,_)=>DesktopIntegration.Caption(this);
  Activated+=(_,_)=>{if(route=="Espaço")spaceStale=true;}; // back from the browser, where the data may have changed
  if(args.Contains("--compact-smoke")){Width=900;Height=720;}
  if(args.Contains("--reference-preview")&&!args.Contains("--compact-smoke")){Width=1456;Height=939;}
  frame.Child=root;Content=frame;FitScale();
  UseToasts();
  BuildShell();
  Loaded += async (_, _) => await OpenAlvis();
  timer.Tick += async (_, _) => { if (refreshing||loadingEarlier) return; refreshing = true; try { await KeepConnected(); if(route == "Agentes" && chat != "") await FollowChat();if(route=="Automações"&&operations==0)await RefreshFlow();if(route=="Voz"&&operations==0)await RefreshVoice();if(route=="Início"&&operations==0)await RefreshHome();if(route=="Tarefas"&&operations==0)await RefreshTasks();if(route=="Ideias"&&operations==0)await RefreshIdeas();if(route=="Biblioteca"&&operations==0)await RefreshFiles();if(operations==0)await RefreshSpaces();await PollAgentNotifications();KeepListening();if(!Smoke){await CheckAwake();await WatchQuota();} } catch(Exception e) { Warn(e.Message); if(args.Contains("--smoke")){var report=Array.IndexOf(args,"--report");if(report>=0)await File.AppendAllTextAsync(args[report+1]+".background-errors",e.ToString()+"\n");} } finally { refreshing = false; } };
  Closed += (_, _) => { desktopPet?.Close();timer.Stop(); ClosePhoneWorker(); api.Dispose(); };
  IsVisibleChanged += (_, _) => { if(!IsVisible){endTeamCall?.Invoke();ClosePcTabs();} };
 }
 async Task Start()
 {
  navigationWaits=Smoke; // the checks read each area as soon as it opens
  var urlIndex = Array.IndexOf(args, "--url");
  if(urlIndex >= 0 && urlIndex + 1 < args.Length) api.Configure(args[urlIndex+1]);
  else await ConnectService();
  opening?.Report("Carregando suas preferências…");
  try { workspace = S(JsonNode.Parse(await File.ReadAllTextAsync(preferences)), "workspace"); } catch (IOException) { } catch (System.Text.Json.JsonException) { }
  // The look of the account, when it answers quickly. Later it waits for the next start, so nothing moves under the person.
  if(!Smoke){await LoadOpus();if(OpusIn){ResumePhone();var sync=SyncAppearance();if(await Task.WhenAny(sync,Task.Delay(3000))==sync)await ApplyAccountAppearance(false);else appearanceRound++;}}
  opening?.Report("Abrindo seu espaço de trabalho…");
  await Navigate(Smoke&&!args.Contains("--exercise-pets")?"Agentes":"Início");await FinishOpening();
  RemoveExpiredPhotos();if(!Smoke){await Reopen();await LoadSpaces();} timer.Start();_ = RefreshAgentQuota();
  if(!Smoke){RefreshDesktopPet();await EnsureScheduler();_=OfferLogin();_=DefaultContext7();await StartPcControl();}
  if(args.Contains("--settings")&&!args.Contains("--smoke"))await OpenAppSettings();
  if(args.Contains("--smoke")) {
   await api.Call("/api/ping");
   if(args.Contains("--exercise-agent-settings")||args.Contains("--exercise-split")){
    if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("É preciso um serviço de teste.");
    var folder=Path.Combine(Path.GetTempPath(),"alvis-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
    try{
     var added=await Workspace("add-agent",new{name="Alvis Memory",provider="codex",path=folder,request=Guid.NewGuid().ToString()});
     catalog=await Workspace("projects");await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(added,"id")));
     if(args.Contains("--exercise-split"))await ExerciseSplit();else await ExerciseSettingsNavigation();
    }finally{if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);}
    Application.Current.Shutdown(0);return;
   }
   if(args.Contains("--exercise-pc")){
    if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("É preciso um serviço de teste.");
    await ExerciseChatPanel();
    Application.Current.Shutdown(0);
    return;
   }
   if(args.Contains("--exercise-account")){
    if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("É preciso um serviço de teste.");
    await ExerciseOpus();
    Application.Current.Shutdown(0);
    return;
   }
   if(args.Contains("--exercise-roster")){
    if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("É preciso um serviço de teste.");
    await ExerciseRoster();Application.Current.Shutdown(0);return;
   }
   if(args.Contains("--exercise-messages")){await ExerciseMessageTools();Application.Current.Shutdown(0);return;}
   if(args.Contains("--exercise-computer")){await ExerciseComputerPages();Application.Current.Shutdown(0);return;}
   if(args.Contains("--exercise-emoji")){await ExerciseEmoji();Application.Current.Shutdown(0);return;}
   if(args.Contains("--exercise-queue-panel")){await ExerciseQueueAndTaskPanel();Application.Current.Shutdown(0);return;}
   if(args.Contains("--exercise-ideas")||args.Contains("--exercise-library")){
    if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("É preciso um serviço de teste.");
    foreach(string name in new[]{"Escritor","Revisor","Designer"})
     await Workspace("add-agent",new{name,provider="claude",request=Guid.NewGuid().ToString(),path=""});
    catalog=await Workspace("projects");var writer=Rows(catalog,"bots").Single(b=>S(b,"name")=="Escritor").DeepClone();
    if(args.Contains("--exercise-library"))await ExerciseLibrary(writer);else await ExerciseIdeas(writer);
    Application.Current.Shutdown(0);return;
   }
   if(args.Contains("--exercise-pets")){
    await ExercisePets();Application.Current.Shutdown(0);return;
   }
   if(args.Contains("--exercise-notebook")){
    await ExerciseNotebook();Application.Current.Shutdown(0);return;
   }
   if(args.Contains("--exercise"))await Exercise();
   if(args.Contains("--reference-preview"))await ReferencePreview();
   foreach(var name in new[]{"Second Brain","Automações","Contas","Agentes"}) {
    await InvokeNavigation(name);
    if(name=="Second Brain"&&(args.Contains("--exercise")||args.Contains("--reference-preview")))await ExerciseNotes();
    var flag=name switch{"Second Brain"=>"--notes-screenshot","Automações"=>"--automations-screenshot","Contas"=>"--accounts-screenshot",_=>""};if(flag!="")await Screenshot(flag);
   }
   await Screenshot();
   var report=Array.IndexOf(args,"--report");if(report>=0)await File.WriteAllTextAsync(args[report+1],"All five native pages loaded. No provider execution requested.");
   Application.Current.Shutdown(0);
  }
 }
 async Task Screenshot(string flag="--screenshot",FrameworkElement? view=null)
 {
  var index = Array.IndexOf(args, flag); if(index < 0 || index+1 >= args.Length) return;
  await Task.Delay(250);
  await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
  view??=frame;var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
  bitmap.Render(view); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
  using var file = File.Create(args[index+1]); encoder.Save(file);
 }
 async Task Navigate(string name)
 {
  if(name=="Contas"){await OpenAppSettings("accounts");return;}
  if(!LeaveAgentSettings())return;settingsDetail=null;
  if(route=="Anotações"&&!await LeaveNotebook())return;
  if(route=="Second Brain"&&name!=route&&!LeaveNote())return;
  if(route=="Second Brain"&&name!=route)noteEditing=false;
  if(name is "Computadores" or "Tarefas" && prompt!=null)RememberComposer();
  route = name; spaceOpen=name=="Espaço"?spaceGoal:"";spaceGoal=""; generation++; chat = "";activeRequest=""; messages = null; prompt = null;
  UpdateNavigation();
  // The area comes back at once as it was last seen, still, while its data is read again; with no earlier visit, the previous one waits.
  if(workspace!=shownFor){shownAreas.Clear();shownFor=workspace;}returning=null;
  int turn=generation;var kept=spaceOpen==""&&shownAreas.TryGetValue(name,out var last)&&((last as FrameworkElement)?.Parent is not {} holder||holder==cover)?last:null;
  if(kept is not null){Show(kept);page.IsHitTestVisible=false;page.UpdateLayout();returning=Descendants<ScrollViewer>(page).Select(v=>v.VerticalOffset).ToList();if(returning.All(v=>v==0))returning=null;}
  else if(!starting)_=LoadingLater("Carregando…");
  // This one reads from the internet and gives up by itself when the person leaves, so the window stays free meanwhile.
  if(!navigationWaits&&name=="Computadores"){RecordPlace();_=BuildFreely(name,turn);return;}
  await Build(name,turn);
 }
 bool navigationWaits;
 async Task BuildFreely(string name,int turn)
 {
  try{await Build(name,turn);}catch(Exception e){if(turn==generation)Warn(e.Message);}
 }
 async Task Build(string name,int turn)
 {
  bool built=false;
  try{
  switch(name) { case "Início": await HomePage(); break; case "Agentes": await Agents(); if(route==name&&messages is null&&openTeam=="")turn=generation;else shownAreas.Remove(name); break; case "Anotações": await OpenNotebook(); break; case "Computadores": await ComputersPage(); break; case "Second Brain": await Notes(); break; case "Automações": await WorkflowsPage(); break; case "Voz": await VoicePage(); break; case "Tarefas": await TasksPage(); break; case "Ideias": await IdeasPage(); break; case "Biblioteca": await FilesPage(); break; case "Espaço": await SpacesPage(); break; case "Contas": await Accounts(); break; }
  built=true;
  }finally{
   // A failed read leaves the old picture usable and forgets it, so the next visit reads everything again.
   if(turn==generation){
    if(!built){shownAreas.Remove(name);page.IsHitTestVisible=true;}
    else if(page.Content is UIElement fresh&&fresh is not Border{Child:ProgressBar})shownAreas[name]=fresh;
   }
  }
  if(route==name)RecordPlace();
 }
 readonly Dictionary<string,UIElement> shownAreas=new();string shownFor=""; // and the profile they belong to
 async Task OpenAgent(JsonNode bot,string talk="")
 {
  if(!LeaveAgentSettings())return;
  RememberComposer();
  agentRosterOpen=false;showPrevious=false;
  generation++;activeRequest=""; project=S(bot,"project_id"); agent=S(bot,"id");
  projectData=await Workspace("project",new{agent,direct=true});chat=S(projectData,"direct_chat");
  if(talk!=""&&AgentChats(false).Any(c=>S(c,"id")==talk))chat=talk;
  rosterProjects=false;
  if(chat=="")newChatRequest=Guid.NewGuid().ToString();
  bool direct=chat==S(projectData,"direct_chat");await ChatScreen();directComposer=direct;
 }
 async Task ChatScreen()
 {
  if(!LeaveAgentSettings())return;settingsDetail=null;
  if(VoiceChat)await Assistant(workspace); // who can receive a task from here
  directComposer=false;generation++; lastTurns="";followedTurn="";activeRequest="";earlierTurns.Clear();earlierHasOlder=false;firstTurn="";
  var layout=new DockPanel();
  var owner=Rows(projectData,"profiles").FirstOrDefault(x=>S(x,"id")==agent);
  chatTabs=new StackPanel();UpdateChatTabs();
  chatRail=new ScrollViewer{Content=chatTabs,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=220};

  chatExecutor=S(owner,"runner") is {Length:>0} runner?runner:agent;chatModel=S(ProfileOf(chatExecutor),"model");
  if(!VoiceChat && S(owner,"preferences") is {Length:>0} raw && S(JsonNode.Parse(raw),"provider") is "codex" or "claude" or "agy")
   chatExecutor=ExecutorFor(S(JsonNode.Parse(raw),"provider"));
  folderPicker=new ComboBox{MinWidth=160,ToolTip="Pasta do chat"};
  foreach(var folder in Rows(projectData,"folders"))folderPicker.Items.Add(new ComboBoxItem{Content=S(folder,"label"),Tag=S(folder,"id")});
  var currentFolder=chat==""?S(projectData["project"],"primary_folder"):S(Rows(projectData,"chats").FirstOrDefault(c=>S(c,"id")==chat),"folder_id");
  folderPicker.SelectedItem=folderPicker.Items.Cast<ComboBoxItem>().FirstOrDefault(f=>f.Tag?.ToString()==currentFolder)??folderPicker.Items.Cast<ComboBoxItem>().FirstOrDefault();folderPicker.IsEnabled=chat=="";
  write=new CheckBox{Style=SwitchStyle,Content="Permitir alterações",IsChecked=EditsByDefault(),IsEnabled=!VoiceChat};
  reset=new CheckBox{Style=SwitchStyle,Content="Renovar contexto",IsChecked=false};
  prompt=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=85,MaxHeight=180,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  prompt.SetResourceReference(TextBox.FontFamilyProperty,"ChatFont");
  var draftKey=project+":"+agent+":"+chat;prompt.Text=drafts.GetValueOrDefault(draftKey,"");
  selectedAttachments=attachmentDrafts.TryGetValue(draftKey,out var files)?files:(attachmentDrafts[draftKey]=new List<JsonNode>());
  var composer=prompt;composer.TextChanged+=(_,_)=>drafts[DraftKey]=composer.Text;
  System.Windows.Automation.AutomationProperties.SetName(prompt,"Mensagem para o agente");
  prompt.PreviewKeyDown+=async(_,e)=>{bool other=e.Key==Key.Enter&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift);if(!other&&!SendsMessage(e))return;e.Handled=true;if(!e.IsRepeat)await Run(()=>Deliver(other));};
  send=SendButton("Enviar",()=>Deliver());PaintSend(send,agent);
  AcceptPaste(prompt,AttachData);
  stopButton=Button("Interromper",async()=>{if(activeRequest!=""){await Workspace("stop",new{chat,request=activeRequest});await RefreshChat();}});stopButton.Visibility=Visibility.Collapsed;
  completionButton=null;
  var footer=ChatComposer();
  RestoreComposer();
  DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
  messages=new StackPanel{MaxWidth=732,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(32,20,32,8)};historyScroll=new ScrollViewer{Content=messages};
  pinLine=new Border{Visibility=Visibility.Collapsed};pinsShown="";DockPanel.SetDock(pinLine,Dock.Top);layout.Children.Add(pinLine);
  var historyHost=new Grid();historyHost.Children.Add(historyScroll);var latest=IconButton("arrow-down","Última resposta",()=>{historyScroll?.ScrollToEnd();return Task.CompletedTask;},34);latest.Background=Tone("Popup");latest.BorderThickness=new Thickness(1);Corner.SetRadius(latest,new CornerRadius(17));latest.HorizontalAlignment=HorizontalAlignment.Center;latest.VerticalAlignment=VerticalAlignment.Bottom;latest.Margin=new Thickness(0,0,0,8);latest.Visibility=Visibility.Collapsed;historyHost.Children.Add(latest);var scroller=historyScroll;scroller.ScrollChanged+=(_,_)=>latest.Visibility=scroller.ScrollableHeight-scroller.VerticalOffset>60?Visibility.Visible:Visibility.Collapsed;layout.Children.Add(historyHost);
  chatGrid=new Grid();chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(240)});chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0)});chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0)});
  chatGrid.Background=Tone("Surface");chatGrid.Children.Add(SidebarSurface(Roster(agent)));var talk=new Grid();Grid.SetColumn(talk,1);talk.Children.Add(layout);talk.Children.Add(AcceptDrop(layout,AttachData));chatGrid.Children.Add(talk);
  var splitter=new GridSplitter{Width=6,HorizontalAlignment=HorizontalAlignment.Stretch,ResizeBehavior=GridResizeBehavior.PreviousAndNext,Background=Brushes.Transparent};splitter.MouseEnter+=(_,_)=>splitter.Background=Tone("Edge");splitter.MouseLeave+=(_,_)=>splitter.Background=Brushes.Transparent;Grid.SetColumn(splitter,2);chatGrid.Children.Add(splitter);
  CloseFlyout();contextPane=new ContentControl();Grid.SetColumn(contextPane,3);chatGrid.Children.Add(contextPane);contextOpen=false;panelBody=null;growthOpen=false;growthData=null;panelData=null;panelKey="";panelFailed=panelAllFiles=panelAllChanges=false;
  closeFile=null;fileLayer=new(){Visibility=Visibility.Collapsed};KeyboardNavigation.SetTabNavigation(fileLayer,KeyboardNavigationMode.Cycle);Grid.SetColumnSpan(fileLayer,4);chatGrid.Children.Add(fileLayer);
  foreach(var box in new[]{write,reset}){box.Checked+=(_,_)=>PaintPanel();box.Unchecked+=(_,_)=>PaintPanel();}
  folderPicker.SelectionChanged+=(_,_)=>{paintComposer?.Invoke();if(chat=="")_=RefreshPanel();};
  chatGrid.SizeChanged+=(_,_)=>ArrangeChat();chatGrid.Tag=new PageSidebar(ArrangeChat,false);SetTitle(ChatTitle(owner),ChatTools());Show(chatGrid,chat!="");if(Deck is {Hidden:false} split)ShowSplit(split);else RestoreChatPanel();RecordPlace();_ = RefreshAgentQuota();
  RevealSelectedChat();
  if(chat!="")try{await RefreshChat();}finally{Uncover();}else messages.Children.Add(NewChatGreeting(owner));
 }
 UIElement NewChatGreeting(JsonNode? owner)
 {
  var face=Avatar(owner,56);face.HorizontalAlignment=HorizontalAlignment.Center;
  var title=Label(S(owner,"name"),24,true);title.TextAlignment=TextAlignment.Center;title.Margin=new Thickness(0,16,0,6);
  var note=Muted("Envie uma mensagem para começar.",14);note.TextAlignment=TextAlignment.Center;
  var context=Button("Consultar contexto do agente",ToggleContext);context.HorizontalAlignment=HorizontalAlignment.Center;context.Margin=new Thickness(0,18,0,0);
  var panel=Stack(face,title,note,context);
  panel.Margin=new Thickness(0,96,0,0);return panel;
 }
 bool chatNarrow,sidebarHidden;
 // Side list, conversation and settings share the width. Below the thresholds one of them steps aside; the chat stays mounted.
 void ArrangeChat()
 {
  if(chatGrid is null)return;
  double width=chatGrid.ActualWidth;if(width==0)return;bool narrow=chatNarrow=width<(SplitVisible&&Deck?.Items.Count>1?1400:contextOpen?panelBody is null?1060:PanelRoom:720);
  bool list=narrow?agentRosterOpen:!sidebarHidden,settings=contextOpen&&!(narrow&&agentRosterOpen),conversation=!narrow||!agentRosterOpen&&(!contextOpen||width>=760);
  GridLength Fill()=>new(1,GridUnitType.Star);
  chatGrid.ColumnDefinitions[0].Width=!list?new GridLength(0):narrow?Fill():new GridLength(288);chatGrid.Children[0].Visibility=list?Visibility.Visible:Visibility.Collapsed;
  if(rosterBackButton is not null)rosterBackButton.Visibility=narrow?Visibility.Visible:Visibility.Collapsed;
  chatGrid.ColumnDefinitions[1].Width=conversation?Fill():new GridLength(0);chatGrid.Children[1].Visibility=conversation?Visibility.Visible:Visibility.Collapsed;
  chatGrid.ColumnDefinitions[2].Width=new GridLength(settings&&conversation?6:0);
  var pane=chatGrid.ColumnDefinitions[3];
  if(!settings)pane.Width=new GridLength(0);
  else if(!conversation)pane.Width=Fill();
  else if(SplitVisible){if(!pane.Width.IsStar)pane.Width=Fill();}
  else if(pane.Width.IsStar||pane.Width.Value==0||narrow)pane.Width=new GridLength(panelBody is not null?(growthOpen?Math.Min(366,width*.39):PanelWidth):narrow?340:380);
  if(settings&&SplitVisible)ArrangeSplits(width-(list?288:0),conversation);
  AlignTitleBar(list&&!narrow?288:0);
 }
 async Task ToggleContext()
 {
  if(agentSettingsOpen&&settingsSection=="context"){await CloseAgentSettings();return;}
  await OpenAgentSettings("context");
 }
 void RevealSelectedChat()
 {
  var tab=selectedChatTab;var epoch=generation;
  Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{if(epoch==generation&&tab is not null&&tab==selectedChatTab&&tab.IsVisible)tab.BringIntoView();});
 }
 async Task Send(bool steer=false)
 {
  if(sending||prompt is null||string.IsNullOrWhiteSpace(prompt.Text))return;
  sending=true; if(send is not null)send.IsEnabled=false;
  try {
   if(await FileRequest(prompt.Text,selectedAttachments))return;
   if(chat=="")await StartChat();
   var command=new JsonObject{["chat"]=chat,["profile"]=ChatExecutor(),["prompt"]=prompt.Text,["model"]=chatModel,["mode"]=write!.IsChecked==true?"write":"read-only",["reset"]=reset!.IsChecked==true};if(chatEffort!="")command["effort"]=chatEffort;if(chatSpeed!=""&&HasSpeed(ChatProvider,chatModel))command["speed"]=chatSpeed;
   if(!PrepareApproval(command,ChatProvider,OtherAgent is not null))return;
   command["attachments"]=new JsonArray(selectedAttachments.Select(a=>(JsonNode?)JsonValue.Create(S(a,"id"))).ToArray());
   if(sendSignature!=command.ToJsonString()){sendSignature=command.ToJsonString();sendRequest=Guid.NewGuid().ToString();}
   command["request"]=sendRequest;if(steer)command["steer"]=true;
   lastSent="";await Workspace("send",command);lastSent=sendRequest;if(VoiceChat)askedOpus.Add(sendRequest);
   sendSignature="";prompt.Clear();selectedAttachments.Clear();UpdateAttachmentChips();reset.IsChecked=false;await RefreshChat();projectData=await Workspace("project");UpdateChatTabs();
  } finally {sending=false;if(send is not null)send.IsEnabled=true;}
 }
 // The conversation can be left or deleted while this reading is on its way.
 async Task FollowChat()
 {
  var epoch=generation;var selected=chat;
  try{await RefreshChat();}catch(IOException)when(operations>0||epoch!=generation||chat!=selected){}
  if(rosterStale)await RefreshRoster();
 }
 Task RefreshChat()
 {
  _ = RefreshAgentQuota();
  return ReadChat(api.Call("/api/agent-workspace",new{action="chat",project,chat,seen=Watching},retryRead:true));
 }
 // A slow poll must never replace a more recent queue or turn already on screen.
 long chatRead,chatApplied;
 async Task ReadChat(Task<JsonNode> reading)
 {
  var epoch=generation;var selected=chat;long serial=++chatRead;
  var data=await reading;
  if(epoch!=generation||chat!=selected||messages is null||serial<chatApplied)return;
  chatApplied=serial;
  completed=S(data,"taskCompleted")=="true";
  var turns=Rows(data,"turns").ToList();
  activeRequest=S(turns.LastOrDefault(x=>new[]{"starting","running","stopping","needs_input"}.Contains(S(x,"state"))),"id");
  var talked=selected+S(turns.LastOrDefault(),"id")+activeRequest;if(talked!=rosterTalk){rosterTalk=talked;rosterStale=turns.Count>0;}
  if(stopButton is not null)stopButton.Visibility=activeRequest==""?Visibility.Collapsed:Visibility.Visible;
  if(send is not null)send.IsEnabled=!sending;arrangeComposer?.Invoke();
  takesMessages=True(data,"guides");UpdateWorking(data["working"]);UpdateQueue(data["queue"]);limitHoldsQueue=Rows(data["queue"],"items").Any(i=>S(i,"limit")!=""&&S(i,"limit")==S(turns.LastOrDefault()?["limit"],"provider"));UpdateLimitNote();
  UpdateContextUsage(turns);FollowPanel(turns);workingClock?.Invoke();
  if(completionButton is not null){completionButton.IsEnabled=activeRequest=="";completionButton.ToolTip=completed?"Reabrir tarefa":"Concluir tarefa";completionButton.Background=completed?Tone("Selection"):Tone("ButtonSurface");System.Windows.Automation.AutomationProperties.SetName(completionButton,completed?"Reabrir tarefa":"Concluir tarefa");}
  PaintPins(Rows(data,"pins"));
  var serialized=data["turns"]?.ToJsonString()??"";if(serialized==lastTurns)return;lastTurns=serialized;
  var offset=historyScroll?.VerticalOffset??0;var stick=renderedChat!=chat||(historyScroll?.ScrollableHeight??0)-offset<45;renderedChat=chat;
  messages.Children.Clear();turnCards.Clear();workingClock=null;limitNote=null;lastTurnId=S(turns.LastOrDefault(),"id");FollowContinuation(turns);
  firstTurn=S(earlierTurns.FirstOrDefault()??turns.FirstOrDefault(),"id");
  earlierMessages=(earlierTurns.Count>0?earlierHasOlder:S(data,"hasOlder")=="true")&&firstTurn!="";
  if(turns.Count==0)messages.Children.Add(NewChatGreeting(Rows(projectData,"profiles").FirstOrDefault(p=>S(p,"id")==agent)));
  if(earlierMessages)messages.Children.Add(Button("Carregar mensagens anteriores",LoadEarlier));
  foreach(var turn in earlierTurns.Concat(turns).DistinctBy(t=>S(t,"id"))) {
   var card=ChatTurn(turn);turnCards[S(turn,"id")]=card;messages.Children.Add(card);
  }
  await Dispatcher.InvokeAsync(()=>{if(epoch!=generation||chat!=selected||historyScroll is null)return;if(stick)historyScroll.ScrollToEnd();else historyScroll.ScrollToVerticalOffset(offset);historyScroll.UpdateLayout();},DispatcherPriority.Loaded);if(epoch==generation)Uncover();
  if(VoiceChat&&epoch==generation)await HandOver(turns.LastOrDefault());
 }
 async Task LoadEarlier()
 {
  if(firstTurn==""||historyScroll is null)return;
  loadingEarlier=true;
  var epoch=generation;var offset=historyScroll.VerticalOffset;var height=historyScroll.ExtentHeight;
  try{var previous=await Workspace("chat",new{chat,before=firstTurn});if(epoch!=generation)return;earlierTurns.InsertRange(0,Rows(previous,"turns"));earlierHasOlder=S(previous,"hasOlder")=="true";lastTurns="";await RefreshChat();await Dispatcher.InvokeAsync(()=>{if(epoch==generation&&historyScroll is not null)historyScroll.ScrollToVerticalOffset(offset+historyScroll.ExtentHeight-height);},DispatcherPriority.Loaded);}finally{loadingEarlier=false;}
 }
 async Task Checkpoint()
 {
  if(chat=="")return;
  var data=await Workspace("checkpoint",new{chat});
  var labels=new Dictionary<string,string>{{"objective","Objetivo"},{"decisions","Decisões"},{"files","Arquivos"},{"checks","Verificações"},{"pending","Pendências"}};
  var fields=data["checkpoint"]!.AsObject().Select(x=>new Field(x.Key,labels.GetValueOrDefault(x.Key,x.Key),x.Value?.ToString()??"",null,false,true)).ToArray();
  await Form("Checkpoint",fields,async values=>{var changed=values.Where(x=>x.Value.ToString()!=S(data["checkpoint"],x.Key)).ToDictionary(x=>x.Key,x=>x.Value);if(changed.Count>0)await Workspace("checkpoint",new{chat,fields=changed});});
 }
}
