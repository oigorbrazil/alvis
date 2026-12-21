using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

namespace Alvis.Native;
// The dashboard shows the request and its own controls. The floating window keeps
// one header throughout a call, including when the dashboard hands off a live turn.
internal sealed class VoiceSheet:Border
{
 internal readonly string Title;
 internal readonly PetLook Look;
 internal readonly bool Thinking;
 readonly StackPanel body=new(){Margin=new Thickness(20,18,20,20)};
 readonly UIElement heading;
 internal VoiceSheet(string title,PetLook look,bool thinking,UIElement heading,params UIElement[] parts)
 {
  Title=title;Look=look;Thinking=thinking;this.heading=heading;
  body.Children.Add(heading);foreach(var part in parts)body.Children.Add(part);Child=body;
 }
 internal void ForPopup(){body.Children.Remove(heading);body.Margin=new Thickness(20,4,20,20);}
}

// The small bar grows downwards with the first answer. It never takes the keyboard.
internal sealed class IslandWindow:Window,IVoicePlace
{
 // Stiffness and damping give one small overshoot, then rest.
 sealed class Spring(double value,double stiffness=230,double damping=23)
 {
  internal double Value=value,Target=value,Speed;
  internal void Step(double seconds){for(double left=seconds;left>0;left-=.004){double dt=Math.Min(left,.004);Speed+=(stiffness*(Target-Value)-damping*Speed)*dt;Value+=Speed*dt;}}
  internal bool Resting=>Math.Abs(Target-Value)<.15&&Math.Abs(Speed)<2;
  internal void Settle(){Value=Target;Speed=0;}
 }
 internal const double PillWidth=288,PillHeight=68,CardWidth=440,Under=12;
 const double Wide=540,Tall=536;
 internal static readonly SolidColorBrush Ink=Frozen("#F5F5F7"),Soft=Frozen("#A1A1A8"),Raised=Frozen("#303033"),Wave=Frozen("#99C2FF");
 static SolidColorBrush Frozen(string color){var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));brush.Freeze();return brush;}
 readonly Canvas stage=new();readonly Border shape=new(){Background=Frozen("#17171A"),BorderBrush=Frozen("#37373B"),BorderThickness=new Thickness(1)};
 readonly Grid layers=new(){ClipToBounds=true};readonly TextBlock spoken=new(){Opacity=0,IsHitTestVisible=false};
 readonly Spring width=new(PillWidth),height=new(PillHeight),radius=new(PillHeight/2);
 readonly Border caption=new(){Margin=new Thickness(5,0,14,0)};
 readonly ScrollViewer reply=new(){Focusable=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
 readonly Border lower=new(){Margin=new Thickness(0,PillHeight-2,0,0),VerticalAlignment=VerticalAlignment.Top,BorderBrush=Frozen("#37373B"),BorderThickness=new Thickness(0,1,0,0)};
 readonly PetView pet;readonly PetLook original;readonly Func<string> name;
 internal FrameworkElement Surface=>shape;
 TimeSpan last;bool moving;
 internal event Action? Gone;
 public bool Open{get;private set;}
 internal Size ShapeSize=>new(shape.Width,shape.Height);
 internal bool Resting=>!moving;
 static bool Animated=>SystemParameters.ClientAreaAnimation;

 internal IslandWindow(PetView figure,Func<string> name,Action end)
 {
  Style=null;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;Topmost=true;ShowInTaskbar=false;ShowActivated=false;Focusable=false;
  Width=Wide;Height=Tall+Under+22;Title="Alvis · voz";FontFamily=new FontFamily(new Uri("pack://application:,,,/"),"./Fonts/#Inter Text");FontSize=14;Foreground=Ink;UseLayoutRounding=true;
  this.name=name;pet=figure;original=pet.Look;pet.Width=pet.Height=62;pet.Margin=new Thickness(4,0,0,0);pet.IsHitTestVisible=false;
  var header=new Grid{Height=PillHeight-2,VerticalAlignment=VerticalAlignment.Top};
  header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new());header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  var stop=MainWindow.IslandButton("Encerrar",()=>{if(Open)end();return Task.CompletedTask;});
  stop.Content=new Border{Width=10,Height=10,CornerRadius=new(2),Background=Ink};stop.ToolTip="Encerrar";stop.Padding=new Thickness(0);
  stop.Width=stop.Height=34;stop.Margin=new Thickness(0,0,13,0);stop.VerticalAlignment=VerticalAlignment.Center;
  Grid.SetColumn(caption,1);Grid.SetColumn(stop,2);header.Children.Add(pet);header.Children.Add(caption);header.Children.Add(stop);
  lower.Child=reply;layers.Children.Add(header);layers.Children.Add(lower);
  shape.Child=layers;stage.Children.Add(shape);stage.Children.Add(spoken);Content=stage;Draw();
  shape.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=22,ShadowDepth=4,Direction=270,Opacity=.28,Color=Colors.Black};
  AutomationProperties.SetLiveSetting(spoken,AutomationLiveSetting.Polite);
  SourceInitialized+=(_,_)=>{var handle=new WindowInteropHelper(this).Handle;SetWindowLong(handle,-20,GetWindowLong(handle,-20)|0x08000000|0x80);};
  Closed+=(_,_)=>Stop();
 }
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
 [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window,int index,int value);

 // It shows on the screen where the pointer is, which is where the person is looking.
 void Place()
 {
  var area=Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;var zoom=VisualTreeHelper.GetDpi(Application.Current.MainWindow??this);
  Left=area.Left/zoom.DpiScaleX+(area.Width/zoom.DpiScaleX-Wide)/2;Top=area.Top/zoom.DpiScaleY;
 }
 public void Fall(Action then)
 {
  // Each interaction starts with a fresh live region, also when the words are the same.
  spoken.Text="";AutomationProperties.SetName(spoken,"");
  Stop();shape.BeginAnimation(OpacityProperty,null);shape.IsHitTestVisible=true;
  width.Target=PillWidth;height.Target=PillHeight;radius.Target=PillHeight/2;width.Settle();height.Settle();radius.Settle();Draw();
  Open=true;Place();Show();then();if(Animated)Fade(shape,0,1,140);
 }
 internal static Grid Caption(string text,UIElement? signal=null)
 {
  var row=new Grid();row.ColumnDefinitions.Add(new());row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  var label=new TextBlock{Text=text,Foreground=Ink,FontWeight=FontWeights.SemiBold,FontSize=15,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
  row.Children.Add(label);if(signal is not null){Grid.SetColumn(signal,1);row.Children.Add(signal);}
  return row;
 }
 public void Present(FrameworkElement content,double wide,double? tall,string announcement)
 {
  if(!Open)return;
  var sheet=content as VoiceSheet;pet.SetLook(sheet?.Look??original);
  bool compact=tall==PillHeight||sheet is {Thinking:true};
  caption.Child=tall==PillHeight?content:Caption(sheet?.Title??name(),sheet is {Thinking:true}?new SoundBars(Wave,true,dots:true):null);
  reply.Content=null;lower.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
  width.Target=compact?PillWidth:wide;height.Target=PillHeight;radius.Target=compact?PillHeight/2:24;
  if(!compact){
   // Measure with the actual inherited font and final width, even during expansion.
   sheet?.ForPopup();lower.Width=wide-2;reply.MaxHeight=Tall-PillHeight-1;reply.Content=content;reply.ScrollToTop();
   lower.Measure(new Size(wide-2,double.PositiveInfinity));height.Target+=Math.Ceiling(lower.DesiredSize.Height)-lower.Margin.Top;
   if(Animated)Fade(content,0,1,180);
  }
  Start();Announce(announcement);
 }
 public void Announce(string text)=>Say(spoken,text);
 internal static void Say(TextBlock spoken,string text)
 {
  if(spoken.Text==text||text=="")return;spoken.Text=text;AutomationProperties.SetName(spoken,text);
  (UIElementAutomationPeer.FromElement(spoken)??UIElementAutomationPeer.CreatePeerForElement(spoken))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
 }
 public void Leave()
 {
  if(!Open)return;Open=false;Stop();shape.IsHitTestVisible=false;
  void Finish(){if(Open)return;caption.Child=null;reply.Content=null;Hide();Gone?.Invoke();}
  if(Animated)Fade(shape,shape.Opacity,0,130,Finish);else Finish();
 }
 static void Fade(UIElement element,double from,double to,int milliseconds,Action? done=null)
 {
  var motion=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(milliseconds));if(done is not null)motion.Completed+=(_,_)=>done();element.BeginAnimation(OpacityProperty,motion);
 }
 void Start(){if(moving)return;moving=true;last=TimeSpan.Zero;CompositionTarget.Rendering+=Frame;}
 void Stop(){if(!moving)return;moving=false;CompositionTarget.Rendering-=Frame;}
 void Frame(object? sender,EventArgs e)
 {
  var now=((RenderingEventArgs)e).RenderingTime;if(now==last)return;double seconds=last==TimeSpan.Zero?1/60.0:Math.Min((now-last).TotalSeconds,.05);last=now;
  Spring[] all=[width,height,radius];foreach(var spring in all)if(Animated)spring.Step(seconds);else spring.Settle();
  Draw();
  if(!all.All(s=>s.Resting))return;foreach(var spring in all)spring.Settle();Draw();Stop();
 }
 void Draw()
 {
  double w=Math.Max(PillWidth,width.Value),h=Math.Max(PillHeight,height.Value);
  shape.Width=w;shape.Height=h;Canvas.SetLeft(shape,(Wide-w)/2);Canvas.SetTop(shape,Under);
  double corner=Math.Min(Math.Max(0,radius.Value),Math.Min(w,h)/2);shape.CornerRadius=new CornerRadius(corner);
  layers.Clip=new RectangleGeometry(new Rect(0,0,Math.Max(0,w-2),Math.Max(0,h-2)),Math.Max(0,corner-1),Math.Max(0,corner-1));
 }
}

