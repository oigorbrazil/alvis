using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 Button ActionButton(string title,string icon,Func<Task> action,bool primary=false)
 {
  var button=Button(title,action,primary);button.Content=WithIcon(icon,title,primary?Tone("PrimaryText"):Tone("Ink"));button.HorizontalAlignment=HorizontalAlignment.Left;return button;
 }
 FrameworkElement PageHeading(string title,string subtitle,UIElement? actions=null)
 {
  var heading=new Grid{Margin=new Thickness(0,0,0,18)};heading.ColumnDefinitions.Add(new ColumnDefinition());heading.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  var name=Label(title,22,true);var caption=Muted(subtitle,13.5);caption.Margin=new Thickness(0,4,0,0);heading.Children.Add(Stack(name,caption));
  if(actions is not null){actions.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);actions.SetValue(MarginProperty,new Thickness(16,0,0,0));Grid.SetColumn(actions,1);heading.Children.Add(actions);}return heading;
 }
 // One reading column for every page outside the chat; the heading scrolls with its content.
 ScrollViewer CenteredPage(string title,string subtitle,StackPanel body,UIElement? actions)=>new(){Content=new Border{MaxWidth=844,Padding=new Thickness(24,24,24,32),Child=Stack(PageHeading(title,subtitle,actions),body)}};
 void SettingsPage(string title,string subtitle,StackPanel body,UIElement? actions=null)
 {
  if(route=="Configurações"||agentSettingsOpen){ShowSettingsContent(title,subtitle,body,actions);return;}
  Show(new Border{Background=Tone("Surface"),Child=CenteredPage(title,subtitle,body,actions)});
 }
 // Only the choice and its arrow, against the right edge. The list opens under it, also from the right.
 static void CompactChoice(ComboBox box)
 {
  box.Width=double.NaN;box.MaxWidth=300;box.HorizontalAlignment=HorizontalAlignment.Right;box.MinHeight=28;box.FontSize=14;box.Margin=new Thickness(0);
  box.BorderThickness=new Thickness(0);box.Background=Brushes.Transparent;box.Padding=new Thickness(9,3,2,3);
  box.Loaded+=(_,_)=>{
   if(box.Template.FindName("PART_Popup",box) is not System.Windows.Controls.Primitives.Popup list)return;
   list.Placement=System.Windows.Controls.Primitives.PlacementMode.Custom;
   list.CustomPopupPlacementCallback=(size,place,_)=>[new(new Point(place.Width-size.Width,place.Height+4),System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal),new(new Point(place.Width-size.Width,-size.Height-4),System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)];
  };
 }
 // A single preference shares the row with its control until the text column gets too narrow.
 static Border SettingLine(string title,string detail,FrameworkElement control,string note="")
 {
  var text=Stack(Label(title,14));text.VerticalAlignment=VerticalAlignment.Center;
  foreach(var line in new[]{detail,note}){
   if(line=="")continue;
   var description=Muted(line,13.5);description.Margin=new Thickness(0,4,0,0);text.Children.Add(description);
  }
  var grid=new Grid();
  grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  grid.Children.Add(text);grid.Children.Add(control);
  control.VerticalAlignment=VerticalAlignment.Center;
  if(control is ComboBox box){
   CompactChoice(box);
  }
  void Arrange(bool stacked){
   Grid.SetColumn(control,stacked?0:1);Grid.SetRow(control,stacked?1:0);
   control.HorizontalAlignment=stacked?HorizontalAlignment.Left:HorizontalAlignment.Right;
   control.Margin=stacked?new Thickness(0,8,0,0):new Thickness(20,0,0,0);
  }
  Arrange(false);grid.SizeChanged+=(_,e)=>{
   if(e.WidthChanged)Arrange(e.NewSize.Width<(control is WrapPanel?630:475));
  };
  return new Border{Child=grid,Tag=title,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,12,0,12)};
 }
 static Border SettingGroup(string title,UIElement body,string detail=""){
  var heading=Label(title,15,true);
  System.Windows.Automation.AutomationProperties.SetHeadingLevel(heading,System.Windows.Automation.AutomationHeadingLevel.Level2);
  var items=Stack(heading);
  if(detail!=""){
   var summary=Muted(detail,13.5);summary.Margin=new Thickness(0,4,0,0);items.Children.Add(summary);
  }
  items.Children.Add(body);
  return new Border{Child=items,Tag=title,Margin=new Thickness(0,0,0,28)};
 }
 Border Section(string title,string description,UIElement body,string icon="")
 {
  var caption=Muted(description,13.5);caption.Margin=new Thickness(0,4,0,12);double size=agentSettingsDocked?14:15;
  var content=Stack(icon==""?Label(title,size,true):WithIcon(icon,title,Tone("Ink"),size),caption,body);
  if(route=="Configurações" && !agentSettingsOpen){
   return new Border{Child=content,Tag=title,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,16,0,16)};
  }
  return new Border{Child=content,Tag=title,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,16,0,20)};
 }
 // One line that leads somewhere else: what it is, what it has now and an arrow.
 Button LinkRow(string icon,string title,string detail,Func<Task> open)
 {
  var line=new DockPanel();var mark=Symbol(icon,18);mark.Margin=new Thickness(0,0,8,0);DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
  var arrow=Symbol("chevron",14);arrow.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(arrow,Dock.Right);line.Children.Add(arrow);
  var words=Stack(OneLine(Label(title,14,true)));if(detail!=""){var about=Muted(detail,13);about.Margin=new Thickness(0,2,0,0);words.Children.Add(about);}words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
  var row=Plain(line,title,open);row.Padding=new Thickness(10,8,8,8);row.Margin=new Thickness(-10,0,0,2);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;System.Windows.Automation.AutomationProperties.SetHelpText(row,detail);return row;
 }
 Button ViewTab(string text,string name,Func<Task> action)
 {
  var button=Plain(Label(text,13,true),name,action);button.Padding=new Thickness(10,5,10,5);button.Margin=new Thickness(0,0,2,0);return button;
 }
 static void PaintTab(Button tab,bool active)
 {
  tab.Background=active?Tone("Selection"):Brushes.Transparent;((TextBlock)tab.Content).Foreground=active?Tone("Ink"):Tone("Muted");
 }
 static Border Pill(string text,bool selected=false)
 {
  var label=Label(text,11,true);label.Foreground=selected?Tone("Good"):Tone("Muted");return new Border{Child=label,Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,0,6,0),Background=Tone("Selection"),CornerRadius=new CornerRadius(6),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
 }
 FrameworkElement EmptyPanel(string icon,string title,string explanation,UIElement? action=null)
 {
  var mark=Symbol(icon,24);mark.HorizontalAlignment=HorizontalAlignment.Left;mark.Margin=new Thickness(0,0,0,14);
  var heading=Label(title,18,true);heading.Margin=new Thickness(0,0,0,8);var caption=Muted(explanation,14);caption.MaxWidth=520;caption.HorizontalAlignment=HorizontalAlignment.Left;caption.Margin=new Thickness(0,0,0,20);var content=Stack(mark,heading,caption);if(action is not null){action.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Left);content.Children.Add(action);}content.Margin=new Thickness(32);content.VerticalAlignment=VerticalAlignment.Center;return content;
 }
 static string DateLabel(string value,bool time=false)=>DateTimeOffset.TryParse(value,out var date)?date.ToLocalTime().ToString(time?"dd MMM · HH:mm":"dd MMM yyyy",CultureInfo.GetCultureInfo("pt-BR")):value;
 static Border ItemDivider(UIElement child)=>new(){Child=child,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,12,0,12)};
 static TextBox ReadableText(string value)=>new(){Text=value,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),Margin=new Thickness(-2,0,0,0),MinHeight=0,IsTabStop=false};
}
