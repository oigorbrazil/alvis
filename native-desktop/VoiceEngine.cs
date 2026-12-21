using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Recognition;

namespace Alvis.Native;
// Listens on this computer only: the audio stays in memory and nothing is written to disk.
internal static class Sound
{
 internal const int Rate=16000,BlockBytes=3200; // 100 ms of 16-bit mono
 internal static double Loudness(ReadOnlySpan<byte> pcm)
 {
  var samples=MemoryMarshal.Cast<byte,short>(pcm);if(samples.Length==0)return 0;double sum=0;foreach(var s in samples)sum+=(double)s*s;
  return Math.Sqrt(sum/samples.Length)/32768;
 }
}

internal sealed class Microphone:IDisposable
{
 [StructLayout(LayoutKind.Sequential,Pack=1)] internal struct Format{public short Tag,Channels;public int Rate,BytesPerSecond;public short Align,Bits,Extra;}
 [StructLayout(LayoutKind.Sequential)] internal struct Header{public IntPtr Data;public int Length,Recorded;public IntPtr User;public int Flags,Loops;public IntPtr Next,Reserved;}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Caps{public short Maker,Product;public int Version;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Name;public int Formats;public short Channels,Reserved;}
 [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr handle,int device,ref Format format,IntPtr callback,IntPtr instance,int flags);
 [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr handle,IntPtr header,int size);
 [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr handle,IntPtr header,int size);
 [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr handle,IntPtr header,int size);
 [DllImport("winmm.dll")] static extern int waveInStart(IntPtr handle);
 [DllImport("winmm.dll")] static extern int waveInReset(IntPtr handle);
 [DllImport("winmm.dll")] static extern int waveInClose(IntPtr handle);
 [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
 [DllImport("winmm.dll",CharSet=CharSet.Unicode,EntryPoint="waveInGetDevCapsW")] static extern int waveInGetDevCaps(IntPtr device,out Caps caps,int size);
 const int Done=1,OnEvent=0x50000;
 static readonly int headerSize=Marshal.SizeOf<Header>();
 readonly AutoResetEvent ready=new(false);readonly Thread thread;readonly IntPtr handle;readonly IntPtr[] headers=new IntPtr[6];
 volatile bool closing;
 internal event Action<byte[]>? Data;
 internal event Action? Lost;
 // Windows cuts these names at 31 characters.
 internal static string[] Names()=>Enumerable.Range(0,waveInGetNumDevs()).Select(i=>waveInGetDevCaps(i,out var caps,Marshal.SizeOf<Caps>())==0?caps.Name:"").Where(n=>n!="").Distinct().ToArray();
 internal Microphone(string name)
 {
  int device=-1;for(int i=0;name!=""&&i<waveInGetNumDevs();i++)if(waveInGetDevCaps(i,out var caps,Marshal.SizeOf<Caps>())==0&&caps.Name==name)device=i;
  if(waveInGetNumDevs()==0)throw new IOException("Nenhum microfone encontrado.");
  var format=new Format{Tag=1,Channels=1,Rate=Sound.Rate,BytesPerSecond=Sound.Rate*2,Align=2,Bits=16};
  if(waveInOpen(out handle,device,ref format,ready.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,OnEvent)!=0)throw new IOException("O microfone não abriu. Confira se ele está ligado e se o Windows permite o uso por aplicativos.");
  for(int i=0;i<headers.Length;i++){
   headers[i]=Marshal.AllocHGlobal(headerSize+Sound.BlockBytes);Marshal.StructureToPtr(new Header{Data=headers[i]+headerSize,Length=Sound.BlockBytes},headers[i],false);
   waveInPrepareHeader(handle,headers[i],headerSize);waveInAddBuffer(handle,headers[i],headerSize);
  }
  waveInStart(handle);thread=new Thread(Listen){IsBackground=true,Name="Microfone"};thread.Start();
 }
 void Listen()
 {
  int next=0;
  while(!closing){
   // Blocks arrive ten times a second, so a long wait means the device is gone.
   if(!ready.WaitOne(3000)){if(!closing)Lost?.Invoke();return;}
   while(!closing&&Marshal.PtrToStructure<Header>(headers[next]) is var head&&(head.Flags&Done)!=0){
    var block=new byte[head.Recorded];Marshal.Copy(head.Data,block,0,block.Length);
    if(waveInAddBuffer(handle,headers[next],headerSize)!=0){Lost?.Invoke();return;}
    next=(next+1)%headers.Length;if(block.Length>0)Data?.Invoke(block);
   }
  }
 }
 public void Dispose()
 {
  if(closing)return;closing=true;ready.Set();if(Thread.CurrentThread!=thread)thread.Join(1000);
  waveInReset(handle);foreach(var header in headers){waveInUnprepareHeader(handle,header,headerSize);Marshal.FreeHGlobal(header);}waveInClose(handle);ready.Dispose();
 }
}

// The recognizer pulls from here and waits while there is nothing new.
internal sealed class AudioPipe:Stream
{
 readonly Queue<byte[]> blocks=new();byte[] current=[];int used;bool closed;
 internal void Push(byte[] block){lock(blocks){if(closed)return;blocks.Enqueue(block);while(blocks.Count>100)blocks.Dequeue();Monitor.PulseAll(blocks);}}
 public override int Read(byte[] buffer,int offset,int count)
 {
  int done=0;
  lock(blocks)while(done<count){
   if(used==current.Length){while(blocks.Count==0&&!closed)Monitor.Wait(blocks);if(closed)return 0;current=blocks.Dequeue();used=0;}
   int take=Math.Min(count-done,current.Length-used);Array.Copy(current,used,buffer,offset+done,take);used+=take;done+=take;
  }
  return done;
 }
 protected override void Dispose(bool disposing){lock(blocks){closed=true;Monitor.PulseAll(blocks);}base.Dispose(disposing);}
 public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;public override long Length=>-1;
 public override long Position{get=>0;set{}}
 public override long Seek(long offset,SeekOrigin origin)=>0;public override void SetLength(long value){}public override void Write(byte[] buffer,int offset,int count){}public override void Flush(){}
}

// “Hey, Alvis”, or another name, recognized by the speech engine that comes with Windows.
internal sealed class WakeWord:IDisposable
{
 // How the phrase sounds to an English recognizer when a Brazilian says it.
 static readonly string[] phrases=["hey alvis","hey al viss","ey alvis"];
 // Close phrases compete with it, so that a greeting does not count as a call.
 static readonly string[] greetings=["hey","hey people","hey guys","hey there","hey you","hey what","hey open the"];
 static readonly string[] others=["hey","hey people","hey paul","hey boss","hey open the","hey pass oh all","hey pess wow","hey guys","hey there","hey oh"];
 readonly SpeechRecognitionEngine engine;readonly AudioPipe pipe=new();
 internal event Action<string,double>? Heard;
 internal static bool Available=>SpeechRecognitionEngine.InstalledRecognizers().Any(r=>r.Culture.Name=="en-US");
 internal WakeWord(string name=VoiceWords.Alvis)
 {
  var culture=CultureInfo.GetCultureInfo("en-US");engine=new(culture);
  Grammar Of(string[] words,string name)=>new(new GrammarBuilder(new Choices(words)){Culture=culture}){Name=name};
  bool usual=name==VoiceWords.Alvis;engine.LoadGrammar(Of(usual?phrases:["hey "+name,"ey "+name],"wake"));engine.LoadGrammar(Of(usual?others:greetings,"other"));
  engine.SpeechRecognized+=(_,e)=>{if(e.Result.Grammar?.Name=="wake")Heard?.Invoke(e.Result.Text,e.Result.Confidence);};
  engine.SetInputToAudioStream(pipe,new SpeechAudioFormatInfo(Sound.Rate,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
  engine.RecognizeAsync(RecognizeMode.Multiple);
 }
 internal void Push(byte[] block)=>pipe.Push(block);
 public void Dispose(){pipe.Dispose();engine.RecognizeAsyncCancel();engine.Dispose();}
}
