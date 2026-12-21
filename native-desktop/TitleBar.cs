using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Alvis.Native;
// One bar holds the app menu, the side list, the history, the agent on screen and the window buttons.
public partial class MainWindow
{
 const double BarHeight=44;
 record PageSidebar(Action Arrange,bool Pinned);
 record Place(string Route,string Workspace,string Project,string Agent,string Chat,string Section);
 readonly List<Place> places=[];
 int placeIndex=-1;
 bool travelling;
 PageSidebar? pageSidebar;
 Grid? barLead;
 Border? barLine;
 ContentControl? barTitle,barTools;
 Button? barSidebar,barBack,barForward,barAgents,barProjects,maximizeButton;

 void UseTitleBar()
 {
  WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=BarHeight,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0,0,0,1),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
  SourceInitialized+=(_,_)=>HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!.AddHook(WindowMessage);
  StateChanged+=(_,_)=>FitWindow();DpiChanged+=(_,_)=>FitWindow();
  PreviewKeyDown+=async(_,e)=>{
   if(starting||farewell!=null)return;
   var key=e.Key==Key.System?e.SystemKey:e.Key;
   if(LoginOpen){if(key==Key.Escape){e.Handled=true;await Run(CloseLogin);}return;}
   if(Keyboard.Modifiers==ModifierKeys.Alt&&key is(Key.Left or Key.Right)){e.Handled=true;await StepHistory(key==Key.Left?-1:1);}
   else if(Keyboard.Modifiers==ModifierKeys.Control&&key==Key.B&&barSidebar?.IsEnabled==true){e.Handled=true;ToggleSidebar();}
   else if(Keyboard.Modifiers==ModifierKeys.Control&&key==Key.K){e.Handled=true;if(!e.IsRepeat)ToggleSearch();}
   else if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)&&key==Key.A){e.Handled=true;if(!e.IsRepeat)ToggleNotices();}
  };
  PreviewMouseDown+=async(_,e)=>{if(e.ChangedButton is MouseButton.XButton1 or MouseButton.XButton2){e.Handled=true;await StepHistory(e.ChangedButton==MouseButton.XButton1?-1:1);}};
 }
 async Task StepHistory(int step){if((step<0?barBack:barForward)?.IsEnabled==true)await Run(()=>Travel(step));}

 // Same look as IconButton, without its busy handling: the window buttons must answer while a request runs.
 static Button BarButton(string name,UIElement icon,Action action,double width=32,double height=32)
 {
  var button=new Button{Content=icon,Width=width,Height=height,Padding=new Thickness(0),Margin=new Thickness(0),Background=Brushes.Transparent,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,ToolTip=name};
  ToolTipService.SetShowOnDisabled(button,true);AutomationProperties.SetName(button,name);WindowChrome.SetIsHitTestVisibleInChrome(button,true);button.Click+=(_,_)=>action();return button;
 }
 // A button keeps its own height in a row, and the room the style leaves below it would lift it above the others.
 static StackPanel Across(params UIElement[] children)
 {
  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  foreach(var child in children){
   if(child is Button button){button.VerticalAlignment=VerticalAlignment.Center;if(button.ReadLocalValue(FrameworkElement.MarginProperty)==DependencyProperty.UnsetValue)button.Margin=new Thickness(0,0,8,0);}
   row.Children.Add(child);
  }
  return row;
 }
 UIElement TitleBar()
 {
  Button menu=null!;menu=BarButton("Menu do aplicativo",Symbol("menu",19),()=>OpenAppMenu(menu));
  barSidebar=BarButton("Lista lateral (Ctrl+B)",Symbol("sidebar",18),ToggleSidebar);
  barBack=BarButton("Voltar no histórico (Alt+←)",Symbol("chevron-left",18),async()=>await StepHistory(-1));
  barForward=BarButton("Avançar no histórico (Alt+→)",Symbol("chevron",18),async()=>await StepHistory(1));
  barAgents=BarButton("Mostrar agentes",Symbol("bot",16),async()=>await Run(()=>ShowList(false)),34,28);barProjects=BarButton("Mostrar projetos",Symbol("folder",16),async()=>await Run(()=>ShowList(true)),34,28);
  var lists=new Border{Child=Across(barAgents,barProjects),CornerRadius=new CornerRadius(9),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,10,0)};
  var find=BarButton("Buscar em tudo (Ctrl+K)",Symbol("search",18),ToggleSearch);
  var controls=Across(menu,barSidebar,barBack,barForward,find);controls.Margin=new Thickness(12,0,0,0);
  barLead=new Grid();barLead.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});barLead.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetColumn(lists,1);barLead.Children.Add(controls);barLead.Children.Add(lists);
  barTitle=new ContentControl{Focusable=false,Margin=new Thickness(16,0,12,0),VerticalAlignment=VerticalAlignment.Center};barTools=new ContentControl{Focusable=false,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
  foreach(var group in new UIElement[]{barLead,barTitle,barTools})BindingOperations.SetBinding(group,IsEnabledProperty,new Binding(nameof(IsEnabled)){Source=work});
  var minimize=CaptionButton("Minimizar","M0,5 L10,5",()=>WindowState=WindowState.Minimized);
  maximizeButton=CaptionButton("Maximizar","M0,0 L10,0 L10,10 L0,10 Z",ToggleMaximized);
  var close=CaptionButton("Fechar","M0,0 L10,10 M10,0 L0,10",Close);
  close.MouseEnter+=(_,_)=>{close.Background=Brush("#C42B1C");((System.Windows.Shapes.Path)close.Content).Stroke=Brushes.White;};close.MouseLeave+=(_,_)=>{close.Background=Brushes.Transparent;((System.Windows.Shapes.Path)close.Content).Stroke=Tone("Ink");};
  var bar=new Grid();foreach(var width in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,GridLength.Auto})bar.ColumnDefinitions.Add(new ColumnDefinition{Width=width});
  UIElement[] cells=[barLead,barTitle,barTools,Across(Bell(),minimize,maximizeButton,close)];for(int i=0;i<cells.Length;i++){Grid.SetColumn(cells[i],i);bar.Children.Add(cells[i]);}
  FitWindow();PaintTitleBar();
  // Rail and bar share one tone and one line: a single frame around the page, the same on every area.
  barLine=new Border{Height=1,Background=Tone("Edge"),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(RailWidth,0,0,0)};
  var host=new Grid{Height=BarHeight,Background=Tone("Pane")};host.Children.Add(bar);host.Children.Add(barLine);return host;
 }
 static Button CaptionButton(string name,string shape,Action action)
 {
  var button=BarButton(name,new System.Windows.Shapes.Path{Data=Geometry.Parse(shape),Stroke=Tone("Ink"),StrokeThickness=1,Width=11,Height=11,SnapsToDevicePixels=true},action,46,BarHeight-1);
  button.VerticalAlignment=VerticalAlignment.Top;button.Focusable=false;Corner.SetRadius(button,new CornerRadius(0));return button;
 }
 void ToggleMaximized(){if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this);}
 void FitWindow()
 {
  bool full=WindowState==WindowState.Maximized;
  if(maximizeButton is not null){
   var name=full?"Restaurar":"Maximizar";maximizeButton.ToolTip=name;AutomationProperties.SetName(maximizeButton,name);
   ((System.Windows.Shapes.Path)maximizeButton.Content).Data=Geometry.Parse(full?"M0,2.5 L7.5,2.5 L7.5,10 L0,10 Z M2.5,2.5 L2.5,0 L10,0 L10,7.5 L7.5,7.5":"M0,0 L10,0 L10,10 L0,10 Z");
  }
  // Windows lets a maximized window overhang the screen by its frame; keep the content inside.
  if(!full){root.Margin=new Thickness(0);return;}
  var dpi=VisualTreeHelper.GetDpi(this);uint value=(uint)dpi.PixelsPerInchX;double overhang=GetSystemMetricsForDpi(92,value);
  root.Margin=new Thickness((GetSystemMetricsForDpi(32,value)+overhang)/dpi.DpiScaleX,(GetSystemMetricsForDpi(33,value)+overhang)/dpi.DpiScaleY,(GetSystemMetricsForDpi(32,value)+overhang)/dpi.DpiScaleX,(GetSystemMetricsForDpi(33,value)+overhang)/dpi.DpiScaleY);
 }
 [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index,uint dpi);
 // Reporting the button as the system one gives it the Windows 11 snap layouts; the clicks then arrive as window messages.
 IntPtr WindowMessage(IntPtr window,int message,IntPtr word,IntPtr extra,ref bool handled)
 {
  const int HitTest=0x84,Down=0xA1,Up=0xA2,Leave=0x2A2,MaximizeHit=9;
  if(maximizeButton is null||!maximizeButton.IsVisible)return IntPtr.Zero;
  if(message==HitTest){
   long packed=extra.ToInt64();var point=maximizeButton.PointFromScreen(new Point((short)(packed&0xFFFF),(short)(packed>>16&0xFFFF)));
   bool over=point.X>=0&&point.Y>=0&&point.X<maximizeButton.ActualWidth&&point.Y<maximizeButton.ActualHeight&&(WindowState==WindowState.Maximized||point.Y>=6);
   maximizeButton.Background=over?Tone("Selection"):Brushes.Transparent;
   if(over){handled=true;return MaximizeHit;}
  }
  else if(message==Leave)maximizeButton.Background=Brushes.Transparent;
  else if(message is Down or Up&&word.ToInt64()==MaximizeHit){handled=true;if(message==Up)ToggleMaximized();}
  return IntPtr.Zero;
 }

 void OpenAppMenu(Button target)
 {
  var menu=new ContextMenu();
  void Add(string title,Func<Task> action,string keys=""){var item=new MenuItem{Header=title,InputGestureText=keys};item.Click+=async(_,_)=>await Run(action);menu.Items.Add(item);}
  async Task Create(Func<Task> action){if(route!="Agentes"||agentSettingsOpen)await Navigate("Agentes");if(route=="Agentes"&&!agentSettingsOpen)await action();}
  Add("Novo agente",()=>Create(CreateAgent));Add("Adicionar projeto",()=>Create(CreateProject));
  Add("Buscar em tudo",()=>{Dispatcher.BeginInvoke(OpenSearch);return Task.CompletedTask;},"Ctrl+K");
  menu.Items.Add(new Separator());
  Add("Configurações",()=>OpenAppSettings());Add("Verificar atualizações",()=>OpenAppSettings("updates"));
  menu.Items.Add(new Separator());
  Add("Sair",()=>{Dispatcher.BeginInvoke(Quit);return Task.CompletedTask;});
  menu.PlacementTarget=target;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;
 }
 async Task ShowList(bool projects)
 {
  if(route!="Agentes"||agentSettingsOpen&&!agentSettingsDocked){await Navigate("Agentes");if(route!="Agentes")return;}
  rosterProjects=projects;updateRoster?.Invoke();
  if(chatNarrow&&messages is not null)agentRosterOpen=true;else sidebarHidden=false;
  pageSidebar?.Arrange();PaintTitleBar();
 }
 void ToggleSidebar()
 {
  if(messages is not null&&chatNarrow)agentRosterOpen=!agentRosterOpen;else sidebarHidden=!sidebarHidden;
  pageSidebar?.Arrange();
 }
 // The title starts where the page starts, after the side list when there is one.
 void AlignTitleBar(double sidebar)
 {
  if(barLead is null)return;
  barLead.Width=sidebar>0?RailWidth+1+sidebar:double.NaN;
 }
 void PaintTitleBar()
 {
  if(barBack is null)return;
  barBack.IsEnabled=placeIndex>0;barForward!.IsEnabled=placeIndex<places.Count-1;barSidebar!.IsEnabled=pageSidebar is {Pinned:false};
  void Paint(Button button,string icon,bool on){button.Background=on?Tone("Selection"):Brushes.Transparent;button.Content=Symbol(icon,16,on?Tone("Ink"):Tone("Muted"));AutomationProperties.SetHelpText(button,on?"Lista atual":"");}
  bool lists=route=="Agentes";Paint(barAgents!,"bot",lists&&!rosterProjects);Paint(barProjects!,"folder",lists&&rosterProjects);
 }
 void SetTitle(UIElement? title=null,UIElement? tools=null)
 {
  if(barTitle is null)return;barTools!.Content=tools;if(title is not null){barTitle.Content=title;return;}
  // The same line of text changes its words, so the name of the area never blinks.
  string name=route==""?"Alvis":areas.FirstOrDefault(a=>a.Route==route)?.Name??route;if(barTitle.Content is TextBlock{Tag:"area"} line){line.Text=name;return;}
  var first=Muted(name,13.5);first.Tag="area";barTitle.Content=first;
 }
 UIElement ChatTitle(System.Text.Json.Nodes.JsonNode? owner)
 {
  // The conversation comes first: it is what changes while the agent stays the same.
  var face=Avatar(owner,22);var name=OneLine(Label("",14,true));name.Margin=new Thickness(9,0,0,0);var place=OneLine(Muted("",13));chatTitle=name;chatAgentTitle=place;PaintChatTitle();
  Button more=null!;more=BarButton("Mais ações do agente",Symbol("more",16),()=>{var menu=AgentMenu(Rows(catalog,"bots").First(x=>S(x,"id")==agent));menu.PlacementTarget=more;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;},30,30);more.Margin=new Thickness(4,0,0,0);if(VoiceChat)more.Visibility=Visibility.Collapsed;
  var row=Across(face,name,place,more);var zone=new Grid{Background=null};zone.Children.Add(row);row.HorizontalAlignment=HorizontalAlignment.Left;
  fitChatTitle=()=>{double room=Math.Max(40,zone.ActualWidth-22-9-34);name.MaxWidth=room;name.Measure(new Size(room,40));place.MaxWidth=Math.Max(0,room-name.DesiredSize.Width);};
  zone.SizeChanged+=(_,_)=>fitChatTitle();return zone;
 }
 TextBlock? chatTitle,chatAgentTitle;Action? fitChatTitle;
 void PaintChatTitle()
 {
  if(chatTitle is null||chatAgentTitle is null)return;var owner=S(Rows(projectData,"profiles").FirstOrDefault(p=>S(p,"id")==agent),"name");bool own=True(projectData["project"],"personal");
  var entry=Rows(projectData,"chats").FirstOrDefault(c=>S(c,"id")==chat);
  var detail=True(entry,"historical")?S(entry,"title"):own?"":S(projectData["project"],"name");
  chatTitle.Text=owner;chatAgentTitle.Text=detail==""?"":" · "+detail;
  chatTitle.ToolTip=chatAgentTitle.ToolTip=owner+chatAgentTitle.Text;fitChatTitle?.Invoke();
 }
 UIElement ChatTools()
 {
  panelButton=BarButton("Painel da conversa",Symbol("list",18),async()=>await Run(ToggleChatPanel));PaintPanelButton();
  return Across(SplitTools(),BarButton("Abrir dispositivos",Symbol("devices",18),()=>_=Run(()=>Navigate("Computadores"))),
   panelButton,BarButton(VoiceChat?"Configurar o agente principal":"Configurações do agente",Symbol("panel",17),async()=>await Run(()=>agentSettingsOpen?CloseAgentSettings():OpenAgentSettings())));
 }

 Place Here()=>route=="Agentes"?messages is null?new(route,workspace,"","","",""):new(route,workspace,project,agent,chat,""):new(route,"","","","",route=="Configurações"?settingsSection:route=="Espaço"?spaceOpen:"");
 void RecordPlace()
 {
  if(route=="Agentes"&&messages is not null&&Rows(catalog,"bots").Any(b=>S(b,"id")==agent))RememberTalk(agent,chat);
  if(travelling)return;var here=Here();
  if(placeIndex>=0&&places[placeIndex]==here){PaintTitleBar();return;}
  // A new conversation only gets its id when the first message is sent.
  if(placeIndex>=0&&here.Chat!=""&&places[placeIndex]==here with{Chat=""})places[placeIndex]=here;
  else{places.RemoveRange(placeIndex+1,places.Count-placeIndex-1);places.Add(here);if(places.Count>50)places.RemoveAt(0);placeIndex=places.Count-1;}
  RememberPlace();PaintTitleBar();
 }
 async Task Travel(int step)
 {
  RecordPlace();int next=placeIndex+step;if(next<0||next>=places.Count)return;var target=places[next];
  travelling=true;
  try{
   if(target.Route!="Configurações"){
    if(!LeaveAgentSettings()||route=="Second Brain"&&!LeaveNote())return;
    RememberComposer();noteEditing=false;settingsDetail=null;agentRosterOpen=false;
   }
   if(target.Route=="Agentes"&&target.Workspace!=workspace){workspace=target.Workspace;catalog=await Workspace("projects");}
   if(target.Agent!=""){
    var previous=project;project=target.Project;
    try{projectData=await Workspace("project");}catch{project=previous;places.RemoveAt(next);if(next<placeIndex)placeIndex--;throw;}
    await ShowConversation(target.Agent,target.Chat);
   }else await(target.Route=="Configurações"?OpenAppSettings(target.Section):target.Route=="Espaço"?OpenSpace(target.Section):Navigate(target.Route));
   if(Here()==target)placeIndex=next;
  }finally{travelling=false;PaintTitleBar();}
 }
}
