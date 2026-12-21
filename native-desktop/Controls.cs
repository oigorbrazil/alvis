using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Alvis.Native;
public static class Corner
{
 public static readonly DependencyProperty RadiusProperty=DependencyProperty.RegisterAttached("Radius",typeof(CornerRadius),typeof(Corner),new PropertyMetadata(new CornerRadius(8)));
 public static CornerRadius GetRadius(DependencyObject target)=>(CornerRadius)target.GetValue(RadiusProperty);
 public static void SetRadius(DependencyObject target,CornerRadius value)=>target.SetValue(RadiusProperty,value);
}
public partial class MainWindow
{
 static Style SwitchStyle=>(Style)Application.Current.FindResource("SettingSwitch");
 static SolidColorBrush Tone(string key)=>(SolidColorBrush)Application.Current.Resources[key];
 static TextBlock Label(string value,double size=14,bool bold=false)=>new(){Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
 static TextBlock Muted(string value,double size=13){var text=Label(value,size);text.Foreground=Tone("Muted");return text;}
 // Use the original two-tone mark as a stencil. Keep the selected button's
 // background visible through it, including the counters inside the letter.
 static readonly Lazy<ImageBrush> BrandMask=new(()=>
 {
  var source=new BitmapImage();
  source.BeginInit();
  source.UriSource=new Uri("pack://application:,,,/Alvis.png");
  source.DecodePixelWidth=384;
  source.EndInit();
  var pixels=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
  int stride=pixels.PixelWidth*4;
  var data=new byte[stride*pixels.PixelHeight];
  pixels.CopyPixels(data,stride,0);
  // Original red channel ranges from #10 (tile) to #f8 (letter).
  for(int i=0;i<data.Length;i+=4)
   data[i+3]=(byte)Math.Clamp(((data[i+2]-16)*255+116)/232,0,255);
  var alpha=BitmapSource.Create(pixels.PixelWidth,pixels.PixelHeight,96,96,PixelFormats.Bgra32,null,data,stride);
  var mask=new ImageBrush(alpha){Viewbox=new Rect(.16,.17,.66,.66)};
  mask.Freeze();
  return mask;
 });
 static Border BrandMark(double size,Brush? ink=null)=>new Border{Width=size,Height=size,Background=ink??Tone("Ink"),OpacityMask=BrandMask.Value,VerticalAlignment=VerticalAlignment.Center};
 static readonly Dictionary<string,Geometry> iconShapes=new();
 static Geometry IconShape(string name)
 {
  if(iconShapes.TryGetValue(name,out var shape))return shape;
  shape=Geometry.Parse(Icons.Paths.GetValueOrDefault(name,Icons.Paths["minus"]));shape.Freeze();return iconShapes[name]=shape;
 }
 static FrameworkElement Symbol(string name,double size=18,Brush? ink=null)
 {
  if(name=="mark")return BrandMark(size,ink);
  if(colouredMarks.ContainsKey(name)||marks.ContainsKey(name))return new Viewbox{Child=MarkCanvas(name,ink),Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
  var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(new System.Windows.Shapes.Path{Data=IconShape(name),Stroke=ink??Tone("Muted"),StrokeThickness=Icons.Stroke(size),StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
  return new Viewbox{Child=canvas,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
 }
 static UIElement WithIcon(string symbol,string text,Brush? ink=null,double font=13)
 {
  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(Symbol(symbol,18,ink));var label=Label(text,font,true);label.Margin=new Thickness(8,0,0,0);if(ink is not null)label.Foreground=ink;row.Children.Add(label);return row;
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
 static readonly string[] faceTones=["#EE9C86","#E9C06A","#A8C98B","#82C4BA","#95B6EA","#B9A8E6","#E8A0BA","#CDBFA2"];
 // The colour of the conversation comes from the coat of the pet, in the order of PetLook.Colors, with enough weight for the arrow and the marks.
 static readonly string[] coatTones=["#BAC2D0","#E9C06A","#EE9C86","#E8A0BA","#B9A8E6","#95B6EA","#82C4BA","#9AA3BA"];
 static readonly Dictionary<string,int> agentTones=new();
 static int CoatTone(PetLook look)=>Math.Max(0,Array.FindIndex(PetLook.Colors,c=>c.Id==look.Coat));
 static uint AgentSeed(string id){
  uint hash=0;foreach(var c in id)hash=unchecked(hash*31+c);
  return hash;
 }
 void AssignFaces(IEnumerable<JsonNode> bots)
 {
  var ids=bots.Select(b=>S(b,"id")).Where(id=>id!=""&&PetKey(id)!=AssistantPet).Distinct().Order(StringComparer.Ordinal).ToArray();
  EnsureAgentPets(ids);foreach(var id in ids)agentTones[id]=CoatTone(LookFor(id));
 }
 static string mainAgent="";
 Border Avatar(JsonNode? bot,int size=40)
 {
  string id=S(bot,"id");
  if(id=="")return new Border{Width=size,Height=size};
  return CustomFace(id,size);
 }
 // The black background has a single grey: what sits on a grey card goes back to black.
 static bool OneGrey=>Tone("ButtonSurface").Color==Tone("InputSurface").Color;
 // Who answers gives the colour of the conversation. Alvis is the only one without a colour: it uses the ink.
 static bool Colourless(string id)=>id==""||id==mainAgent||SystemParameters.HighContrast;
 static Color Mix(Color a,Color b,double part)=>Color.FromRgb((byte)(a.R+(b.R-a.R)*part),(byte)(a.G+(b.G-a.G)*part),(byte)(a.B+(b.B-a.B)*part));
 static SolidColorBrush AgentTone(string id)=>Colourless(id)?Tone("Primary"):Brush(coatTones[agentTones.GetValueOrDefault(id,CoatTone(InitialPet(id)))]);
 // Small marks need more weight over white than a filled button.
 static SolidColorBrush AgentMark(string id)=>Colourless(id)||NativeTheme.Dark?AgentTone(id):NativeTheme.Follow(new(Mix(AgentTone(id).Color,Colors.Black,.32)),()=>AgentMark(id));
 static SolidColorBrush AgentSelection(string id)=>Colourless(id)?Tone("Selection"):NativeTheme.Follow(new(Mix(Tone("Pane").Color,AgentTone(id).Color,NativeTheme.Dark?.17:.22)),()=>AgentSelection(id));
 static void PaintSend(Button button,string id){button.Background=AgentTone(id);button.Content=Symbol("send",16,Colourless(id)?Tone("PrimaryText"):Brush("#26221C"));}
 static TextBlock OneLine(TextBlock text){text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;return text;}
 static DateTimeOffset? Moment(string value)=>double.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var seconds)?DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds*1000)):DateTimeOffset.TryParse(value,out var date)?date:null;
 static string ShortTime(string value)
 {
  if(Moment(value)?.ToLocalTime() is not DateTimeOffset moment)return "";
  var days=(DateTime.Today-moment.Date).Days;
  return days<=0?moment.ToString("HH:mm"):days==1?"ontem":moment.ToString("dd MMM",System.Globalization.CultureInfo.GetCultureInfo("pt-BR")).Replace(".","");
 }
 static (Grid wrapper,TextBox input) SearchBox(string hint,bool compact=false,bool round=false)
 {
  var grid=new Grid{Height=compact?28:34};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(round?4:compact?30:26)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});if(!round)grid.Children.Add(Symbol("search",compact?18:15));
  var input=new TextBox{BorderThickness=new Thickness(0),Padding=new Thickness(0),Margin=new Thickness(0),MinHeight=0,VerticalContentAlignment=VerticalAlignment.Center,Background=Brushes.Transparent};Grid.SetColumn(input,1);grid.Children.Add(input);
  var placeholder=OneLine(Muted(hint,compact?13:13.5));placeholder.IsHitTestVisible=false;Grid.SetColumn(placeholder,1);grid.Children.Add(placeholder);input.Tag=placeholder;input.TextChanged+=(_,_)=>placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
  System.Windows.Automation.AutomationProperties.SetName(input,hint);
  var outer=new Grid();outer.Children.Add(new Border{Child=grid,Background=Tone("InputSurface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(compact?0:1),CornerRadius=new CornerRadius(round?17:compact?8:9),Padding=new Thickness(compact?6:10,0,round?36:10,0)});return(outer,input);
 }
}
