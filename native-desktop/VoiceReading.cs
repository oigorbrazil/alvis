using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alvis.Native;
// What never leaves the screen: the room hears what is read.
internal static class Aloud
{
 const string Hidden="algo que não leio em voz alta";
 static readonly (Regex Find,string Say)[] kinds=[
  (new(@"(?:https?://|www\.)\S+",RegexOptions.IgnoreCase),"um link"),
  (new(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+"),"um e-mail"),
  (new(@"\b(?:sk|pk|rk|ghp|gho|ghs|github_pat|glpat|xox[abpr]|AKIA|AIza|eyJ)[-_A-Za-z0-9.]{8,}"),"uma chave"),
  (new(@"\b[0-9a-fA-F]{32,}\b"),"uma chave"),
  (new(@"\b\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}\b"),"um CNPJ"),
  (new(@"\b\d{3}\.\d{3}\.\d{3}-\d{2}\b"),"um CPF"),
  (new(@"(?<![\d,.])(?:\d{4}[ -]?){3}\d{1,4}(?!\d|,\d)"),"um número de cartão"),
  (new(@"(?<![\d,.])(?:\+?55[ -]?)?\(?[1-9]\d\)?[ -]?9?\d{4}[ -]?\d{4}(?!\d|,\d)"),"um telefone"),
  (new(@"(?<![\d,.-])(?:9\d{4}[ -]?|(?!(?:19|20)\d\d)\d{4}-)\d{4}(?![\d-]|,\d)"),"um telefone")];
 const string Secret=@"\b(senhas?|password|pin|cvv|token|c[óo]digos? de (?:acesso|verifica[çc][ãa]o|seguran[çc]a|confirma[çc][ãa]o|recupera[çc][ãa]o))\b";
 // "Senha: flor azul", also with the value on the next line
 static readonly Regex written=new(Secret+@"([^.!?\n:=]{0,50}?\s*[:=][\s""“'*`•]*)(\S[^\n]*?)(?=[.!?](?:\s|$)|\n|$)",RegexOptions.IgnoreCase);
 // "O PIN 4821"
 static readonly Regex beside=new(Secret+@"\s+(?=\S*\d{3})[^\s.,;!?]+",RegexOptions.IgnoreCase);
 // "A senha do Wi-Fi é Casa1234", "minha chave ficou X9-22"
 static readonly Regex told=new(@"\b(senhas?|password|pin|cvv|token|chaves?|pix|c[óo]digos? de \w+)\b([^.!?\n:=]{0,50}?\s(?:é|eh|são|ficou|era|será)\s+[""“'*`]*)([^\s""”'*`]+)",RegexOptions.IgnoreCase);
 static readonly HashSet<string> ordinary=new(["obrigatória","opcional","fraca","forte","curta","longa","inválida","válida","incorreta","correta","diferente","necessária","nova","antiga","segura","igual","pedida","sua","minha","essa","esta","aquela","outra"],StringComparer.OrdinalIgnoreCase);
 internal static string Safe(string text)
 {
  foreach(var (find,say) in kinds.Take(2))text=find.Replace(text,say);
  text=written.Replace(text,m=>m.Groups[1].Value+m.Groups[2].Value+Hidden);text=beside.Replace(text,m=>m.Groups[1].Value+", "+Hidden);
  text=told.Replace(text,m=>{
   string value=m.Groups[3].Value.TrimEnd('.',',',';','!','?',')'),left=m.Groups[3].Value[value.Length..];if(value==""||text.AsSpan(m.Groups[3].Index).StartsWith(Hidden))return m.Value;
   bool code=value.Any(char.IsDigit)||value.Skip(1).Any(c=>char.IsUpper(c)||!char.IsLetter(c)&&c!='-'),ends=left.IndexOfAny(['.','!','?'])>=0||m.Index+m.Length==text.Length;
   bool word=m.Groups[1].Value.StartsWith("chave",StringComparison.OrdinalIgnoreCase)||ordinary.Contains(value); // "a chave é paciência"
   return code||ends&&!word?m.Groups[1].Value+m.Groups[2].Value+Hidden+left:m.Value;
  });
  foreach(var (find,say) in kinds.Skip(2))text=find.Replace(text,say);
  // A long mix of small and capital letters and digits is not a word.
  return Regex.Replace(text,@"[A-Za-z0-9+_=-]{20,}",m=>m.Value.Any(char.IsDigit)&&m.Value.Any(char.IsUpper)&&m.Value.Any(char.IsLower)?"uma chave":m.Value);
 }
}

// Plays one sentence and can be stopped in the middle of it.
internal static class Loudspeaker
{
 [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr handle,int device,ref Microphone.Format format,IntPtr callback,IntPtr instance,int flags);
 [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr handle,IntPtr header,int size);
 [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr handle,IntPtr header,int size);
 [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr handle,IntPtr header,int size);
 [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr handle);
 [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr handle);
 internal static Task Play(byte[] pcm,int rate,CancellationToken stop)=>Task.Run(()=>{
  using var done=new AutoResetEvent(false);int size=Marshal.SizeOf<Microphone.Header>(),length=pcm.Length&~1;
  var format=new Microphone.Format{Tag=1,Channels=1,Rate=rate,BytesPerSecond=rate*2,Align=2,Bits=16};
  if(waveOutOpen(out var handle,-1,ref format,done.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x50000)!=0)throw new IOException("O alto-falante não abriu.");
  var header=Marshal.AllocHGlobal(size+length);
  try{
   Marshal.Copy(pcm,0,header+size,length);Marshal.StructureToPtr(new Microphone.Header{Data=header+size,Length=length},header,false);
   waveOutPrepareHeader(handle,header,size);if(waveOutWrite(handle,header,size)!=0)throw new IOException("O alto-falante não tocou a resposta.");
   while((Marshal.PtrToStructure<Microphone.Header>(header).Flags&1)==0&&!stop.IsCancellationRequested)WaitHandle.WaitAny([done,stop.WaitHandle],500);
  }finally{waveOutReset(handle);waveOutUnprepareHeader(handle,header,size);waveOutClose(handle);Marshal.FreeHGlobal(header);}
 },CancellationToken.None);
}

// Reading the answers aloud, with the natural voice that runs on this computer.
public partial class MainWindow
{
 int readingNow; // speeches still being read aloud
 readonly List<string> readAloud=[]; // in the window tests nothing is played
 // Each sentence is prepared while the one before it plays.
 CancellationTokenSource? readingStop,readingFailed;Task readingFetch=Task.CompletedTask,readingPlay=Task.CompletedTask;int readingLeft;string readingProblem="";
 LocalVoice? localVoice;LocalVoice Local=>localVoice??=new(LocalVoiceModel.Folder);
 // Until the voice is downloaded, the answers are only on the screen.
 static bool CanRead=>LocalVoice.Stand is not null||LocalVoiceModel.Ready;
 string LocalName=>LocalVoice.Voices.Any(v=>v.Id==S(voice,"localVoice"))?S(voice,"localVoice"):LocalVoice.First;
 double ReadingSpeed=>int.TryParse(S(voice,"rate"),out var rate)?rate switch{<0=>.85,0=>1,<3=>1.1,_=>1.2}:1;
 // Reading aloud would reach the microphone and could call the app by itself.
 void Speak(string text,bool after=false,string speaker="")
 {
  text=Aloud.Safe(text);if(text.Length>900)text=text[..900]+"… O resto está na conversa.";if(!after)Hush();if(!CanRead)return;
  var stop=readingStop??=new();readingNow++;readingLeft++;if(ears is not null)ears.Deaf=true;
  var overrideVoice=speaker==""?null:Rows(catalog,"bots").FirstOrDefault(b=>S(b,"id")==speaker);
  var name=S(overrideVoice,"localVoice");if(!LocalVoice.Voices.Any(v=>v.Id==name))name=LocalName;
  double speed=S(overrideVoice,"rate") switch{"slow"=>.85,"normal"=>1,"fast"=>1.1,"faster"=>1.2,_=>ReadingSpeed};
  var sound=FetchReading(readingFetch,text,stop,name,speed);readingFetch=sound;readingPlay=PlayReading(readingPlay,sound,text,stop);
 }
 // The next reading starts with the new voice or speed.
 void ChangeReader(string key,JsonNode? value){SaveVoice(key,value);readingProblem="";Hush();}
 void Hush()
 {
  if(readingStop is {} stop){readingStop=null;stop.Cancel();readingNow=Math.Max(0,readingNow-readingLeft);readingLeft=0;}
  if(ears is not null)ears.Deaf=false;
 }
 // After a failure the rest of this reading stays on the screen. The next one tries again.
 async Task<byte[]?> FetchReading(Task before,string text,CancellationTokenSource stop,string name,double speed)
 {
  await before;if(stop.IsCancellationRequested||readingFailed==stop)return null;
  try{var sound=await Local.Read(text,name,speed,S(voice,"localEffect"),stop.Token);readingProblem="";return sound;}
  catch(OperationCanceledException){return null;}catch(Exception e)when(e is IOException or ObjectDisposedException){readingFailed=stop;readingProblem=e.Message;return null;}
 }
 async Task PlayReading(Task before,Task<byte[]?> fetched,string text,CancellationTokenSource stop)
 {
  await before;var sound=await fetched;if(stop.IsCancellationRequested)return;
  if(sound is not null&&Smoke)readAloud.Add(text);
  else if(sound is not null)try{_=Follow(sound,LocalVoice.Rate,stop.Token);await Loudspeaker.Play(sound,LocalVoice.Rate,stop.Token);}catch(IOException e){readingFailed=stop;readingProblem=e.Message;}
  if(stop.IsCancellationRequested)return;readingLeft--;readingNow=Math.Max(0,readingNow-1);if(readingNow==0&&ears is not null)ears.Deaf=false;
 }
}
