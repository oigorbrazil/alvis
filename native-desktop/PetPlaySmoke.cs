using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Alvis alone on the edge of the request: what it does, frame by frame, and that it stops for who is writing.
 async Task ExercisePlay()
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Pet no campo: "+message);}
  async Task Idle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  // Nothing jumps from one frame to the next, and everything ends standing.
  foreach(var (act,to,length) in new[]{(PetAct.Walk,270d,2.74),(PetAct.Hop,100d,1.15),(PetAct.Flip,144d,.95),(PetAct.Hide,300d,2.9)}){
   var old=PetGame.At(PetAct.Rest,100,100,0,1);double low=0;
   for(double t=0;t<=length+.02;t+=1/60d){
    var now=PetGame.At(act,100,to,t,length);low=Math.Max(low,now.Y);
    Check(Math.Abs(now.Y-old.Y)<9&&Math.Abs(now.Tall-old.Tall)<.06&&Math.Abs(now.Turn-old.Turn)<24&&(Math.Abs(now.X-old.X)<4||now.Y>PetPlay.Seen),$"{act} salta em {t:0.00}: {old} -> {now}");old=now;
   }
   Check(Math.Abs(old.X-to)<.01&&Math.Abs(old.Y)<.01&&Math.Abs(old.Tall-1)<.01&&Math.Abs(old.Turn%360)<.1,$"{act} não termina de pé: {old}");Check(act!=PetAct.Hide||low>PetPlay.Seen,"não se escondeu.");
  }
  await Navigate("Início");await Task.Delay(300);await Idle();var play=homePlay!;
  Check(play.IsVisible&&Descendants<PetView>((DependencyObject)play.Parent).Count()==1&&!Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b).StartsWith("Pedir para ")),"deveria haver só o Alvis na borda.");
  Check(!Descendants<TextBlock>(play).Any(),"o nome continua ao lado do pet.");
  if(SystemParameters.ClientAreaAnimation){
   play.Start(PetAct.Walk);double goal=play.Game.To;Check(Math.Abs(goal-play.Game.From)>=PetGame.Step*4,"não andou.");
   for(int i=0;i<400&&play.Game.Act==PetAct.Walk;i++)await Task.Delay(20);Check(play.Game.Act==PetAct.Rest&&Math.Abs(play.Game.Now.X-goal)<.01,"a caminhada não terminou no lugar.");
   play.Start(PetAct.Walk);await Task.Delay(250);play.Watch(200);await Task.Delay(900);Check(play.Game.Act==PetAct.Rest&&Math.Abs(play.Game.Now.X-play.Game.To)<.01,"continuou andando enquanto a pessoa escreve.");
   // The page drawn again goes on from the same place.
   double stood=play.Game.Now.X;await Navigate("Biblioteca");await Navigate("Início");await Idle();Check(homePlay!=play&&homePlay!.IsVisible&&Math.Abs(homePlay.Game.Now.X-stood)<.01,"o pet mudou de lugar ao voltar.");play=homePlay;
  }
  // Picked up, carried to the corners of the window and let go: it always comes back to the field, and a click does not open the voice.
  play.Game.Begin(PetAct.Rest,100,60);play.Draw();var home=homeVoice!;
  foreach(var (goal,flag) in new[]{(new Point(30,20),"--pet-carried"),(new Point(stage.ActualWidth-30,stage.ActualHeight-30),""),(new Point(stage.ActualWidth/2,-20),"")}){
   play.Lift(new Point(30,12));Check(play.Held&&play.Pet.Parent!=play&&Descendants<PetView>(stage).Contains(play.Pet),"não foi para a mão.");
   var old=play.Spot;for(int i=0;i<40;i++){play.Carry(old+(goal-old)*Math.Min(1,i/25d));await Task.Delay(16);}
   Check((play.Spot-goal).Length<60,$"não acompanhou o ponteiro: {play.Spot} {goal}");if(flag!="")await Screenshot(flag);
   play.Drop();old=play.Spot;for(int i=0;i<200&&play.Flying;i++){Check((play.Spot-old).Length<190,$"saltou na volta: {old} {play.Spot}");old=play.Spot;await Task.Delay(12);}
   Check(!play.Held&&!play.Flying&&play.Pet.Parent==play,"não voltou para o campo.");await Task.Delay(700);await Idle();
   var feet=play.Pet.TranslatePoint(new Point(0,0),play);Check(play.Game.Act==PetAct.Rest&&feet.X>=-1&&feet.X<play.ActualWidth&&play.Pet.ActualWidth>50,"não ficou de pé no campo: "+feet);play.Game.Begin(PetAct.Rest,play.Game.Now.X,60);
  }
  Check(stage.Children.OfType<Canvas>().Count()==0,"sobrou uma camada sobre a janela.");
  // The real press holds the pointer, and losing it lets the pet go.
  play.Pet.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=MouseLeftButtonDownEvent});Check(play.Held&&stage.Children.OfType<Canvas>().Single().IsMouseCaptured,"o clique não segurou o pet.");
  stage.Children.OfType<Canvas>().Single().ReleaseMouseCapture();Check(!play.Held,"soltar o mouse não soltou o pet.");for(int i=0;i<200&&play.Flying;i++)await Task.Delay(12);Check(!home.Open&&!VoiceOpen,"o pet pequeno abriu a fala.");
  // Leaving the page with the pet in the hand does not leave it behind.
  play.Lift(new Point(30,12));await Navigate("Biblioteca");await Idle();await Task.Delay(100);Check(stage.Children.OfType<Canvas>().Count()==0&&!play.Held,"o pet ficou na janela ao sair da página.");await Navigate("Início");await Task.Delay(700);await Idle();play=homePlay!;
  int at=Array.IndexOf(args,"--pet-play");if(at<0||at+1>=args.Length)return;
  play.Game.Begin(PetAct.Rest,100,60);const int cols=10,wide=136,high=118;var sheet=new DrawingVisual();var acts=new[]{(PetAct.Walk,168d,2.74),(PetAct.Hop,100d,1.15),(PetAct.Flip,144d,.95),(PetAct.Hide,150d,2.9),(PetAct.Wave,100d,1.44),(PetAct.Rest,100d,9d)};
  using(var draw=sheet.RenderOpen())for(int r=0;r<acts.Length;r++)for(int c=0;c<cols;c++){
   var (act,to,length)=acts[r];var game=play.Game;game.From=100;game.To=to;game.Act=act;game.Length=length;game.Time=length*c/(cols-1);
   if(act==PetAct.Wave&&c==0)play.Pet.Greet=true;if(act==PetAct.Rest)play.Watch(c*70);play.Draw();if(act==PetAct.Wave)await Task.Delay(130);else await Idle();
   var shot=new RenderTargetBitmap((int)frame.ActualWidth*2,(int)frame.ActualHeight*2,192,192,PixelFormats.Pbgra32);shot.Render(frame);
   var corner=play.TranslatePoint(new Point(80,-46),frame);var part=new CroppedBitmap(shot,new Int32Rect((int)corner.X*2,(int)corner.Y*2,wide*2,high*2));draw.DrawImage(part,new Rect(c*wide,r*high,wide-2,high-2));
  }
  var picture=new RenderTargetBitmap(cols*wide,acts.Length*high,96,96,PixelFormats.Pbgra32);picture.Render(sheet);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(picture));using(var file=File.Create(args[at+1]))encoder.Save(file);
  play.Game.Begin(PetAct.Rest,100,1);play.Draw();
 }
}
