using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Alvis.Native;
// Decides when a person started and stopped talking, against the noise of the room.
internal sealed class SpeechGauge
{
 double noise=.004;
 internal bool Talking(double loudness)
 {
  bool talking=loudness>Math.Max(.007,noise*2.8);
  noise=loudness<noise?noise*.6+loudness*.4:talking?noise*1.004:noise*.95+loudness*.05;return talking;
 }
}

// Waits for “Hey, Alvis”, or the name the person gave it, and then keeps what is said until the person stops.
internal sealed class VoiceEars:IDisposable
{
 internal const int PastBlocks=25,QuietBlocks=12,PatienceBlocks=55,LongestBlocks=280;
 readonly object gate=new();readonly SpeechGauge gauge=new();readonly Queue<byte[]> past=new();
 readonly string name;readonly WakeWord? wake;readonly Func<float[],string,Task<string>> write;
 List<byte[]>? request;int talked,quiet,waited,attempt;bool announced,hadPast;
 internal volatile bool Deaf;
 internal volatile bool Held; // the key is down: a pause to think does not end the request
 int leaving; // blocks still on their way when the key went up
 internal event Action? Called,Cancelled;
 internal event Action<double>? Level;
 // The audio, whether anyone spoke after the call, and whether it should start with the call.
 internal event Action<float[],bool,bool>? Finished;
 internal VoiceEars(Func<float[],string,Task<string>> write,bool waits,string name=VoiceWords.Alvis)
 {
  this.write=write;this.name=name;if(!waits)return;
  wake=new(name);wake.Heard+=(_,confidence)=>{if(!Deaf&&confidence>=.3)Task.Run(()=>Consider(confidence>=.9));};
 }
 internal void Take(byte[] block)
 {
  if(Deaf){lock(gate){past.Clear();request=null;}return;}
  Action? after=null;double loudness=Sound.Loudness(block);
  lock(gate){
   bool talking=gauge.Talking(loudness);
   if(request is null){past.Enqueue(block);while(past.Count>PastBlocks)past.Dequeue();}
   else{
    request.Add(block);waited++;if(talking){talked++;quiet=0;}else quiet++;
    bool spoke=talked>=3;
    if(announced&&(leaving>0&&--leaving==0||!Held&&(spoke&&quiet>=QuietBlocks||!spoke&&waited>=PatienceBlocks)||waited>=LongestBlocks)){
     // Without a request after the call, the silence that follows is left out: it only invites invented words.
     var blocks=spoke?request:request.Take(request.Count-waited+5).ToList();var audio=Samples(blocks);bool called=hadPast;request=null;past.Clear();after=()=>Finished?.Invoke(audio,spoke,called);
    }
   }
  }
  wake?.Push(block);Level?.Invoke(loudness);after?.Invoke();
 }
 // Recording starts before the call is checked, so a request said in one breath is kept whole.
 // The usual hint contains the call, and Whisper wrote it over “Hey, all this…” and plain noise. So the
 // name also has to come out of a second reading, whose hint has no call in it.
 internal async Task Consider(bool certain)
 {
  float[] audio;int mine;
  lock(gate){if(request is not null)return;Open(true);mine=++attempt;audio=Samples(request!);}
  async Task<string> Read(string hint){try{return await write(audio,hint);}catch(Exception e)when(e is IOException or InvalidOperationException or WhisperModelLoadException){return"";}}
  if(!((certain||VoiceWords.Calls(await Read(""),name))&&VoiceWords.Names(await Read(VoiceWords.Alike(name)),name))){lock(gate)if(attempt==mine&&!announced)request=null;return;}
  lock(gate){if(request is null||attempt!=mine)return;announced=true;}Called?.Invoke();
 }
 void Open(bool withPast){request=withPast?[..past]:[];hadPast=withPast;past.Clear();talked=quiet=waited=leaving=0;announced=false;}
 internal void Begin(){lock(gate){Open(false);attempt++;announced=true;}Called?.Invoke();}
 // Held and let go: that is the end of the request. A tap leaves the end to the pause.
 internal void Release(bool ends){lock(gate){Held=false;if(ends&&request is not null)leaving=2;}}
 internal void Cancel(){lock(gate){request=null;attempt++;}Cancelled?.Invoke();}
 internal static float[] Samples(IReadOnlyCollection<byte[]> blocks)
 {
  var all=new float[blocks.Sum(b=>b.Length/2)];int at=0;foreach(var block in blocks)for(int i=0;i+1<block.Length;i+=2)all[at++]=BitConverter.ToInt16(block,i)/32768f;return all;
 }
 public void Dispose()=>wake?.Dispose();
}

