using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Alvis.Native;
// How busy the computer is now, in two small rings. It is read only while they are on the screen.
public partial class MainWindow
{
 static StackPanel PcLoad()
 {
  const double size=15,stroke=2.2;var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,2,0)};var (idle,busy)=CpuTimes();
  (Grid Ring,TextBlock Text) Meter()
  {
   var ring=new Grid{Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};var text=Muted("",12.5);text.Margin=new Thickness(6,0,8,0);text.MinWidth=56;row.Children.Add(ring);row.Children.Add(text);return(ring,text);
  }
  var cpu=Meter();var memory=Meter();
  void Draw((Grid Ring,TextBlock Text) one,string name,string full,double percent)
  {
   percent=Math.Clamp(percent,0,100);one.Ring.Children.Clear();one.Ring.Children.Add(new Ellipse{Stroke=Tone("Edge"),StrokeThickness=stroke});
   if(percent>=1)one.Ring.Children.Add(new Path{Data=Arc(Math.Min(percent,99.9)/100,size,stroke),Stroke=Tone(percent>=90?"Danger":"Ink"),StrokeThickness=stroke,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
   one.Text.Text=$"{name} {Math.Round(percent)}%";one.Text.ToolTip=one.Ring.ToolTip=full+" deste computador agora";
  }
  void Read()
  {
   var (free,all)=CpuTimes();double passed=all-busy;Draw(cpu,"CPU","Processador",passed>0?100*(1-(free-idle)/passed):0);(idle,busy)=(free,all);Draw(memory,"RAM","Memória",MemoryUsed());
  }
  Read();var clock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};clock.Tick+=(_,_)=>{if(row.IsVisible)Read();};row.Loaded+=(_,_)=>clock.Start();row.Unloaded+=(_,_)=>clock.Stop();return row;
 }
 // The kernel time of Windows already holds the idle time.
 static (double Idle,double All) CpuTimes()=>GetSystemTimes(out var idle,out var kernel,out var user)?(idle,(double)kernel+user):(0,0);
 static double MemoryUsed(){var state=new MemoryState{Length=(uint)Marshal.SizeOf<MemoryState>()};return GlobalMemoryStatusEx(ref state)?state.Load:0;}
 [StructLayout(LayoutKind.Sequential)] struct MemoryState{public uint Length,Load;public ulong Total,Free,PageTotal,PageFree,VirtualTotal,VirtualFree,Extended;}
 [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
 [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryState state);
}
