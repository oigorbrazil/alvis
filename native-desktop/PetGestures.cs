using System.Windows;
using System.Windows.Media;

namespace Alvis.Native;

internal sealed partial class PetView
{
 // Dimensions use the same 460-unit camera plane as the Blender layers.
 static class Props
 {
  internal static readonly Geometry Cover=Shape("M0,67 Q47,38 114,47 Q121,47 121,55 L121,144 Q121,152 114,151 Q43,141 0,162 Z");
  internal static readonly Geometry Page=Shape("M0,62 Q47,30 105,36 L105,130 Q43,126 0,154 Z");
  internal static readonly Geometry Lines=Shape("M23,75 Q51,59 85,60 M23,96 Q51,80 85,81 M23,117 Q46,103 69,103");
  internal static readonly Geometry Reflection=Shape("M-32,0 Q-31,-24 -7,-31");
  internal static readonly Brush Blue=Frozen(66,117,203),Paper=Frozen(255,246,220),Leaf=Frozen(255,254,246);
  internal static readonly Pen Spine=Stroke(Frozen(40,74,134),7),Print=Stroke(Frozen(177,148,117),7);
  internal static readonly Pen Rim=Stroke(Frozen(54,75,107),13),Shine=Stroke(Brushes.White,7);
  internal static readonly Pen Grip=Stroke(Frozen(229,151,64),26),Handle=Stroke(Frozen(62,76,104),35);
  internal static readonly Brush Glass=Lens();
  internal static readonly Brush[] Streamers=[Frozen(96,179,255),Frozen(255,185,65),Frozen(95,214,169),Frozen(254,124,154)];
  static Brush Lens(){var b=new SolidColorBrush(Color.FromArgb(54,106,209,255));b.Freeze();return b;}
  static Geometry Shape(string path){var g=Geometry.Parse(path);g.Freeze();return g;}
  static Pen Stroke(Brush color,double width){
   var p=new Pen(color,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};p.Freeze();return p;
  }
 }
 void ReadBook(DrawingContext dc,double t)
 {
  for(int sign=-1;sign<=1;sign+=2){
   dc.PushTransform(new ScaleTransform(sign,1));
   dc.PushTransform(new RotateTransform(37,113,19));
   PetArt.Draw(dc,"arm0",Look);dc.Pop();
   dc.DrawGeometry(Props.Blue,Props.Spine,Props.Cover);
   dc.DrawGeometry(Props.Paper,null,Props.Page);
   dc.DrawGeometry(null,Props.Print,Props.Lines);
   dc.Pop();
  }
  // A leaf turns around the spine, lifting at the middle of the turn.
  double phase=Math.Clamp((t%3.15-2.35)/.8,0,1)*Math.PI;
  if(phase>0&&phase<Math.PI){
   dc.PushTransform(new MatrixTransform(Math.Cos(phase),-.32*Math.Sin(phase),0,1,0,0));
   dc.DrawGeometry(Props.Leaf,null,Props.Page);
   dc.DrawGeometry(null,Props.Print,Props.Lines);
   dc.Pop();
  }
  dc.DrawLine(Props.Spine,new Point(0,65),new Point(0,156));
 }
 void Inspect(DrawingContext dc,double t)
 {
  // Keep the lens over the enlarged eye and the grip in the right paw.
  double sweep=Math.Sin(t*3.1),x=50+19*sweep,y=-16+9*Math.Cos(t*4);
  var grip=new Point(145+10*sweep,99);
  var neck=new Point(x+(grip.X-x)*.46,y+(grip.Y-y)*.46);
  dc.PushTransform(new RotateTransform(17-9*sweep,113,19));
  PetArt.Draw(dc,"arm0",Look);dc.Pop();
  dc.DrawLine(Props.Handle,neck,grip);
  dc.DrawLine(Props.Grip,neck,grip);
  dc.PushTransform(new TranslateTransform(x,y));
  dc.DrawEllipse(Props.Glass,Props.Rim,new Point(),49,49);
  dc.DrawGeometry(null,Props.Shine,Props.Reflection);
  dc.Pop();
 }
 static void Confetti(DrawingContext dc,double phase)
 {
  for(int i=0;i<12;i++){
   double u=(phase-.035*(i%4))/.855;
   if(u<=0||u>=1)continue;
   double x=(i%2==0?-1:1)*(110+(25+i%3*15)*Math.Sin(u*Math.PI/2));
   double y=-36-(90+i%3*27)*4*u*(1-u)+u*u*172;
   double size=Math.Min(1,(1-u)*4);
   dc.PushTransform(new RotateTransform(i*71+u*390,x,y));
   dc.DrawRoundedRectangle(Props.Streamers[i%4],null,new Rect(x-6*size,y-12*size,12*size,24*size),4,4);
   dc.Pop();
  }
 }
}
