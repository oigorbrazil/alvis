using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
// One square a day, one column a week, from Sunday to Saturday. The stronger the colour, the more tokens that day used.
// The day under the pointer, or under the arrow keys, is told to whoever shows the map, so nothing covers the squares.
sealed class ActivityMap:FrameworkElement
{
 internal sealed record Day(long Tokens,int Requests);
 internal const int Levels=4;
 const double Top=18;
 static readonly CultureInfo culture=CultureInfo.GetCultureInfo("pt-BR");
 readonly Dictionary<DateTime,Day> days;readonly DateTime first,last,start;readonly int weeks;readonly long most;DateTime? at;
 internal Action<DateTime?,Day>? Pointed;
 internal ActivityMap(Dictionary<DateTime,Day> days,DateTime today,int length)
 {
  this.days=days;last=today.Date;first=last.AddDays(1-length);start=first.AddDays(-(int)first.DayOfWeek);weeks=(last-start).Days/7+1;
  most=Math.Max(1,days.Where(d=>d.Key>=first&&d.Key<=last).Select(d=>d.Value.Tokens).DefaultIfEmpty(0).Max());Focusable=true;
 }
 internal int Level(DateTime day)=>!days.TryGetValue(day,out var found)||found.Requests==0?0:Math.Clamp((int)Math.Ceiling(Math.Pow((double)found.Tokens/most,.7)*Levels),1,Levels);
 internal static SolidColorBrush Tone(int level)
 {
  Color back=((SolidColorBrush)Application.Current.Resources["Selection"]).Color,full=((SolidColorBrush)Application.Current.Resources["Part3"]).Color;
  double part=level switch{0=>0,1=>.34,2=>.56,3=>.78,_=>1};
  return NativeTheme.Follow(new(Color.FromRgb((byte)(back.R+(full.R-back.R)*part),(byte)(back.G+(full.G-back.G)*part),(byte)(back.B+(full.B-back.B)*part))),()=>Tone(level));
 }
 double Pitch(double width)=>Math.Min(18,Math.Max(4,width/weeks));
 protected override Size MeasureOverride(Size room)
 {
  double width=double.IsInfinity(room.Width)?weeks*14:room.Width;return new(Math.Min(width,Pitch(width)*weeks),Top+Pitch(width)*7);
 }
 protected override void OnRender(DrawingContext draw)
 {
  double pitch=Pitch(ActualWidth),size=pitch*.8,round=Math.Min(3,size*.25);draw.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
  var ink=(Brush)Application.Current.Resources["Ink"];
  for(var day=first;day<=last;day=day.AddDays(1)){
   int far=(day-start).Days;var cell=new Rect(far/7*pitch,Top+far%7*pitch,size,size);draw.DrawRoundedRectangle(Tone(Level(day)),day==at?new Pen(ink,1.5):null,cell,round,round);
  }
  // The name of a month stands over its first week, unless it would touch the one before.
  var face=new Typeface((FontFamily)GetValue(System.Windows.Documents.TextElement.FontFamilyProperty),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);double free=0;
  for(int week=0;week<weeks;week++){
   var head=start.AddDays(week*7);if(week>0&&head.Month==head.AddDays(-7).Month||week==0&&start.AddDays(14).Month!=head.Month)continue;
   var words=new FormattedText(head.ToString("MMM",culture).TrimEnd('.'),culture,FlowDirection.LeftToRight,face,11,(Brush)Application.Current.Resources["Muted"],VisualTreeHelper.GetDpi(this).PixelsPerDip);
   double left=week*pitch;if(left<free||left+words.Width>ActualWidth+2)continue;draw.DrawText(words,new Point(left,0));free=left+words.Width+8;
  }
 }
 DateTime? Under(Point point)
 {
  double pitch=Pitch(ActualWidth);if(point.Y<Top||point.X<0)return null;
  int row=(int)((point.Y-Top)/pitch),week=(int)(point.X/pitch);if(row>6||week>=weeks)return null;
  var day=start.AddDays(week*7+row);return day<first||day>last?null:day;
 }
 internal void PointAt(DateTime? day)
 {
  if(day==at)return;at=day;InvalidateVisual();Pointed?.Invoke(day,day is {} one&&days.TryGetValue(one,out var found)?found:new(0,0));
 }
 protected override void OnMouseMove(MouseEventArgs e)=>PointAt(Under(e.GetPosition(this)));
 protected override void OnMouseLeave(MouseEventArgs e)=>PointAt(null);
 protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)=>PointAt(null);
 protected override void OnKeyDown(KeyEventArgs e)
 {
  int step=e.Key switch{Key.Left=>-7,Key.Right=>7,Key.Up=>-1,Key.Down=>1,_=>0};if(step==0){base.OnKeyDown(e);return;}
  var next=at is {} now?now.AddDays(step):last;if(next>=first&&next<=last)PointAt(next);e.Handled=true;
 }
 protected override AutomationPeer OnCreateAutomationPeer()=>new Peer(this);
 sealed class Peer(ActivityMap map):FrameworkElementAutomationPeer(map)
 {
  protected override AutomationControlType GetAutomationControlTypeCore()=>AutomationControlType.Image;
  protected override bool IsControlElementCore()=>true;
 }
}
