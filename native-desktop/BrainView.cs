using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Vector=System.Windows.Vector;

namespace Alvis.Native;
// The notes as a graph in the shape of a brain: each subject takes a region, each link a fibre.
// It knows nothing about the pages: it receives notes and links and says which note was chosen.
internal sealed class BrainView:FrameworkElement
{
 internal sealed class Note(string id,string title,int topic)
 {
  internal readonly string Id=id,Title=title;internal readonly int Topic=topic;internal readonly List<int> Near=[];
  internal double X,Y,Z;internal Point At;internal double Depth,Size;internal FormattedText? Name;
 }
 internal sealed record Look(Color Ink,Color Muted,Color Accent,Color Surface,Color Edge,bool Dark);
 readonly record struct Grain(float X,float Y,float Z,float Nx,float Ny,float Nz,float Light);
 const double SideOn=-.32,Lean=.16;const int MostSparks=7;
 static readonly string[] tones=["#EE9C86","#82C4BA","#B9A8E6","#E9C06A","#95B6EA","#A8C98B","#E8A0BA","#CDBFA2"];
 readonly Func<Look> look;readonly Typeface face,strong;Look paint=null!;
 Note[] notes=[];(int A,int B)[] links=[];readonly Dictionary<string,int> places=[];HashSet<string>? lit;
 readonly List<(int Link,bool Back,double Done,double Pace)> sparks=[];readonly Random chance=new(11);
 WriteableBitmap? picture;int[] pixels=[];double grain=1;
 double turn=SideOn,lean=Lean,sway,spin,zoom=1,aim=1,clock,age,still,due;Vector moved;TimeSpan last;Point? held;Point pointer;bool dragged,panning,moving,over;int under=-1;string chosen="";int topic=-1;
 internal Action<string>? Opened;internal Action? Zoomed;
 internal int Drawn{get;private set;}internal double Zoom=>aim;internal double Turned=>turn;internal string Hovered=>under<0?"":notes[under].Id;
 internal static int Grains=>tissue.Length;internal IReadOnlyList<Note> Notes=>notes;internal int Links=>links.Length;
 internal static bool Animated=>SystemParameters.ClientAreaAnimation;
 internal static string ToneOf(int topic)=>topic<0?"":tones[topic%tones.Length];

 internal BrainView(Func<Look> look,FontFamily font)
 {
  this.look=look;face=new(font,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);strong=new(font,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
  Focusable=true;FocusVisualStyle=null;ClipToBounds=true;RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.Linear);
  IsVisibleChanged+=(_,_)=>Follow();Loaded+=(_,_)=>Follow();Unloaded+=(_,_)=>Follow();GotKeyboardFocus+=(_,_)=>Redraw();LostKeyboardFocus+=(_,_)=>Redraw();
 }

 // --- What is shown ---
 internal void Load(IReadOnlyList<Note> found,IReadOnlyList<(int A,int B)> pairs)
 {
  bool first=notes.Length==0;notes=[..found];links=[..pairs];places.Clear();sparks.Clear();under=-1;
  for(int i=0;i<notes.Length;i++){places[notes[i].Id]=i;notes[i].Near.Clear();}
  foreach(var (a,b) in links){notes[a].Near.Add(b);notes[b].Near.Add(a);}
  foreach(var note in notes)note.Size=3.4+Math.Min(6.5,Math.Sqrt(note.Near.Count)*1.75);
  Arrange(notes,links);if(first)age=0;Redraw();
 }
 internal void Point(string id)=>Hover(places.GetValueOrDefault(id,-1));
 internal void Choose(string id){chosen=id;Redraw();}
 // Only these stay bright: the result of a search, the section of the list or the note under the pointer there.
 internal void Light(IEnumerable<string>? ids){lit=ids?.ToHashSet();Redraw();}
 internal void Topic(int one){if(topic==one)return;topic=one;Redraw();}
 internal void Scale(double by){Aim(aim*by,new Point(ActualWidth/2,ActualHeight/2));}
 internal void Rest(){aim=1;moved=default;turn=SideOn;lean=Lean;spin=0;if(!Animated)zoom=1;Redraw();Zoomed?.Invoke();}
 internal Point? PlaceOf(string id)=>places.TryGetValue(id,out var at)&&ActualWidth>0?notes[at].At:null;

