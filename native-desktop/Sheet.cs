using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// A window that opens inside the Alvis: the page dims behind it and the card stands in the middle.
// It answers to what the code asked of a separate window (Title, Close, DialogResult, ShowDialog), so each window only changes where it opens.
public sealed class Sheet : ContentControl
{
 public string Title{get;set;}="";
 public event EventHandler? Closed;
 // Raised once the sheet is laid out on screen. WPF does not always send Loaded to what is added to a window already open.
 public event EventHandler? Shown;
 internal void Show(){if(!shut){UpdateLayout();Shown?.Invoke(this,EventArgs.Empty);}}
 bool? result;bool shut;DispatcherFrame? frame;readonly TaskCompletionSource<bool?> done=new();
 internal Action<Sheet>? Leave;
 public Sheet(){Focusable=false;HorizontalContentAlignment=HorizontalAlignment.Stretch;VerticalContentAlignment=VerticalAlignment.Stretch;}
 public bool IsOpen=>!shut&&Leave is not null;
 public bool? DialogResult{get=>result;set{result=value;Close();}}
 public void Close()
 {
  if(shut)return;shut=true;Leave?.Invoke(this);Closed?.Invoke(this,EventArgs.Empty);
  done.TrySetResult(result);if(frame is not null)frame.Continue=false;
 }
 // Waits for the answer without stopping the app, the way a separate window did.
 public bool? ShowDialog(){if(!shut){frame=new DispatcherFrame();Dispatcher.PushFrame(frame);}return result;}
 public Task<bool?> Answer=>done.Task;
}

