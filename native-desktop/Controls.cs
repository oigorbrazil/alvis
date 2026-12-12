using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace OpusAgent.Native;
public static class Corner
{
 public static readonly DependencyProperty RadiusProperty=DependencyProperty.RegisterAttached("Radius",typeof(CornerRadius),typeof(Corner),new PropertyMetadata(new CornerRadius(8)));
 public static CornerRadius GetRadius(DependencyObject target)=>(CornerRadius)target.GetValue(RadiusProperty);
 public static void SetRadius(DependencyObject target,CornerRadius value)=>target.SetValue(RadiusProperty,value);
}
public partial class MainWindow
{
 static SolidColorBrush Tone(string key)=>(SolidColorBrush)Application.Current.Resources[key];
 static TextBlock Label(string value,double size=14,bool bold=false)=>new(){Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
 static TextBlock Muted(string value,double size=13){var text=Label(value,size);text.Foreground=Tone("Muted");return text;}
 static FrameworkElement Symbol(string name,double size=18,Brush? ink=null)
 {
  var geometry=name switch {
   "mark"=>"M3,5 L10,12 L3,19 M12,19 L20,19 M14,8 L19,5 M14,8 L19,11 M13.2,8 A.9,.9 0 1 0 15,8 A.9,.9 0 1 0 13.2,8 M18.6,4.6 A.9,.9 0 1 0 20.4,4.6 A.9,.9 0 1 0 18.6,4.6 M18.6,11.4 A.9,.9 0 1 0 20.4,11.4 A.9,.9 0 1 0 18.6,11.4",
   "chat"=>"M6,4 L18,4 Q21,4 21,7 L21,14 Q21,17 18,17 L11,17 L6,21 L6,17 Q3,17 3,14 L3,7 Q3,4 6,4",
   "sidebar"=>"M6,4 L18,4 Q21,4 21,7 L21,17 Q21,20 18,20 L6,20 Q3,20 3,17 L3,7 Q3,4 6,4 M9,4 L9,20",
   "chevron-down"=>"M6,9 L12,15 L18,9",
   "terminal"=>"M4,5 L10,11 L4,17 M12,18 L20,18",
   "bot"=>"M8,8 L16,8 Q19,8 19,11 L19,18 L5,18 L5,11 Q5,8 8,8 M9,12 L9,14 M15,12 L15,14 M12,3 L12,8 M10,3 L14,3 M2,12 L5,12 M19,12 L22,12",
   "book"=>"M12,5 Q7,2 3,4 L3,19 Q7,17 12,20 Q17,17 21,19 L21,4 Q17,2 12,5 L12,20",
   "zap"=>"M13,2 L4,14 L11,14 L10,22 L20,9 L13,9 Z",
   "user"=>"M16,7 A4,4 0 1 1 8,7 A4,4 0 1 1 16,7 M5,21 L5,18 Q5,13 12,13 Q19,13 19,18 L19,21",
   "plug"=>"M8,2 L8,7 M16,2 L16,7 M6,7 L18,7 L18,10 Q18,16 12,16 Q6,16 6,10 Z M12,16 L12,22",
   "laptop"=>"M4,16 L4,5 L20,5 L20,16 M2,20 L4,16 L20,16 L22,20 Z",
   "plus"=>"M12,4 L12,20 M4,12 L20,12",
   "more"=>"M4,12 L5,12 M11,12 L12,12 M18,12 L19,12",
   "panel"=>"M6,4 L18,4 Q21,4 21,7 L21,17 Q21,20 18,20 L6,20 Q3,20 3,17 L3,7 Q3,4 6,4 M15,4 L15,20",
   "search"=>"M17,10 A7,7 0 1 1 3,10 A7,7 0 1 1 17,10 M15,15 L21,21",
   "folder"=>"M3,6 L9,6 L11,9 L21,9 L21,20 L3,20 Z M3,6 L3,4 L9,4 L11,6 L19,6 L21,9",
   "arrow"=>"M6,18 L18,6 M6,6 L18,6 L18,18",
   "sparkles"=>"M12,2 L14.5,9.5 L22,12 L14.5,14.5 L12,22 L9.5,14.5 L2,12 L9.5,9.5 Z M20,2 L20,6 M18,4 L22,4",
   "cloud"=>"M7,17 Q2,17 2,12 Q2,8 7,8 Q8,2 14,4 Q18,4 19,9 Q23,9 22,14 M12,11 L12,21 M8,17 L12,21 L16,17",
   "chevron"=>"M8,5 L15,12 L8,19",
   "chevron-left"=>"M16,5 L9,12 L16,19",
   "compose"=>"M12,4 L6,4 Q4,4 4,6 L4,18 Q4,20 6,20 L18,20 Q20,20 20,18 L20,12 M9,15 L10,11.5 L18,3.5 L20.5,6 L12.5,14 Z",
   "copy"=>"M9,8 L20,8 L20,21 L9,21 Z M15,8 L15,3 L4,3 L4,16 L9,16",
   "file"=>"M5,2 L14,2 L20,8 L20,22 L5,22 Z M14,2 L14,8 L20,8 M8,12 L17,12 M8,16 L17,16",
   "refresh"=>"M20,7 A9,9 0 1 0 21,15 M20,2 L20,8 L14,8",
   "close"=>"M5,5 L19,19 M19,5 L5,19",
   "pencil"=>"M3,21 L4,15 L17,2 L22,7 L9,20 Z M14,5 L19,10",
   "check"=>"M4,12 L9,17 L20,6",
   "shield"=>"M12,2 L21,6 L20,15 Q18,20 12,23 Q6,20 4,15 L3,6 Z M8,12 L11,15 L16,9",
   "stop"=>"M5,5 L19,5 L19,19 L5,19 Z",
   "send"=>"M12,20 L12,4 M5,11 L12,4 L19,11",
   "clock"=>"M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,6 L12,12 L16,15",
   "bell"=>"M6,16 L6,9 Q6,3 12,3 Q18,3 18,9 L18,16 L21,19 L3,19 Z M10,22 L14,22",
   "settings"=>"M4,6 L20,6 M4,12 L20,12 M4,18 L20,18 M8,3 L8,9 M16,9 L16,15 M10,15 L10,21",
   "gear"=>"M9.5,2 L14.5,2 L15.1,4.7 L16.7,5.6 L19.3,4.8 L21.8,9.2 L19.8,11.1 L19.8,12.9 L21.8,14.8 L19.3,19.2 L16.7,18.4 L15.1,19.3 L14.5,22 L9.5,22 L8.9,19.3 L7.3,18.4 L4.7,19.2 L2.2,14.8 L4.2,12.9 L4.2,11.1 L2.2,9.2 L4.7,4.8 L7.3,5.6 L8.9,4.7 Z M15.3,12 A3.3,3.3 0 1 1 8.7,12 A3.3,3.3 0 1 1 15.3,12",
   "trash"=>"M3,6 L21,6 M6,6 L7,21 L17,21 L18,6 M9,6 L9,3 L15,3 L15,6 M10,10 L10,17 M14,10 L14,17",
   "play"=>"M7,3 L21,12 L7,21 Z",
   "arrow-down"=>"M12,3 L12,21 M5,14 L12,21 L19,14",
   "back"=>"M19,12 L4,12 M11,5 L4,12 L11,19",
   _=>"M6,12 L18,12"
  };
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(geometry),Stroke=ink??Tone("Muted"),StrokeThickness=1.7,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
  return new Viewbox{Child=canvas,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
 }
 static UIElement WithIcon(string symbol,string text,Brush? ink=null,double font=13)
 {
  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(Symbol(symbol,17,ink));var label=Label(text,font,true);label.Margin=new Thickness(8,0,0,0);if(ink is not null)label.Foreground=ink;row.Children.Add(label);return row;
 }
 Button IconButton(string symbol,string title,Func<Task> action,int size=32)
 {
  var button=Button(title,action);button.Content=Symbol(symbol,17);button.Width=size;button.Height=size;button.Padding=new Thickness(0);button.Margin=new Thickness(0);button.ToolTip=title;button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);button.HorizontalContentAlignment=HorizontalAlignment.Center;System.Windows.Automation.AutomationProperties.SetName(button,title);return button;
 }
 Button Plain(UIElement content,string name,Func<Task> action)
 {
  var button=Button(name,action);button.Content=content;button.HorizontalAlignment=HorizontalAlignment.Stretch;button.Background=Brushes.Transparent;button.BorderThickness=new Thickness(0);button.Margin=new Thickness(0);button.Padding=new Thickness(0);System.Windows.Automation.AutomationProperties.SetName(button,name);return button;
 }
 static Border Card(UIElement child,string tone="Surface",int padding=16,int radius=12)=>new(){Child=child,Background=Tone(tone),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(radius),Padding=new Thickness(padding)};
 static string ProviderIcon(string provider)=>provider=="claude"?"sparkles":"terminal";
 static readonly string[] faceTones=["#E39A7C","#E0B65E","#9CBD8E","#7DB9B2","#8FAEDD","#B7A3DC","#DD9BAE","#C4B79C"];
 // Expressions drawn from prompt characters: >_ , > < , ^ ^ , - - , | | and a wink.
 static readonly string[] faceMarks=["M6,8 L10.5,12 L6,16 M13.5,16 L18.5,16","M5,8 L9.5,12 L5,16 M19,8 L14.5,12 L19,16","M5,14 L8,10 L11,14 M13,14 L16,10 L19,14","M5.5,12 L10,12 M14,12 L18.5,12","M8,8.5 L8,15.5 M16,8.5 L16,15.5","M8,8.5 L8,15.5 M13.5,13 L18.5,13"];
 static readonly Dictionary<string,(int Tone,int Mark)> faces=new();
 // The agent id picks the face, here and in the web interface (agent-face.ts). Inside a profile, a repeated colour moves to the next free one.
 static (int Tone,int Mark) FaceOf(string identity){if(faces.TryGetValue(identity,out var known))return known;uint hash=0;foreach(var c in identity)hash=unchecked(hash*31+c);return((int)(hash%8),(int)(hash/8%6));}
 static void AssignFaces(IEnumerable<JsonNode> bots)
 {
  faces.Clear();var used=new HashSet<int>();var assigned=new Dictionary<string,(int,int)>();
  foreach(var identity in bots.Select(b=>S(b,"id")).Order(StringComparer.Ordinal)){var (tone,mark)=FaceOf(identity);if(used.Count<faceTones.Length)while(!used.Add(tone))tone=(tone+1)%faceTones.Length;assigned[identity]=(tone,mark);}
  foreach(var entry in assigned)faces[entry.Key]=entry.Value;
 }
 static Border Avatar(JsonNode? bot,int size=40)
 {
  var (tone,mark)=FaceOf(S(bot,"id"));
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(faceMarks[mark]),Stroke=Brush("#26221C"),StrokeThickness=2.4,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
  return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.3),Background=Brush(faceTones[tone]),Child=new Viewbox{Child=canvas,Width=size*.68,Height=size*.68}};
 }
 static Border ProviderTag(string provider)
 {
  var label=Muted(OptionLabel(provider),11);label.TextWrapping=TextWrapping.NoWrap;return new Border{Child=label,Background=Tone("Selection"),CornerRadius=new CornerRadius(5),Padding=new Thickness(6,1.5,6,1.5),Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center};
 }
 static TextBlock OneLine(TextBlock text){text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;return text;}
 static DateTimeOffset? Moment(string value)=>double.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var seconds)?DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds*1000)):DateTimeOffset.TryParse(value,out var date)?date:null;
 static string ShortTime(string value)
 {
  if(Moment(value)?.ToLocalTime() is not DateTimeOffset moment)return "";
  var days=(DateTime.Today-moment.Date).Days;
  return days<=0?moment.ToString("HH:mm"):days==1?"ontem":moment.ToString("dd MMM",System.Globalization.CultureInfo.GetCultureInfo("pt-BR")).Replace(".","");
 }
 FrameworkElement AgentRow(JsonNode bot,bool selected=false)
 {
  var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});grid.ColumnDefinitions.Add(new ColumnDefinition());
  grid.Children.Add(Avatar(bot));
  var time=Muted(ShortTime(S(bot,"latest_updated")),11);time.Margin=new Thickness(8,0,0,0);
  var head=new Grid();head.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});head.ColumnDefinitions.Add(new ColumnDefinition());head.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  var title=OneLine(Label(S(bot,"name"),14,true));title.MaxWidth=112;var tag=ProviderTag(S(bot,"provider"));tag.HorizontalAlignment=HorizontalAlignment.Left;if(selected)tag.Background=Tone("Surface");Grid.SetColumn(tag,1);Grid.SetColumn(time,2);head.Children.Add(title);head.Children.Add(tag);head.Children.Add(time);
  tag.Measure(new Size(double.PositiveInfinity,40));time.Measure(new Size(double.PositiveInfinity,40));double beside=tag.DesiredSize.Width+time.DesiredSize.Width+10;head.SizeChanged+=(_,_)=>title.MaxWidth=Math.Max(60,head.ActualWidth-beside);
  var preview=OneLine(Muted(True(bot,"latest_active")?"Trabalhando…":new[]{S(bot,"latest_preview"),S(bot,"latest_title"),True(bot,"personal")?"":S(bot,"project_name")}.FirstOrDefault(x=>x!="")??"Nenhuma conversa ainda",12.5));preview.Margin=new Thickness(0,3,30,0);if(True(bot,"latest_active"))preview.Foreground=Tone("Accent");
  var labels=Stack(head,preview);labels.VerticalAlignment=VerticalAlignment.Center;labels.Margin=new Thickness(11,0,0,0);Grid.SetColumn(labels,1);grid.Children.Add(labels);
  var button=Plain(grid,S(bot,"name"),()=>OpenAgent(bot));button.Padding=new Thickness(9,9,10,9);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(button,new CornerRadius(10));
  if(selected)button.Background=Tone("Selection");
  button.ToolTip=S(bot,"name")+" · "+S(bot,"project_name")+" · clique direito para ações";button.ContextMenu=AgentMenu(bot);
  var more=IconButton("more","Ações de "+S(bot,"name"),()=>Task.CompletedTask,24);more.Click+=(_,_)=>{var menu=AgentMenu(bot);menu.PlacementTarget=more;menu.IsOpen=true;};
  more.HorizontalAlignment=HorizontalAlignment.Right;more.VerticalAlignment=VerticalAlignment.Bottom;more.Margin=new Thickness(0,0,7,6);
  var row=new Grid{Margin=new Thickness(0,0,0,2)};row.Children.Add(button);row.Children.Add(more);
  void Reveal()=>more.Opacity=selected||row.IsMouseOver||row.IsKeyboardFocusWithin?1:0;
  row.MouseEnter+=(_,_)=>Reveal();row.MouseLeave+=(_,_)=>Reveal();row.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();return row;
 }
 static (Grid wrapper,TextBox input) SearchBox(string hint)
 {
  var grid=new Grid{Height=34};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(26)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.Children.Add(Symbol("search",15));
  var input=new TextBox{BorderThickness=new Thickness(0),Padding=new Thickness(0),Margin=new Thickness(0),MinHeight=0,VerticalContentAlignment=VerticalAlignment.Center,Background=Brushes.Transparent};Grid.SetColumn(input,1);grid.Children.Add(input);
  var placeholder=OneLine(Muted(hint,13.5));placeholder.IsHitTestVisible=false;Grid.SetColumn(placeholder,1);grid.Children.Add(placeholder);input.TextChanged+=(_,_)=>placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
  System.Windows.Automation.AutomationProperties.SetName(input,hint);
  var outer=new Grid();outer.Children.Add(new Border{Child=grid,Background=Tone("InputSurface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(10,0,10,0)});return(outer,input);
 }
}
