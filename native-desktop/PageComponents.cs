using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpusAgent.Native;
public partial class MainWindow
{
 Button ActionButton(string title,string icon,Func<Task> action,bool primary=false)
 {
  var button=Button(title,action,primary);button.Content=WithIcon(icon,title,primary?Tone("PrimaryText"):Tone("Ink"));button.HorizontalAlignment=HorizontalAlignment.Left;return button;
 }
 FrameworkElement PageHeading(string title,string subtitle,UIElement? actions=null)
 {
  var heading=new Grid{Margin=new Thickness(0,0,0,24)};heading.ColumnDefinitions.Add(new ColumnDefinition());heading.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  var name=Label(title,24,true);var caption=Muted(subtitle);caption.Margin=new Thickness(0,6,0,0);heading.Children.Add(Stack(name,caption));
  if(actions is not null){actions.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);actions.SetValue(MarginProperty,new Thickness(16,0,0,0));Grid.SetColumn(actions,1);heading.Children.Add(actions);}return heading;
 }
 // One reading column for every page outside the chat; the heading scrolls with its content.
 ScrollViewer CenteredPage(string title,string subtitle,StackPanel body,UIElement? actions)=>new(){Content=new Border{MaxWidth=844,Padding=new Thickness(32,32,32,40),Child=Stack(PageHeading(title,subtitle,actions),body)}};
 void SettingsPage(string title,string subtitle,StackPanel body,UIElement? actions=null)
 {
  if(route=="Configurações"||agentSettingsOpen){ShowSettingsContent(title,subtitle,body,actions);return;}
  Show(new Border{Background=Tone("Surface"),Child=CenteredPage(title,subtitle,body,actions)});
 }
 Border Section(string title,string description,UIElement body,string icon="")
 {
  var caption=Muted(description);caption.Margin=new Thickness(0,4,0,16);double size=agentSettingsDocked?14:16;
  var content=Stack(icon==""?Label(title,size,true):WithIcon(icon,title,Tone("Ink"),size),caption,body);
  return new Border{Child=content,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,20,0,28)};
 }
 static Border Pill(string text,bool selected=false)
 {
  var label=Label(text,11,true);label.Foreground=selected?Tone("Good"):Tone("Muted");return new Border{Child=label,Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,0,6,0),Background=Tone("Selection"),CornerRadius=new CornerRadius(6),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
 }
 FrameworkElement EmptyPanel(string icon,string title,string explanation,UIElement? action=null)
 {
  var mark=Symbol(icon,28);mark.HorizontalAlignment=HorizontalAlignment.Left;mark.Margin=new Thickness(0,0,0,14);
  var heading=Label(title,20,true);heading.Margin=new Thickness(0,0,0,8);var caption=Muted(explanation,14);caption.MaxWidth=520;caption.Margin=new Thickness(0,0,0,20);var content=Stack(mark,heading,caption);if(action is not null){action.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Left);content.Children.Add(action);}content.Margin=new Thickness(32);content.VerticalAlignment=VerticalAlignment.Center;return content;
 }
 static string DateLabel(string value,bool time=false)=>DateTimeOffset.TryParse(value,out var date)?date.ToLocalTime().ToString(time?"dd MMM · HH:mm":"dd MMM yyyy",CultureInfo.GetCultureInfo("pt-BR")):value;
 static Border ItemDivider(UIElement child)=>new(){Child=child,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,15,0,15)};
 static TextBox ReadableText(string value)=>new(){Text=value,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),Margin=new Thickness(-2,0,0,0),MinHeight=0,IsTabStop=false};
}
