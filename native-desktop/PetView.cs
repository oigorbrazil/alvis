using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Alvis.Native;

internal enum PetMood { Idle, Listening, Thinking, Speaking, Working, Done, Waiting, Sleep, Greeting, Reading, Searching }
internal sealed record PetLook(string Coat="ice",string Wear="none",string Nature="curious")
{
 internal static readonly (string Id,string Name,string Tint)[] Colors=[
  ("ice","Branco-gelo","#FFFFFF"),("honey","Mel","#FFCD81"),("peach","Pêssego","#FF9E88"),
  ("rose","Rosa","#F5B6DA"),("lilac","Lilás","#D0B9FF"),("sky","Céu","#8CCBFF"),
  ("mint","Menta","#8ADFCC"),("smoke","Grafite","#747B90")];
 internal static readonly (string Value,string Label)[] Accessories=[("none","Sem acessório"),("glasses","Óculos"),("phones","Fones"),("star","Broche de estrela")];
 internal static readonly (string Value,string Label)[] Natures=[("curious","Curioso"),("quiet","Tranquilo"),("lively","Brincalhão")];
 internal Color Tint=>(Color)ColorConverter.ConvertFromString(Colors.FirstOrDefault(c=>c.Id==Coat).Tint??Colors[0].Tint);
 internal string Description=>Colors.FirstOrDefault(c=>c.Id==Coat).Name??Colors[0].Name;
}

// Orthographic plates exported by art/alvis-pet/build.py. Only the fleece is dyed.
// Crop transparent pixels once, so an arm animation does not allocate full-size bitmaps per frame.
internal static class PetArt
{
 internal record Layer(BitmapSource Source,Rect Area);
 static readonly Dictionary<(string,string),Layer> cache=new();
 static Layer Load(string key,PetLook look)
 {
  bool dye=key=="body"||key.StartsWith("arm",StringComparison.Ordinal);
  var tint=dye?look.Coat:"ice";
  if(cache.TryGetValue((key,tint),out var found))return found;
  var src=new BitmapImage(new Uri("pack://application:,,,/Pet/"+key+".png"));
  var pixels=new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
  int n=pixels.PixelWidth,minX=n,maxX=0,minY=n,maxY=0;
  var raw=new byte[n*n*4];pixels.CopyPixels(raw,n*4,0);
  Color color=look.Tint;
  for(int y=0;y<n;y++)for(int x=0;x<n;x++){
   int i=(y*n+x)*4;if(raw[i+3]==0)continue;
   minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
   if(!dye||tint=="ice")continue;
   raw[i]=(byte)(raw[i]*color.B/255);
   raw[i+1]=(byte)(raw[i+1]*color.G/255);
   raw[i+2]=(byte)Math.Min(255,raw[i+2]*color.R/237);
  }
  int w=maxX-minX+1,h=maxY-minY+1;double unit=460d/n;
  var cropped=new byte[w*h*4];
  for(int y=0;y<h;y++)Buffer.BlockCopy(raw,((minY+y)*n+minX)*4,cropped,y*w*4,w*4);
  var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,cropped,w*4);
  bitmap.Freeze();
  return cache[(key,tint)]=new(bitmap,new Rect(minX*unit-230,minY*unit-230,w*unit,h*unit));
 }
 internal static void Draw(DrawingContext d,string key,PetLook look)
 {
  var plate=Load(key,look);d.DrawImage(plate.Source,plate.Area);
 }
}

