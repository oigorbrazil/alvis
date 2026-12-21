using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
// One thin bar for each day, or for each week of a long period, with a part for each provider.
// The whole column answers to the pointer and to the arrow keys; who shows the chart writes what is in it.
sealed class UsageChart:FrameworkElement
{
 internal sealed record Part(string Provider,double Value,SolidColorBrush Ink);
 internal sealed record Bar(DateTime From,DateTime To,IReadOnlyList<Part> Parts){internal double Total=>Parts.Sum(p=>p.Value);}
 const double Top=6,Foot=22,Gap=2,Thickest=24;
 static readonly CultureInfo culture=CultureInfo.GetCultureInfo("pt-BR");
 readonly IReadOnlyList<Bar> bars;readonly Func<double,string> told;readonly double step,high;int at=-1;
 // The bar, and the middle of its column.
 internal Action<Bar?,double>? Pointed;
 internal UsageChart(IReadOnlyList<Bar> bars,Func<double,string> told)
 {
  this.bars=bars;this.told=told;Focusable=true;FocusVisualStyle=null;double most=bars.Select(b=>b.Total).DefaultIfEmpty(0).Max();step=Step(most);high=step*Math.Max(1,Math.Ceiling(Math.Round(most/step,6)));
 }
 // Round numbers, up to five lines.
 internal static double Step(double most)
 {
  if(!(most>0))return 1;double raw=most/4,unit=Math.Pow(10,Math.Floor(Math.Log10(raw)));return new[]{1,2,5,10}.First(n=>n*unit>=raw*.999)*unit;
 }
 FormattedText Words(string text)=>new(text,culture,FlowDirection.LeftToRight,new Typeface((FontFamily)GetValue(System.Windows.Documents.TextElement.FontFamilyProperty),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),11,(Brush)Application.Current.Resources["Muted"],VisualTreeHelper.GetDpi(this).PixelsPerDip);
 double Gutter(){double most=0;for(double v=0;v<=high*1.001;v+=step)most=Math.Max(most,Words(told(v)).Width);return Math.Ceiling(most)+10;}
 protected override Size MeasureOverride(Size room)=>new(double.IsInfinity(room.Width)?480:room.Width,double.IsInfinity(room.Height)?240:room.Height);
 protected override void OnRender(DrawingContext draw)
 {
  draw.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));double left=Gutter(),wide=ActualWidth-left,floor=ActualHeight-Foot,tall=floor-Top;if(wide<=0||tall<=0||bars.Count==0)return;
  double pitch=wide/bars.Count,thick=Math.Max(2,Math.Min(Thickest,pitch*.66));
  if(at>=0)draw.DrawRoundedRectangle((Brush)Application.Current.Resources["Selection"],null,new Rect(left+at*pitch,Top,pitch,tall),Math.Min(4,pitch/4),Math.Min(4,pitch/4));
  var line=new Pen((Brush)Application.Current.Resources["Edge"],1);
  for(double v=0;v<=high*1.001;v+=step){
   double y=Math.Round(floor-tall*v/high)+.5;draw.DrawLine(line,new Point(left,y),new Point(ActualWidth,y));var words=Words(told(v));draw.DrawText(words,new Point(left-10-words.Width,y-words.Height/2));
  }
  for(int i=0;i<bars.Count;i++){
   double x=Math.Round(left+i*pitch+(pitch-thick)/2),y=floor;var parts=bars[i].Parts.Where(p=>p.Value>0).ToList();
   for(int p=0;p<parts.Count;p++){
    double size=Math.Max(2,tall*parts[p].Value/high);var box=new Rect(x,Math.Max(Top,y-size),thick,Math.Max(0,Math.Min(size,y-Top)));bool last=p==parts.Count-1;y=box.Top-Gap;
    draw.DrawGeometry(parts[p].Ink,null,Rounded(box,last?Math.Min(4,Math.Min(thick/2,box.Height)):0));
   }
  }
  // Up to five dates, the first and the last against the edges.
  int dates=Math.Min(bars.Count,wide<330?3:5);for(int i=0;i<dates;i++){
   int place=dates==1?0:(int)Math.Round(i*(bars.Count-1d)/(dates-1));var words=Words(bars[place].From.ToString("d 'de' MMM",culture).TrimEnd('.'));double middle=left+(place+.5)*pitch-words.Width/2;
   draw.DrawText(words,new Point(Math.Clamp(middle,left,Math.Max(left,ActualWidth-words.Width)),floor+7));
  }
 }
 // Round at the end of the value and square where it starts.
 static Geometry Rounded(Rect box,double round)
 {
  var shape=new StreamGeometry();using(var pen=shape.Open()){
   pen.BeginFigure(box.BottomLeft,true,true);pen.LineTo(new Point(box.Left,box.Top+round),false,false);
   if(round>0)pen.ArcTo(new Point(box.Left+round,box.Top),new Size(round,round),0,false,SweepDirection.Clockwise,false,false);pen.LineTo(new Point(box.Right-round,box.Top),false,false);
   if(round>0)pen.ArcTo(new Point(box.Right,box.Top+round),new Size(round,round),0,false,SweepDirection.Clockwise,false,false);pen.LineTo(box.BottomRight,false,false);
  }
  shape.Freeze();return shape;
 }
 internal void PointAt(int bar)
 {
  if(bar==at)return;at=bar;InvalidateVisual();double left=Gutter(),pitch=(ActualWidth-left)/Math.Max(1,bars.Count);Pointed?.Invoke(bar<0?null:bars[bar],bar<0?0:left+(bar+.5)*pitch);
 }
 protected override void OnMouseMove(MouseEventArgs e)
 {
  var point=e.GetPosition(this);double left=Gutter(),pitch=(ActualWidth-left)/Math.Max(1,bars.Count);PointAt(point.X<left||pitch<=0||bars.Count==0?-1:Math.Clamp((int)((point.X-left)/pitch),0,bars.Count-1));
 }
 protected override void OnMouseLeave(MouseEventArgs e)=>PointAt(-1);
 protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)=>PointAt(-1);
 protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e){if(at<0&&bars.Count>0)PointAt(bars.Count-1);}
 protected override void OnKeyDown(KeyEventArgs e)
 {
  int move=e.Key switch{Key.Left=>-1,Key.Right=>1,_=>0};if(move==0||bars.Count==0){base.OnKeyDown(e);return;}
  PointAt(Math.Clamp(at<0?bars.Count-1:at+move,0,bars.Count-1));e.Handled=true;
 }
 protected override AutomationPeer OnCreateAutomationPeer()=>new Peer(this);
 sealed class Peer(UsageChart chart):FrameworkElementAutomationPeer(chart)
 {
  protected override AutomationControlType GetAutomationControlTypeCore()=>AutomationControlType.Image;
  protected override bool IsControlElementCore()=>true;
 }
}
