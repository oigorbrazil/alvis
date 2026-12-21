using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Alvis.Native;
// One key for any program: hold it and talk, or tap it and the pause ends the request. It also silences the assistant.
public partial class MainWindow
{
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 const int KeyMessage=0x312,TalkKeyId=0x4F50;const uint Alt=1,Control=2,Shift=4,NoRepeat=0x4000;
 static readonly TimeSpan Tap=TimeSpan.FromMilliseconds(400);
 internal static readonly (string Key,string Name,uint Modifiers,uint Code)[] TalkKeys=[("ctrl+alt+o","Ctrl + Alt + O",Control|Alt,0x4F),("ctrl+shift+space","Ctrl + Shift + Espaço",Control|Shift,0x20),("ctrl+alt+space","Ctrl + Alt + Espaço",Control|Alt,0x20),("f9","F9",0,0x78)];
 IntPtr keyWindow;string talkKeyOn="",talkKeyProblem="";
 (string Key,string Name,uint Modifiers,uint Code)? TalkKey=>S(voice,"key")=="off"?null:TalkKeys.FirstOrDefault(k=>k.Key==S(voice,"key")) is {Key:not null} chosen?chosen:TalkKeys[0];
 // Only after the speech recognition is here: before that the key would have nothing to do.
 void UseTalkKey()
 {
  if(Smoke)return;var wanted=VoiceModel.Ready?TalkKey:null;if(talkKeyOn==(wanted?.Key??""))return;
  if(keyWindow==IntPtr.Zero){keyWindow=new WindowInteropHelper(this).EnsureHandle();HwndSource.FromHwnd(keyWindow)!.AddHook(TalkKeyMessage);Closed+=(_,_)=>UnregisterHotKey(keyWindow,TalkKeyId);}
  if(talkKeyOn!="")UnregisterHotKey(keyWindow,TalkKeyId);talkKeyOn="";talkKeyProblem="";if(wanted is not {} key)return;
  // Tried again by the follow-up timer: the other program may let it go.
  if(RegisterHotKey(keyWindow,TalkKeyId,key.Modifiers|NoRepeat,key.Code))talkKeyOn=key.Key;else talkKeyProblem=key.Name+" já é usada por outro programa. Escolha outra.";
 }
 IntPtr TalkKeyMessage(IntPtr window,int message,IntPtr which,IntPtr keys,ref bool handled)
 {
  if(message!=KeyMessage||which!=TalkKeyId||TalkKey is not {} key)return IntPtr.Zero;handled=true;
  _=TalkWithKey(()=>(GetAsyncKeyState((int)key.Code)&0x8000)!=0);return IntPtr.Zero;
 }
 async Task TalkWithKey(Func<bool> down)
 {
  if(groupCalling)return;
  var since=DateTime.UtcNow;
  try{Interrupt();}catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or PlatformNotSupportedException or COMException){StopListening();await VoiceSay(e.Message);return;}
  voiceHeld=true;if(ears is not null)ears.Held=true;
  while(down())await Task.Delay(30);
  voiceHeld=false;if(ears is VoiceEars open)open.Release(DateTime.UtcNow-since>Tap);
 }
 bool voiceHeld;
 // Whatever it was doing stops, and what comes next is what the person says.
 void Interrupt()
 {
  Hush();
  // It is asking who does the task: the speech is the answer, not another request.
  if(voiceAgain.Step==voiceStep&&voiceAgain.Ask is {} again){again();return;}
  if(voiceStop is {} stop){voiceStop=null;voiceSettled=stop();}
  ListenNow();
 }
 Func<Task>? voiceStop; // stops the answer being written
 Task voiceSettled=Task.CompletedTask; // the conversation only takes another request after the stop
 (int Step,Action? Ask) voiceAgain;

 // The provider opens while the person talks. Without it the request only takes longer, so a failure says nothing.
 (string Workspace,string Chat) voiceNext;
 async Task VoiceReady(string place)
 {
  await voiceSettled;
  voiceNext=(place,VoiceFollows&&voiceTalk.Workspace==place?voiceTalk.Chat:Guid.NewGuid().ToString());
  try{await Workspace("voice-ready",new{workspace=place,chat=voiceNext.Chat});}catch(Exception e)when(e is IOException or HttpRequestException){}
 }
}
