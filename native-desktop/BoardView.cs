using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Alvis.Native;
// A surface with blocks and links: moves, zooms, drags and connects. It knows nothing about what a block does.
sealed class BoardView:Border
{
 internal const double Dot=20,Head=24,PortTop=34,BranchGap=40,Least=.3,Most=1.6;
 // The link points follow the place and the width of a block, so they are right before anything is measured.
 internal sealed class Block(string id,FrameworkElement body,Point at,double width,bool takes,string[] gives)
 {
  public readonly string Id=id;public readonly FrameworkElement Body=body;public Point At=at;public readonly double Width=width;public readonly bool Takes=takes;public readonly string[] Gives=gives;
  public Point In=>new(At.X,At.Y+Head+PortTop);
  public Point Out(string branch)=>new(At.X+Width,At.Y+Head+PortTop+Math.Max(0,Array.IndexOf(Gives,branch))*BranchGap);
  public Rect Area=>new(At,new Size(Width,Math.Max(Head+PortTop*2,Body.ActualHeight)));
 }
 internal sealed record Link(string From,string To,string Branch);
 readonly Canvas world=new(),lines=new(),ports=new();readonly Grid host=new(){ClipToBounds=true};
 readonly Dictionary<string,Block> blocks=[];List<Link> links=[];readonly Func<string,SolidColorBrush> tone;
 readonly Path ghost=new(){StrokeThickness=2,StrokeDashArray=[4,3],IsHitTestVisible=false,Visibility=Visibility.Collapsed};
 double zoom=1;Point origin=new(60,90);HashSet<Link> busy=[];
 internal string Selected{get;private set;}="";internal Link? Picked{get;private set;}
 internal double Zoom=>zoom;internal IReadOnlyDictionary<string,Block> Blocks=>blocks;internal IReadOnlyList<Link> Links=>links;
 internal Action<string>? Moved;internal Action? Choosing,Viewed;internal Action<Link>? Linked,Cut;internal Action<string,string,Point>? Dropped;internal Action<Point>? MenuAt;
 // What floats over the board, so that fitting leaves the blocks clear of it.
 internal Thickness Covered=new(40,84,40,84);

