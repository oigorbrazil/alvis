using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace OpusAgent.Native;
public partial class MainWindow : Window
{
 readonly LocalApi api = new();
 readonly DockPanel root = new();
 readonly ContentControl page = new();
 readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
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
 ComboBox? provider;
 ComboBox? model;
 CheckBox? write;
 Button? send;
 bool refreshing, sending;
 int generation;
 string lastTurns = "";
 string newChatRequest = Guid.NewGuid().ToString(), sendRequest = "", sendSignature = "";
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
 bool earlierHasOlder, loadingEarlier;
 string firstTurn="";
 readonly string preferences = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Opus Agent", "native-preferences.json");
 static string S(JsonNode? n, string key) => n?[key]?.ToString() ?? "";
 static bool True(JsonNode? n,string key)=>S(n,key) is "true" or "1";
 static string StateName(string value)=>value switch {"succeeded" or "complete" or "completed"=>"Concluído","running"=>"Em andamento","starting"=>"Iniciando","stopping"=>"Interrompendo","needs_input"=>"Aguardando sua resposta","failed" or "error"=>"Falhou","cancelled"=>"Cancelado","pending"=>"Aguardando autenticação","skipped_no_changes"=>"Sem novidades · nenhuma chamada à IA","skipped_precheck"=>"Não executada pela pré-checagem","skipped_unavailable"=>"Pasta indisponível ou ocupada","dispatch_failed"=>"Falha ao iniciar",_=>value};
 static IEnumerable<JsonNode> Rows(JsonNode? n, string key) => n?[key] is JsonArray a ? a.OfType<JsonNode>() : [];
 static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
 static TextBlock Text(string value, double size = 14) => new() { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
 static StackPanel Stack(params UIElement[] children) { var p = new StackPanel(); foreach(var c in children) p.Children.Add(c); return p; }
 static WrapPanel Row(params UIElement[] children) { var p = new WrapPanel{Margin=new Thickness(0,8,0,0)}; foreach(var c in children){ if(c is Button { Margin.Bottom: 0 } icon)icon.Margin=new Thickness(0,0,4,8); p.Children.Add(c);} return p; }
 static Border LoadingPage(string text){var label=Muted(text,14);label.HorizontalAlignment=HorizontalAlignment.Center;return new Border{Background=Tone("Surface"),Child=label};}
 Button Button(string title, Func<Task> action, bool primary = false)
 {
  var b = new Button { Content = new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},FontSize=13,HorizontalAlignment=HorizontalAlignment.Left };
  System.Windows.Automation.AutomationProperties.SetName(b,title);
  if (primary) { b.Background = Tone("Primary"); b.Foreground = Tone("PrimaryText");b.BorderThickness=new Thickness(0); }
  b.Click += async (_, _) => { b.IsEnabled = false; try { await Run(action); } finally { if(b!=send&&b!=completionButton)b.IsEnabled=true; } };
  return b;
 }
 async Task Run(Func<Task> action) { operations++;root.IsEnabled=false;try { lastActionError=null;status.Text = ""; await action(); } catch(Exception e) { lastActionError=e.Message;status.Text = e.Message; } finally { operations--;root.IsEnabled=operations==0; } }
 void Show(UIElement content)
 {
  page.Content = content;
  if (SystemParameters.ClientAreaAnimation) page.BeginAnimation(OpacityProperty, new DoubleAnimation(.65, 1, TimeSpan.FromMilliseconds(180)));
 }
 Task<JsonNode> Workspace(string action, object? extras = null)
 {
  var data = extras is null ? new JsonObject() : System.Text.Json.JsonSerializer.SerializeToNode(extras)!.AsObject();
  data["action"] = action;
  if (!data.ContainsKey("workspace")) data["workspace"] = workspace;
  if (!data.ContainsKey("project")) data["project"] = project;
  // A new chat carries its own id and "stop" names one request, so repeating either after a dropped local connection is safe.
  return api.Call("/api/agent-workspace", data,retryRead:action is "project" or "projects" or "chat" or "agent-context" or "new-chat" or "stop");
 }
 public MainWindow(string[] arguments)
 {
  args = arguments;
  Style = (Style)Application.Current.FindResource(typeof(Window));
  Title = "Opus Agent"; Width = 1360; Height = 900; MinWidth = 860; MinHeight = 600; WindowStartupLocation = WindowStartupLocation.CenterScreen;
  SourceInitialized+=(_,_)=>DesktopIntegration.Caption(this);
  if(args.Contains("--compact-smoke")){Width=900;Height=720;}
  if(args.Contains("--reference-preview")&&!args.Contains("--compact-smoke")){Width=1456;Height=939;}
  Content = root;
  status.Visibility=Visibility.Collapsed;
  System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock)).AddValueChanged(status,(_,_)=>status.Visibility=string.IsNullOrEmpty(status.Text)?Visibility.Collapsed:Visibility.Visible);
  BuildShell();
  Show(LoadingPage("Abrindo seu espaço de trabalho…"));
  Loaded += async (_, _) => { try { await Start(); } catch(Exception e) { status.Text=e.Message; if(args.Contains("--smoke")){var report=Array.IndexOf(args,"--report");if(report>=0)await File.WriteAllTextAsync(args[report+1],e.ToString());Application.Current.Shutdown(1);} } };
  timer.Tick += async (_, _) => { if (refreshing||loadingEarlier) return; refreshing = true; try { await api.Call("/api/ping"); if(route == "Agentes" && chat != "") await RefreshChat();await PollAgentNotifications(); } catch(Exception e) { status.Text = e.Message; if(args.Contains("--smoke")){var report=Array.IndexOf(args,"--report");if(report>=0)await File.AppendAllTextAsync(args[report+1]+".background-errors",e.ToString()+"\n");} } finally { refreshing = false; } };
  Closed += (_, _) => { timer.Stop();notificationIcon?.Dispose();notificationImage?.Dispose(); api.Dispose(); };
  Closing+=(_,e)=>{if(NoteDirty&&!LeaveNote()||!LeaveAgentSettings())e.Cancel=true;};
 }
 async Task Start()
 {
  var launcherIndex = Array.IndexOf(args, "--launcher");
  var urlIndex = Array.IndexOf(args, "--url");
  if(urlIndex >= 0 && urlIndex + 1 < args.Length) api.Configure(args[urlIndex+1]);
  else await api.Connect(launcherIndex >= 0 && launcherIndex+1 < args.Length ? args[launcherIndex+1] : Path.Combine(AppContext.BaseDirectory, "launcher.json"));
  try { workspace = S(JsonNode.Parse(await File.ReadAllTextAsync(preferences)), "workspace"); } catch (IOException) { } catch (System.Text.Json.JsonException) { }
  await Navigate("Agentes"); timer.Start();_ = RefreshAgentQuota();
  if(args.Contains("--settings")&&!args.Contains("--smoke"))await OpenAppSettings();
  if(args.Contains("--smoke")) {
   await api.Call("/api/ping");
   if(args.Contains("--exercise"))await Exercise();
   if(args.Contains("--reference-preview"))await ReferencePreview();
   foreach(var name in new[]{"Second Brain","Automações","Contas","Integrações","Dispositivos","Agentes"}) {
    await InvokeNavigation(name);
    if(name=="Second Brain"&&(args.Contains("--exercise")||args.Contains("--reference-preview")))await ExerciseNotes();
    var flag=name switch{"Second Brain"=>"--notes-screenshot","Automações"=>"--automations-screenshot","Contas"=>"--accounts-screenshot","Integrações"=>"--integrations-screenshot","Dispositivos"=>"--devices-screenshot",_=>""};if(flag!="")await Screenshot(flag);
   }
   await Screenshot();
   var report=Array.IndexOf(args,"--report");if(report>=0)await File.WriteAllTextAsync(args[report+1],"All six native pages loaded. No provider execution requested.");
   Application.Current.Shutdown(0);
  }
 }
 async Task Screenshot(string flag="--screenshot")
 {
  var index = Array.IndexOf(args, flag); if(index < 0 || index+1 >= args.Length) return;
  await Task.Delay(250);
  await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
  var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
  bitmap.Render(root); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
  using var file = File.Create(args[index+1]); encoder.Save(file);
 }
 async Task Navigate(string name)
 {
  if(name is "Contas" or "Integrações" or "Dispositivos"){await OpenAppSettings(name=="Contas"?"accounts":name=="Integrações"?"integrations":"devices");return;}
  if(!LeaveAgentSettings())return;settingsDetail=null;
  if(route=="Second Brain"&&name!=route&&!LeaveNote())return;
  if(route=="Second Brain"&&name!=route)noteEditing=false;
  route = name; generation++; chat = "";activeRequest=""; messages = null; prompt = null;
  UpdateNavigation();
  Show(LoadingPage("Carregando…"));
  switch(name) { case "Agentes": await Agents(); break; case "Second Brain": await Notes(); break; case "Automações": await Automations(); break; case "Contas": await Accounts(); break; case "Integrações": await Integrations(); break; case "Dispositivos": await Devices(); break; }
 }
 async Task OpenAgent(JsonNode bot)
 {
  if(!LeaveAgentSettings())return;
  RememberComposer();
  agentRosterOpen=false;
  generation++;activeRequest=""; project=S(bot,"project_id"); agent=S(bot,"id"); chat=S(bot,"latest_chat");
  rosterProjects=false;
  if(chat=="")newChatRequest=Guid.NewGuid().ToString();
  projectData=await Workspace("project"); await ChatScreen();
 }
 async Task ChatScreen()
 {
  if(!LeaveAgentSettings())return;settingsDetail=null;
  generation++; lastTurns="";activeRequest="";earlierTurns.Clear();earlierHasOlder=false;firstTurn="";
  var layout=new DockPanel();
  var owner=Rows(projectData,"profiles").FirstOrDefault(x=>S(x,"id")==agent);
  var identity=new DockPanel();var avatar=Avatar(owner,30);avatar.Margin=new Thickness(4,0,10,0);DockPanel.SetDock(avatar,Dock.Left);identity.Children.Add(avatar);var name=OneLine(Label(S(owner,"name"),14.5,true));chatAgentTitle=name;var place=OneLine(Muted(True(projectData["project"],"personal")?"":" · "+S(projectData["project"],"name"),13));var identityText=new StackPanel{Orientation=Orientation.Horizontal};identityText.Children.Add(name);identityText.Children.Add(place);identity.Children.Add(identityText);
  var header=new Grid{Height=52,Margin=new Thickness(12,0,14,0)};header.ColumnDefinitions.Add(new ColumnDefinition());header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});header.Children.Add(identity);
  var more=IconButton("more","Mais ações do agente",()=>Task.CompletedTask);more.Click+=(_,_)=>{var bot=Rows(catalog,"bots").First(x=>S(x,"id")==agent);var menu=AgentMenu(bot);menu.PlacementTarget=more;menu.IsOpen=true;};
  var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};tools.Children.Add(IconButton("compose","Nova conversa",NewAgentChat));tools.Children.Add(IconButton("panel","Configurações do agente",()=>agentSettingsOpen?CloseAgentSettings():OpenAgentSettings()));tools.Children.Add(more);Grid.SetColumn(tools,1);header.Children.Add(tools);
  var showAgents=IconButton("sidebar","Agentes e conversas",()=>{if(chatNarrow)agentRosterOpen=!agentRosterOpen;else sidebarHidden=!sidebarHidden;ArrangeChat();return Task.CompletedTask;});DockPanel.SetDock(showAgents,Dock.Left);identity.Children.Insert(0,showAgents);
  chatTabs=new StackPanel();UpdateChatTabs();
  chatRail=new ScrollViewer{Content=chatTabs,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=220};

  DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);
  provider=new ComboBox{MinWidth=180};
  foreach(var p in Rows(projectData,"profiles")) provider.Items.Add(new ComboBoxItem{Content=S(p,"name")+" · "+OptionLabel(S(p,"provider")),Tag=S(p,"id")});
  provider.SelectedItem=provider.Items.Cast<ComboBoxItem>().FirstOrDefault(x=>(string)x.Tag==agent) ?? provider.Items.Cast<ComboBoxItem>().FirstOrDefault();
  model=new ComboBox{Width=200,IsEditable=true,ToolTip="Modelo (vazio usa o padrão do agente)"};
  var modelCatalog=await api.Call("/api/models");
  void Models(){var identity=(provider.SelectedItem as ComboBoxItem)?.Tag?.ToString();var selectedProvider=S(Rows(projectData,"profiles").FirstOrDefault(p=>S(p,"id")==identity),"provider");model.ItemsSource=Rows(modelCatalog["catalog"]?["providers"],selectedProvider).Select(m=>S(m,"id")).Prepend("Padrão").ToArray();var preferred=S(Rows(projectData,"profiles").FirstOrDefault(p=>S(p,"id")==identity),"model");model.Text=preferred==""?"Padrão":preferred;}
  provider.SelectionChanged+=(_,_)=>{Models();UpdateQuotaButton();};Models();
  folderPicker=new ComboBox{MinWidth=160,ToolTip="Pasta do chat"};
  foreach(var folder in Rows(projectData,"folders"))folderPicker.Items.Add(new ComboBoxItem{Content=S(folder,"label"),Tag=S(folder,"id")});
  var currentFolder=chat==""?S(projectData["project"],"primary_folder"):S(Rows(projectData,"chats").FirstOrDefault(c=>S(c,"id")==chat),"folder_id");
  folderPicker.SelectedItem=folderPicker.Items.Cast<ComboBoxItem>().FirstOrDefault(f=>f.Tag?.ToString()==currentFolder)??folderPicker.Items.Cast<ComboBoxItem>().FirstOrDefault();folderPicker.IsEnabled=chat=="";
  write=new CheckBox{Content="Permitir alterações",IsChecked=false};
  reset=new CheckBox{Content="Renovar contexto",IsChecked=false};
  prompt=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=85,MaxHeight=180,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var draftKey=project+":"+agent+":"+chat;prompt.Text=drafts.GetValueOrDefault(draftKey,"");
  selectedAttachments=attachmentDrafts.TryGetValue(draftKey,out var files)?files:(attachmentDrafts[draftKey]=new List<JsonNode>());
  var composer=prompt;composer.TextChanged+=(_,_)=>drafts[DraftKey]=composer.Text;
  System.Windows.Automation.AutomationProperties.SetName(prompt,"Mensagem para o agente");
  System.Windows.Automation.AutomationProperties.SetName(provider,"Agente do próximo pedido");
  System.Windows.Automation.AutomationProperties.SetName(model,"Modelo do próximo pedido");
  prompt.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter&&(Keyboard.Modifiers==ModifierKeys.None||Keyboard.Modifiers==ModifierKeys.Control)){e.Handled=true;if(!e.IsRepeat)await Run(Send);}};
  send=SendButton("Enviar",Send);
  stopButton=Button("Interromper",async()=>{if(activeRequest!=""){await Workspace("stop",new{chat,request=activeRequest});await RefreshChat();}});stopButton.Visibility=Visibility.Collapsed;
  completionButton=null;
  var footer=ChatComposer();
  RestoreComposer();
  DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
  messages=new StackPanel{MaxWidth=732,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(32,8,32,8)};historyScroll=new ScrollViewer{Content=messages};
  var historyHost=new Grid();historyHost.Children.Add(historyScroll);var latest=IconButton("arrow-down","Última resposta",()=>{historyScroll?.ScrollToEnd();return Task.CompletedTask;},34);latest.Background=Tone("Popup");latest.BorderThickness=new Thickness(1);Corner.SetRadius(latest,new CornerRadius(17));latest.HorizontalAlignment=HorizontalAlignment.Center;latest.VerticalAlignment=VerticalAlignment.Bottom;latest.Margin=new Thickness(0,0,0,8);latest.Visibility=Visibility.Collapsed;historyHost.Children.Add(latest);historyScroll.ScrollChanged+=(_,_)=>latest.Visibility=historyScroll.ScrollableHeight-historyScroll.VerticalOffset>60?Visibility.Visible:Visibility.Collapsed;layout.Children.Add(historyHost);
  chatGrid=new Grid();chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(240)});chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0)});chatGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0)});
  chatGrid.Background=Tone("Surface");chatGrid.Children.Add(SidebarSurface(Roster(agent)));Grid.SetColumn(layout,1);chatGrid.Children.Add(layout);
  var splitter=new GridSplitter{Width=6,HorizontalAlignment=HorizontalAlignment.Stretch,ResizeBehavior=GridResizeBehavior.PreviousAndNext,Background=Brushes.Transparent};splitter.MouseEnter+=(_,_)=>splitter.Background=Tone("Edge");splitter.MouseLeave+=(_,_)=>splitter.Background=Brushes.Transparent;Grid.SetColumn(splitter,2);chatGrid.Children.Add(splitter);
  contextPane=new ContentControl();Grid.SetColumn(contextPane,3);chatGrid.Children.Add(contextPane);contextOpen=false;
  chatGrid.SizeChanged+=(_,_)=>ArrangeChat();Show(chatGrid);ArrangeChat();_ = RefreshAgentQuota();
  RevealSelectedChat();
  if(chat!="")await RefreshChat();else messages.Children.Add(NewChatGreeting(owner));
 }
 UIElement NewChatGreeting(JsonNode? owner)
 {
  var face=Avatar(owner,56);face.HorizontalAlignment=HorizontalAlignment.Center;
  var title=Label(S(owner,"name"),24,true);title.TextAlignment=TextAlignment.Center;title.Margin=new Thickness(0,16,0,6);
  var note=Muted("Nova conversa. O contexto compartilhado deste agente acompanha o pedido.",14);note.TextAlignment=TextAlignment.Center;
  var context=Button("Consultar contexto do agente",ToggleContext);context.HorizontalAlignment=HorizontalAlignment.Center;context.Margin=new Thickness(0,18,0,0);
  var panel=Stack(face,title,note,context);panel.Margin=new Thickness(0,96,0,0);return panel;
 }
 bool chatNarrow,sidebarHidden;
 // Side list, conversation and settings share the width. Below the thresholds one of them steps aside; the chat stays mounted.
 void ArrangeChat()
 {
  if(chatGrid is null)return;
  double width=chatGrid.ActualWidth;bool narrow=chatNarrow=width<(contextOpen?1060:720);
  bool list=narrow?agentRosterOpen:!sidebarHidden,settings=contextOpen&&!(narrow&&agentRosterOpen),conversation=!narrow||!agentRosterOpen&&(!contextOpen||width>=760);
  GridLength Fill()=>new(1,GridUnitType.Star);
  chatGrid.ColumnDefinitions[0].Width=!list?new GridLength(0):narrow?Fill():new GridLength(288);chatGrid.Children[0].Visibility=list?Visibility.Visible:Visibility.Collapsed;
  if(rosterBackButton is not null)rosterBackButton.Visibility=narrow?Visibility.Visible:Visibility.Collapsed;
  chatGrid.ColumnDefinitions[1].Width=conversation?Fill():new GridLength(0);chatGrid.Children[1].Visibility=conversation?Visibility.Visible:Visibility.Collapsed;
  chatGrid.ColumnDefinitions[2].Width=new GridLength(settings&&conversation?6:0);
  var pane=chatGrid.ColumnDefinitions[3];
  if(!settings)pane.Width=new GridLength(0);
  else if(!conversation)pane.Width=Fill();
  else if(pane.Width.IsStar||pane.Width.Value==0||narrow)pane.Width=new GridLength(narrow?340:380);
 }
 async Task ToggleContext()
 {
  if(agentSettingsOpen&&settingsSection=="context"){await CloseAgentSettings();return;}
  await OpenAgentSettings("context");
 }
 void UpdateChatTabs()
 {
  if(chatTabs is null)return;chatTabs.Children.Clear();selectedChatTab=null;
  foreach(var c in Rows(projectData,"chats").Where(x=>S(x,"agent_id")==agent&&S(x,"title").Contains(agentChatQuery,StringComparison.OrdinalIgnoreCase))){
   bool active=S(c,"id")==chat;var title=OneLine(Label(S(c,"title"),13,active));if(!active)title.Foreground=Tone("Muted");
   var tab=Plain(title,S(c,"title"),()=>SelectAgentChat(S(c,"id")));tab.ToolTip=S(c,"title");tab.HorizontalContentAlignment=HorizontalAlignment.Stretch;tab.Padding=new Thickness(10,6,10,6);tab.Background=active?Tone("Selection"):Brushes.Transparent;chatTabs.Children.Add(tab);if(active)selectedChatTab=tab;
  }
  RevealSelectedChat();
 }
 void RevealSelectedChat()
 {
  var tab=selectedChatTab;var epoch=generation;
  Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{if(epoch==generation&&tab is not null&&tab==selectedChatTab&&tab.IsVisible)tab.BringIntoView();});
 }
 async Task Send()
 {
  if(sending||prompt is null||string.IsNullOrWhiteSpace(prompt.Text))return;
  sending=true; if(send is not null)send.IsEnabled=false;
  try {
   if(chat=="") { var created=await Workspace("new-chat",new{agent,request=newChatRequest,folder=(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??""});chat=S(created,"id");if(folderPicker is not null)folderPicker.IsEnabled=false;drafts[DraftKey]=prompt.Text;attachmentDrafts[DraftKey]=selectedAttachments; }
   var command=new JsonObject{["chat"]=chat,["profile"]=(provider!.SelectedItem as ComboBoxItem)?.Tag?.ToString(),["prompt"]=prompt.Text,["model"]=model!.Text.Trim()=="Padrão"?"":model.Text.Trim(),["mode"]=write!.IsChecked==true?"write":"read-only",["reset"]=reset!.IsChecked==true};
   command["attachments"]=new JsonArray(selectedAttachments.Select(a=>(JsonNode?)JsonValue.Create(S(a,"id"))).ToArray());
   if(sendSignature!=command.ToJsonString()){sendSignature=command.ToJsonString();sendRequest=Guid.NewGuid().ToString();}
   command["request"]=sendRequest;
   await Workspace("send",command);
   sendSignature="";prompt.Clear();selectedAttachments.Clear();UpdateAttachmentChips();reset.IsChecked=false;await RefreshChat();projectData=await Workspace("project");UpdateChatTabs();
  } finally {sending=false;if(send is not null)send.IsEnabled=true;}
 }
 async Task RefreshChat()
 {
  _ = RefreshAgentQuota();
  var epoch=generation;var selected=chat;
  var data=await api.Call("/api/agent-workspace",new{action="chat",project,chat=selected},retryRead:true);
  if(epoch!=generation||chat!=selected||messages is null)return;
  completed=S(data,"taskCompleted")=="true";
  var turns=Rows(data,"turns").ToList();
  activeRequest=S(turns.LastOrDefault(x=>new[]{"starting","running","stopping","needs_input"}.Contains(S(x,"state"))),"id");
  if(stopButton is not null)stopButton.Visibility=activeRequest==""?Visibility.Collapsed:Visibility.Visible;
  if(send is not null)send.IsEnabled=!sending;
  UpdateQueue(data["queue"]);
  UpdateContextUsage(turns);
  if(completionButton is not null){completionButton.IsEnabled=activeRequest=="";completionButton.ToolTip=completed?"Reabrir tarefa":"Concluir tarefa";completionButton.Background=completed?Tone("Selection"):Tone("ButtonSurface");System.Windows.Automation.AutomationProperties.SetName(completionButton,completed?"Reabrir tarefa":"Concluir tarefa");}
  var serialized=data["turns"]?.ToJsonString()??"";if(serialized==lastTurns)return;lastTurns=serialized;
  var offset=historyScroll?.VerticalOffset??0;var stick=renderedChat!=chat||(historyScroll?.ScrollableHeight??0)-offset<45;renderedChat=chat;
  messages.Children.Clear();
  firstTurn=S(earlierTurns.FirstOrDefault()??turns.FirstOrDefault(),"id");
  if((earlierTurns.Count>0?earlierHasOlder:S(data,"hasOlder")=="true")&&firstTurn!="")messages.Children.Add(Button("Carregar mensagens anteriores",LoadEarlier));
  foreach(var turn in earlierTurns.Concat(turns).DistinctBy(t=>S(t,"id"))) {
   messages.Children.Add(ChatTurn(turn));
  }
  await Dispatcher.InvokeAsync(()=>{if(epoch!=generation||historyScroll is null)return;if(stick)historyScroll.ScrollToEnd();else historyScroll.ScrollToVerticalOffset(offset);},DispatcherPriority.Loaded);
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
