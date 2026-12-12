using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpusAgent.Native;
public partial class MainWindow
{
 const double RailWidth=56;
 Button? settingsButton;
 StackPanel? quotaRail;
 static readonly Dictionary<string,string> navigationIcons=new(){["Agentes"]="chat",["Second Brain"]="book",["Automações"]="zap"};
 void BuildShell()
 {
  if(page.Parent is Panel parent)parent.Children.Remove(page);
  root.Children.Clear();navigationButtons.Clear();
  Background=root.Background=Tone("Backdrop");
  var rail=new DockPanel{Width=RailWidth,LastChildFill=false};
  var top=new StackPanel{Margin=new Thickness(0,10,0,0)};
  var home=RailButton("Opus Agent — início",Symbol("mark",22,Tone("Ink")),()=>Navigate("Agentes"));home.Margin=new Thickness(0,0,0,12);top.Children.Add(home);
  foreach(var name in navigationIcons.Keys){var button=RailButton(name,Symbol(navigationIcons[name],19),()=>Navigate(name));top.Children.Add(button);navigationButtons[name]=button;}
  DockPanel.SetDock(top,Dock.Top);rail.Children.Add(top);
  var bottom=new StackPanel{Margin=new Thickness(0,0,0,12)};
  quotaRail=new StackPanel();bottom.Children.Add(quotaRail);UpdateQuotaRail();
  settingsButton=RailButton("Configurações",Symbol("gear",19),()=>OpenAppSettings());settingsButton.Margin=new Thickness(0,8,0,0);bottom.Children.Add(settingsButton);
  DockPanel.SetDock(bottom,Dock.Bottom);rail.Children.Add(bottom);
  DockPanel.SetDock(rail,Dock.Left);root.Children.Add(rail);
  status.Background=Tone("Pane");status.Margin=new Thickness(0);status.Padding=new Thickness(20,9,20,9);status.FontSize=13;
  DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);
  root.Children.Add(page);UpdateNavigation();
 }
 Button RailButton(string name,UIElement icon,Func<Task> action)
 {
  var button=IconButton("more",name,action,38);button.Content=icon;button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);button.Margin=new Thickness(0,0,0,6);button.HorizontalAlignment=HorizontalAlignment.Center;Corner.SetRadius(button,new CornerRadius(11));return button;
 }
 void UpdateNavigation()
 {
  void Paint(Button button,string icon,bool selected){button.Background=selected?Tone("Selection"):Brushes.Transparent;button.Content=Symbol(icon,19,selected?Tone("Ink"):Tone("Muted"));}
  foreach(var entry in navigationButtons){
   bool selected=entry.Key==route;Paint(entry.Value,navigationIcons[entry.Key],selected);
   System.Windows.Automation.AutomationProperties.SetHelpText(entry.Value,selected?"Área atual":"Abrir "+entry.Key);
  }
  if(settingsButton is not null)Paint(settingsButton,"gear",route=="Configurações");
 }
 // Each ring is one CLI login. The quota belongs to the login, so it stays visible outside the chats.
 void UpdateQuotaRail()
 {
  if(quotaRail is null)return;quotaRail.Children.Clear();
  foreach(var name in new[]{"claude","codex"}){
   var value=agentQuota?["providers"]?[name]?["remainingPercent"];
   bool known=double.TryParse(value?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var remaining);
   var title="Cota do "+OptionLabel(name)+" · "+(known?Percent(value)+" restante":quotaBusy?"consultando…":"sem leitura atual");
   var tone=remaining<=10?"Danger":remaining<=30?"Warn":"Good";
   var ring=new Grid{Width=30,Height=30};
   ring.Children.Add(new System.Windows.Shapes.Ellipse{Stroke=Tone("Edge"),StrokeThickness=2.5});
   if(known&&remaining>0)ring.Children.Add(new System.Windows.Shapes.Path{Data=Arc(Math.Min(remaining,99.9)/100,30,2.5),Stroke=Tone(tone),StrokeThickness=2.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
   var glyph=Symbol(ProviderIcon(name),13,Tone(known?"Ink":"Muted"));glyph.HorizontalAlignment=HorizontalAlignment.Center;ring.Children.Add(glyph);
   var provider=name;var button=RailButton(title,ring,()=>messages is not null&&route=="Agentes"?OpenAgentSettings("usage",quotaProvider:provider):OpenAppSettings("accounts"));button.Padding=new Thickness(0);button.Margin=new Thickness(0,0,0,2);quotaRail.Children.Add(button);
  }
 }
 static Geometry Arc(double share,double size,double stroke)
 {
  double radius=(size-stroke)/2,center=size/2,angle=share*2*Math.PI;
  var figure=new PathFigure{StartPoint=new Point(center,center-radius)};
  figure.Segments.Add(new ArcSegment(new Point(center+radius*Math.Sin(angle),center-radius*Math.Cos(angle)),new Size(radius,radius),0,share>.5,SweepDirection.Clockwise,true));
  return new PathGeometry([figure]);
 }
 // Full-bleed work area: list on the left, reading surface on the right, one hairline between them.
 Grid SplitPage(UIElement sidebar,UIElement content,double width=288)
 {
  var split=new Grid{Background=Tone("Surface")};split.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width)});split.ColumnDefinitions.Add(new ColumnDefinition());
  split.Children.Add(SidebarSurface(sidebar));Grid.SetColumn(content,1);split.Children.Add(content);
  split.SizeChanged+=(_,_)=>split.ColumnDefinitions[0].Width=new GridLength(split.ActualWidth<900?Math.Min(width,270):width);
  return split;
 }
 static Border SidebarSurface(UIElement child)=>new(){Child=child,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1,0,1,0),Padding=new Thickness(12,12,12,0)};
}
