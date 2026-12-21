using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alvis.Native;
// WPF draws emojis in one colour. With the pictures of emoji.zip (build-emoji.ps1) on this PC, they appear in colour.
// The pictures belong to Apple: they stay out of the repository and of the installer, and without them nothing changes.
internal static class Emoji
{
 internal static string File=Path.Combine(AppFolder.Home,"emoji.zip");
 static readonly Regex possible=new("[\u203c-\u3299\ufe0f\u20e3]|[\ud83c-\ud83e]",RegexOptions.Compiled);
 static Dictionary<string,ZipArchiveEntry>? pictures;
 static readonly Dictionary<string,ImageSource> drawn=new();

 static Dictionary<string,ZipArchiveEntry> Pictures()
 {
  if(pictures is not null)return pictures;
  var found=new Dictionary<string,ZipArchiveEntry>();
  try{
   if(System.IO.File.Exists(File))foreach(var entry in new ZipArchive(new FileStream(File,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)).Entries){
    var name=string.Concat(Path.GetFileNameWithoutExtension(entry.Name).Split('-').Select(code=>char.ConvertFromUtf32(int.Parse(code,NumberStyles.HexNumber))));found[name]=entry;
    // Some programs leave the presentation mark out of the middle of a sequence. A lone sign such as ☀ without it is text.
    var bare=name.Replace("\ufe0f","");if(bare!=name&&new StringInfo(bare).LengthInTextElements==1&&bare.EnumerateRunes().Count()>1)found.TryAdd(bare,entry);
   }
  }catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException or ArgumentException){found.Clear();}
  return pictures=found;
 }
 internal static void Reload(string file){File=file;pictures=null;drawn.Clear();}
 static string? Known(string sign)=>Pictures().ContainsKey(sign)?sign:sign.EndsWith('\ufe0f')&&Pictures().ContainsKey(sign[..^1])?sign[..^1]:null;
 internal static bool In(string? text)
 {
  if(string.IsNullOrEmpty(text)||!possible.IsMatch(text)||Pictures().Count==0)return false;
  var signs=StringInfo.GetTextElementEnumerator(text);while(signs.MoveNext())if(Known(signs.GetTextElement()) is not null)return true;return false;
 }
 static ImageSource Picture(string sign)
 {
  if(drawn.TryGetValue(sign,out var ready))return ready;
  using var source=Pictures()[sign].Open();var bytes=new MemoryStream();source.CopyTo(bytes);bytes.Position=0;
  var image=BitmapFrame.Create(bytes,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);image.Freeze();return drawn[sign]=image;
 }

 /// One emoji the size of the text around it.
 internal sealed class Sign:FrameworkElement
 {
  internal readonly string Text;readonly ImageSource picture;
  internal Sign(string text){Text=text;picture=Picture(Known(text)!);RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);AutomationProperties.SetName(this,text);}
  protected override Size MeasureOverride(Size room){double size=TextElement.GetFontSize(this);TextBlock.SetBaselineOffset(this,size*.96);return new Size(size*1.3,size*1.18);}
  protected override void OnRender(DrawingContext on){double side=TextElement.GetFontSize(this)*1.18;on.DrawImage(picture,new Rect((ActualWidth-side)/2,0,side,side));}
 }

 static IEnumerable<Run> Runs(DependencyObject at)
 {
  foreach(var child in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>())
   if(child is Run run)yield return run;else if(child is TextElement)foreach(var inner in Runs(child))yield return inner;
 }
 /// Changes the emojis of a text block or document into pictures. Code keeps its characters.
 internal static void Dress(DependencyObject text)
 {
  foreach(var run in Runs(text).Where(r=>In(r.Text)&&r.FontFamily.Source!=NativeTheme.Code.Source).ToList()){
   var span=new Span();var set=run.GetLocalValueEnumerator();while(set.MoveNext())if(!set.Current.Property.ReadOnly&&set.Current.Property!=Run.TextProperty)span.SetValue(set.Current.Property,run.GetValue(set.Current.Property));
   var words=new StringBuilder();void Flush(){if(words.Length>0)span.Inlines.Add(new Run(words.ToString()));words.Clear();}
   var signs=StringInfo.GetTextElementEnumerator(run.Text);
   while(signs.MoveNext()){var sign=signs.GetTextElement();if(Known(sign) is null)words.Append(sign);else{Flush();span.Inlines.Add(new InlineUIContainer(new Sign(sign)));}}
   Flush();run.SiblingInlines.InsertBefore(run,span);run.SiblingInlines.Remove(run);
  }
 }
 /// The characters of a selection, with the emojis that the pictures stand for.
 internal static string Copy(TextPointer from,TextPointer to)
 {
  var text=new StringBuilder();
  for(var at=from;at is not null&&at.CompareTo(to)<0;at=at.GetNextContextPosition(LogicalDirection.Forward)){
   var kind=at.GetPointerContext(LogicalDirection.Forward);
   if(kind==TextPointerContext.Text){var part=at.GetTextInRun(LogicalDirection.Forward);int left=at.GetOffsetToPosition(to);text.Append(left<part.Length?part[..left]:part);}
   else if(kind==TextPointerContext.ElementStart&&at.GetAdjacentElement(LogicalDirection.Forward) is InlineUIContainer{Child:Sign sign})text.Append(sign.Text);
   else if(kind==TextPointerContext.ElementStart&&at.GetAdjacentElement(LogicalDirection.Forward) is LineBreak)text.Append("\r\n");
   else if(kind==TextPointerContext.ElementEnd&&at.Parent is Paragraph line)text.Append(line.Parent is TableCell cell&&cell!=((TableRow)cell.Parent).Cells[^1]?"\t":"\r\n");
  }
  return text.ToString();
 }
 internal static void KeepInCopy(RichTextBox view)=>DataObject.AddCopyingHandler(view,(_,e)=>{
  var text=Copy(view.Selection.Start,view.Selection.End);if(!In(text))return;
  e.CancelCommand();if(e.IsDragDrop)return;
  try{Clipboard.SetText(text);}catch(System.Runtime.InteropServices.COMException){/* Another program holds the clipboard; copying again works. */}
 });

 /// A text box cannot hold pictures: one with emojis becomes a reading view that is as wide as its words.
 internal static FrameworkElement Selectable(TextBox plain)
 {
  if(!In(plain.Text))return plain;
  var paragraph=new Paragraph{Margin=new Thickness(0)};paragraph.Inlines.Add(new Run(plain.Text));
  var document=new FlowDocument(paragraph){PagePadding=new Thickness(0)};
  var view=new RichTextBox{Document=document,IsReadOnly=true,IsTabStop=false,FontSize=plain.FontSize,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
  if(plain.ReadLocalValue(Control.FontFamilyProperty)!=DependencyProperty.UnsetValue)view.SetResourceReference(Control.FontFamilyProperty,"ChatFont");
  if(plain.ReadLocalValue(Control.ForegroundProperty) is Brush ink)view.Foreground=ink;else view.SetResourceReference(Control.ForegroundProperty,"Ink");
  if(plain.ReadLocalValue(TextBlock.LineHeightProperty) is double height)document.LineHeight=height;
  Dress(document);KeepInCopy(view);AutomationProperties.SetName(view,plain.Text);return new Hug(view,plain.Text){Margin=plain.Margin};
 }
 sealed class Hug:Decorator
 {
  readonly TextBlock probe;
  internal Hug(RichTextBox view,string text){Child=view;view.Margin=new Thickness(-5,0,-5,0);probe=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap};_=probe.Inlines.Count;Dress(probe);}
  protected override Size MeasureOverride(Size room)
  {
   var view=(RichTextBox)Child;probe.FontFamily=view.FontFamily;probe.FontSize=view.FontSize;probe.Measure(new Size(room.Width,double.PositiveInfinity));
   view.Measure(new Size(Math.Min(room.Width,probe.DesiredSize.Width+1),room.Height));return new Size(Math.Min(room.Width,probe.DesiredSize.Width+1),view.DesiredSize.Height);
  }
 }

 static bool dressing;
 /// Every text block of the app, as soon as it has a place on the screen and whenever its words change.
 internal static void Start()=>EventManager.RegisterClassHandler(typeof(TextBlock),FrameworkElement.SizeChangedEvent,new SizeChangedEventHandler((sender,_)=>Watch((TextBlock)sender)));
 static readonly DependencyProperty WatchedProperty=DependencyProperty.RegisterAttached("Watched",typeof(bool),typeof(Emoji),new PropertyMetadata(false));
 static readonly DependencyPropertyDescriptor words=DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock));
 // A text made of several runs does not tell its words through Text.
 static bool Has(TextBlock text)=>In(text.Text)||Runs(text).Any(r=>In(r.Text));
 static void Watch(TextBlock text)
 {
  if(dressing||!Has(text))return;Change(text);
  if((bool)text.GetValue(WatchedProperty))return;text.SetValue(WatchedProperty,true);
  void Changed(object? _,EventArgs e)=>Change(text);
  // The descriptor holds on to what it watches, so it lets go of a text that left the screen.
  if(text.IsLoaded)words.AddValueChanged(text,Changed);
  text.Loaded+=(_,_)=>{words.RemoveValueChanged(text,Changed);words.AddValueChanged(text,Changed);Change(text);};text.Unloaded+=(_,_)=>words.RemoveValueChanged(text,Changed);
 }
 static void Change(TextBlock text)
 {
  if(dressing||!Has(text))return;dressing=true;
  try{_=text.Inlines.Count;var said=string.Concat(Runs(text).Select(r=>r.Text));Dress(text);if(AutomationProperties.GetName(text)=="")AutomationProperties.SetName(text,said);}finally{dressing=false;}
 }
}