 // --- Where each note goes ---
 // Subjects start in different regions; links pull, every pair pushes, and nothing leaves the brain.
 static readonly (double X,double Y,double Z)[] regions=[(.48,.2,.1),(-.16,.4,-.1),(-.62,.08,.12),(.16,-.24,.4),(-.6,-.42,.1),(.12,.06,-.36),(.6,-.06,-.22),(-.36,.3,.34)];
 static void Arrange(Note[] notes,(int A,int B)[] links)
 {
  int count=notes.Length;if(count==0)return;var chance=new Random(5);var speed=new double[count,3];double Jitter(double by)=>(chance.NextDouble()-.5)*2*by;
  for(int i=0;i<count;i++){var home=notes[i].Topic<0?(X:Jitter(.7),Y:.1+Jitter(.35),Z:Jitter(.35)):regions[notes[i].Topic%regions.Length];(notes[i].X,notes[i].Y,notes[i].Z)=(home.X+Jitter(.16),home.Y+Jitter(.16),home.Z+Jitter(.16));}
  double apart=.62/Math.Pow(Math.Max(8,count),1/3.0);int rounds=count<400?220:70,others=count<400?count:60;
  for(int round=0;round<rounds;round++){
   double cool=1-round/(double)rounds;Array.Clear(speed);
   for(int i=0;i<count;i++)for(int n=0;n<others;n++){
    int j=others==count?n:chance.Next(count);if(j==i)continue;double dx=notes[i].X-notes[j].X,dy=notes[i].Y-notes[j].Y,dz=notes[i].Z-notes[j].Z,far=Math.Max(.0004,dx*dx+dy*dy+dz*dz);if(far>apart*apart*9)continue;
    double push=apart*apart/far*.02;speed[i,0]+=dx*push/Math.Sqrt(far)*apart*4;speed[i,1]+=dy*push/Math.Sqrt(far)*apart*4;speed[i,2]+=dz*push/Math.Sqrt(far)*apart*4;
   }
   foreach(var (a,b) in links){
    double dx=notes[b].X-notes[a].X,dy=notes[b].Y-notes[a].Y,dz=notes[b].Z-notes[a].Z,far=Math.Sqrt(dx*dx+dy*dy+dz*dz)+1e-6,pull=(far-apart)*.05/Math.Sqrt(Math.Min(notes[a].Near.Count,notes[b].Near.Count));
    speed[a,0]+=dx*pull;speed[a,1]+=dy*pull;speed[a,2]+=dz*pull;speed[b,0]-=dx*pull;speed[b,1]-=dy*pull;speed[b,2]-=dz*pull;
   }
   for(int i=0;i<count;i++){
    var note=notes[i];if(note.Topic>=0){var home=regions[note.Topic%regions.Length];speed[i,0]+=(home.X-note.X)*.035;speed[i,1]+=(home.Y-note.Y)*.035;speed[i,2]+=(home.Z-note.Z)*.035;}
    double step=Math.Sqrt(speed[i,0]*speed[i,0]+speed[i,1]*speed[i,1]+speed[i,2]*speed[i,2]),most=.06*cool+.004,by=step>most?most/step:1;note.X+=speed[i,0]*by;note.Y+=speed[i,1]*by;note.Z+=speed[i,2]*by;
    for(int t=0;t<12&&!Within(note.X,note.Y,note.Z,.86);t++){bool low=note.X<-.3&&note.Y<-.22;note.X+=((low?-.56:0)-note.X)*.1;note.Y+=((low?-.4:.12)-note.Y)*.1;note.Z*=.9;}
   }
  }
 }

