using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alvis.Native;
// The picture of the last six months, to copy or to save. Nothing is sent anywhere from here.
public partial class MainWindow
{
 Action<Sheet>? shareOpened;
 Border ActivityPicture(JsonNode data)
 {
  var head=new DockPanel();var mark=BrandMark(22);DockPanel.SetDock(mark,Dock.Right);head.Children.Add(mark);head.Children.Add(OneLine(Label(OpusIn&&S(opusData?["user"],"name") is {Length:>0} name?name:"Minha atividade no Alvis",20,true)));
  var tiles=new UniformGrid{Columns=5,Margin=new Thickness(0,22,0,24)};foreach(var (value,title,_) in ActivityNumbers(data))tiles.Children.Add(Stack(Label(value,20,true),Muted(title,12)));
  var map=new ActivityMap(ActivityDays(data),ActivityToday(data),182){HorizontalAlignment=HorizontalAlignment.Left};
  var foot=new DockPanel{Margin=new Thickness(0,12,0,0)};var legend=MapLegend();DockPanel.SetDock(legend,Dock.Right);foot.Children.Add(legend);foot.Children.Add(Muted("Últimos seis meses · números do último ano",12));
  var card=new Border{Width=560,Background=Tone("Surface"),Padding=new Thickness(28),Child=Stack(head,tiles,map,foot)};card.SetValue(TextElement.FontFamilyProperty,FontFamily);card.SetValue(TextElement.ForegroundProperty,Tone("Ink"));return card;
 }
 static BitmapSource Photograph(FrameworkElement view,double scale=2)
 {
  view.Measure(new Size(view.Width,double.PositiveInfinity));view.Arrange(new Rect(view.DesiredSize));view.UpdateLayout();
  var picture=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*scale),(int)Math.Ceiling(view.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);picture.Render(view);picture.Freeze();return picture;
 }
 static void SavePicture(BitmapSource picture,string path)
 {
  var file=new PngBitmapEncoder();file.Frames.Add(BitmapFrame.Create(picture));using var stream=File.Create(path);file.Save(stream);
 }
 Task ShareActivity()
 {
  var picture=Photograph(ActivityPicture(activity!));
  var window=new Sheet{Title="Compartilhar atividade",Width=640,Background=Tone("Pane")};
  var view=new Image{Source=picture,Stretch=Stretch.Uniform};AutomationProperties.SetName(view,"Prévia da imagem");
  var close=DialogButton("Fechar",cancel:true);var save=DialogButton("Salvar imagem");var copy=DialogButton("Copiar imagem",main:true);
  copy.Click+=(_,_)=>{Clipboard.SetImage(picture);status.Text="Imagem copiada.";window.Close();};
  save.Click+=(_,_)=>{
   var dialog=new Microsoft.Win32.SaveFileDialog{Title="Salvar imagem",Filter="Imagem PNG|*.png",FileName=$"alvis-atividade-{DateTime.Now:yyyy-MM-dd}.png"};
   if(dialog.ShowDialog(this)==true){SavePicture(picture,dialog.FileName);status.Text="Imagem salva.";window.Close();}};
  var frame=new Border{Child=view,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),ClipToBounds=true};
  window.Content=DialogLayout("share","Compartilhar atividade","Só números e o mapa dos dias. Suas conversas não aparecem.",frame,Muted("",13),DialogActions(close,save,copy));
  window.Shown+=(_,_)=>shareOpened?.Invoke(window);Open(window);return window.Answer;
 }
}
