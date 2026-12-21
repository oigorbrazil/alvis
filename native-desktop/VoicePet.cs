using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Alvis.Native;
public partial class MainWindow
{
 bool voiceWriting,opusBusy;
 Button PetButton(string name,Func<Task> talk)
 {
   var pet=NewPet(AssistantLook,DashboardMood);
   var call=BarButton($"Pet de {name}: clique para falar",pet,async()=>await Run(talk));
   call.ToolTip="Clique para falar.";
   call.HorizontalAlignment=HorizontalAlignment.Center;call.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   call.VerticalContentAlignment=VerticalAlignment.Stretch;call.Cursor=Cursors.Hand;
   // The app's usual button template centers its contents. The pet needs the entire voice canvas.
   var content=new FrameworkElementFactory(typeof(ContentPresenter));
   call.Template=new ControlTemplate(typeof(Button)){VisualTree=content};
   return call;
 }
 // Leave room for the paws around the visible pet when the dashboard grows.
 void SizePet(Button ball,double wide,bool moves)
 {
  double side=Math.Round(Math.Max(wide,190)/PetView.Outline),from=ball.ActualWidth;if(ball.Tag is double now&&now==side)return;ball.Tag=side;var room=new Thickness(0,-side*.12,0,-side*.075);
  ball.BeginAnimation(WidthProperty,null);ball.BeginAnimation(HeightProperty,null);ball.BeginAnimation(MarginProperty,null);ball.Width=ball.Height=side;ball.Margin=room;
  if(!moves||Smoke||!SystemParameters.ClientAreaAnimation||from<1)return;var time=TimeSpan.FromMilliseconds(420);var ease=new QuinticEase{EasingMode=EasingMode.EaseOut};
  var grow=new DoubleAnimation(from,side,time){EasingFunction=ease,FillBehavior=FillBehavior.Stop};ball.BeginAnimation(WidthProperty,grow);ball.BeginAnimation(HeightProperty,grow);
  ball.BeginAnimation(MarginProperty,new ThicknessAnimation(new Thickness(0,-from*.12,0,-from*.075),room,time){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
 }
 // The mouth follows the sound that is playing.
 async Task Follow(byte[] sound,int rate,CancellationToken stop)
 {
  for(var since=System.Diagnostics.Stopwatch.StartNew();!stop.IsCancellationRequested;){
   int from=(int)(since.Elapsed.TotalSeconds*rate)*2,count=rate/25;if(from+count*2>=sound.Length)return;
   double sum=0;for(int i=0;i<count;i++){double one=BitConverter.ToInt16(sound,from+i*2)/32768.0;sum+=one*one;}
   ShowLoudness(Math.Sqrt(sum/count)*4.5);await Task.Delay(40);
  }
 }
}