 // --- The shape ---
 sealed record Lobe(double X,double Y,double Z,double Rx,double Ry,double Rz,double Tilt,int Count,char Kind)
 {
  // Below 1 is inside.
  internal double Reach(double x,double y,double z)
  {
   x-=X;y-=Y;z-=Z;double c=Math.Cos(Tilt),s=Math.Sin(Tilt);(x,y)=(x*c+y*s,-x*s+y*c);if(Kind=='c'&&y<0)y/=.74;return Math.Sqrt(x*x/(Rx*Rx)+y*y/(Ry*Ry)+z*z/(Rz*Rz));
  }
 }
 static readonly Lobe[] lobes=[
  new(.02,.1,.235,.96,.64,.42,.04,52000,'c'),new(.02,.1,-.235,.96,.64,.42,.04,52000,'c'),
  new(.12,-.29,.39,.52,.235,.22,.2,9000,'t'),new(.12,-.29,-.39,.52,.235,.22,.2,9000,'t'),
  new(-.6,-.45,.17,.35,.235,.28,-.22,7000,'b'),new(-.6,-.45,-.17,.35,.235,.28,-.22,7000,'b')];
 static bool Within(double x,double y,double z,double part)=>lobes.Any(l=>l.Reach(x,y,z)<part)||new Lobe(.02,.1,0,.9,.6,.5,.04,0,'c').Reach(x,y,z)<part;
 // Waves of one length in many directions: the curves where they cancel wind like the folds of a brain.
 static readonly (double X,double Y,double Z,double Phase)[] waves=Waves();
 static (double,double,double,double)[] Waves()
 {
  var chance=new Random(21);return [..Enumerable.Range(0,11).Select(i=>{double b=1-(i+.5)/11*2,r=Math.Sqrt(1-b*b),a=i*2.399963229728653;return(Math.Cos(a)*r,b,Math.Sin(a)*r,chance.NextDouble()*Math.PI*2);})];
 }
 static double Fold(double x,double y,double z){double sum=0;foreach(var w in waves)sum+=Math.Cos(27*(w.X*x+w.Y*y+w.Z*z)+w.Phase);return sum*.3;}
 static readonly Grain[] tissue=Grow(); // after what it reads
 static Grain[] Grow()
 {
  var made=new List<Grain>();var chance=new Random(7);
  foreach(var lobe in lobes){
   double c=Math.Cos(lobe.Tilt),s=Math.Sin(lobe.Tilt);
   (double X,double Y,double Z) On(Vector3 u){double x=u.X*lobe.Rx,y=u.Y*lobe.Ry*(lobe.Kind=='c'&&u.Y<0?.74:1);return(x*c-y*s+lobe.X,x*s+y*c+lobe.Y,u.Z*lobe.Rz+lobe.Z);}
   double Edge(double x,double y,double z){double least=9;foreach(var other in lobes)if(other!=lobe&&other.Z*lobe.Z>0)least=Math.Min(least,other.Reach(x,y,z));return least;}
   bool Open(double x,double y,double z)=>lobe.Z*z>0&&Math.Abs(z)>.012&&Edge(x,y,z)>=.985; // the halves do not touch, and a lobe does not show inside another
   void Put(Vector3 u,float light){var (x,y,z)=On(u);double nx=u.X/lobe.Rx,ny=u.Y/lobe.Ry,nz=u.Z/lobe.Rz,size=Math.Sqrt(nx*nx+ny*ny+nz*nz);(nx,ny)=(nx*c-ny*s,nx*s+ny*c);made.Add(new((float)x,(float)y,(float)z,(float)(nx/size),(float)(ny/size),(float)(nz/size),light));}
   // The same number of points for each piece of surface, also where the ellipsoid is flat.
   double narrow=Math.Min(lobe.Rx,Math.Min(lobe.Ry,lobe.Rz));bool Fair(Vector3 u)=>chance.NextDouble()<Math.Sqrt(Math.Pow(u.X/lobe.Rx,2)+Math.Pow(u.Y/lobe.Ry,2)+Math.Pow(u.Z/lobe.Rz,2))*narrow;
   // Lines: a point near a curve slides onto it, and keeps its distance from the others.
   double Curve(Vector3 u,bool seam){var (x,y,z)=On(u);return seam?Edge(x,y,z)-.995:lobe.Kind=='b'?Math.Sin((y+.2*x-.04*Math.Abs(z))*46)*.4:Fold(x,y,z);}
   var taken=new HashSet<(int,int,int)>();
   for(int i=0;i<lobe.Count;i++){
    var u=Vector3.Normalize(new((float)(chance.NextDouble()-.5),(float)(chance.NextDouble()-.5),(float)(chance.NextDouble()-.5)));if(!Fair(u))continue;bool seam=i%5==0;double at=Curve(u,seam);if(Math.Abs(at)>.16)continue;
    for(int t=0;t<5&&Math.Abs(at)>.002;t++){
     var one=Vector3.Normalize(Vector3.Cross(u,Math.Abs(u.Y)<.9f?Vector3.UnitY:Vector3.UnitX));var two=Vector3.Cross(u,one);double a=(Curve(Vector3.Normalize(u+one*.002f),seam)-at)/.002,b=(Curve(Vector3.Normalize(u+two*.002f),seam)-at)/.002,steep=a*a+b*b;if(steep<1e-6)break;
     var step=(one*(float)(a/steep)+two*(float)(b/steep))*(float)at;if(step.Length()>.05f)step*=.05f/step.Length();u=Vector3.Normalize(u-step);at=Curve(u,seam);
    }
    if(Math.Abs(at)>.02)continue;var (x,y,z)=On(u);if(!Open(x,y,z))continue;const double room=.009;var cell=((int)Math.Floor(x/room),(int)Math.Floor(y/room),(int)Math.Floor(z/room));if(!taken.Add(cell))continue;Put(u,1);
   }
   // And a fine even skin, that shows where the surface turns away.
   int skin=lobe.Kind=='c'?6400:2200;for(int i=0;i<skin;i++){double b=1-(i+.5)/skin*2,r=Math.Sqrt(1-b*b),a=i*2.399963229728653;var u=Vector3.Normalize(new Vector3((float)(Math.Cos(a)*r),(float)b,(float)(Math.Sin(a)*r))+new Vector3((float)chance.NextDouble()-.5f,(float)chance.NextDouble()-.5f,(float)chance.NextDouble()-.5f)*.03f);var (x,y,z)=On(u);if(Fair(u)&&Open(x,y,z))Put(u,0);}
  }
  for(int i=0;i<700;i++){double down=(i+.5)/700,angle=i*2.399963229728653,wide=.125-.045*down,x=-.24-.17*down+Math.Cos(angle)*wide,y=-.36-.5*down,z=Math.Sin(angle)*wide;if(lobes.Any(l=>l.Reach(x,y,z)<1))continue;made.Add(new((float)x,(float)y,(float)z,(float)Math.Cos(angle),0,(float)Math.Sin(angle),0));}
  return [..made];
 }

