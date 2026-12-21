using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
internal enum PetAct { Rest, Walk, Hop, Flip, Hide, Wave, Land }
// What the pet is doing, apart from the page: a page drawn again goes on from the same place.
internal sealed class PetGame
{
 internal PetAct Act;
 internal double From=14,To=14,Time,Length=1.2;
 internal void Begin(PetAct act,double to,double length){From=Now.X;To=to;Act=act;Time=0;Length=length;}
 internal readonly record struct Pose(double X,double Y,double Turn,double Tall,int Arms,bool Joy,double Gaze);
 internal Pose Now=>At(Act,From,To,Time,Length);

 internal const double Step=17; // a walk is made of whole steps, so it always ends standing
 static double Soft(double p){p=Math.Clamp(p,0,1);return p*p*(3-2*p);}
 // Crouch, leave the ground, land: how high, and how tall the body is.
 static (double Y,double Tall) Jump(double p,double high)
 {
  if(p is <=0 or >=1)return (0,1);double give=Math.Min(.12,high*.0075);
  if(p<.2)return (0,1-give*Math.Sin(p/.2*Math.PI/2));
  if(p<.82){double air=(p-.2)/.62;return (-high*4*air*(1-air),1-give+(give+.06)*Soft(air*4)-.06*air);}
  return (0,1-give*Math.Sin((1-p)/.18*Math.PI));
 }
 internal static Pose At(PetAct act,double from,double to,double time,double length)
 {
  double p=Math.Clamp(time/length,0,1),way=Math.Sign(to-from);
  switch(act){
   case PetAct.Walk:
    double gone=Math.Abs(to-from)*(p-.55*Math.Sin(Math.Tau*p)/Math.Tau),foot=Math.Sin(Math.PI*gone/Step);
    return new(from+way*gone,-3*Math.Abs(foot),5.5*foot,1,0,false,way);
   case PetAct.Hop:
    var (up,tall)=p<.55?Jump(p/.55,15):Jump((p-.55)/.45,9);
    return new(from,up,0,tall,(int)Math.Round(-up*.45),up<-2,0);
   case PetAct.Flip:
    var (high,size)=Jump(p,27);double air=Math.Clamp((p-.2)/.62,0,1);
    return new(from+(to-from)*Soft(air),high,360*way*Soft(air),size,(int)Math.Round(-high*.22),high<-2,0);
   case PetAct.Hide: // down behind the field, and the eyes come out first somewhere else
    const double down=PetPlay.Seen+8,eyes=PetPlay.Seen*.3;double t=p*2.9;
    double y=t<.4?down*Soft(t/.4):t<1?down:t<1.35?down+(eyes-down)*Soft((t-1)/.35):t<2.3?eyes:t<2.6?eyes-(eyes+6)*Soft((t-2.3)/.3):-6*(1-Soft((t-2.6)/.3));
    return new(t<.7?from:to,y,0,1,t>2.3?(int)Math.Round(5*Math.Sin(Math.Clamp((t-2.3)/.6,0,1)*Math.PI)):0,t>2.35,t is >1.35 and <2.3?Math.Sin((t-1.35)/.95*Math.Tau):0);
   case PetAct.Land:return new(to,0,0,1-.17*Math.Sin(Math.Tau*p)*(1-p),(int)Math.Round(6*(1-p)),p<.8,0);
   default:return new(act==PetAct.Rest?from:to,0,0,1,0,false,0);
  }
 }
}
// Alvis on the edge of the field: it walks, jumps, waves and hides behind it. While something is being written it stands still and watches.
// It can be picked up and carried around the window. Let go, it falls or leaps back to the field.
internal sealed class PetPlay:Canvas
{
 internal const double Seen=46;const double Side=Seen*460/359,Feet=Side*.5+Seen*.43;
 readonly PetGame game;readonly Random luck=new();readonly DispatcherTimer rest=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(100)};
 readonly ScaleTransform tall=new(1,1,Side/2,Feet);readonly RotateTransform turn=new(0,Side/2,Feet);readonly TranslateTransform place=new();
 readonly Stopwatch clock=new();double reading=-9,caret;bool drawing;PetAct before;
 internal PetView Pet{get;}
 internal PetGame Game=>game;
 internal bool Away{get;set;}
 internal PetPlay(PetView pet,PetGame game,Panel sky)
 {
  this.sky=sky;Pet=pet;this.game=game;Height=Seen-4;pet.Width=pet.Height=Side;pet.Cursor=Cursors.Hand;pet.RenderTransform=new TransformGroup{Children={tall,turn,place}};
  SetTop(pet,Height-Feet);Children.Add(pet);rest.Tick+=(_,_)=>Beat();clock.Start();
  IsVisibleChanged+=(_,_)=>Life();Loaded+=(_,_)=>Life();Unloaded+=(_,_)=>Life();SizeChanged+=(_,_)=>Draw();
  pet.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Lift(e.GetPosition(pet));hand=e.GetPosition(air);air!.CaptureMouse();};
  pet.MouseEnter+=(_,_)=>{if(air is null&&game.Act==PetAct.Rest&&Plays)Start(PetAct.Wave);};
 }
 static bool Plays=>SystemParameters.ClientAreaAnimation;
 double Lane=>Math.Max(0,ActualWidth-Side-4);
 void Life(){bool on=IsLoaded&&IsVisible;if(on){Draw();rest.Start();Frames(air is not null||game.Act!=PetAct.Rest);}else{if(air is not null)Home();rest.Stop();Frames(false);}}
 void Frames(bool on){if(on==drawing)return;drawing=on;if(on)CompositionTarget.Rendering+=Frame;else CompositionTarget.Rendering-=Frame;last=clock.Elapsed.TotalSeconds;}
 double last;
 void Frame(object? sender,EventArgs e)
 {
  double now=clock.Elapsed.TotalSeconds,passed=Math.Min(now-last,.05);if(passed<=0)return;last=now;if(air is null)Go(passed);else Fly(passed);
 }
 // ---- in the hand of the person, over the whole window
 readonly Panel sky;Canvas? air;Point hand,hold,thrown;Vector speed;double swing,spin,flight,span,goal;bool held;
 internal bool Held=>held;internal bool Flying=>air is not null&&!held;internal Point Spot=>new(place.X,place.Y);
 internal void Lift(Point grip)
 {
  if(air is null){
   var at=TranslatePoint(new Point(place.X,GetTop(Pet)+place.Y),sky);swing=Math.IEEERemainder(turn.Angle,360);
   air=new Canvas();Panel.SetZIndex(air,90);Children.Remove(Pet);SetTop(Pet,0);air.Children.Add(Pet);sky.Children.Add(air);place.X=at.X;place.Y=at.Y;
   air.MouseLeftButtonUp+=(_,_)=>Drop();air.LostMouseCapture+=(_,_)=>Drop();game.Begin(PetAct.Rest,game.Now.X,1);
  }
  air.Background=Brushes.Transparent;air.Cursor=Cursors.Hand;held=true;hold=grip;hand=new(place.X+grip.X,place.Y+grip.Y);speed=default;spin=0;Pet.Greet=false;Pet.Wake();Frames(true);
 }
 internal void Carry(Point to)=>hand=to;
 internal void Drop()
 {
  if(!held||air is null)return;held=false;air.Background=null;if(air.IsMouseCaptured)air.ReleaseMouseCapture();
  thrown=Spot;goal=Math.Clamp(sky.TranslatePoint(thrown,this).X+speed.X*.12,0,Lane);var (rise,_)=Arc();span=Math.Clamp(Math.Sqrt(2*rise/2600),.34,1);flight=0;if(!Plays)Home();
 }
 Point Landing=>TranslatePoint(new Point(goal,Height-Feet),sky);
 // Let go above the field it falls; below it, it leaps over the edge. Always a little higher than both.
 (double Rise,double Way) Arc()
 {
  double way=Landing.Y-thrown.Y,up=Math.Max(0,-way);return (way>0?way+120:up+60+Math.Sqrt(120*up+3600),way);
 }
 internal void Fly(double passed)
 {
  if(held){
   if(air!.IsMouseCaptured)hand=Mouse.GetPosition(air);
   // Held by the head, the body swings behind the hand.
   hold+=(new Point(Side/2,Side*.2)-hold)*Math.Min(1,passed*14);
   Point to=new(Math.Clamp(hand.X,Side*.4,Math.Max(Side*.4,sky.ActualWidth-Side*.4)),Math.Clamp(hand.Y,-24,Math.Max(0,sky.ActualHeight-Side*.7)));
   Point next=new(to.X-hold.X,to.Y-hold.Y);speed+=((next-Spot)/passed-speed)*Math.Min(1,passed*16);place.X=next.X;place.Y=next.Y;
   spin+=((Math.Clamp(speed.X*.045,-42,42)-swing)*160-spin*11)*passed;swing+=spin*passed;
   turn.CenterX=hold.X;turn.CenterY=hold.Y;turn.Angle=swing;tall.ScaleX=tall.ScaleY=1;
   Pet.Wake();Pet.Play(new(Math.Clamp(speed.X/60,-9,9),Math.Clamp(speed.Y/60,-6,6)),7,speed.Length>650);return;
  }
  double p=Math.Min(1,(flight+=passed)/span);var (rise,way)=Arc();
  place.X=thrown.X+(Landing.X-thrown.X)*p;place.Y=thrown.Y+way*p-rise*p*(1-p);turn.Angle=swing*(1-p)*(1-p);Pet.Play(new(0,6),8,true);
  if(p>=1)Home();
 }
 void Home()
 {
  held=false;var up=air!;air=null;up.Children.Remove(Pet);sky.Children.Remove(up);SetTop(Pet,Height-Feet);Children.Add(Pet);
  game.Begin(Plays?PetAct.Land:PetAct.Rest,goal,.45);game.From=goal;reading=-9;Draw();Frames(IsLoaded&&IsVisible&&Plays);
 }
 internal void Go(double passed)
 {
  var was=game.Now;game.Time+=passed;
  // Under the pointer, or beside someone writing, the walk ends at the next step.
  if(game.Act==PetAct.Walk&&(Pet.IsMouseOver||Watching)&&Math.Floor(Math.Abs(was.X-game.From)/PetGame.Step)<Math.Floor(Math.Abs(game.Now.X-game.From)/PetGame.Step)){Stand(Pet.IsMouseOver);return;}
  if(game.Time>=game.Length){Stand(false);return;}
  Draw();
 }
 void Stand(bool greet)
 {
  before=game.Act;double quiet=Pet.Look.Nature switch{"quiet"=>2,"lively"=>.6,_=>1};
  game.Begin(PetAct.Rest,game.Now.X,(1.4+luck.NextDouble()*2.6)*quiet);Draw();if(greet)Start(PetAct.Wave);else Frames(false);
 }
 bool Watching=>clock.Elapsed.TotalSeconds-reading<2.5;
 internal void Watch(double x){reading=clock.Elapsed.TotalSeconds;caret=x;Pet.Wake();if(game.Act==PetAct.Rest)Draw();}
 // Ten times a second while it stands: is it time for something else?
 void Beat()
 {
  if(air is not null||game.Act!=PetAct.Rest)return;Draw();
  if(!Plays||Away||Watching||Pet.IsMouseOver||Pet.State is not(PetMood.Idle or PetMood.Sleep)||Window.GetWindow(this) is not {IsActive:true}||Lane<60)return;
  if((game.Time+=.1)<game.Length)return;
  PetAct[] can=Pet.Look.Nature=="quiet"?[PetAct.Walk,PetAct.Walk,PetAct.Wave,PetAct.Hide,PetAct.Hop]:[PetAct.Walk,PetAct.Walk,PetAct.Walk,PetAct.Hop,PetAct.Flip,PetAct.Hide,PetAct.Wave];
  can=[..can.Where(a=>a!=before||a==PetAct.Walk)];Start(can[luck.Next(can.Length)]);
 }
 internal void Start(PetAct act)
 {
  double x=Math.Clamp(game.Now.X,0,Lane),to=x,length=1.44;game.From=game.To=x;Pet.Wake();
  if(act is PetAct.Walk or PetAct.Flip or PetAct.Hide){
   double far=act==PetAct.Walk?PetGame.Step*luck.Next(4,15):act==PetAct.Flip?44:90+luck.NextDouble()*240;bool right=luck.Next(2)==0;
   if(right?x+far>Lane:x-far<0)right=!right;
   if(right?x+far>Lane:x-far<0){right=x<Lane/2;far=Math.Floor((right?Lane-x:x)/PetGame.Step)*PetGame.Step;}
   to=right?x+far:x-far;length=act switch{PetAct.Walk=>Math.Max(.4,far/62),PetAct.Flip=>.95,_=>2.9};
  }else if(act==PetAct.Hop)length=1.15;else if(act==PetAct.Wave)Pet.Greet=true;
  game.Begin(act,to,length);Draw();Frames(IsLoaded&&IsVisible);
 }
 internal void Draw()
 {
  if(air is not null)return;  var pose=game.Now;place.X=Math.Clamp(pose.X,0,Lane);place.Y=pose.Y;turn.Angle=pose.Turn;turn.CenterX=Side/2;turn.CenterY=game.Act==PetAct.Flip?Side*.5:Feet;tall.ScaleY=pose.Tall;tall.ScaleX=2-pose.Tall;
  Point? gaze=pose.Gaze!=0?new(pose.Gaze*9,0):Watching&&game.Act==PetAct.Rest?new(Math.Clamp((caret-place.X-Side/2)/14,-9,9),8):null;
  Pet.Play(gaze,pose.Arms,pose.Joy);
 }
}