internal static partial class VoiceWords
{
 [GeneratedRegex(@"\b(?:h?ey|h?ei|reia?|hi|oi|ok)[\s,.!?…-]*[aá]l+\s*v[ií]s+\b[\s,.!?:;…-]*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)] private static partial Regex Call();
 [GeneratedRegex(@"\b(?:h?ey|h?ei|rei|hi|oi|ok)\b[\s,.!?…-]*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)] private static partial Regex Greeting();
 internal const string Alvis="Alvis";
 // What can be said out loud of the name: letters and digits, in at most three words.
 internal static string Callable(string name){var words=Regex.Split(name,@"[^\p{L}\p{N}]+").Where(w=>w!="").Take(3).ToArray();return words.Length==0?Alvis:string.Join(' ',words);}
 // The transcription may write a name a little differently, or cut it in two.
 static (int At,int End)? Find(string text,string name)
 {
  if(Bare(name)=="alvis"){var call=Call().Match(text);return call.Success?(call.Index,call.Index+call.Length):null;}
  var wanted=Bare(name).Replace(" ","");int size=Bare(name).Split(' ').Length;
  foreach(Match hello in Greeting().Matches(text))for(int words=size;words<=size+1;words++){
   int from=hello.Index+hello.Length;var said=Regex.Match(text[from..],$@"^(?:[\w'’]+[\s,.!?:;…-]*){{{words}}}");
   if(!said.Success)continue;
   var heard=Bare(said.Value).Replace(" ","");
   // A customized assistant should not wake on the default name, even if it sounds similar.
   if(heard=="alvis"&&wanted!=heard)continue;
   if(Distance(heard,wanted)<=Math.Max(1,wanted.Length/3))return(hello.Index,from+said.Length);
  }
  return null;
 }
 // The name anywhere, however the transcription spelled it: “Ei, Alves”, “Realvis”.
 internal static bool Names(string text,string name=Alvis)
 {
  var words=Bare(text).Split(' ',StringSplitOptions.RemoveEmptyEntries);var wanted=Bare(name).Replace(" ","");
  if(wanted=="alvis")return Regex.IsMatch(string.Join(' ',words),@"al+ ?v[ie]s");
  for(int at=0;at<words.Length;at++)for(int size=1;size<=4&&at+size<=words.Length;size++){var heard=string.Concat(words.Skip(at).Take(size));if(heard!="alvis"&&Distance(heard,wanted)<=Math.Max(1,wanted.Length/3))return true;}
  return false;
 }
 internal static string Alike(string name)=>Bare(name)=="alvis"?"Alvis, Elvis, Alves, Davis":name;
 internal static bool Calls(string text,string name=Alvis)=>Find(text,name) is not null;
 // How the transcription may spell the providers.
 static readonly (string Provider,string Spelling)[] providers=[("claude","cl[oa]u?d[ei]?|cl[oó]di?"),("codex","c[oó]d[ei]x|c[oó]decs?|k[oó]dex|conex"),("agy","anti ?gr[aá]vit[yi]|anti ?gravidade")];
 const string Asking=@"(?:(?:eu\s+)?(?:quero|queria)\s+(?:que\s+)?|pergunt[ae]r?|p[ei]n?d[eai]r?|fal[ae]r?|mand[ae]r?|dig[ao]|diz|us[ae]r?|cham[ae]r?|com|par?a|pr[ao]|ao)";
 // “Pergunta pro Claude qual é…”, “Claude, qual é…”. A name alone needs the pause: it may be part of the request.
 internal static (string Key,string Request)? Addressed(string request,IEnumerable<(string Key,string Name)> agents)
 {
  var known=agents.Where(a=>a.Name.Trim()!="").OrderByDescending(a=>a.Name.Length).Select(a=>(a.Key,Regex.Escape(a.Name.Trim()))).Concat(providers.Select(p=>(p.Provider,p.Spelling)));
  foreach(var (key,name) in known){
   var found=Regex.Match(request,$@"^(?:{Asking}\s+(?:(?:par?a|pr[ao]|ao|com)\s+)?(?:[oa]\s+)?(?:agente\s+)?(?:{name})(?!\w)[\s,.:;!-]*|(?:{name})\s*[,.:!]+\s*)(?:(?:e|que|par?a|pra)\s+(?=\w))?",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   if(!found.Success)continue;var rest=request[found.Length..].Trim();return(key,rest==""?"":char.ToUpper(rest[0])+rest[1..]);
  }
  return null;
 }
 // “Abre o Chrome”, “consegue abrir o YouTube pra mim?”: only the name of what to open. With anything else to do, it is a request to the assistant.
 [GeneratedRegex(@"^(?:(?:por favor|então|oi)[\s,]+)*(?:(?:(?:você|tu)\s+)?(?:consegues?|podes?|poderia|dá\s+pra|quero|queria|preciso)\s+(?:que\s+(?:você|tu)\s+)?)?(?:me\s+)?(?:abr[eai]r?|inici[ae]r?|execut[ae]r?)\s+(?:par?a\s+mim\s+|pra\s+mim\s+)?(?:(?:[oa]s?|meu|minha|uma?)\s+)*(?:(?:programa|aplicativo|app|site)\s+(?:d[oae]\s+)?)?(?<name>.+?)(?:[\s,]+(?:pra\s+mim|para\s+mim|por\s+favor|agora|aí|aqui))*[\s.!?…]*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)] private static partial Regex Opening();
 internal static string? Opens(string request)
 {
  // Talk may come before it, as in “O controle do PC tá ligado. Tu consegue abrir o WhatsApp?”, but not a question or another request.
  var said=Regex.Split(request.Trim(),@"(?<=[.!?…])\s+");
  if(said[..^1].Any(s=>s.EndsWith('?')||Regex.IsMatch(s,@"\b(?:manda|compr|cliqu|envi|abr[aei]|coloqu|toqu|diz|diga|fal[ae]|escrev|salv|baix|respond|mostr|fa[zç]|cri[ae]|pesquis|procur|busc|fech|lembr|agend|não)",RegexOptions.IgnoreCase)))return null;
  var found=Opening().Match(said[^1]);if(!found.Success)return null;var name=found.Groups["name"].Value.Trim(' ',',','"','“','”');
  return name.Length is >1 and <=40&&name.Split(' ').Length<=4&&!Regex.IsMatch(name,@"[,;:]|\s(?:e|depois|pra|para|que|no|na|do|da)\s",RegexOptions.IgnoreCase)?name:null;
 }
 // “Abre o Chrome e pesquisa passagem pra Belém”, “procura jazz no YouTube”. Without a place, or with something else to do after it, the assistant answers.
 static readonly (string Said,string Name,string Address,string Browser)[] searchPlaces=[
  ("chrome|google chrome","Chrome","https://www.google.com/search?q=","chrome.exe"),("edge|microsoft edge","Edge","https://www.google.com/search?q=","msedge.exe"),("firefox","Firefox","https://www.google.com/search?q=","firefox.exe"),
  ("google|navegador","Google","https://www.google.com/search?q=",""),("youtube","YouTube","https://www.youtube.com/results?search_query=",""),("spotify","Spotify","https://open.spotify.com/search/",""),
  ("mercado livre","Mercado Livre","https://lista.mercadolivre.com.br/",""),("amazon","Amazon","https://www.amazon.com.br/s?k=",""),("google maps|maps|mapa","Google Maps","https://www.google.com/maps/search/","")];
 [GeneratedRegex(@"^(?:(?:por favor|então|oi)[\s,]+)*(?:(?:você\s+)?(?:consegue|pode|poderia|dá\s+pra|quero|queria|preciso)\s+(?:que\s+você\s+)?)?(?:me\s+)?(?:abr[eai]r?\s+(?:[oa]\s+|meu\s+)?(?<app>[\w ]{4,16}?)\s*(?:,|\se)\s+)?(?:pesquis[ae]r?|procur[ae]r?|busc[ae]r?)\s+(?:por\s+|sobre\s+)?(?<what>.+?)[\s.!?…]*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)] private static partial Regex Searching();
 internal static (string Name,string Address,string Browser)? Searches(string request)
 {
  var found=Searching().Match(request.Trim());if(!found.Success)return null;string app=found.Groups["app"].Value.Trim().ToLowerInvariant(),what=found.Groups["what"].Value.Trim(' ',',','"','“','”');
  foreach(var place in searchPlaces){
   var query=what;
   // Google without “abre” is a way to ask for the answer, not for the page.
   if(app!=""){if(!Regex.IsMatch(app,"^(?:"+place.Said+")$"))continue;}
   else{
    if(place.Address.EndsWith("/search?q="))continue;
    query=Regex.Replace(what,@"^n[oa]\s+(?:"+place.Said+@")\s+(?:por\s+|sobre\s+)?|\s+n[oa]\s+(?:"+place.Said+")$","",RegexOptions.IgnoreCase);if(query==what)continue;
   }
   if(query.Length is <2 or >120||Regex.IsMatch(query,@"(?:,|\s(?:e|depois))\s+(?:me\s|manda|compr|clic|envi|abr|coloc|toc|diz|diga|fal|escrev|salv|baix|respond|mostr|faz|cri)",RegexOptions.IgnoreCase))return null;
   return(place.Name,place.Address+Uri.EscapeDataString(query),place.Browser);
  }
  return null;
 }
 static string Bare(string text)=>Regex.Replace(string.Concat(text.Normalize(System.Text.NormalizationForm.FormD).Where(c=>System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.NonSpacingMark)).ToLowerInvariant(),@"[^\w]+"," ").Trim();
 internal static int Distance(string a,string b)
 {
  var row=Enumerable.Range(0,b.Length+1).ToArray();
  for(int i=1;i<=a.Length;i++){int corner=row[0];row[0]=i;for(int j=1;j<=b.Length;j++){int above=row[j];row[j]=Math.Min(Math.Min(row[j],row[j-1])+1,corner+(a[i-1]==b[j-1]?0:1));corner=above;}}return row[^1];
 }
 // Who the person chose: the key of the agent, "" for nobody, or null when it was not understood.
 internal static string? Pick(string said,IReadOnlyList<(string Key,string Name,string Provider)> team)
 {
  var heard=Bare(said);if(heard==""||team.Count==0)return null;
  var found=team.Where(a=>Bare(a.Name)!=""&&Regex.IsMatch(heard,$@"\b{Regex.Escape(Bare(a.Name))}\b")).ToList();
  // “Ana Clara” also holds “Ana”: the longest name is the one that was said.
  if(found.Count>1)found=found.Where(a=>!found.Any(b=>b.Key!=a.Key&&Bare(b.Name).Length>Bare(a.Name).Length&&Bare(b.Name).Contains(Bare(a.Name)))).ToList();
  if(found.Count==1)return found[0].Key;if(found.Count>1)return null;
  if(Regex.IsMatch(heard,@"^(?:nao|nenhum|ninguem|cancela|deixa|esquece|agora nao)\b"))return "";
  if(team.Count==1&&Regex.IsMatch(heard,@"^(?:sim|pode|isso|claro|manda|envia|ok|okay|certo|vai|beleza|confirm\w*|quero|por favor|com certeza|ele|ela)\b"))return team[0].Key;
  if(Regex.IsMatch(heard,@"\b(?:tanto faz|qualquer um|voce escolhe|pode escolher|voce decide)\b"))return team[0].Key; // the first is the one used last
  string[] places=["primeir[oa]","segund[oa]","terceir[oa]","quart[oa]","quint[oa]"];
  for(int i=0;i<Math.Min(places.Length,team.Count);i++)if(Regex.IsMatch(heard,$@"\b{places[i]}\b"))return team[i].Key;
  if(Regex.IsMatch(heard,@"\bultim[oa]\b"))return team[^1].Key;
  foreach(var (provider,spelling) in providers)if(Regex.IsMatch(said,$@"\b(?:{spelling})\b",RegexOptions.IgnoreCase)){var own=team.Where(a=>a.Provider==provider).ToList();return own.Count==1?own[0].Key:null;}
  // One or two letters off, as the transcription may write a name it does not know.
  var words=heard.Split(' ');(string Key,int Off)[] near=team.Select(a=>{
   var name=Bare(a.Name);int size=name.Split(' ').Length;if(name.Length<4)return(a.Key,99);
   int off=Enumerable.Range(0,Math.Max(0,words.Length-size+1)).Select(i=>Distance(name,string.Join(' ',words.Skip(i).Take(size)))).DefaultIfEmpty(99).Min();return(a.Key,off<=Math.Max(1,name.Length/4)?off:99);
  }).Where(x=>x.Item2<99).OrderBy(x=>x.Item2).ToArray();
  return near.Length==1||near.Length>1&&near[0].Off<near[1].Off?near[0].Key:null;
 }
 // Everyone the words still allow: a name that two profiles have, or the name of a profile.
 internal static List<string> Narrow(string said,IReadOnlyList<(string Key,string Name,string Profile)> team)
 {
  var heard=Bare(said);bool Has(string name)=>Bare(name)!=""&&Regex.IsMatch(heard,$@"\b{Regex.Escape(Bare(name))}\b");
  var named=team.Where(a=>Has(a.Name)).ToList();var place=team.Where(a=>Has(a.Profile)).ToList();var both=named.Intersect(place).ToList();
  return [..(both.Count>0?both:named.Count>0?named:place).Select(a=>a.Key)];
 }
 // Null when the call is not there: the recognizer woke up by mistake.
 internal static string? Request(string text,bool called,string name=Alvis)
 {
  text=Regex.Replace(text,@"\[[^\]]*\]|\([^)]*\)"," ");var found=Find(text,name);if(called&&found is null)return null;if(found is {} call&&(called||call.At<3))text=text[call.End..];
  text=Regex.Replace(text,@"\s+"," ").Trim();if(!text.Any(char.IsLetterOrDigit))return "";return char.ToUpper(text[0])+text[1..];
 }
}

// Turns speech into Portuguese text on this computer, in a process of its own that only lives while it is in use.
// Without free video memory the speech library ends the whole process it is in: here only the helper goes, and the small model goes on.
internal sealed class Transcriber(string small,string large):IDisposable
{
 // Names the model would not guess: without them, “abre o Chrome” comes out as an invented word.
 // With “Sim” in the hint, plain noise was written as a yes: the question is asked with the names alone.
 internal string Name=VoiceWords.Alvis;string Hint=>$"Hey, {Name}, abre o Chrome. Pergunta pro Claude. Pede pro Codex.";
 readonly SemaphoreSlim turn=new(1,1);Process? helper;bool card,warm,graphics;DateTime used,plain;bool disposed;
 internal async Task<string> Write(float[] audio,string names="")
 {
  if(audio.Length<Sound.Rate/4)return "";
  await turn.WaitAsync();
  try{
   ObjectDisposedException.ThrowIf(disposed,this);used=DateTime.UtcNow;var hint=names==""?Hint:$"Quem deve fazer: {names}?";
   // With the card full with another program, one sentence could take minutes. The processor answers instead, and for an hour.
   if(used>=plain)try{return await Ask(true,audio,hint);}catch(Exception e)when(e is TimeoutException or IOException or InvalidOperationException){plain=DateTime.UtcNow.AddHours(1);}
   return await Ask(false,audio,hint);
  }finally{used=DateTime.UtcNow;turn.Release();}
 }
 async Task<string> Ask(bool withCard,float[] audio,string hint)
 {
  try{
   if(helper is not {HasExited:false}||card!=withCard){
    Stop();var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
    foreach(var part in new[]{Hearing.Flag,small,withCard?large:"",withCard?"card":"plain"})start.ArgumentList.Add(part);
    helper=Process.Start(start)??throw new IOException("O reconhecimento de fala não abriu.");card=withCard;warm=false;
   }
   var process=helper;var asked=Task.Run(()=>{
    var to=new BinaryWriter(process.StandardInput.BaseStream);to.Write(hint);to.Write(audio.Length);to.Write(MemoryMarshal.AsBytes(audio.AsSpan()));to.Flush();
    var from=new BinaryReader(process.StandardOutput.BaseStream);return(ok:from.ReadBoolean(),card:from.ReadBoolean(),text:from.ReadString());
   });
   _=asked.ContinueWith(t=>t.Exception,TaskScheduler.Default);
   var said=await asked.WaitAsync(TimeSpan.FromSeconds(!withCard||warm&&!graphics?90:warm?6:15));
   if(!said.ok)throw new InvalidOperationException(said.text);graphics=said.card;warm=true;return said.text;
  }catch{Stop();throw;}
 }
 void Stop(){if(helper is null)return;try{helper.Kill();}catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}helper.Dispose();helper=null;}
 internal void Rest(){if(helper is null||DateTime.UtcNow-used<TimeSpan.FromMinutes(5)||!turn.Wait(0))return;try{Stop();}finally{turn.Release();}}
 public void Dispose(){if(disposed)return;disposed=true;_=Task.Run(async()=>{await turn.WaitAsync();Stop();turn.Release();});}
}

// The helper: reads one sentence at a time and writes its text back. It ends with the app, when its input closes.
internal static class Hearing
{
 internal const string Flag="--hear";
 internal static void Serve(string[] args)
 {
  int at=Array.IndexOf(args,Flag);string small=args[at+1],large=args[at+2];bool card=args[at+3]=="card";WhisperFactory? factory=null;bool graphics=false;
  var from=new BinaryReader(Console.OpenStandardInput());var to=new BinaryWriter(Console.OpenStandardOutput());
  try{
   while(true){
    var hint=from.ReadString();var audio=new float[from.ReadInt32()];from.BaseStream.ReadExactly(MemoryMarshal.AsBytes(audio.AsSpan()));bool ok=true;string text;
    try{if(factory is null)(factory,graphics)=Load(small,large,card);text=Read(factory,graphics,audio,hint).GetAwaiter().GetResult();}catch(Exception e)when(e is not EndOfStreamException){ok=false;text=e.Message;}
    to.Write(ok);to.Write(graphics);to.Write(text);to.Flush();
   }
  }catch(Exception e)when(e is EndOfStreamException or IOException){}
 }
 static async Task<string> Read(WhisperFactory factory,bool graphics,float[] audio,string hint)
 {
  // The whole window is the most accurate, and the graphics card takes about a second for it. The processor gets a shorter one.
  using var writer=factory.CreateBuilder().WithLanguage("pt").WithThreads(Math.Clamp(Environment.ProcessorCount/2,2,8)).WithPrompt(hint).WithNoContext().WithAudioContextSize(graphics?1500:Math.Min(1500,audio.Length/320+400)).Build();
  var text="";await foreach(var part in writer.ProcessAsync(audio))text+=part.Text;return text.Trim();
 }
 static (WhisperFactory,bool) Load(string small,string large,bool card)
 {
  // Installed as one file, the app unpacks its libraries into a folder that the package does not look in.
  foreach(var folder in (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries))if(Directory.Exists(Path.Combine(folder,"runtimes","win-x64"))){RuntimeOptions.LibraryPath=Path.Combine(folder,"whisper.dll");break;}
  RuntimeOptions.RuntimeLibraryOrder=card?[RuntimeLibrary.Vulkan,RuntimeLibrary.Cpu]:[RuntimeLibrary.Cpu];
  bool big=large!=""&&File.Exists(large);var made=WhisperFactory.FromPath(big?large:small);bool graphics=RuntimeOptions.LoadedLibrary==RuntimeLibrary.Vulkan;
  if(graphics||!big)return(made,graphics);made.Dispose();return(WhisperFactory.FromPath(small),false);
 }
}

internal static class VoiceModel
{
 internal const string Address="https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin",Signature="ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb";
 internal const long Size=190085487;
 internal static string File=Path.Combine(AppFolder.Home,"voice","ggml-small-q5_1.bin");
 internal static bool Ready=>new FileInfo(File) is {Exists:true,Length:Size};
 internal static Task Download(Action<double> progress,CancellationToken stop)=>ModelFile.Fetch(Address,File,Size,Signature,done=>progress((double)done/Size),stop);
 // Three times fewer wrong words than the small one, in the same test. It goes beside it.
 const string preciseAddress="https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin",preciseSignature="394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2";
 internal const long PreciseSize=574041195;
 internal static string PreciseFile=>Path.Combine(Path.GetDirectoryName(File)!,"ggml-large-v3-turbo-q5_0.bin");
 internal static bool PreciseReady=>new FileInfo(PreciseFile) is {Exists:true,Length:PreciseSize};
 internal static Task DownloadPrecise(Action<double> progress,CancellationToken stop)=>ModelFile.Fetch(preciseAddress,PreciseFile,PreciseSize,preciseSignature,done=>progress((double)done/PreciseSize),stop);
}