 // --- Time ---
 void Follow()
 {
  bool wanted=IsVisible&&IsLoaded;if(wanted&&!Animated)Redraw();if(wanted&&Animated==moving)return;if(moving){CompositionTarget.Rendering-=Frame;moving=false;}
  if(wanted&&Animated){last=TimeSpan.Zero;moving=true;CompositionTarget.Rendering+=Frame;}
 }
 void Frame(object? sender,EventArgs e)
 {
  var now=((RenderingEventArgs)e).RenderingTime;if(now==last)return;if(last==TimeSpan.Zero)last=now;double passed=(now-last).TotalSeconds;
  if(Window.GetWindow(this)?.WindowState==WindowState.Minimized){last=now;return;}
  // Half the frames while nobody touches it, fewer with very many notes.
  due=(notes.Length>500?2:1)*(over||held is not null||Math.Abs(spin)>.05||Math.Abs(aim-zoom)>.004?1/75.0:1/26.0);if(Drawn>0&&passed<due)return;
  last=now;Move(Math.Min(passed,.1));Draw();
 }
 void Move(double seconds)
 {
  double Ease(double pace)=>1-Math.Exp(-pace*seconds);clock+=seconds;age+=seconds;zoom+=(aim-zoom)*Ease(12);
  still+=((over||held is not null?0:1)-still)*Ease(over?7:1.2);if(held is null){turn+=spin*seconds;spin*=Math.Exp(-3*seconds);}
  sway+=seconds*still; // it rocks instead of turning, so the side of the brain is always the one in view
  if(age>1.2&&links.Length>0&&sparks.Count<MostSparks&&chance.NextDouble()<seconds*2.4)sparks.Add((chance.Next(links.Length),chance.Next(2)==0,0,.55+chance.NextDouble()*.6));
  for(int i=sparks.Count-1;i>=0;i--){var spark=sparks[i];double done=spark.Done+spark.Pace*seconds;if(done>=1)sparks.RemoveAt(i);else sparks[i]=spark with{Done=done};}
 }
 void Redraw(){if(IsLoaded&&ActualWidth>8&&(!moving||Drawn==0)){age=9;zoom=aim;Draw();}}
 protected override void OnRenderSizeChanged(SizeChangedInfo info){base.OnRenderSizeChanged(info);if(IsLoaded)Draw();}
 protected override void OnDpiChanged(DpiScale from,DpiScale to){base.OnDpiChanged(from,to);foreach(var note in notes)note.Name=null;if(IsLoaded)Draw();}

 protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()=>new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);

 // --- The hand ---
 protected override HitTestResult HitTestCore(PointHitTestParameters at)=>new PointHitTestResult(this,at.HitPoint);
 protected override void OnMouseDown(MouseButtonEventArgs e)
 {
  base.OnMouseDown(e);if(e.ChangedButton is not(MouseButton.Left or MouseButton.Middle or MouseButton.Right))return;Focus();
  if(e.ChangedButton==MouseButton.Left&&e.ClickCount==2&&Near(e.GetPosition(this))<0){Rest();return;}
  held=e.GetPosition(this);dragged=false;panning=e.ChangedButton!=MouseButton.Left||Keyboard.Modifiers==ModifierKeys.Shift;CaptureMouse();e.Handled=true;
 }
 protected override void OnMouseMove(MouseEventArgs e)
 {
  base.OnMouseMove(e);var now=e.GetPosition(this);pointer=now;over=true;
  if(held is Point from){
   var by=now-from;if(!dragged&&by.Length<5)return;dragged=true;held=now;Cursor=Cursors.SizeAll;Hover(-1);
   if(panning)moved+=by;else Push(by.X,by.Y);if(!moving)Redraw();return;
  }
  Hover(Near(now));
 }
 protected override void OnMouseUp(MouseButtonEventArgs e)
 {
  base.OnMouseUp(e);if(held is null)return;var at=held.Value;held=null;ReleaseMouseCapture();Cursor=Cursors.Arrow;if(dragged||e.ChangedButton!=MouseButton.Left)return;if(Near(at) is >=0 and var one)Opened?.Invoke(notes[one].Id);
 }
 protected override void OnLostMouseCapture(MouseEventArgs e){base.OnLostMouseCapture(e);held=null;}
 protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);over=false;Hover(-1);}
 protected override void OnMouseWheel(MouseWheelEventArgs e){base.OnMouseWheel(e);Aim(aim*Math.Pow(1.0016,e.Delta),e.GetPosition(this));e.Handled=true;}
 protected override void OnKeyDown(KeyEventArgs e)
 {
  base.OnKeyDown(e);e.Handled=true;
  switch(e.Key){case Key.Left:Push(-40,0);break;case Key.Right:Push(40,0);break;case Key.Up:Push(0,-30);break;case Key.Down:Push(0,30);break;case Key.Add or Key.OemPlus:Scale(1.25);break;case Key.Subtract or Key.OemMinus:Scale(.8);break;case Key.Home or Key.D0 or Key.NumPad0:Rest();break;default:e.Handled=false;return;}
  if(!moving)Redraw();
 }
 internal void Push(double x,double y){double reach=Math.Max(60,Size*zoom);turn+=x/reach;lean=Math.Clamp(lean+y/reach,-1.1,1.3);spin=Math.Clamp(x/reach*26,-2.4,2.4);}
 void Aim(double to,Point at)
 {
  to=Math.Clamp(to,.6,5);var middle=Middle;moved=(at-middle)*(1-to/aim)+moved*(to/aim);aim=to;double wide=ActualWidth*.5*aim,tall=ActualHeight*.5*aim;moved=new(Math.Clamp(moved.X,-wide,wide),Math.Clamp(moved.Y,-tall,tall));if(!moving)Redraw();Zoomed?.Invoke();
 }
 void Hover(int one){if(one==under)return;under=one;if(held is null)Cursor=one<0?Cursors.Arrow:Cursors.Hand;if(!moving)Redraw();}
 internal int Near(Point at)
 {
  int best=-1;double least=double.MaxValue;
  for(int i=0;i<notes.Length;i++){double far=(notes[i].At-at).Length;if(far>Radius(notes[i])+7||!Bright(i)&&lit is not null)continue;far-=notes[i].Depth*5;if(far<least){least=far;best=i;}}
  return best;
 }

 // --- The drawing ---
 new double Size=>Math.Max(40,Math.Min((ActualWidth-36)/2.16,(ActualHeight-150)/1.84));
 Point Middle=>new(ActualWidth/2,ActualHeight/2+Size*-.06+4);
 double Radius(Note note)=>note.Size*Math.Clamp(Size/330,.72,1.25)*(.72+.38*note.Depth)*Math.Pow(zoom,.45)*Arrived(note);
 double Arrived(Note note){double part=Math.Clamp((age-.15-.5*Math.Abs(note.X))*1.9,0,1);return 1-Math.Pow(1-part,3);}
 bool Bright(int at)=>(lit is null||lit.Contains(notes[at].Id))&&(topic<0||notes[at].Topic==topic);
 Color Ink(Note note)
 {
  if(note.Topic<0)return paint.Muted;var tone=(Color)ColorConverter.ConvertFromString(ToneOf(note.Topic));return paint.Dark?tone:Color.FromRgb((byte)(tone.R*.8),(byte)(tone.G*.76),(byte)(tone.B*.78));
 }
 (Point At,double Depth) Seen(double x,double y,double z,double sinTurn,double cosTurn,double sinLean,double cosLean,double scale,Point middle)
 {
  double x1=x*cosTurn+z*sinTurn,z1=-x*sinTurn+z*cosTurn,y1=y*cosLean-z1*sinLean,z2=y*sinLean+z1*cosLean,view=2.6/(2.6-z2*.55);return(new(middle.X+x1*scale*view,middle.Y-y1*scale*view),Math.Clamp((z2+.75)/1.5,0,1));
 }
 void Draw()
 {
  if(ActualWidth<8||ActualHeight<8)return;paint=look();double dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;grain=Math.Min(dpi,Math.Sqrt(2_200_000/(ActualWidth*ActualHeight)));int wide=(int)Math.Ceiling(ActualWidth*grain),tall=(int)Math.Ceiling(ActualHeight*grain);
  if(picture is null||picture.PixelWidth!=wide||picture.PixelHeight!=tall){picture=new(wide,tall,96,96,PixelFormats.Pbgra32,null);pixels=new int[wide*tall];}
  Array.Clear(pixels);double angle=turn+.3*Math.Sin(sway*.32),tip=lean+.05*Math.Sin(sway*.21),sinTurn=Math.Sin(angle),cosTurn=Math.Cos(angle),sinLean=Math.Sin(tip),cosLean=Math.Cos(tip),scale=Size*zoom;var middle=Middle+moved;
  var color=paint.Ink;double dot0=Math.Clamp(Size/250,.8,1.7)*Math.Pow(zoom,.35),strength=notes.Length==0?.8:paint.Dark?.58:.62;
  foreach(var p in tissue){
   double nx=p.Nx*cosTurn+p.Nz*sinTurn,nz1=-p.Nx*sinTurn+p.Nz*cosTurn,ny=p.Ny*cosLean-nz1*sinLean,nz=p.Ny*sinLean+nz1*cosLean;
   var (at,depth)=Seen(p.X,p.Y,p.Z,sinTurn,cosTurn,sinLean,cosLean,scale,middle);
   // The folds are lit from above and in front, the skin only where it turns away, and the far side is a hint.
   double rim=1-Math.Min(1,Math.Abs(nz)*1.7),near=Math.Clamp(nz*5+.5,0,1),shade=p.Light>0?.2+.8*Math.Clamp(.55+.34*ny-.16*nx+.3*nz,0,1)*Math.Clamp(nz*3.2,.3,1):.13+.8*rim*rim,light=shade*strength*(.06+.94*near),dot=dot0*(p.Light>0?1.1:.85)*(.8+.4*depth)*grain;if(light<.012)continue;
   Dot(wide,tall,at.X*grain-dot/2,at.Y*grain-dot/2,dot,light,color);
  }
  picture.WritePixels(new Int32Rect(0,0,wide,tall),pixels,wide*4,0);
  foreach(var note in notes)(note.At,note.Depth)=Seen(note.X,note.Y,note.Z,sinTurn,cosTurn,sinLean,cosLean,scale,middle);
  Drawn++;InvalidateVisual();
 }
 void Dot(int wide,int tall,double left,double top,double dot,double light,Color color)
 {
  int x0=(int)Math.Floor(left),y0=(int)Math.Floor(top),x1=(int)Math.Floor(left+dot),y1=(int)Math.Floor(top+dot);if(x0<0||y0<0||x1>=wide||y1>=tall)return;
  for(int y=y0;y<=y1;y++){
   double high=Math.Min(y+1,top+dot)-Math.Max(y,top);
   for(int x=x0;x<=x1;x++){int at=y*wide+x,alpha=Math.Min(255,(int)(255*light*high*(Math.Min(x+1,left+dot)-Math.Max(x,left)))+(int)((uint)pixels[at]>>24));pixels[at]=alpha<<24|color.R*alpha/255<<16|color.G*alpha/255<<8|color.B*alpha/255;}
  }
 }
 static SolidColorBrush Fill(Color color,double alpha){var brush=new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(alpha*255,0,255),color.R,color.G,color.B));brush.Freeze();return brush;}
 static Pen Line(Brush brush,double wide){var pen=new Pen(brush,wide);pen.Freeze();return pen;}
 static Point Along(Point a,Point b,double part){var by=b-a;double bend=4*part*(1-part)*.09;return a+by*part+new Vector(by.Y,-by.X)*bend;}
 protected override void OnRender(DrawingContext context)
 {
  context.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));if(picture is null)return;context.DrawImage(picture,new Rect(0,0,picture.PixelWidth/grain,picture.PixelHeight/grain));
  if(IsKeyboardFocused&&InputManager.Current.MostRecentInputDevice is KeyboardDevice)context.DrawRoundedRectangle(null,Line(Fill(paint.Accent,.9),2),new Rect(3,3,Math.Max(0,ActualWidth-6),Math.Max(0,ActualHeight-6)),10,10);
  if(notes.Length==0)return;
  int lead=under>=0?under:places.TryGetValue(chosen,out var here)&&lit is null&&topic<0?here:-1;bool Kin(int at)=>at==under||under>=0&&notes[under].Near.Contains(at);bool Shown(int at)=>under>=0?Kin(at):Bright(at);bool some=under>=0||lit is not null||topic>=0;
  // The fibres: one quiet drawing for all of them, and the ones that matter now over it.
  StreamGeometry quiet=new(),loud=new();using(var low=quiet.Open())using(var high=loud.Open())foreach(var (a,b) in links){
   if(Math.Min(Arrived(notes[a]),Arrived(notes[b]))<.6)continue;bool up=lead>=0?a==lead||b==lead:some&&Bright(a)&&Bright(b);var pen=up?high:low;var (from,to)=(notes[a].At,notes[b].At);pen.BeginFigure(from,false,false);pen.QuadraticBezierTo(Along(from,to,.5)+(Along(from,to,.5)-(from+(to-from)*.5)),to,true,false);
  }
  quiet.Freeze();loud.Freeze();context.DrawGeometry(null,Line(Fill(paint.Ink,some?.09:paint.Dark?.27:.3),1),quiet);context.DrawGeometry(null,Line(Fill(lead>=0&&notes[lead].Topic>=0?Ink(notes[lead]):paint.Ink,lead>=0?.95:.5),1.5),loud);
  if(!some)foreach(var spark in sparks){var (a,b)=links[spark.Link];if(spark.Back)(a,b)=(b,a);var at=Along(notes[a].At,notes[b].At,spark.Back?spark.Done:spark.Done);if(spark.Back){var by=notes[b].At-notes[a].At;at-=new Vector(by.Y,-by.X)*(8*spark.Done*(1-spark.Done)*.09);}double glow=Math.Sin(spark.Done*Math.PI);var tone=Ink(notes[a]);context.DrawEllipse(Fill(tone,.22*glow),null,at,5.5,5.5);context.DrawEllipse(Fill(paint.Dark?Colors.White:tone,.95*glow),null,at,1.7,1.7);}
  // The notes, the far ones first.
  foreach(int i in Enumerable.Range(0,notes.Length).OrderBy(i=>notes[i].Depth)){
   var note=notes[i];double size=Radius(note);if(size<.3||note.At.X<-20||note.At.Y<-20||note.At.X>ActualWidth+20||note.At.Y>ActualHeight+20)continue;bool up=!some||Shown(i);var tone=Ink(note);
   if(up&&(i==lead||note.Near.Count>=5))context.DrawEllipse(Fill(tone,i==lead?.3:.13),null,note.At,size*2,size*2);
   context.DrawEllipse(Fill(paint.Surface,up?1:.8),null,note.At,size+1.2,size+1.2);context.DrawEllipse(Fill(tone,up?.62+.38*note.Depth:.2),null,note.At,size,size);
   if(note.Id==chosen)context.DrawEllipse(null,Line(Fill(paint.Accent,1),2),note.At,size+4,size+4);
  }
  // Names: the note under the pointer and what it touches; up close, the rest too.
  var taken=new List<Rect>();void Write(int i,bool main,double alpha)
  {
   var note=notes[i];if(note.At.X<0||note.At.Y<0||note.At.X>ActualWidth||note.At.Y>ActualHeight)return;
   var text=main||note.Name is null?Words(note,main):note.Name;if(!main)note.Name=text;double size=Radius(note),left=note.At.X+size+8,top=note.At.Y-text.Height/2;if(left+text.Width+8>ActualWidth)left=note.At.X-size-8-text.Width;left=Math.Max(6,left);
   var box=new Rect(left-6,top-3,text.Width+12,text.Height+6);if(!main&&taken.Any(t=>t.IntersectsWith(box)))return;taken.Add(box);
   context.PushOpacity(alpha);context.DrawRoundedRectangle(Fill(paint.Surface,main?1:.82),main?Line(Fill(paint.Edge,1),1):null,box,6,6);text.SetForegroundBrush(Fill(paint.Ink,1));context.DrawText(text,new Point(left,top));context.Pop();
  }
  if(under>=0){Write(under,true,1);foreach(var other in notes[under].Near.Distinct().OrderByDescending(n=>notes[n].Depth).Take(14))Write(other,false,.95);}
  else{
   if(lead>=0)Write(lead,true,1);double near=Math.Clamp((zoom-1.45)*1.6,0,1);
   if(near>0||some&&lead<0)foreach(int i in Enumerable.Range(0,notes.Length).Where(i=>Shown(i)&&i!=lead).OrderByDescending(i=>notes[i].Near.Count+notes[i].Depth*3).Take(near>0?60:12))Write(i,false,Math.Max(near,some?.95:0)*(.55+.45*notes[i].Depth));
  }
 }
 FormattedText Words(Note note,bool main)=>new(note.Title,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,main?strong:face,main?13:12,Brushes.Black,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=main?320:210,MaxLineCount=main?2:1,Trimming=TextTrimming.CharacterEllipsis};
}
