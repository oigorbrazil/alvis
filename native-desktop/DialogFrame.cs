using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
// Every window that asks for something has one look: a mark, the title, what it is for, the fields and a foot with the buttons.
// The window takes the height of what it holds, so a short question never opens in a tall empty box.
public partial class MainWindow
{
 const double DialogButtonHeight=34;
 // The buttons of a foot: one height, no room of their own below, the main one last.
 Button DialogButton(string text,bool main=false,bool cancel=false)
 {
  var button=new Button{Content=text,Height=DialogButtonHeight,MinWidth=88,FontSize=13.5,Padding=new Thickness(16,0,16,0),Margin=new Thickness(8,0,0,0),
   HorizontalContentAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsDefault=main,IsCancel=cancel};
  if(main){button.Background=Tone("Primary");button.Foreground=Tone("PrimaryText");button.BorderBrush=Tone("Primary");}
  // A cancel button closes the sheet it is in, as it closed its window.
  if(cancel)button.Click+=(_,_)=>{for(DependencyObject? up=button;up is not null;up=VisualTreeHelper.GetParent(up))if(up is Sheet sheet){sheet.Close();return;}};
  AutomationProperties.SetName(button,text);return button;
 }
 static StackPanel DialogActions(params Button[] buttons)
 {
  var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
  foreach(var button in buttons)row.Children.Add(button);if(buttons.Length>0)buttons[0].Margin=new Thickness(0);return row;
 }
 static string FormIcon(string title)=>title switch{
  var t when t.StartsWith("Renomear")||t.StartsWith("Editar")||t.StartsWith("Nome")=>"pencil",
  var t when t.Contains("pasta")=>"folder-plus",var t when t.Contains("computador")=>"laptop",var t when t.StartsWith("Compartilhar")||t.Contains("envio")=>"share",
  var t when t.StartsWith("Excluir")=>"trash",var t when t.Contains("nota")=>"compose",var t when t=="Checkpoint"=>"flag",var t when t.StartsWith("Resposta")=>"reply",
  var t when t.Contains("arquivo")=>"file",var t when t.Contains("perfil")=>"user",var t when t.Contains("projeto")=>"folder-plus",var t when t.Contains("grupo")=>"team",
  var t when t.Contains("workflow")||t.Contains("bloco")=>"flow",_=>"sparkles"};
 // The head, the part that scrolls and the foot, in that order. The window gets its height from them.
 FrameworkElement DialogLayout(string icon,string title,string note,UIElement body,TextBlock error,StackPanel actions)
 {
  var mark=new Border{Width=38,Height=38,CornerRadius=new CornerRadius(11),Background=Tone("Selection"),Child=Symbol(icon,19,Tone("Ink")),VerticalAlignment=note==""?VerticalAlignment.Center:VerticalAlignment.Top,Margin=new Thickness(0,1,14,0)};
  var name=Label(title,19,true);name.VerticalAlignment=note==""?VerticalAlignment.Center:VerticalAlignment.Top;AutomationProperties.SetHeadingLevel(name,AutomationHeadingLevel.Level1);var words=Stack(name);words.VerticalAlignment=note==""?VerticalAlignment.Center:VerticalAlignment.Top;
  if(note!=""){var about=Muted(note,13.5);about.Margin=new Thickness(0,4,0,0);words.Children.Add(about);}
  var head=new DockPanel{Margin=new Thickness(24,22,24,18)};DockPanel.SetDock(mark,Dock.Left);head.Children.Add(mark);head.Children.Add(words);
  error.Foreground=Tone("Danger");error.TextWrapping=TextWrapping.Wrap;error.VerticalAlignment=VerticalAlignment.Center;error.Margin=new Thickness(0,0,16,0);AutomationProperties.SetLiveSetting(error,AutomationLiveSetting.Assertive);
  var foot=new DockPanel{Margin=new Thickness(24,14,24,16)};DockPanel.SetDock(actions,Dock.Right);foot.Children.Add(actions);foot.Children.Add(error);
  var line=new Border{BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Child=foot};
  var whole=new DockPanel();DockPanel.SetDock(head,Dock.Top);whole.Children.Add(head);DockPanel.SetDock(line,Dock.Bottom);whole.Children.Add(line);
  whole.Children.Add(new ScrollViewer{Content=new Border{Padding=new Thickness(24,0,24,20),Child=body},VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
  return whole;
 }
 // Opens inside the app, as wide as asked and as tall as what it holds.
 Sheet DialogWindow(string title,double width)=>new(){Title=title,Width=width,Background=Tone("Pane")};
 // A title and, below it, what to write: the help sits next to the field it is about.
 static StackPanel FieldHead(string label,string hint="")
 {
  var name=Label(label,13.5,true);var head=Stack(name);head.Margin=new Thickness(0,0,0,7);
  if(hint!=""){var help=Muted(hint,12.5);help.Margin=new Thickness(0,2,0,0);head.Children.Add(help);}return head;
 }
 // Numbered steps, for a window that explains what to do somewhere else.
 static StackPanel DialogSteps(params string[] steps)
 {
  var list=new StackPanel();int n=0;
  foreach(var step in steps){
   n++;var number=new Border{Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=Tone("Selection"),Child=new TextBlock{Text=n.ToString(),FontSize=12.5,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,12,0)};
   var text=Label(step,13.5);text.VerticalAlignment=VerticalAlignment.Top;text.Margin=new Thickness(0,2,0,0);var line=new DockPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(number,Dock.Left);line.Children.Add(number);line.Children.Add(text);list.Children.Add(line);
  }
  return list;
 }
}