// Bars that follow the voice, or breathe while an agent works.
internal sealed class SoundBars:StackPanel
{
 static readonly double[] shapeOf=[.21,.58,1,.72,.85,.47,.17];
 readonly Rectangle[] bars;readonly System.Windows.Threading.DispatcherTimer clock=new(){Interval=TimeSpan.FromMilliseconds(70)};
 double level,tick;readonly bool breathing,dots;
 internal SoundBars(Brush ink,bool breathing,bool dots=false)
 {
  this.breathing=breathing;this.dots=dots;Orientation=Orientation.Horizontal;Height=24;VerticalAlignment=VerticalAlignment.Center;
  bars=shapeOf.Take(dots?3:shapeOf.Length).Select(_=>new Rectangle{Width=dots?5:3,Height=dots?5:4,RadiusX=3,RadiusY=3,Fill=ink,Margin=new Thickness(dots?3:1.5,0,dots?3:1.5,0),VerticalAlignment=VerticalAlignment.Center}).ToArray();foreach(var bar in bars)Children.Add(bar);
  clock.Tick+=(_,_)=>Move();Loaded+=(_,_)=>clock.Start();Unloaded+=(_,_)=>clock.Stop();Move();
 }
 internal void Hear(double loudness)=>level=Math.Max(level,Math.Clamp(Math.Sqrt(loudness)*3.2,0,1));
 void Move()
 {
  tick+=.38;bool still=!SystemParameters.ClientAreaAnimation;
  for(int i=0;i<bars.Length;i++){
   double wave=still?.5:(Math.Sin(tick+i*.9)+1)/2,size=breathing?.25+.45*wave:.1+level*shapeOf[i]*(.65+.35*wave);
   if(dots)bars[i].Opacity=.35+.65*wave;else bars[i].Height=4+18*Math.Clamp(size,0,1);
  }
  level*=.72;
 }
}
