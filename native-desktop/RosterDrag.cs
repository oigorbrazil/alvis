using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Alvis.Native;
// As in OpenBot: the row leaves its place, a copy of it follows the pointer, and the rest of the list slides open where it will land.
// An agent or a group goes between any two rows, inside a folder or outside them; a folder goes between the other folders.
public partial class MainWindow
{
 const string DragItem="alvis-roster-item",DragFolder="alvis-roster-folder";
 // What the list shows, in the order it is seen.
 sealed record RosterSpot(FrameworkElement Element,string Kind,string Id,string Section);
 readonly List<RosterSpot> rosterSpots=[];
 readonly Dictionary<string,Border> rosterBlocks=[];
 readonly List<Border> rosterFolderBlocks=[];
 StackPanel? rosterRows;Canvas? rosterLayer;ScrollViewer? rosterScroll;bool rosterDraggable;string rosterOpened="";
 sealed class Moving
 {
  public required FrameworkElement Source,Ghost;public required string Kind,Id,From;public double Top,Height,Grab;
  public List<(FrameworkElement Element,RosterSpot? Spot,double Top,double Height)> Others=[];
  public int At=-1;public string Section="";public Border? Lit;
 }
 Moving? moving;bool dropping,rosterWaiting;
 static readonly Duration Slide=new(TimeSpan.FromMilliseconds(150));
 // A row starts to move once the pointer leaves it pressed, so a click still opens it.
 void Draggable(FrameworkElement handle,FrameworkElement row,string kind,string id)
 {
  Point? start=null;
  handle.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(row);
  handle.PreviewMouseLeftButtonUp+=(_,_)=>start=null;
  handle.PreviewMouseMove+=(_,e)=>{
   if(start is not {} from||e.LeftButton!=MouseButtonState.Pressed||operations>0||moving is not null||rosterRows is null)return;
   var now=e.GetPosition(row);
   if(Math.Abs(now.X-from.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(now.Y-from.Y)<SystemParameters.MinimumVerticalDragDistance)return;
   start=null;if(!rosterDraggable)return;if(handle.IsMouseCaptured)handle.ReleaseMouseCapture();e.Handled=true;
   if(StartRosterDrag(row,kind,id,e.GetPosition(rosterRows).Y))rosterRows.CaptureMouse();
  };
 }
 bool StartRosterDrag(FrameworkElement row,string kind,string id,double pointer)
 {
  if(rosterRows is null||rosterLayer is null||moving is not null)return false;
  bool folder=kind==DragFolder;
  FrameworkElement source=folder&&rosterBlocks.TryGetValue(id,out var block)?block:row;
  if(!source.IsVisible)return false;
  double top=source.TranslatePoint(new Point(0,0),rosterRows).Y,height=source.ActualHeight+source.Margin.Top+source.Margin.Bottom;
  // The copy: the row itself, or the head of the folder, raised over the list.
  var picture=new Image{Source=Snapshot(row),Width=row.ActualWidth,Height=row.ActualHeight,Stretch=Stretch.None};
  var ghost=new Border{Child=picture,Background=Tone("Popup"),CornerRadius=new CornerRadius(10),Opacity=.96,IsHitTestVisible=false,
   Effect=new DropShadowEffect{BlurRadius=18,ShadowDepth=4,Direction=270,Opacity=.26,Color=Colors.Black}};
  Canvas.SetLeft(ghost,row.TranslatePoint(new Point(0,0),rosterLayer).X);rosterLayer.Children.Add(ghost);
  moving=new Moving{Source=source,Ghost=ghost,Kind=kind,Id=id,From=folder?"":rosterSpots.FirstOrDefault(s=>s.Element==row)?.Section??"",
   Top=top,Height=height,Grab=pointer-row.TranslatePoint(new Point(0,0),rosterRows).Y};
  IEnumerable<(FrameworkElement,RosterSpot?)> others=folder?rosterFolderBlocks.Where(b=>b!=source).Select(b=>((FrameworkElement)b,(RosterSpot?)null))
   :rosterSpots.Where(s=>s.Element!=source&&s.Element.IsVisible).Select(s=>(s.Element,(RosterSpot?)s));
  foreach(var (element,spot) in others){
   if(element.RenderTransform is not TranslateTransform)element.RenderTransform=new TranslateTransform();
   moving.Others.Add((element,spot,element.TranslatePoint(new Point(0,0),rosterRows).Y,element.ActualHeight+element.Margin.Top+element.Margin.Bottom));
  }
  source.Opacity=0;
  rosterRows.MouseMove+=RosterMove;rosterRows.MouseLeftButtonUp+=RosterUp;rosterRows.LostMouseCapture+=RosterLost;PreviewKeyDown+=RosterKey;
  MoveRosterDrag(pointer);return true;
 }
 static ImageSource Snapshot(FrameworkElement element)
 {
  var dpi=VisualTreeHelper.GetDpi(element);double width=Math.Max(1,element.ActualWidth),height=Math.Max(1,element.ActualHeight);
  var picture=new RenderTargetBitmap((int)Math.Ceiling(width*dpi.DpiScaleX),(int)Math.Ceiling(height*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
  var drawing=new DrawingVisual();using(var context=drawing.RenderOpen())context.DrawRectangle(new VisualBrush(element),null,new Rect(0,0,width,height));
  picture.Render(drawing);picture.Freeze();return picture;
 }
 // Where a row sits once the dragged one has left the list.
 double Settled((FrameworkElement Element,RosterSpot? Spot,double Top,double Height) other)=>other.Top>moving!.Top?other.Top-moving.Height:other.Top;
 void MoveRosterDrag(double pointer)
 {
  if(moving is not {} now||rosterRows is null||rosterLayer is null)return;
  double top=pointer-now.Grab;Canvas.SetTop(now.Ghost,rosterRows.TranslatePoint(new Point(0,top),rosterLayer).Y);
  double middle=top+(now.Ghost.ActualHeight>0?now.Ghost.ActualHeight:now.Height)/2;
  int at=now.Others.Count(o=>Settled(o)+o.Height/2<middle);
  if(at==now.At)return;now.At=at;
  for(int index=0;index<now.Others.Count;index++){
   var other=now.Others[index];double shift=(index>=at?now.Height:0)-(other.Top>now.Top?now.Height:0);
   Glide((TranslateTransform)other.Element.RenderTransform,shift);
  }
  if(now.Kind!=DragItem)return;
  var before=at>0?now.Others[at-1].Spot:null;
  now.Section=before is null?"":before.Kind=="head"?before.Id:before.Kind=="title"?"":before.Section;
  var lit=rosterBlocks.GetValueOrDefault(now.Section);
  if(lit!=now.Lit){Light(now.Lit,false);Light(lit,true);now.Lit=lit;}
 }
 void Glide(TranslateTransform move,double to)
 {
  if(Smoke||!SystemParameters.ClientAreaAnimation){move.BeginAnimation(TranslateTransform.YProperty,null);move.Y=to;return;}
  move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(to,Slide){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
 }
 // The folder that will take the row: a soft fill and a thin line around it.
 void Light(Border? block,bool on)
 {
  if(block is null)return;
  block.Background=on?Tone("Selection"):Brushes.Transparent;
  block.BorderBrush=on?new SolidColorBrush(Tone("Ink").Color){Opacity=.28}:Brushes.Transparent;
 }
 void RosterMove(object sender,MouseEventArgs e)
 {
  if(moving is null||rosterRows is null)return;
  // Near the top or the bottom the list scrolls by itself.
  if(rosterScroll is {} scroll){double y=e.GetPosition(scroll).Y;if(y<28)scroll.ScrollToVerticalOffset(scroll.VerticalOffset-10);else if(y>scroll.ActualHeight-28)scroll.ScrollToVerticalOffset(scroll.VerticalOffset+10);}
  MoveRosterDrag(e.GetPosition(rosterRows).Y);
 }
 async void RosterUp(object sender,MouseButtonEventArgs e){e.Handled=true;await DropRosterDrag();}
 void RosterLost(object sender,MouseEventArgs e){if(moving is not null&&!dropping)_=DropRosterDrag(true);}
 void RosterKey(object sender,KeyEventArgs e){if(e.Key!=Key.Escape||moving is null)return;e.Handled=true;_=DropRosterDrag(true);}
 async Task DropRosterDrag(bool cancel=false)
 {
  if(moving is not {} now||rosterRows is null||dropping)return;
  dropping=true;
  try{
   rosterRows.MouseMove-=RosterMove;rosterRows.MouseLeftButtonUp-=RosterUp;rosterRows.LostMouseCapture-=RosterLost;PreviewKeyDown-=RosterKey;
   if(rosterRows.IsMouseCaptured)rosterRows.ReleaseMouseCapture();
   Func<Task>? change=null;
   if(!cancel&&now.At>=0){
    if(now.Kind==DragFolder){
     var ids=now.Others.Select(o=>(string)o.Element.Tag).ToList();ids.Insert(Math.Min(now.At,ids.Count),now.Id);
     if(!ids.SequenceEqual(Rows(catalog,"sections").Select(s=>S(s,"id"))))change=()=>Organize(new{op="order",ids});
    }else{
     string? before=now.Others.Skip(now.At).Select(o=>o.Spot).FirstOrDefault(s=>s is {Kind:"item"}&&s.Section==now.Section)?.Id;
     var ids=RosterIdsIn(now.Section).Where(i=>i!=now.Id).ToList();int at=before is null?ids.Count:ids.IndexOf(before);ids.Insert(at<0?ids.Count:at,now.Id);
     if(now.Section!=now.From||!ids.SequenceEqual(RosterIdsIn(now.Section)))change=()=>PlaceItem(now.Id,now.Section,before);
    }
   }
   // The copy lands where the row goes, or back where it came from.
   double land=now.Top;
   if(change is not null&&now.At<now.Others.Count)land=Settled(now.Others[now.At]);
   else if(change is not null&&now.Others.Count>0){var last=now.Others[^1];land=Settled(last)+last.Height;}
   if(change is null)foreach(var other in now.Others)Glide((TranslateTransform)other.Element.RenderTransform,0);
   if(rosterLayer is not null&&!Smoke&&SystemParameters.ClientAreaAnimation){
    var done=new TaskCompletionSource();var fall=new DoubleAnimation(rosterRows.TranslatePoint(new Point(0,land),rosterLayer).Y,Slide){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
    fall.Completed+=(_,_)=>done.TrySetResult();now.Ghost.BeginAnimation(Canvas.TopProperty,fall);await done.Task;
   }
   if(change is not null)await Run(change);
  }
  finally{
   Light(now.Lit,false);now.Source.Opacity=1;rosterLayer?.Children.Remove(now.Ghost);
   foreach(var other in now.Others){var move=(TranslateTransform)other.Element.RenderTransform;move.BeginAnimation(TranslateTransform.YProperty,null);move.Y=0;}
   moving=null;dropping=false;
   if(rosterWaiting){rosterWaiting=false;updateRoster?.Invoke();}
  }
 }
 // The ids of a folder ("" is outside them) in the order the list shows them when nothing sorts it.
 IEnumerable<string> RosterIdsIn(string folder)=>Rows(catalog,"groups").Concat(Rows(catalog,"bots")).Where(x=>SectionOf(S(x,"id"))==folder)
  .Select(x=>S(x,"id")).Where(i=>i!="").OrderBy(RosterPosition);
 int RosterPosition(string id)=>catalog?["positions"]?[id] is JsonValue value&&value.TryGetValue(out int place)?place:int.MaxValue;
 // Puts an agent or a group into a folder, right before another item of it, or last.
 Task PlaceItem(string id,string folder,string? before)
 {
  var ids=RosterIdsIn(folder).Where(i=>i!=id).ToList();int at=before is null?-1:ids.IndexOf(before);ids.Insert(at<0?ids.Count:at,id);
  return Organize(new{op="place",id,folder,ids});
 }
 Task DropInto(string id,string folder)=>SectionOf(id)==folder?Task.CompletedTask:PlaceItem(id,folder,null);
 // Puts a folder right before another, or last when there is none.
 Task PlaceFolder(string moved,string? before)
 {
  var ids=Rows(catalog,"sections").Select(s=>S(s,"id")).Where(i=>i!=moved).ToList();
  int at=before is null?-1:ids.IndexOf(before);ids.Insert(at<0?ids.Count:at,moved);
  return Organize(new{op="order",ids});
 }
}
