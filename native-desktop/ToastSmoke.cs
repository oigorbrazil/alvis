using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // A change is told over the page, at the top, and the page does not move.
 async Task ExerciseToasts()
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Aviso: "+message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  string Seen()=>string.Join("|",Descendants<TextBlock>(toasts).Select(b=>b.Text).Where(x=>x!=""));
  HideUndo();status.Text="";toasts.Children.Clear();await Idle();double tall=page.ActualHeight;var origin=page.TranslatePoint(default,this);
  await Run(()=>{Told("Primeira mudança.");return Task.CompletedTask;});await Idle();
  var card=toasts.Children.OfType<Border>().Single();var at=card.TranslatePoint(new Point(card.ActualWidth/2,0),stage);
  Check(Seen()=="Primeira mudança."&&at.Y<40&&Math.Abs(at.X-stage.ActualWidth/2)<2,$"saiu do lugar: {at} {Seen()}");
  Check(page.ActualHeight==tall&&page.TranslatePoint(default,this)==origin,"a página se moveu.");await Screenshot("--toast-screenshot");
  await Run(()=>{Told("Primeira mudança.");return Task.CompletedTask;});Check(toasts.Children.Count==1,"o mesmo aviso se repetiu.");
  // What has a better message keeps it; an error is told instead of the change.
  await Run(()=>{Told("Genérico.");status.Text="Específico.";return Task.CompletedTask;});Check(!Seen().Contains("Genérico")&&Seen().Contains("Específico."),"saiu o aviso errado. "+Seen());
  await Run(()=>{Told("Mudou.");throw new IOException("Não deu.");});Check(Seen().Contains("Não deu.")&&!Seen().Contains("Mudou."),"o erro não foi dito. "+Seen());
  await Run(()=>{Told("Outra.");return Task.CompletedTask;});Check(toasts.Children.Count==ToastLimit,"os avisos se acumularam.");
  // Work in progress leaves when its end is told.
  status.Text="Fazendo a cópia…";status.Text="Cópia pronta.";Check(!Seen().Contains("Fazendo"),"o andamento ficou na tela.");
  bool back=false;OfferUndo("Item excluído.",()=>{back=true;return Task.CompletedTask;});await Idle();Check(undoBar.IsVisible&&page.ActualHeight==tall,"desfazer moveu a página.");
  await InvokeNativeButton(undoButton!);Check(back&&!undoBar.IsVisible,"desfazer não funcionou.");
  foreach(var close in Descendants<Button>(toasts).ToList())await InvokeNativeButton(close);Check(toasts.Children.Count==0,"não deu para dispensar.");
  toasts.Children.Clear();status.Text="";lastActionError=null;
  if(SystemParameters.ClientAreaAnimation){
   Toast("Sai para cima.");await Idle();var leaving=toasts.Children.OfType<Border>().Single();
   var seen=new List<(double Opacity,double Y)>();void Frame(object? sender,EventArgs e){if(toasts.Children.Contains(leaving))seen.Add((leaving.Opacity,leaving.RenderTransform.Value.OffsetY));}
   System.Windows.Media.CompositionTarget.Rendering+=Frame;leaving.RenderTransform=new System.Windows.Media.TranslateTransform();SlideOut(leaving);await Task.Delay(100);
   Toast("Sai para cima.");Check(toasts.Children.Count==2,"o aviso que saía segurou o novo.");await Task.Delay(1000);System.Windows.Media.CompositionTarget.Rendering-=Frame;
   // The way out is seen: several steps halfway, and it only goes when it is almost clear.
   var half=seen.Where(s=>s.Opacity is >.1 and <.9).ToList();Check(half.Count>=5&&half.Any(s=>s.Opacity>.4&&s.Y<-8)&&seen[^1].Opacity<.12,"a saída do aviso quase não aparece: "+string.Join(" ",seen.Select(s=>$"{s.Opacity:0.00}/{s.Y:0}")));
   if(Array.IndexOf(args,"--switch-film") is >=0 and var to)File.WriteAllText(Path.Combine(args[to+1],"aviso.txt"),string.Join(" ",seen.Select(s=>$"{s.Opacity:0.00}/{s.Y:0}")));
   Check(toasts.Children.Count==1&&!Leaving((Border)toasts.Children[0]),"o aviso não saiu de vez.");toasts.Children.Clear();
   // The card with Desfazer, by its own button, while the page is busy drawing something else: the way out is still seen whole.
   foreach(var name in new[]{"Dispensar aviso","Desfazer"}){
    toastsMove=true;seen.Clear();string shot=Array.IndexOf(args,"--switch-film") is >=0 and var film?Path.Combine(args[film+1],name=="Desfazer"?"aviso-desfazer.png":"aviso-saindo.png"):"";
    OfferUndo("Skills foi para a Lixeira.",()=>Task.CompletedTask);await Idle();leaving=undoBar;
    void Look(object? sender,EventArgs e){
     if(!toasts.Children.Contains(leaving))return;seen.Add((leaving.Opacity,leaving.RenderTransform.Value.OffsetY));if(seen.Count%9==0)System.Threading.Thread.Sleep(220);
     if(shot==""||leaving.Opacity is >.75 or <.4)return;
     var picture=new System.Windows.Media.Imaging.RenderTargetBitmap((int)frame.ActualWidth,(int)frame.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);picture.Render(frame);
     var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));using(var file=File.Create(shot))png.Save(file);shot="";
    }
    System.Windows.Media.CompositionTarget.Rendering+=Look;Descendants<Button>(leaving).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name||b.Content as string==name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    for(int i=0;i<120&&toasts.Children.Contains(leaving);i++)await Task.Delay(25);System.Windows.Media.CompositionTarget.Rendering-=Look;toastsMove=false;
    Check(!toasts.Children.Contains(leaving)&&seen.Count(s=>s.Opacity is >.1 and <.9)>=12,$"com a tela ocupada, {name} sumiu de uma vez: "+string.Join(" ",seen.Select(s=>$"{s.Opacity:0.00}/{s.Y:0}")));toasts.Children.Clear();
   }
  }
  Toast("Some sozinho.");for(int i=0;i<60&&toasts.Children.Count>0&&!toasts.Children[0].IsMouseOver;i++)await Task.Delay(100);Check(toasts.Children.Count==0||toasts.Children[0].IsMouseOver,"não saiu sozinho.");toasts.Children.Clear();
 }
}
