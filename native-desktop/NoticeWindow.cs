using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;
// The notices near the clock. The window has room for three cards, and what is not a card lets the clicks through.
internal sealed class NoticeWindow:Window
{
 sealed class Card(string id,FrameworkElement view,double left){internal readonly string Id=id;internal readonly FrameworkElement View=view;internal double Left=left;internal bool Going;}
 const double Wide=404,Tall=720,Tick=.25;
 const int Most=3;
 readonly StackPanel pile=new(){VerticalAlignment=VerticalAlignment.Bottom};readonly List<Card> cards=[];
 readonly DispatcherTimer clock=new(){Interval=TimeSpan.FromSeconds(Tick)};
 // The tests open it far from any screen.
 internal bool Away;internal int Shown=>cards.Count(c=>!c.Going);
 static bool Animated=>SystemParameters.ClientAreaAnimation;
 internal NoticeWindow()
 {
  Style=null;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;Topmost=true;ShowInTaskbar=false;ShowActivated=false;Focusable=false;
  Title="Alvis · avisos";FontFamily=new FontFamily(new Uri("pack://application:,,,/"),"./Fonts/#Inter Text");FontSize=14;UseLayoutRounding=true;Content=pile;
  // It never takes the keyboard from what the person is typing.
  SourceInitialized+=(_,_)=>{var handle=new WindowInteropHelper(this).Handle;SetWindowLong(handle,-20,GetWindowLong(handle,-20)|0x08000000|0x80);};
  clock.Tick+=(_,_)=>Count();Closed+=(_,_)=>clock.Stop();
 }
 internal void Add(string id,FrameworkElement view,double seconds,string spoken)
 {
  if(cards.FirstOrDefault(c=>c.Id==id) is Card old)Remove(old);
  while(cards.Count(c=>!c.Going)>=Most)Remove(cards.First(c=>!c.Going)); // still in the bell
  // Windows has an accessibility option for how long notices stay.
  cards.Add(new Card(id,view,Math.Max(seconds,Attention.Seconds())));view.Margin=new Thickness(12,5,12,5);
  view.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=18,ShadowDepth=3,Direction=270,Opacity=.22,Color=Colors.Black};pile.LayoutTransform=NativeTheme.Zoom;pile.Children.Add(view);
  var area=SystemParameters.WorkArea;Width=Wide*NativeTheme.Scale;Height=Math.Min(area.Height,Tall*NativeTheme.Scale);Left=area.Right-Width;Top=area.Bottom-Height-6;if(Away)Left=-32000;if(!IsVisible)Show();
  if(Animated){
   var move=new TranslateTransform();view.RenderTransform=move;move.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(28,0,TimeSpan.FromMilliseconds(220)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
   view.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)));
  }
  AutomationProperties.SetName(view,spoken);AutomationProperties.SetLiveSetting(view,AutomationLiveSetting.Polite);new FrameworkElementAutomationPeer(view).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
  clock.Start();
 }
 internal void Drop(string id){if(cards.FirstOrDefault(c=>c.Id==id&&!c.Going) is Card card)Leave(card);}
 // Nothing leaves while the pointer is over the pile.
 void Count(){if(pile.IsMouseOver)return;foreach(var card in cards.Where(c=>!c.Going).ToArray())if((card.Left-=Tick)<=0)Leave(card);}
 void Leave(Card card)
 {
  card.Going=true;card.View.IsHitTestVisible=false;if(!Animated){Remove(card);return;}
  var fade=new DoubleAnimation(0,TimeSpan.FromMilliseconds(150));fade.Completed+=(_,_)=>Remove(card);card.View.BeginAnimation(OpacityProperty,fade);
 }
 void Remove(Card card){if(!cards.Remove(card))return;pile.Children.Remove(card.View);if(cards.Count>0)return;clock.Stop();Hide();}
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
 [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window,int index,int value);
}

// What Windows knows about the person: there, away from a locked screen, or not to be disturbed.
internal static class Attention
{
 internal static string Now()
 {
  if(SHQueryUserNotificationState(out int state)==0){if(state==1)return "away";if(state is 2 or 3 or 4 or 7)return "busy";}
  return DoNotDisturb()?"busy":"free";
 }
 // Windows has no documented way to read this switch. If the answer changes one day, the notice simply shows.
 static bool DoNotDisturb()
 {
  try{ulong name=0xD83063EA3BF1C75;uint size=4;return NtQueryWnfStateData(ref name,IntPtr.Zero,IntPtr.Zero,out _,out uint mode,ref size)==0&&size==4&&(mode is 1 or 2);}
  catch(Exception e)when(e is EntryPointNotFoundException or DllNotFoundException){return false;}
 }
 internal static double Seconds()=>SystemParametersInfo(0x2016,0,out uint seconds,0)&&seconds<=300?seconds:5;
 internal static void Sound()=>PlaySound("Notification.Default",IntPtr.Zero,0x10000|0x200000|1|2);
 internal static void Flash(Window window)
 {
  var info=new FlashInfo{Size=(uint)Marshal.SizeOf<FlashInfo>(),Window=new WindowInteropHelper(window).Handle,Flags=2|12,Count=3};FlashWindowEx(ref info);
 }
 [StructLayout(LayoutKind.Sequential)] struct FlashInfo{public uint Size;public IntPtr Window;public uint Flags,Count,Timeout;}
 [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
 [DllImport("ntdll.dll")] static extern int NtQueryWnfStateData(ref ulong name,IntPtr type,IntPtr scope,out uint stamp,out uint buffer,ref uint size);
 [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")] static extern bool SystemParametersInfo(uint action,uint number,out uint value,uint change);
 [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FlashInfo info);
 [DllImport("winmm.dll",CharSet=CharSet.Unicode)] static extern bool PlaySound(string sound,IntPtr module,uint flags);
}
