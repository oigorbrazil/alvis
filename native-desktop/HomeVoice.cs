using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Alvis.Native;
// Where a talk with Alvis is shown: the island on top of the screen, or the dashboard when it is what the person is looking at.
internal interface IVoicePlace
{
 bool Open{get;}
 bool IsMouseOver{get;}
 void Fall(Action then);
 void Present(FrameworkElement content,double wide,double? tall,string announcement);
 void Announce(string text);
 void Leave();
}

// In the dashboard the pet itself talks: it grows, the request gives its place to the words, and the rest steps back.
internal sealed class HomeVoice:IVoicePlace
{
 const double Wide=600;
 readonly Action<bool> arrange;readonly Action cancel,gone;readonly Func<string,Func<Task>,Button> button;
 readonly ContentControl words=new(){Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Top};readonly TextBlock spoken=new(){Opacity=0,IsHitTestVisible=false,Height=0};
 readonly List<Action> dressed=[];(FrameworkElement Content,double Wide,double? Tall,string Said)? shown;
 internal FrameworkElement View{get;}
 public bool Open{get;private set;}
 public bool IsMouseOver=>View.IsMouseOver;
 internal HomeVoice(Action<bool> arrange,Action cancel,Action gone,Func<string,Func<Task>,Button> button)
 {
  (this.arrange,this.cancel,this.gone,this.button)=(arrange,cancel,gone,button);var all=new Grid();all.Children.Add(words);all.Children.Add(spoken);
  View=new Border{Child=all,MaxWidth=Wide,Visibility=Visibility.Collapsed};AutomationProperties.SetLiveSetting(spoken,AutomationLiveSetting.Polite);
 }
 public void Fall(Action then){if(!Open){Open=true;words.Content=null;View.Visibility=Visibility.Visible;arrange(true);}then();}
 public void Present(FrameworkElement content,double wide,double? tall,string announcement)
 {
  if(!Open)return;Undress();shown=(content,wide,tall,announcement);
  // A short state, like “Ouvindo…”, is said large under the pet, which already shows the voice.
  if(tall==IslandWindow.PillHeight)words.Content=Short(MainWindow.Descend<TextBlock>(content).FirstOrDefault()?.Text??"");
  else{Dress(content);content.Width=content.Height=double.NaN;content.HorizontalAlignment=HorizontalAlignment.Stretch;words.Content=new Border{Child=content,Background=Tone("InputSurface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(20)};}
  if(SystemParameters.ClientAreaAnimation)words.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(220)));
  Announce(announcement);View.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{if(Open)View.BringIntoView();});
 }
 FrameworkElement Short(string text)
 {
  var state=new TextBlock{Text=text,FontSize=20,FontWeight=FontWeights.SemiBold,Foreground=Tone("Ink"),HorizontalAlignment=HorizontalAlignment.Center};
  var stop=button("Cancelar",()=>{cancel();return Task.CompletedTask;});stop.HorizontalAlignment=HorizontalAlignment.Center;stop.Margin=new Thickness(0,12,0,0);
  var both=new StackPanel();both.Children.Add(state);both.Children.Add(stop);return both;
 }
 public void Announce(string text)=>IslandWindow.Say(spoken,text);
 public void Leave(){if(!Open)return;Open=false;Undress();shown=null;words.Content=null;View.Visibility=Visibility.Collapsed;arrange(false);gone();}
 // Another page, or the window put away: the same words go on somewhere else.
 internal void MoveTo(IVoicePlace other)
 {
  if(!Open)return;Open=false;Undress();words.Content=null;View.Visibility=Visibility.Collapsed;arrange(false);var now=shown;shown=null;
  other.Fall(()=>{if(now is var (content,wide,tall,said))other.Present(content,wide,tall,said);});
 }
 internal bool Escape()
 {
  if(!Open)return false;var close=MainWindow.Descend<Button>(words).FirstOrDefault(b=>AutomationProperties.GetName(b) is "Cancelar" or "Fechar" or "Agora não");
  if(close is null)cancel();else close.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));return true;
 }

 // What was made for the black island takes the colours of the page, and gives them back when it leaves.
 static SolidColorBrush Tone(string key)=>MainWindow.PageTone(key);
 void Undress(){if((words.Content as Border)?.Child is FrameworkElement)((Border)words.Content).Child=null;foreach(var back in dressed)back();dressed.Clear();}
 void Dress(DependencyObject part)
 {
  void Swap(DependencyProperty property)
  {
   if(part.ReadLocalValue(property) is not SolidColorBrush was)return;
   var now=ReferenceEquals(was,IslandWindow.Ink)?"Ink":ReferenceEquals(was,IslandWindow.Soft)?"Muted":ReferenceEquals(was,IslandWindow.Raised)?"Selection":was.Color==(Color)ColorConverter.ConvertFromString(NativeTheme.DarkInk)?"Accent":"";
   if(now=="")return;part.SetValue(property,Tone(now));dressed.Add(()=>part.SetValue(property,was));
  }
  switch(part){
   case SoundBars bars:if(bars.Visibility==Visibility.Visible){bars.Visibility=Visibility.Collapsed;dressed.Add(()=>bars.Visibility=Visibility.Visible);}return;
   case TextBlock:Swap(TextBlock.ForegroundProperty);break;
   case Shape:Swap(Shape.FillProperty);Swap(Shape.StrokeProperty);break;
   case Border:Swap(Border.BackgroundProperty);break;
   case Button push:
    var (template,reach)=(push.Template,push.Focusable);push.ClearValue(Control.TemplateProperty);push.Focusable=true;push.HorizontalContentAlignment=HorizontalAlignment.Center;dressed.Add(()=>{push.Template=template;push.Focusable=reach;});break;
  }
  foreach(var child in LogicalTreeHelper.GetChildren(part).OfType<DependencyObject>().ToList())Dress(child);
 }
}

