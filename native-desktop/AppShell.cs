using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 // The areas, in the order of the rail. The route is the name the app keeps in the history and in the saved place.
 record Area(string Route,string Name,string Icon);
 static readonly Area[] areas=[
  new("Voz","Seu Alvis","mark"),
  new("Início","Dashboard","dashboard"),
  new("Agentes","Agentes","bot"),
  new("Anotações","Anotações","book"),
  new("Second Brain","Cérebro","brain"),
  new("Computadores","Dispositivos","devices"),
  new("Automações","Workflows","flow"),
  new("Tarefas","Tarefas","tasks"),
  new("Ideias","Ideias","bulb"),
  new("Biblioteca","Biblioteca","library"),
  new("Espaço","Criar um espaço","plus")
 ];
 // Only icons: the name, or the content of the area, shows beside the pointer.
 bool railWide;double RailWidth=>railWide?184:56;
 DockPanel? rail;Border? railLine;
 Button? settingsButton;
 StackPanel? quotaRail;
 void BuildShell()
 {
  foreach(var view in new[]{page,cover})if(view.Parent is Panel parent)parent.Children.Remove(view);
  root.Children.Clear();work.Children.Clear();stage.Children.Clear();navigationButtons.Clear();
  Background=root.Background=Tone("Backdrop");
  rail=new DockPanel{Background=Tone("Pane")};var top=new StackPanel{Margin=new Thickness(0,6,0,0)};
  foreach(var area in areas){
   if(area.Route is "Início" or "Espaço")top.Children.Add(new Border{Height=1,Background=Tone("Edge"),Margin=new Thickness(12,6,12,8)});
   // The area already on view stays as it is: a second click does not load it again.
   var button=RailButton(area.Name,()=>route==area.Route&&(route!="Espaço"||spaceOpen=="")&&page.Content is not Border{Child:ProgressBar}?Task.CompletedTask:Navigate(area.Route));top.Children.Add(button);navigationButtons[area.Route]=button;
   if(area.Route=="Voz"){button.MouseEnter+=(_,_)=>railPet?.Hover(true);button.MouseLeave+=(_,_)=>railPet?.Hover(false);}
  }
  spaceRail=new StackPanel();top.Children.Add(spaceRail); // the spaces of the person, under the way to make another
  var bottom=new StackPanel{Margin=new Thickness(0,8,0,10)};
  quotaRail=new StackPanel();bottom.Children.Add(quotaRail);
  settingsButton=RailButton("Configurações",()=>route=="Configurações"?Task.CompletedTask:OpenAppSettings());settingsButton.Margin=new Thickness(8,6,8,3);bottom.Children.Add(settingsButton);
  DockPanel.SetDock(bottom,Dock.Bottom);rail.Children.Add(bottom);
  rail.Children.Add(new ScrollViewer{Content=top,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden}); // a low window still reaches every area
  DockPanel.SetDock(rail,Dock.Left);work.Children.Add(rail);
  // The rail keeps its outline on every area, with or without a list beside it.
  railLine=new Border{Width=1,Background=Tone("Edge")};DockPanel.SetDock(railLine,Dock.Left);work.Children.Add(railLine);
  // Every area stands on the same colour, so changing it never flashes the window behind.
  var place=new Grid{Background=Tone("Surface")};place.Children.Add(page);place.Children.Add(cover);work.Children.Add(place);var bar=TitleBar();DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);BuildSearch();BuildNotices();stage.Children.Add(work);work.PreviewKeyDown-=HoldKeys;work.PreviewKeyDown+=HoldKeys;loginLayer.Visibility=Visibility.Collapsed;loginLayer.Children.Clear();stage.Children.Add(loginLayer);stage.Children.Add(searchLayer);stage.Children.Add(noticeLayer);stage.Children.Add(sheetLayer);HideUndo();toasts.Children.Clear();stage.Children.Add(toasts);searchLayer.IsVisibleChanged+=(_,_)=>CoverSite();noticeLayer.IsVisibleChanged+=(_,_)=>CoverSite();root.Children.Add(stage);SetTitle();FitRail(true);
  Recolour();MountOpening();
 }
 void FitRail(bool always=false)
 {
  if(rail is null||!always)return;
  railWide=false;rail.Width=RailWidth;if(barLine is not null)barLine.Margin=new Thickness(RailWidth,0,0,0);
  UpdateNavigation();UpdateQuotaRail();pageSidebar?.Arrange();
 }
 Button RailButton(string name,Func<Task> action)
 {
  var button=IconButton("more",name,action,32);button.Width=double.NaN;button.HorizontalAlignment=HorizontalAlignment.Stretch;button.Margin=new Thickness(8,0,8,2);Corner.SetRadius(button,new CornerRadius(10));return button;
 }
 // The icon alone, or the icon and its name when there is room. Alone, the name shows under the pointer.
 void FillRail(Button button,UIElement icon,string name,Brush ink,string hint="")
 {
  ToolTipService.SetIsEnabled(button,!railWide||hint!="");ToolTipService.SetPlacement(button,System.Windows.Controls.Primitives.PlacementMode.Right);
  ToolTipService.SetHorizontalOffset(button,8);ToolTipService.SetInitialShowDelay(button,150);ToolTipService.SetBetweenShowDelay(button,0);
  button.HorizontalContentAlignment=railWide?HorizontalAlignment.Left:HorizontalAlignment.Center;button.Padding=new Thickness(railWide?10:0,0,0,0);
  if(!railWide){button.Content=icon;return;}
  var text=OneLine(Label(name,14));text.Foreground=ink;text.Margin=new Thickness(8,0,0,0);text.VerticalAlignment=VerticalAlignment.Center;button.Content=Across(new Border{Width=20,Child=icon},text);
 }
 // Reuse the main pet so painting the rail does not restart its animation.
 PetView? railPet;
 FrameworkElement RailPet()
 {
  railPet??=NewPet(AssistantLook,DashboardMood,true);railPet.SetLook(AssistantLook);
  if(railPet.Parent is Border old)old.Child=null;
  return new Border{Width=30,Height=30,Child=railPet,IsHitTestVisible=false};
 }
 void UpdateNavigation()
 {
  void Paint(Button button,string name,string icon,bool selected)
  {
   var ink=selected?Tone("Ink"):Tone("Muted");button.Background=selected?Tone("Selection"):Brushes.Transparent;FillRail(button,icon=="mark"?RailPet():Symbol(icon,18,ink),name,ink);
   System.Windows.Automation.AutomationProperties.SetHelpText(button,selected?"Área atual":"Abrir "+name);
  }
  foreach(var area in areas)if(navigationButtons.TryGetValue(area.Route,out var button))Paint(button,area.Name,area.Icon,area.Route==route&&(route!="Espaço"||spaceOpen==""));
  PaintSpaceRail();
  if(settingsButton is not null)Paint(settingsButton,"Configurações","gear",route=="Configurações");
  PaintTitleBar();
 }
 // Each ring is one CLI login. The quota belongs to the login, so it stays visible outside the chats.
 void UpdateQuotaRail()
 {
  if(quotaRail is null)return;quotaRail.Children.Clear();
  foreach(var name in QuotaProviders){
   var value=agentQuota?["providers"]?[name]?["remainingPercent"];
   bool known=double.TryParse(value?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var remaining);
   var title="Cota do "+OptionLabel(name)+" · "+(known?Percent(value)+" restante":quotaBusy?"consultando…":"sem leitura atual");
   var tone=remaining<=10?"Danger":remaining<=30?"Warn":"Good";
   double size=railWide?24:30;var ring=new Grid{Width=size,Height=size,Margin=new Thickness(railWide?-2:0,0,railWide?-2:0,0)};
   ring.Children.Add(new System.Windows.Shapes.Ellipse{Stroke=Tone("Edge"),StrokeThickness=2.5});
   if(known&&remaining>0)ring.Children.Add(new System.Windows.Shapes.Path{Data=Arc(Math.Min(remaining,99.9)/100,size,2.5),Stroke=Tone(tone),StrokeThickness=2.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
   var glyph=Symbol(ProviderIcon(name),railWide?13:16,Tone("Ink"));if(!known)glyph.Opacity=.6;glyph.HorizontalAlignment=HorizontalAlignment.Center;ring.Children.Add(glyph);
   var provider=name;var button=RailButton(title,()=>messages is not null&&route=="Agentes"?OpenAgentSettings("usage",quotaProvider:provider):OpenAppSettings("limits","Cota restante"));button.Margin=new Thickness(8,0,8,2);FillRail(button,ring,ProviderName(name)+(known?"  "+Percent(value):""),Tone("Muted"),title);button.ToolTip=QuotaCard(name);quotaRail.Children.Add(button);
  }
 }
 // What the ring holds, under the pointer: each window of the quota with what is left and when it renews.
 UIElement QuotaCard(string name)
 {
  var card=new StackPanel{MinWidth=270,Margin=new Thickness(3,2,3,3)};
  var head=Across(Symbol("gauge",14,Tone("Ink")),Label("Uso",13,true));((FrameworkElement)head.Children[1]).Margin=new Thickness(7,0,0,0);card.Children.Add(head);
  var who=Across(Symbol(ProviderIcon(name),14,Tone("Ink")),Label(ProviderName(name),13,true));((FrameworkElement)who.Children[1]).Margin=new Thickness(7,0,0,0);who.Margin=new Thickness(0,12,0,4);card.Children.Add(who);
  var windows=Rows(agentQuota?["providers"]?[name],"windows").Where(w=>S(w,"id")!="opus"&&w["remainingPercent"] is not null).ToList();
  if(windows.Count==0)card.Children.Add(Muted(quotaBusy?"Consultando o provedor…":"Sem leitura atual da cota.",12));
  foreach(var window in windows){
   double left=Number(window,"remainingPercent");var line=new Grid{Margin=new Thickness(0,6,0,0)};
   foreach(var width in new[]{70.0,double.NaN,82,52})line.ColumnDefinitions.Add(new ColumnDefinition{Width=double.IsNaN(width)?new GridLength(1,GridUnitType.Star):new GridLength(width)});
   var label=Muted(S(window,"label"),12);label.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(label);
   var meter=new ProgressBar{Maximum=100,Value=left,Height=4,VerticalAlignment=VerticalAlignment.Center,Foreground=Tone(left<=10?"Danger":left<=30?"Warn":"Ink"),Background=Tone("Edge"),Focusable=false};Grid.SetColumn(meter,1);line.Children.Add(meter);
   var rest=Label(Percent(window["remainingPercent"])+" restante",12,true);rest.HorizontalAlignment=HorizontalAlignment.Right;rest.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(rest,2);line.Children.Add(rest);
   var renew=Muted(TimeLeft(S(window,"resetsAt")),12);renew.HorizontalAlignment=HorizontalAlignment.Right;renew.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(renew,3);line.Children.Add(renew);
   card.Children.Add(line);
  }
  return card;
 }
 static string TimeLeft(string when)
 {
  if(!DateTimeOffset.TryParse(when,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var at))return "";
  var left=at-DateTimeOffset.UtcNow;if(left<=TimeSpan.Zero)return "agora";
  return left.TotalDays>=1?$"{(int)left.TotalDays}d {left.Hours}h":left.TotalHours>=1?$"{(int)left.TotalHours}h {left.Minutes}m":$"{Math.Max(1,left.Minutes)}m";
 }
 static Geometry Arc(double share,double size,double stroke)
 {
  double radius=(size-stroke)/2,center=size/2,angle=share*2*Math.PI;
  var figure=new PathFigure{StartPoint=new Point(center,center-radius)};
  figure.Segments.Add(new ArcSegment(new Point(center+radius*Math.Sin(angle),center-radius*Math.Cos(angle)),new Size(radius,radius),0,share>.5,SweepDirection.Clockwise,true));
  return new PathGeometry([figure]);
 }
 // Full-bleed work area: list on the left, reading surface on the right, one hairline between them.
 Grid SplitPage(UIElement sidebar,UIElement content,double width=288,bool pinned=false)
 {
  var split=new Grid{Background=Tone("Surface")};split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width)});split.ColumnDefinitions.Add(new ColumnDefinition());
  var side=SidebarSurface(sidebar);split.Children.Add(side);Grid.SetColumn(content,1);split.Children.Add(content);
  void Arrange()
  {
   // Before its first layout the page takes the size of the area it is about to fill, so the title bar never shows a wrong frame.
   double total=split.ActualWidth>0?split.ActualWidth:page.ActualWidth;if(total==0)return;bool open=pinned||!sidebarHidden;double room=!open?0:total<900?Math.Min(width,270):width;
   split.ColumnDefinitions[0].Width=new GridLength(room);side.Visibility=open?Visibility.Visible:Visibility.Collapsed;AlignTitleBar(room);
  }
  split.SizeChanged+=(_,_)=>Arrange();split.Tag=new PageSidebar(Arrange,pinned);
  return split;
 }
 static Border SidebarSurface(UIElement child)=>new(){Child=child,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,1,0),Padding=new Thickness(12,12,12,0)};
}