 internal BoardView(Func<string,SolidColorBrush> tone)
 {
  this.tone=tone;Focusable=true;FocusVisualStyle=null;ghost.Stroke=tone("Accent");lines.Children.Add(ghost);
  var layers=new Canvas();foreach(var layer in new[]{lines,world,ports})layers.Children.Add(layer);host.Children.Add(layers);this.layers=layers;Child=host;View();
  SizeChanged+=(_,_)=>View();
  MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource!=this&&e.OriginalSource!=host)return;Focus();Choose("");Pan(e);};
  PreviewMouseDown+=(_,e)=>{if(e.ChangedButton==MouseButton.Middle)Pan(e);};
  MouseRightButtonUp+=(_,e)=>{if(e.OriginalSource==this||e.OriginalSource==host){Choose("");MenuAt?.Invoke(Inside(e.GetPosition(this)));e.Handled=true;}};
  PreviewMouseWheel+=Wheel;
 }
 readonly Canvas layers;
 void View()
 {
  layers.RenderTransform=new MatrixTransform(zoom,0,0,zoom,origin.X,origin.Y);double cell=Dot*zoom<12?Dot*zoom*2:Dot*zoom;
  var mark=new GeometryDrawing(tone("Edge"),null,new EllipseGeometry(new Point(10,10),1.1,1.1));
  Background=new DrawingBrush(new DrawingGroup{Children={new GeometryDrawing(tone("Surface"),null,new RectangleGeometry(new Rect(0,0,20,20))),mark}}){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(origin.X,origin.Y,cell,cell),ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,20,20)};
  Viewed?.Invoke();
 }
 internal Point Inside(Point place)=>new((place.X-origin.X)/zoom,(place.Y-origin.Y)/zoom);
 internal Point Middle=>Inside(new Point(ActualWidth/2,ActualHeight/2));
 internal (double Zoom,Point Origin) Place{get=>(zoom,origin);set{(zoom,origin)=value;View();}}
 internal void ZoomTo(double value,Point? around=null)
 {
  var at=around??new Point(ActualWidth/2,ActualHeight/2);var fixedPoint=Inside(at);zoom=Math.Clamp(value,Least,Most);origin=new(at.X-fixedPoint.X*zoom,at.Y-fixedPoint.Y*zoom);View();
 }
 // With a floor, a long board starts at its first blocks, still readable, instead of all of it in miniature.
 internal void Fit(double least=Least)
 {
  if(blocks.Count==0||ActualWidth==0)return;var all=blocks.Values.Select(b=>b.Area).Aggregate(Rect.Union);var room=new Size(Math.Max(80,ActualWidth-Covered.Left-Covered.Right),Math.Max(80,ActualHeight-Covered.Top-Covered.Bottom));
  zoom=Math.Clamp(Math.Min(room.Width/all.Width,room.Height/all.Height),least,1);
  origin=new(Covered.Left+Math.Max(0,(room.Width-all.Width*zoom)/2)-all.X*zoom,Covered.Top+Math.Max(0,(room.Height-all.Height*zoom)/2)-all.Y*zoom);View();
 }
 // Brings a block into sight without changing the zoom.
 internal void Reveal(string id)
 {
  if(!blocks.TryGetValue(id,out var block)||ActualWidth==0)return;var area=block.Area;double Shift(double start,double size,double from,double to)=>start<from?from-start:start+size>to?Math.Max(from-start,to-start-size):0;
  origin=new(origin.X+Shift(origin.X+area.X*zoom,area.Width*zoom,Covered.Left,ActualWidth-Covered.Right),origin.Y+Shift(origin.Y+area.Y*zoom,area.Height*zoom,Covered.Top,ActualHeight-Covered.Bottom));View();
 }
 void Wheel(object sender,MouseWheelEventArgs e)
 {
  // An open list floats in its own window, and its wheel is not for the board.
  if(e.OriginalSource is Visual over&&PresentationSource.FromVisual(over)!=PresentationSource.FromVisual(this))return;
  bool near=Keyboard.Modifiers==ModifierKeys.Control;
  // A long text under the pointer scrolls first.
  if(!near&&e.OriginalSource is DependencyObject from&&Above<TextBox>(from) is {IsKeyboardFocused:true} box&&box.ExtentHeight>box.ViewportHeight+1)return;
  e.Handled=true;if(near){ZoomTo(zoom*Math.Pow(1.0015,e.Delta),e.GetPosition(this));return;}
  origin+=Keyboard.Modifiers==ModifierKeys.Shift?new Vector(e.Delta*.6,0):new Vector(0,e.Delta*.6);View();
 }
 static T? Above<T>(DependencyObject? node)where T:DependencyObject{while(node is not null and not T)node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);return node as T;}

 // The window tests drag without taking the cursor of who is at the computer.
 internal Point? Pointer;
 Point Where(MouseEventArgs e)=>Pointer??e.GetPosition(this);
 // Follows the pointer until it is released, or until something else takes it.
 void Follow(MouseButton button,Action<Point> move,Action<Point>? end=null)
 {
  if(!Mouse.Capture(this)){Cursor=null;return;}Point last=Pointer??Mouse.GetPosition(this);
  void Move(object s,MouseEventArgs e){last=Where(e);move(last);}
  void Up(object s,MouseButtonEventArgs e){if(e.ChangedButton!=button)return;last=Where(e);ReleaseMouseCapture();}
  void Lost(object s,MouseEventArgs e){if(e.OriginalSource!=this)return;PreviewMouseMove-=Move;PreviewMouseUp-=Up;LostMouseCapture-=Lost;Cursor=null;end?.Invoke(last);}
  PreviewMouseMove+=Move;PreviewMouseUp+=Up;LostMouseCapture+=Lost;
 }
 void Pan(MouseButtonEventArgs e){var from=Where(e);var start=origin;Cursor=Cursors.ScrollAll;e.Handled=true;Follow(e.ChangedButton,now=>{origin=start+(now-from);View();});}

 internal void Draw(IEnumerable<Block> all,IEnumerable<Link> joined)
 {
  world.Children.Clear();blocks.Clear();links=[..joined];
  foreach(var block in all){
   blocks[block.Id]=block;world.Children.Add(block.Body);block.Body.Width=block.Width;Put(block);
   block.Body.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Choose(block.Id);if(Above<ButtonBase>(e.OriginalSource as DependencyObject) is null)Focus();Drag(block,e);};
   block.Body.PreviewMouseDown+=(_,e)=>{if(e.ChangedButton!=MouseButton.Middle&&Selected!=block.Id)Choose(block.Id);};
   block.Body.SizeChanged+=(_,_)=>Viewed?.Invoke();
  }
  if(!blocks.ContainsKey(Selected))Selected="";if(Picked is not null&&!links.Contains(Picked))Picked=null;Lines();
 }
 static void Put(Block block){Canvas.SetLeft(block.Body,block.At.X);Canvas.SetTop(block.Body,block.At.Y);}
 void Drag(Block block,MouseButtonEventArgs e)
 {
  var from=Where(e);var start=block.At;Follow(MouseButton.Left,now=>{
   var moved=(now-from)/zoom;block.At=Snap(start+moved);Put(block);Lines();},_=>{if(block.At!=start)Moved?.Invoke(block.Id);});
 }
 internal static Point Snap(Point at)=>new(Math.Round(at.X/Dot)*Dot,Math.Round(at.Y/Dot)*Dot);
 internal void Move(string id,Point to){if(!blocks.TryGetValue(id,out var block))return;block.At=to;Put(block);Lines();}
 internal void Choose(string id){if(Selected==id&&Picked is null)return;Selected=id;Picked=null;Lines();Choosing?.Invoke();}
 internal void Pick(Link link){Selected="";Picked=link;Lines();Choosing?.Invoke();}
 internal void Working(IEnumerable<Link> now){var next=now.ToHashSet();if(next.SetEquals(busy))return;busy=next;Lines();}

 static Geometry Curve(Point from,Point to)
 {
  double pull=Math.Max(36,Math.Min(160,Math.Abs(to.X-from.X)/2+(to.X<from.X?60:0)));
  return new PathGeometry([new PathFigure(from,[new BezierSegment(new(from.X+pull,from.Y),new(to.X-pull,to.Y),to,true)],false)]);
 }
 void Lines()
 {
  lines.Children.Clear();ports.Children.Clear();
  foreach(var link in links){
   if(!blocks.TryGetValue(link.From,out var start)||!blocks.TryGetValue(link.To,out var end))continue;bool chosen=link==Picked;
   var shape=Curve(start.Out(link.Branch),end.In);
   var wide=new Path{Data=shape,Stroke=Brushes.Transparent,StrokeThickness=16,Cursor=Cursors.Hand};wide.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Focus();Pick(link);};
   lines.Children.Add(new Path{Data=shape,Stroke=chosen||busy.Contains(link)?tone("Accent"):tone("Muted"),StrokeThickness=chosen?2.4:1.6,StrokeDashArray=[4,3],Opacity=chosen||busy.Contains(link)?1:.65,IsHitTestVisible=false});lines.Children.Add(wide);
   if(chosen){var (a,b)=(start.Out(link.Branch),end.In);Round((a.X+b.X)/2,(a.Y+b.Y)/2,11,"Accent","M-3.5,-3.5 L3.5,3.5 M3.5,-3.5 L-3.5,3.5","Remover ligação",e=>{e.Handled=true;Cut?.Invoke(link);});}
  }
  foreach(var block in blocks.Values){
   if(block.Takes)Port(block.In,links.Any(l=>l.To==block.Id));
   foreach(var branch in block.Gives){
    Port(block.Out(branch),links.Any(l=>l.From==block.Id&&l.Branch==branch),e=>{e.Handled=true;Choose(block.Id);Join(block,branch);});
    if(branch!=""){var text=new TextBlock{Text=branch=="yes"?"Sim":"Não",FontSize=11.5,Foreground=tone("Muted"),IsHitTestVisible=false};Canvas.SetLeft(text,block.Out(branch).X+13);Canvas.SetTop(text,block.Out(branch).Y-20);ports.Children.Add(text);}
   }
  }
  lines.Children.Add(ghost);
 }
 // The visible dot is small; the area that answers is not.
 void Port(Point at,bool used,Action<MouseButtonEventArgs>? press=null)
 {
  var dot=new Ellipse{Width=11,Height=11,Fill=used?tone("Muted"):tone("InputSurface"),Stroke=tone("Muted"),StrokeThickness=1.6,IsHitTestVisible=false};Canvas.SetLeft(dot,at.X-5.5);Canvas.SetTop(dot,at.Y-5.5);ports.Children.Add(dot);if(press is null)return;
  var area=new Ellipse{Width=30,Height=30,Fill=Brushes.Transparent,Cursor=Cursors.Cross,ToolTip="Arraste até outro bloco para ligar"};Canvas.SetLeft(area,at.X-11);Canvas.SetTop(area,at.Y-15);
  area.MouseEnter+=(_,_)=>dot.Stroke=dot.Fill=tone("Accent");area.MouseLeave+=(_,_)=>{dot.Stroke=tone("Muted");dot.Fill=used?tone("Muted"):tone("InputSurface");};area.MouseLeftButtonDown+=(_,e)=>press(e);ports.Children.Add(area);
 }
 void Round(double x,double y,double radius,string fill,string sign,string title,Action<MouseButtonEventArgs> press)
 {
  var face=new Grid{Width=radius*2,Height=radius*2,Cursor=Cursors.Hand,ToolTip=title};face.Children.Add(new Ellipse{Fill=tone(fill)});face.Children.Add(new Path{Data=Geometry.Parse(sign),Stroke=tone("PrimaryText"),StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,RenderTransform=new TranslateTransform(radius,radius)});
  Canvas.SetLeft(face,x-radius);Canvas.SetTop(face,y-radius);face.MouseLeftButtonDown+=(_,e)=>press(e);ports.Children.Add(face);
 }
 void Join(Block from,string branch)
 {
  var start=from.Out(branch);ghost.Visibility=Visibility.Visible;ghost.Data=Curve(start,start);Cursor=Cursors.Cross;
  Follow(MouseButton.Left,now=>ghost.Data=Curve(start,Inside(now)),now=>{
   ghost.Visibility=Visibility.Collapsed;var at=Inside(now);
   // A little slack around the block: the drop does not have to hit the dot.
   var target=blocks.Values.Reverse().FirstOrDefault(b=>b.Id!=from.Id&&Rect.Inflate(b.Area,16,10).Contains(at));
   if(target is not null){if(target.Takes)Linked?.Invoke(new(from.Id,target.Id,branch));}
   else if((at-start).Length>40&&!from.Area.Contains(at))Dropped?.Invoke(from.Id,branch,at);
  });
 }
}