public partial class MainWindow
{
 HomeVoice? homeVoice;
 internal static SolidColorBrush PageTone(string key)=>Tone(key);
 // Also before it is on the screen, when there is no visual tree yet.
 internal static IEnumerable<T> Descend<T>(DependencyObject from) where T:DependencyObject
 {
  foreach(var child in LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()){if(child is T found)yield return found;foreach(var below in Descend<T>(child))yield return below;}
 }
 bool VoiceAtHome=>route=="Início"&&homeVoice is {View.IsLoaded:true}&&AtWindow&&IsVisible&&WindowState!=WindowState.Minimized;
 IVoicePlace? VoiceView=>homeVoice is {Open:true}?homeVoice:island is {Open:true}?island:null;
 bool VoiceOpen=>VoiceView is not null;
 void VoiceGone(){voiceBars=null;if(!VoiceOn)StopListening();}
 void CancelTalk()
 {
  voiceStep++;voiceReply=null;voiceBars=null;Hush();
  if(voiceStop is {} stop){voiceStop=null;voiceSettled=stop();}
  ears?.Cancel();StopListening();VoiceView?.Leave();
  if(VoiceOn&&!Smoke){nextListen=DateTime.MinValue;KeepListening();}
 }
 PetLook? popupLook;
 IslandWindow ScreenIsland(){
  // Keep an active session intact when the user changes the character.
  var look=AssistantLook;
  if(island is {Open:false}&&popupLook!=look){island.Close();island=null;}
  if(island is not null)return island;
  popupLook=look;island=NewVoicePopup();island.Gone+=VoiceGone;return island;
 }
 // The page that opens again takes the talk of the one that closes; any other page leaves it to the island.
 HomeVoice HomeTalk(Action<bool> arrange,FrameworkElement page)
 {
  var before=homeVoice;var mine=homeVoice=new HomeVoice(arrange,CancelTalk,VoiceGone,(name,action)=>Button(name,action));
  page.Loaded+=(_,_)=>{if(before is {Open:true}&&homeVoice==mine)before.MoveTo(mine);before=null;};
  page.IsVisibleChanged+=(_,_)=>{if(!page.IsVisible&&mine.Open)Dispatcher.BeginInvoke(()=>{if(mine.Open&&!page.IsVisible&&homeVoice==mine)mine.MoveTo(ScreenIsland());});};
  page.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape&&mine.Escape())e.Handled=true;};return mine;
 }
}
