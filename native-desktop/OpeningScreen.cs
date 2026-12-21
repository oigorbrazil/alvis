using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;

public partial class MainWindow
{
 // Only the first page owns this layer. Rebuilding the shell for a synced theme
 // must keep the opening screen until the page underneath it is ready.
 bool starting=true;
 OpeningScreen? opening;
 void MountOpening()
 {
  if(!starting)return;
  var message=opening?.Message??"Iniciando o Alvis…";
  var pet=opening?.DetachPet()??NewPet(AssistantLook,DashboardMood);
  if(opening==null)pet.Greet=true;
  opening=new OpeningScreen(pet,message,OpenAlvis);
  stage.Children.Add(opening);
  SetShellReady(false);
 }
 void SetShellReady(bool ready)
 {
  work.IsEnabled=ready;
  foreach(var control in new UIElement?[]{barLead,barTitle,barTools,barLine,barBell})
   if(control!=null)control.Visibility=ready?Visibility.Visible:Visibility.Hidden;
 }
 async Task FinishOpening()
 {
  if(opening is not {} splash)return;
  try{
   if(route=="Início"&&splash.Destination is {} button){
    // Resolve the dashboard's final size (including its scroll viewer and zoom).
    stage.UpdateLayout();
    if(IsVisible&&WindowState!=WindowState.Minimized&&SystemParameters.ClientAreaAnimation&&button.IsVisible)
     await splash.Land(button);
    button.Content=splash.DetachPet();
   }
  }finally{
   starting=false;stage.Children.Remove(splash);opening=null;SetShellReady(true);
  }
  if(Smoke&&args.Contains("--exercise-pets"))await CheckLanding(splash);
 }
 async Task OpenAlvis()
 {
  try{
   opening?.Report("Iniciando o Alvis…");
   // Let the first frame render before doing local startup work. No minimum delay.
   await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
   if(Smoke&&args.Contains("--exercise-pets"))await CheckOpening();
   await Start();
  }catch(Exception e){
   if(Smoke){
    var report=Array.IndexOf(args,"--report");
    if(report>=0)await File.WriteAllTextAsync(args[report+1],e.ToString());
    Application.Current.Shutdown(1);
   }else if(opening!=null)opening.Failed(e.Message);
   else Warn(e.Message);
  }
 }