public partial class MainWindow
{
 readonly Grid sheetLayer=new(){Visibility=Visibility.Collapsed};
 readonly List<Sheet> sheets=[];
 internal bool SheetOpen=>sheets.Count>0;
 // Opens a sheet over everything on screen; a sheet opened from another sits above it.
 Sheet Open(Sheet sheet)
 {
  var from=Keyboard.FocusedElement as IInputElement;
  var shade=new Border{Background=new SolidColorBrush(Colors.Black){Opacity=.45}};
  var card=new Border{Child=sheet,Background=sheet.Background??Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),
   HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(24),ClipToBounds=true};
  AutomationProperties.SetName(card,sheet.Title);
  KeyboardNavigation.SetTabNavigation(card,KeyboardNavigationMode.Cycle);KeyboardNavigation.SetControlTabNavigation(card,KeyboardNavigationMode.Cycle);KeyboardNavigation.SetDirectionalNavigation(card,KeyboardNavigationMode.Contained);
  // The room comes from the area of the app, which is always on screen; the layer itself measures nothing while hidden.
  void Fit(){if(stage.ActualWidth<1)return;sheet.MaxWidth=Math.Max(320,stage.ActualWidth-48);sheet.MaxHeight=Math.Max(240,stage.ActualHeight-48);}
  SizeChangedEventHandler resize=(_,_)=>Fit();stage.SizeChanged+=resize;Fit();
  card.PreviewKeyDown+=(_,e)=>SheetKeys(sheet,e);
  sheet.Leave=s=>{
   stage.SizeChanged-=resize;sheetLayer.Children.Remove(shade);sheetLayer.Children.Remove(card);sheets.Remove(s);
   if(sheets.Count==0){sheetLayer.Visibility=Visibility.Collapsed;CoverSite();}
   if(from is UIElement{IsVisible:true} back)back.Focus();
  };
  sheets.Add(sheet);sheetLayer.Children.Add(shade);sheetLayer.Children.Add(card);sheetLayer.Visibility=Visibility.Visible;CoverSite();
  // The focus goes in, unless the sheet already put it on one of its fields.
  Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{Fit();sheet.Show();});
  sheet.Shown+=(_,_)=>Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(sheet.IsOpen&&!sheet.IsKeyboardFocusWithin)sheet.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));});
  return sheet;
 }
 // Esc closes, Enter presses the main button, like in a separate window.
 static void SheetKeys(Sheet sheet,KeyEventArgs e)
 {
  if(Descendants<ComboBox>(sheet).Any(b=>b.IsDropDownOpen))return;
  if(e.Key==Key.Escape){e.Handled=true;var cancel=Descendants<Button>(sheet).FirstOrDefault(b=>b.IsCancel&&b.IsVisible&&b.IsEnabled);if(cancel is not null)PressButton(cancel);else sheet.Close();}
  else if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None&&e.OriginalSource is not ButtonBase&&e.OriginalSource is not TextBox{AcceptsReturn:true}){
   var main=Descendants<Button>(sheet).FirstOrDefault(b=>b.IsDefault&&b.IsVisible&&b.IsEnabled);if(main is null)return;e.Handled=true;PressButton(main);
  }
 }
 // A sheet to look at something, with its name and a way to close it on top.
 internal void ShowPicture(string title,ImageSource picture)
 {
  var sheet=new Sheet{Title=title,Width=860,Height=720,Background=Tone("Pane")};
  var view=new ScrollViewer{Content=new Image{Source=picture,Stretch=Stretch.Uniform},HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  sheet.Content=SheetPage(sheet,title,view);Open(sheet);
 }
 DockPanel SheetPage(Sheet sheet,string title,UIElement body,UIElement? tools=null)
 {
  var close=IconButton("close","Fechar",()=>{sheet.Close();return Task.CompletedTask;},32);close.Margin=new Thickness(8,0,0,0);
  var right=Across();if(tools is not null)right.Children.Add(tools);right.Children.Add(close);
  var name=OneLine(Label(title,17,true));name.VerticalAlignment=VerticalAlignment.Center;
  var head=new DockPanel{Margin=new Thickness(20,14,14,14)};DockPanel.SetDock(right,Dock.Right);head.Children.Add(right);head.Children.Add(name);
  var bar=new Border{Child=head,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1)};
  var whole=new DockPanel();DockPanel.SetDock(bar,Dock.Top);whole.Children.Add(bar);whole.Children.Add(body);return whole;
 }
 static void PressButton(Button button)=>button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
 // A question with a yes and a no, asked inside the app. The caller waits for the answer.
 internal MessageBoxResult Ask(string text,string caption,MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage image=MessageBoxImage.None,MessageBoxResult fallback=MessageBoxResult.None)
 {
  var sheet=new Sheet{Title=caption,Width=460,Background=Tone("Pane")};var answer=buttons==MessageBoxButton.OK?MessageBoxResult.OK:fallback is MessageBoxResult.None?MessageBoxResult.No:fallback;
  bool asks=buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel or MessageBoxButton.OKCancel;
  string first=caption.Split(' ')[0];bool verb=first.Length>3&&first.EndsWith('r')&&char.IsUpper(first[0]);
  var actions=new List<Button>();
  if(buttons==MessageBoxButton.YesNoCancel){
   var cancel=DialogButton("Cancelar",cancel:true);cancel.Click+=(_,_)=>{answer=MessageBoxResult.Cancel;sheet.Close();};actions.Add(cancel);
  }
  if(asks){var no=DialogButton(verb?"Cancelar":"Não",cancel:buttons!=MessageBoxButton.YesNoCancel);no.Click+=(_,_)=>{answer=buttons==MessageBoxButton.OKCancel?MessageBoxResult.Cancel:MessageBoxResult.No;sheet.Close();};actions.Add(no);}
  var yes=DialogButton(!asks?"OK":verb?first:"Sim",main:true,cancel:!asks);
  if(asks&&image is MessageBoxImage.Warning or MessageBoxImage.Error&&verb){yes.Background=Tone("Danger");yes.BorderBrush=Tone("Danger");yes.Foreground=Brushes.White;}
  yes.Click+=(_,_)=>{answer=buttons==MessageBoxButton.OKCancel||!asks?MessageBoxResult.OK:MessageBoxResult.Yes;sheet.Close();};actions.Add(yes);
  string icon=image==MessageBoxImage.Question?"ask":"alert";
  var words=Label(text,14);words.TextWrapping=TextWrapping.Wrap;
  sheet.Content=DialogLayout(icon,caption,"",words,Muted("",13),DialogActions([..actions]));
  sheet.Shown+=(_,_)=>((fallback is MessageBoxResult.No or MessageBoxResult.Cancel)&&asks?actions[0]:yes).Focus();Open(sheet);sheet.ShowDialog();return answer;
 }
}

// The questions of the app open inside it. A question asked from another window (the screen of a computer) stays with that window.
static class InApp
{
 static MainWindow? Main(Window? owner)=>(owner??Application.Current?.MainWindow) is MainWindow main&&main.IsLoaded&&main.IsVisible&&main.WindowState!=WindowState.Minimized?main:null;
 public static MessageBoxResult Show(string text,string caption)=>Show(null,text,caption);
 public static MessageBoxResult Show(Window? owner,string text,string caption,MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage image=MessageBoxImage.None,MessageBoxResult fallback=MessageBoxResult.None)
  =>Main(owner) is {} main?main.Ask(text,caption,buttons,image,fallback):owner is null?MessageBox.Show(text,caption,buttons,image,fallback):MessageBox.Show(owner,text,caption,buttons,image,fallback);
}