internal sealed partial class PetView:FrameworkElement
{
 static readonly SolidColorBrush night=Frozen(35,39,58),tongue=Frozen(252,150,140);
 static SolidColorBrush Frozen(byte r,byte g,byte b){var brush=new SolidColorBrush(Color.FromRgb(r,g,b));brush.Freeze();return brush;}
 static readonly RadialGradientBrush blush=Cheeks();
 static RadialGradientBrush Cheeks(){
  var b=new RadialGradientBrush(Color.FromArgb(156,250,131,119),Color.FromArgb(0,250,131,119));b.Freeze();return b;
 }
 static readonly Pen smile=new(night,3.4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
 readonly Func<PetMood> mood;
 readonly Func<double>? loudness;
 readonly DispatcherTimer timer=new(DispatcherPriority.Background);
 readonly Stopwatch watch=new();
 readonly bool compact;
 internal PetLook Look{get;private set;}
 internal void SetLook(PetLook look){
  if(Look==look)return;
  Look=look;AutomationProperties.SetName(this,"Pet · "+look.Description);InvalidateVisual();
 }
 internal PetMood State{get;private set;}
 internal bool Away{get;set;}
 // A single greeting follows the same pet into the dashboard on a fast startup.
 internal bool Greet{get=>greet;set{greet=value;greets=watch.Elapsed.TotalSeconds;}}
 bool greet;double greets;
 internal const int FarewellMs=1040;
 internal bool Farewell{get;init;}
 double GestureTime(double seconds)=>(seconds-greets)*(Farewell?1440d/FarewellMs:1);
 // The edge of the field decides where it looks, how high the arms are and when it laughs.
 Point? gaze;int arms;bool laughing;
 internal void Play(Point? gaze,int arms,bool joy)
 {
  if(this.gaze==gaze&&this.arms==arms&&laughing==joy)return;
  this.gaze=gaze;this.arms=Math.Clamp(arms,0,8);laughing=joy;InvalidateVisual();
 }
 internal void Wake()=>awake=watch.Elapsed.TotalSeconds;
 internal bool AtLaptop{get;init;}
 internal double WavePose{get;private set;}
 static double GreetingPose(double seconds)
 {
  static double Ease(double x)=>.5-.5*Math.Cos(Math.PI*Math.Clamp(x,0,1));
  if(seconds<.28)return 8*Ease(seconds/.28);
  if(seconds<1.12)return 6.4+1.6*Math.Cos((seconds-.28)*Math.Tau/.42);
  return 8*(1-Ease((seconds-1.12)/.32));
 }
 internal const double Outline=.72;
 internal double LastFrame=>last;
 internal double Mouth{get;private set;}
 double changed,awake,volume,lookX,lookY,tilt,last;
 internal PetView(PetLook look,Func<PetMood> mood,Func<double>? loudness=null,bool compact=false)
 {
  Look=look;this.mood=mood;this.loudness=loudness;this.compact=compact;
  AutomationProperties.SetName(this,"Pet · "+look.Description);
  RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
  timer.Interval=TimeSpan.FromMilliseconds(compact?250:50);
  timer.Tick+=(_,_)=>Tick();
  IsVisibleChanged+=(_,_)=>Life();Loaded+=(_,_)=>Life();Unloaded+=(_,_)=>Stop();
  MouseMove+=(_,_)=>awake=watch.Elapsed.TotalSeconds;
  MouseEnter+=(_,_)=>awake=watch.Elapsed.TotalSeconds;
 }
 bool hovered;
 internal void Hover(bool over){
  hovered=over;
  if(!over&&State==PetMood.Idle){last=0;lookX=lookY=tilt=0;}
  if(IsVisible&&IsLoaded)Tick();
 }
 void Stop(){hovered=false;timer.Stop();watch.Stop();}
 void Life(){
  if(!IsVisible||!IsLoaded){Stop();return;}
  watch.Start();Tick();timer.Start();
 }
 void Tick()
 {
  if(Away||Window.GetWindow(this)?.WindowState==WindowState.Minimized)return;
  double t=watch.Elapsed.TotalSeconds;
  var next=mood();
  if(Greet){
   if(!SystemParameters.ClientAreaAnimation||GestureTime(t)>=1.44||next is PetMood.Listening or PetMood.Speaking)Greet=false;
   else next=PetMood.Greeting;
  }
  WavePose=Greet?GreetingPose(GestureTime(t)):0;
  if(next!=PetMood.Idle||hovered)awake=t;
  if(!compact&&next==PetMood.Idle&&t-awake>55)next=PetMood.Sleep;
  bool transition=next!=State;
  if(transition){changed=t;State=next;}
  bool gesture=State is PetMood.Reading or PetMood.Searching or PetMood.Done||AtLaptop&&State==PetMood.Working;
  bool moving=SystemParameters.ClientAreaAnimation&&(!compact||hovered||gesture||AtLaptop&&State==PetMood.Thinking||State is PetMood.Waiting or PetMood.Speaking or PetMood.Working);
  timer.Interval=TimeSpan.FromMilliseconds(!moving?450:State==PetMood.Greeting?16:State==PetMood.Sleep?160:gesture?50:compact?95:State==PetMood.Idle?66:42);
  if(!moving&&!transition&&last>0)return;
  volume=State==PetMood.Speaking?Math.Clamp(loudness?.Invoke()??0,0,1):0;
  Mouth=State==PetMood.Speaking?Math.Max(volume,Mouth*.62):0;
  last=t;InvalidateVisual();
 }
 protected override void OnRender(DrawingContext dc)
 {
  double side=Math.Min(ActualWidth,ActualHeight);
  if(side<=0)return;
  double scale=side/(compact?359:460);
  bool animate=SystemParameters.ClientAreaAnimation;
  double pace=Look.Nature switch{"quiet"=>.71,"lively"=>1.32,_=>1};
  double t=animate&&(!compact||hovered||State!=PetMood.Idle)?last*pace:0,elapsed=animate?(last-changed)*pace:.55;
  double wave=Math.Sin(t*2.45);
  double dx=0,dy=0,angle=0,jump=0;
  int a=0,b=0;
  bool typing=AtLaptop&&State==PetMood.Working;
  bool sleeping=State==PetMood.Sleep,joy=State==PetMood.Done||laughing&&State==PetMood.Idle||Farewell&&GestureTime(last)>.69;
  if((hovered||IsMouseOver&&!compact)&&animate){
   var pointer=System.Windows.Input.Mouse.GetPosition(this);
   dx=Math.Clamp((pointer.X-ActualWidth*.5)/side*24,-9,9);
   dy=Math.Clamp((pointer.Y-ActualHeight*.5)/side*18,-6,6);
  }else if(animate&&!compact&&Look.Nature!="quiet"){dx=5*Math.Sin(t*.92);dy=2*Math.Cos(t*.7);}
  if(gaze is {} at&&State==PetMood.Idle){dx=at.X;dy=at.Y;}
  if(State==PetMood.Idle)a=b=arms;
  switch(State){
   case PetMood.Listening: angle=-8+wave*1.3;dy=-3;break;
   case PetMood.Thinking: dx=9*Math.Cos(t*1.7);dy=-11;angle=5;break;
   case PetMood.Speaking:angle=wave*2;jump=3*Mouth;break;
   case PetMood.Reading:
    dx=13*Math.Sin(t*3);dy=12+Math.Cos(t*6)*2;angle=2*Math.Sin(t*3);break;
   case PetMood.Searching:
    dx=14*Math.Sin(t*3.1);dy=6*Math.Cos(t*4);angle=-4+wave*4;break;
   case PetMood.Working when typing:
    dx=7*Math.Sin(t*2.4);dy=10;angle=2.8*Math.Sin(t*5);jump=2*Math.Sin(t*13);break;
   case PetMood.Working:a=(int)Math.Round(1.5+Math.Sin(t*9)*1.5);b=3-a;angle=Math.Sin(t*9)*2;dy=6;break;
   case PetMood.Greeting:
    b=(int)Math.Round(WavePose);
    angle=-WavePose*.78;dy=-WavePose*.55;
    jump=WavePose*(.76+.38*Math.Cos(GestureTime(last)*Math.Tau/.42));
    break;
   case PetMood.Waiting:
    double phase=elapsed%4;
    b=phase<2?Math.Clamp((int)Math.Round(Math.Min(phase,2-phase)*24),0,(int)Math.Round(6+2*Math.Sin(phase*10))):0;
    angle=phase<2?-5:0;break;
   case PetMood.Done:
    if(!animate){a=b=6;break;}
    if(elapsed<1.5){
     double rise=Math.Abs(Math.Sin(elapsed*Math.Tau))*(1-elapsed/1.5);
     jump=36*rise;a=b=(int)Math.Round(5*Math.Min(1,rise*3.5));angle=wave*4*rise;
    }
    break;
   case PetMood.Sleep:angle=6;dx=0;dy=9;break;
   case PetMood.Idle when Look.Nature=="lively":jump=Math.Max(0,Math.Sin(t*3)-.85)*30;break;
  }
  lookX+=(dx-lookX)*.34;lookY+=(dy-lookY)*.34;tilt+=(angle-tilt)*.28;
  dc.PushTransform(new TranslateTransform(ActualWidth*.5,ActualHeight*.5));
  dc.PushTransform(new ScaleTransform(scale,scale));
  dc.PushTransform(new TranslateTransform(0,-jump-(sleeping?Math.Sin(t*1.5)*2:wave*2)));
  dc.PushTransform(new RotateTransform(tilt,0,63));
  dc.PushTransform(new ScaleTransform(1,1+(sleeping?.013:.008)*wave,0,105));
  if(!typing&&State!=PetMood.Reading){
   dc.PushTransform(new ScaleTransform(-1,1));PetArt.Draw(dc,"arm"+a,Look);dc.Pop();
   // Blender places the right shoulder at (1.13, -0.19) in the camera plane.
   // Use the nearest lit pose and rotate only the remaining fraction of 16°.
   if(State==PetMood.Greeting)dc.PushTransform(new RotateTransform((b-WavePose)*16,113,19));
   if(State!=PetMood.Searching)PetArt.Draw(dc,"arm"+b,Look);
   if(State==PetMood.Greeting)dc.Pop();
  }
  PetArt.Draw(dc,"body",Look);
  dc.PushTransform(new TranslateTransform(lookX*.58,lookY*.45));
  PetArt.Draw(dc,"mask",Look);
  double blink=t%4.37;
  bool shut=sleeping||joy||(animate&&blink>4.22);
  foreach(int sign in new[]{-1,1}){
   double x=43.4*sign+lookX*.56,y=-15+lookY*.58;
   dc.DrawEllipse(blush,null,new Point(62*sign,6),20,12);
   if(shut)Curve(dc,x,y,10,joy?-9:7);
   else {
    double r=State==PetMood.Searching&&sign==1?15:State==PetMood.Listening?10:8.7;
    dc.DrawEllipse(night,null,new Point(x,y),r,r*1.25);
    dc.DrawEllipse(Brushes.White,null,new Point(x-2.4,y-4),2.15,2.15);
   }
  }
  if(State==PetMood.Speaking&&Mouth>.06){
   double r=3+Mouth*9;
   dc.DrawEllipse(night,null,new Point(0,14),11,r);
   dc.DrawEllipse(tongue,null,new Point(0,14+r*.54),6,r*.31);
  }else if(State==PetMood.Thinking)dc.DrawEllipse(night,null,new Point(1,12),4,4);
  else Curve(dc,0,11,sleeping?6:13,sleeping?2:11+WavePose*.65);
  if(Look.Wear=="glasses")PetArt.Draw(dc,"glasses",Look);
  dc.Pop();
  if(Look.Wear is "phones" or "star")PetArt.Draw(dc,Look.Wear,Look);
  if(State==PetMood.Reading)ReadBook(dc,t);
  if(State==PetMood.Searching)Inspect(dc,t);
  if(typing){
   // Bring both forepaws around the body, alternating strokes at the keyboard.
   for(int sideSign=-1;sideSign<=1;sideSign+=2){
    dc.PushTransform(new ScaleTransform(sideSign,1));
    double stroke=sideSign*Math.Sin(t*13);
    dc.PushTransform(new TranslateTransform(0,-6-10*stroke));
    dc.PushTransform(new RotateTransform(63+26*stroke,113,19));
    PetArt.Draw(dc,"arm0",Look);dc.Pop();dc.Pop();dc.Pop();
   }
  }
  for(int i=0;i<3;i++)dc.Pop();
  if(typing)Laptop.Draw(dc,t);
  if(State==PetMood.Done&&animate&&elapsed<1.5)Confetti(dc,elapsed/1.5);
  dc.Pop();dc.Pop();
 }
 static class Laptop
 {
  static readonly Geometry lid=Geometry.Parse("M-85,50 L85,50 Q98,50 96,63 L84,141 L-84,141 L-96,63 Q-98,50 -85,50 Z");
  static readonly LinearGradientBrush metal=new(Color.FromRgb(136,150,175),Color.FromRgb(63,74,97),90);
  static readonly Pen edge=new(Frozen(199,211,231),4);
  static readonly SolidColorBrush baseColor=Frozen(174,188,213);
  static Laptop(){lid.Freeze();metal.Freeze();edge.Freeze();}
  internal static void Draw(DrawingContext dc,double time)
  {
   dc.DrawGeometry(metal,edge,lid);
   dc.DrawRoundedRectangle(baseColor,null,new Rect(-108,139,216,15),7,7);
   for(int i=-1;i<=1;i++){
    double r=7+3*Math.Max(0,Math.Cos(time*5-i*1.6));
    dc.DrawEllipse(Brushes.White,null,new Point(22*i,96),r,r);
   }
  }
 }
 static void Curve(DrawingContext d,double x,double y,double r,double bend)
 {
  var line=new StreamGeometry();
  using(var c=line.Open()){
   c.BeginFigure(new Point(x-r,y),false,false);
   c.QuadraticBezierTo(new Point(x,y+bend),new Point(x+r,y),true,true);
  }
  line.Freeze();d.DrawGeometry(null,smile,line);
 }
}