 sealed class OpeningScreen:Grid
 {
  readonly TextBlock statusLine=Label("",14);
  readonly Border track;
  readonly Border highlight;
  readonly Button retry;
  internal string Message=>statusLine.Text;
  readonly Grid art=new(){Width=340,Height=226};
  readonly UIElement[] scenery;
  internal readonly PetView Pet;
  internal Button? Destination;
  internal OpeningScreen(PetView pet,string message,Func<Task>? again=null)
  {
   Background=Tone("Pane").Clone();ClipToBounds=true;
   var white=SystemParameters.HighContrast?SystemColors.HighlightBrush:Brushes.White;
   if(!SystemParameters.HighContrast){
    var neutral=NativeTheme.Dark?Colors.White:Colors.Black;
    var glow=new RadialGradientBrush(Color.FromArgb(NativeTheme.Dark?(byte)25:(byte)39,neutral.R,neutral.G,neutral.B),Color.FromArgb(0,neutral.R,neutral.G,neutral.B));
    art.Children.Add(new Border{Margin=new Thickness(-136,-128,-136,-128),Background=glow,IsHitTestVisible=false});
    var shadow=new RadialGradientBrush(Color.FromArgb(NativeTheme.Dark?(byte)91:(byte)40,0,0,0),Color.FromArgb(0,0,0,0));
    art.Children.Add(new Border{Width=170,Height=22,Background=shadow,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,13)});
    var lights=new Canvas{IsHitTestVisible=false};
    var star=Geometry.Parse("M10,0 C11.4,7.1 12.9,8.6 20,10 C12.9,11.4 11.4,12.9 10,20 C8.6,12.9 7.1,11.4 0,10 C7.1,8.6 8.6,7.1 10,0 Z");
    foreach(var (x,y,size,alpha) in new[]{(48,77,15,.8),(260,37,21,1.0),(283,63,9,.62),(271,151,11,.65),(72,49,7,.5)}){
     var spark=new System.Windows.Shapes.Path{Data=star,Stretch=Stretch.Fill,Fill=white,Width=size,Height=size,Opacity=alpha};
     if(!NativeTheme.Dark)spark.Effect=new System.Windows.Media.Effects.DropShadowEffect{ShadowDepth=0,BlurRadius=4,Opacity=.5};
     Canvas.SetLeft(spark,x);Canvas.SetTop(spark,y);lights.Children.Add(spark);
    }
    art.Children.Add(lights);
   }
   Pet=pet;pet.Width=pet.Height=246;pet.Margin=new Thickness(0,-10,0,-10);
   art.Children.Add(pet);
   var name=Label(again==null?message:"Alvis",again==null?26:32,true);name.Foreground=Tone("Ink");name.HorizontalAlignment=HorizontalAlignment.Center;
   highlight=new Border{Background=white,Width=58,CornerRadius=new(2),HorizontalAlignment=HorizontalAlignment.Center};
   track=new Border{Width=176,Height=4,Background=NativeTheme.Dark?Tone("Edge"):Brush("#929292"),CornerRadius=new(2),Child=highlight,Margin=new Thickness(0,23,0,14)};
   statusLine.Foreground=Tone("Muted");statusLine.TextAlignment=TextAlignment.Center;statusLine.MaxWidth=420;
   AutomationProperties.SetLiveSetting(statusLine,AutomationLiveSetting.Polite);
   retry=new Button{Content="Tentar novamente",Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,16,0,0),Padding=new Thickness(16,6,16,6)};
   if(again!=null)retry.Click+=async(_,_)=>{if(retry.IsVisible)await again();};
   scenery=[..art.Children.OfType<UIElement>().Where(child=>child!=pet),name,track,statusLine,retry];
   var center=Stack(art,name,track,statusLine,retry);
   center.VerticalAlignment=VerticalAlignment.Center;center.HorizontalAlignment=HorizontalAlignment.Center;center.Margin=new Thickness(16,0,16,BarHeight+16);
   Children.Add(center);
   if(again==null){
    track.Visibility=statusLine.Visibility=Visibility.Collapsed;
    AutomationProperties.SetName(this,message);
   }else{
    track.IsVisibleChanged+=(_,_)=>Animate();
    Report(message);
   }
  }
  internal PetView DetachPet()
  {
   art.Children.Remove(Pet);
   Pet.Width=Pet.Height=double.NaN;Pet.Margin=new Thickness(0);
   Pet.RenderTransform=Transform.Identity;Pet.RenderTransformOrigin=new Point();
   return Pet;
  }

  // Animate one live view. Both centers are measured in the same coordinate space
  // each frame, so resizing mid-flight cannot change the final landing point.
  internal async Task Land(Button destination)
  {
   var size=new ScaleTransform();var move=new TranslateTransform();
   Pet.RenderTransformOrigin=new Point(.5,.5);
   Pet.RenderTransform=new TransformGroup{Children={size,move}};
   var clock=System.Diagnostics.Stopwatch.StartNew();
   var finished=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   void Step(object? sender,EventArgs e)
   {
    if(!IsVisible||!destination.IsVisible||!SystemParameters.ClientAreaAnimation||Pet.ActualWidth<1||destination.ActualWidth<1){
     finished.TrySetResult();return;
    }
    double t=Math.Min(clock.Elapsed.TotalMilliseconds/600,1);
    double p=t*t*(3-2*t);
    var start=art.TranslatePoint(new Point(art.ActualWidth/2,art.ActualHeight/2),this);
    var end=destination.TranslatePoint(new Point(destination.ActualWidth/2,destination.ActualHeight/2),this);
    move.X=(end.X-start.X)*p;move.Y=(end.Y-start.Y)*p-12*Math.Sin(p*Math.PI);
    size.ScaleX=size.ScaleY=1+(destination.ActualWidth/Pet.ActualWidth-1)*p;
    foreach(var part in scenery)part.Opacity=Math.Max(0,1-t*3);
    Background.Opacity=1-Math.Clamp((p-.15)/.85,0,1);
    if(t>=1)finished.TrySetResult();
   }
   CompositionTarget.Rendering+=Step;
   // A minimized window may stop rendering before the last frame.
   try{await Task.WhenAny(finished.Task,Task.Delay(800));}
   finally{CompositionTarget.Rendering-=Step;}
  }

  void Animate()
  {
   highlight.RenderTransform=Transform.Identity;
   if(!track.IsVisible||!SystemParameters.ClientAreaAnimation)return;
   var shift=new TranslateTransform();highlight.RenderTransform=shift;
   double end=(track.Width-highlight.Width)/2;
   shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(-end,end,TimeSpan.FromMilliseconds(940)){
    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
  }
  internal void Report(string message)
  {
   statusLine.ToolTip=null;retry.Visibility=Visibility.Collapsed;track.Visibility=Visibility.Visible;
   IslandWindow.Say(statusLine,message);
  }
  internal void Failed(string message)
  {
   Pet.Greet=false;track.Visibility=Visibility.Hidden;
   // A long diagnostic must never push the retry button out of a small window.
   string detail=message.ReplaceLineEndings(" ").Trim();
   if(detail.Length>120){statusLine.ToolTip=detail;detail=detail[..117]+"…";}
   IslandWindow.Say(statusLine,"Não foi possível abrir o Alvis.\n"+detail);
   retry.Visibility=Visibility.Visible;retry.Focus();
  }
 }
}
