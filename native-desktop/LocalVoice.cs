using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Alvis.Native;
// A file from a public address. The signature is checked once, before the file takes its final name.
internal static class ModelFile
{
 internal static async Task Fetch(string address,string file,long size,string signature,Action<long> progress,CancellationToken stop)
 {
  Directory.CreateDirectory(Path.GetDirectoryName(file)!);var draft=file+".part";
  try{
   using var client=new HttpClient{Timeout=Timeout.InfiniteTimeSpan};using var answer=await client.GetAsync(address,HttpCompletionOption.ResponseHeadersRead,stop);answer.EnsureSuccessStatusCode();
   using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
   await using(var from=await answer.Content.ReadAsStreamAsync(stop))await using(var to=File.Create(draft)){
    var part=new byte[1<<17];long done=0;
    while(true){
     using var patience=CancellationTokenSource.CreateLinkedTokenSource(stop);patience.CancelAfter(TimeSpan.FromSeconds(60));int read=await from.ReadAsync(part,patience.Token);if(read==0)break;
     await to.WriteAsync(part.AsMemory(0,read),stop);hash.AppendData(part,0,read);done+=read;if(done>size)break;progress(done);
    }
   }
   if(!Convert.ToHexString(hash.GetHashAndReset()).Equals(signature,StringComparison.OrdinalIgnoreCase))throw new IOException("O arquivo baixado não confere com o original. Tente de novo.");
   File.Move(draft,file,true);
  }catch(OperationCanceledException)when(!stop.IsCancellationRequested){throw new IOException("O download parou de responder. Tente de novo.");}
  catch(HttpRequestException){throw new IOException("Não foi possível baixar. Confira a internet e tente de novo.");}
  finally{try{File.Delete(draft);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}}
 }
}

// Supertonic 3, by Supertone (OpenRAIL-M). Each person downloads it from the authors' page: the app does not carry it.
internal static class LocalVoiceModel
{
 internal static string Address="https://huggingface.co/supertone-oss-archive/supertonic-3/resolve/aafc6e32416a594460b32413efc49d7fe4ce6d46/";
 internal static string Folder=Path.Combine(AppFolder.Home,"voice","supertonic-3");
 internal static (string Name,long Size,string Signature)[] Files=[
  ("onnx/duration_predictor.onnx",3700147,"c3eb91414d5ff8a7a239b7fe9e34e7e2bf8a8140d8375ffb14718b1c639325db"),("onnx/text_encoder.onnx",36416150,"c7befd5ea8c3119769e8a6c1486c4edc6a3bc8365c67621c881bbb774b9902ff"),
  ("onnx/vector_estimator.onnx",256534781,"883ac868ea0275ef0e991524dc64f16b3c0376efd7c320af6b53f5b780d7c61c"),("onnx/vocoder.onnx",101424195,"085de76dd8e8d5836d6ca66826601f615939218f90e519f70ee8a36ed2a4c4ba"),
  ("onnx/unicode_indexer.json",277676,"9bf7346e43883a81f8645c81224f786d43c5b57f3641f6e7671a7d6c493cb24f"),
  ("voice_styles/F1.json",292046,"bbdec6ee00231c2c742ad05483df5334cab3b52fda3ba38e6a07059c4563dbc2"),("voice_styles/F2.json",292423,"7c722c6a72707b1a77f035d67f0d1351ba187738e06f7683e8c72b1df3477fc6"),
  ("voice_styles/F3.json",290794,"12f6ef2573baa2defa1128069cb59f203e3ab67c92af77b42df8a0e3a2f7c6ab"),("voice_styles/F4.json",291808,"c2fa764c1225a76dfc3e2c73e8aa4f70d9ee48793860eb34c295fff01c2e032b"),
  ("voice_styles/F5.json",291479,"45966e73316415626cf41a7d1c6f3b4c70dbc1ba2bee5c1978ef0ce33244fc8d"),("voice_styles/M1.json",291748,"e35604687f5d23694b8e91593a93eec0e4eca6c0b02bb8ed69139ab2ea6b0a5b"),
  ("voice_styles/M2.json",292055,"b76cbf62bac707c710cf0ae5aba5e31eea1a6339a9734bfae33ab98499534a50"),("voice_styles/M3.json",290198,"ea1ac35ccb91b0d7ecad533a2fbd0eec10c91513d8951e3b25fbba99954e159b"),
  ("voice_styles/M4.json",291522,"ca8eefad4fcd989c9379032ff3e50738adc547eeb5e221b82593a6d7b3bac303"),("voice_styles/M5.json",291469,"dd22b92740314321f8ae11c5e87f8dd60d060f15dd3a632b5adf77f471f77af2")];
 static bool Here((string Name,long Size,string Signature) file)=>new FileInfo(Path.Combine(Folder,file.Name)) is {Exists:true} found&&found.Length==file.Size;
 internal static bool Ready=>Files.All(Here);
 // What already arrived stays: a new try goes on from the file that was missing.
 internal static async Task Download(Action<double> progress,CancellationToken stop)
 {
  double all=Files.Sum(f=>f.Size);long done=0;
  foreach(var file in Files){if(!Here(file))await ModelFile.Fetch(Address+file.Name,Path.Combine(Folder,file.Name),file.Size,file.Signature,part=>progress((done+part)/all),stop);done+=file.Size;progress(done/all);}
 }
}

// Turns text into speech on this computer. The steps follow the C# example of Supertonic, MIT, Copyright (c) 2025 Supertone Inc.
internal sealed class LocalVoice(string folder):IDisposable
{
 internal const int Rate=44100;const int Samples=512*6,Channels=24*6,Steps=8,Longest=300;
 sealed record Style(DenseTensor<float> Sound,DenseTensor<float> Pace);
 sealed class Engine:IDisposable
 {
  internal readonly InferenceSession Pace,Words,Sound,Wave;internal readonly long[] Letters;internal readonly Dictionary<string,Style> Styles=new();readonly List<InferenceSession> open=[];
  internal Engine(string folder)
  {
   OrtEnv.Instance().DisableTelemetryEvents();using var options=new SessionOptions{IntraOpNumThreads=Math.Clamp(Environment.ProcessorCount/2,2,8)};
   InferenceSession Load(string name){var made=new InferenceSession(Path.Combine(folder,"onnx",name),options);open.Add(made);return made;}
   try{Letters=JsonNode.Parse(File.ReadAllText(Path.Combine(folder,"onnx","unicode_indexer.json")))!.AsArray().Select(n=>(long)n!).ToArray();Pace=Load("duration_predictor.onnx");Words=Load("text_encoder.onnx");Sound=Load("vector_estimator.onnx");Wave=Load("vocoder.onnx");}catch{Dispose();throw;}
  }
  public void Dispose(){foreach(var one in open)one.Dispose();}
 }
 readonly SemaphoreSlim turn=new(1,1);Engine? engine;DateTime used;bool disposed;
 internal static readonly (string Id,string Name)[] Voices=[("M1","Alvis (padrão)"),("M2","Bento"),("M3","Caio"),("M4","Davi"),("M5","Otto, a mais grave"),("F1","Clara"),("F2","Helena"),("F3","Íris"),("F4","Lia"),("F5","Marina")];
 internal const string First="M1";
 internal static Func<string,string,double,string,byte[]>? Stand; // the window tests answer in its place
 async Task<T> Alone<T>(Func<Engine,T> work,CancellationToken stop)
 {
  await turn.WaitAsync(stop);
  try{
   ObjectDisposedException.ThrowIf(disposed,this);
   return await Task.Run(()=>{used=DateTime.UtcNow;return work(engine??=new(folder));},stop);
  }catch(Exception e)when(e is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or TypeInitializationException or System.Text.Json.JsonException or UnauthorizedAccessException or OutOfMemoryException){throw new IOException("A voz não funcionou neste computador. As respostas continuam na tela.",e);}
  finally{used=DateTime.UtcNow;turn.Release();}
 }
 // The model takes about a second to open: it can be ready before the answer comes.
 internal async Task Warm(){if(Stand is not null)return;try{await Alone(_=>true,default);}catch(Exception e)when(e is IOException or ObjectDisposedException){}}
 internal async Task<byte[]> Read(string text,string voice,double speed,string effect,CancellationToken stop)
 {
  text=SpokenNumbers.Spell(text);if(Stand is {} stand){await Task.Delay(10,stop);return stand(text,voice,speed,effect);}
  return await Alone(open=>{
   var style=open.Styles.TryGetValue(voice,out var known)?known:open.Styles[voice]=Dress(voice);var sound=new List<float>();
   foreach(var piece in Pieces(text)){if(sound.Count>0)sound.AddRange(new float[Rate/4]);sound.AddRange(Voice(open,piece,style,speed,stop));}
   var full=Metal(sound.ToArray(),effect=="forte"?1f:effect=="leve"?.5f:0);var pcm=new byte[full.Length*2];
   for(int i=0;i<full.Length;i++)BitConverter.TryWriteBytes(pcm.AsSpan(i*2),(short)(Math.Clamp(full[i],-1f,1f)*32767));return pcm;
  },stop);
 }
 Style Dress(string voice)
 {
  if(!Voices.Any(v=>v.Id==voice))throw new IOException("Esta voz não existe mais. Escolha outra.");var data=JsonNode.Parse(File.ReadAllText(Path.Combine(folder,"voice_styles",voice+".json")))!;
  static IEnumerable<float> Flat(JsonNode node)=>node is JsonArray list?list.SelectMany(n=>Flat(n!)):[(float)node];
  DenseTensor<float> Part(string key)=>new(Flat(data[key]!["data"]!).ToArray(),data[key]!["dims"]!.AsArray().Select(n=>(int)n!).ToArray());return new(Part("style_ttl"),Part("style_dp"));
 }
 // Sentences go together up to a size the model reads well. A longer one breaks at a comma or a space.
 internal static List<string> Pieces(string text)
 {
  var made=new List<string>();
  foreach(var whole in Regex.Split(text.Trim(),@"(?<=[.!?…])\s+|\s*\n\s*")){
   var left=whole.Trim();
   while(left.Length>Longest){int at=left.LastIndexOfAny([',',';',':'],Longest-1);if(at<Longest/3)at=left.LastIndexOf(' ',Longest-1);if(at<=0)at=Longest-1;made.Add(left[..(at+1)].Trim());left=left[(at+1)..].Trim();}
   if(left=="")continue;if(made.Count>0&&made[^1].Length+left.Length<Longest)made[^1]+=" "+left;else made.Add(left);
  }
  return made;
 }
 // Accents come apart from the letters, as the model learned them. What it does not know is left out.
 static long[] Codes(string text,long[] letters)
 {
  text=Regex.Replace(text,@"[–—‑]","-").Replace('“','"').Replace('”','"').Replace('‘','\'').Replace('’','\'').Replace('`','\'').Replace("@"," arroba ").Replace("&"," e ");
  text=Regex.Replace(Regex.Replace(text,@"[_\[\]|/\\#→←*•~<>]"," "),@"\s+(?=[,.!?;:])","");text=Regex.Replace(text,@"\s+"," ").Trim().Normalize(NormalizationForm.FormKD);
  if(!text.Any(char.IsLetterOrDigit))return [];if(!Regex.IsMatch(text,@"[.!?;:,'"")…]$"))text+=".";
  return [..$"<pt>{text}</pt>".Where(c=>c<letters.Length&&letters[c]>=0).Select(c=>letters[c])];
 }
 static float[] Voice(Engine open,string text,Style style,double speed,CancellationToken stop)
 {
  var codes=Codes(text,open.Letters);if(codes.Length==0)return [];
  static DenseTensor<float> Ones(int n){var made=new DenseTensor<float>(new[]{1,1,n});made.Fill(1);return made;}
  static NamedOnnxValue Named<T>(string name,Tensor<T> value)=>NamedOnnxValue.CreateFromTensor(name,value);
  static float[] Run(InferenceSession session,string output,params NamedOnnxValue[] inputs){using var result=session.Run(inputs,[output]);return result[0].AsTensor<float>().ToArray();}
  var ids=new DenseTensor<long>(codes,new[]{1,codes.Length});var mask=Ones(codes.Length);
  float seconds=Run(open.Pace,"duration",Named("text_ids",ids),Named("style_dp",style.Pace),Named("text_mask",mask))[0]/(float)(1.05*speed);
  using var words=open.Words.Run([Named("text_ids",ids),Named("style_ttl",style.Sound),Named("text_mask",mask)]);var meaning=words.First(o=>o.Name=="text_emb").AsTensor<float>();
  int wanted=(int)(seconds*Rate),length=Math.Max(1,(wanted+Samples-1)/Samples);int[] shape=[1,Channels,length];var latent=new float[Channels*length];
  for(int i=0;i<latent.Length;i++)latent[i]=(float)(Math.Sqrt(-2*Math.Log(1-Random.Shared.NextDouble()))*Math.Cos(2*Math.PI*Random.Shared.NextDouble()));
  for(int step=0;step<Steps;step++){
   stop.ThrowIfCancellationRequested();
   latent=Run(open.Sound,"denoised_latent",Named("noisy_latent",new DenseTensor<float>(latent,shape)),Named("text_emb",meaning),Named("style_ttl",style.Sound),Named("text_mask",mask),Named("latent_mask",Ones(length)),
    Named("total_step",new DenseTensor<float>(new[]{(float)Steps},new[]{1})),Named("current_step",new DenseTensor<float>(new[]{(float)step},new[]{1})));
  }
  stop.ThrowIfCancellationRequested();var wave=Run(open.Wave,"wav_tts",Named("latent",new DenseTensor<float>(latent,shape)));return wave.Length>wanted?wave[..wanted]:wave;
 }
 // A metallic ring, a second voice a little late, more bass and a light buzz, at the loudness it had. After the voice of Open Ultron (Apache 2.0).
 internal static float[] Metal(float[] x,float amount)
 {
  if(amount<=0||x.Length==0)return x;int ring=(int)(Rate*.0085),late=(int)(Rate*.021);var comb=new float[x.Length];var y=new float[x.Length];double a=1-Math.Exp(-2*Math.PI*260/Rate),once=0,low=0,before=0,after=0;
  for(int i=0;i<x.Length;i++){
   comb[i]=x[i]+(i>=ring?.5f*comb[i-ring]:0);once+=a*(x[i]-once);low+=a*(once-low);
   y[i]=(float)(x[i]+amount*(.32*comb[i]+.28*(i>=late?x[i-late]:0)+.55*low+.12*x[i]*Math.Sin(2*Math.PI*46*i/Rate)));before+=x[i]*x[i];after+=y[i]*y[i];
  }
  float level=after>0?(float)Math.Sqrt(before/after):1,top=y.Max(Math.Abs)*level;if(top>.98f)level*=.98f/top;for(int i=0;i<y.Length;i++)y[i]*=level;return y;
 }
 internal void Rest(){if(engine is null||DateTime.UtcNow-used<TimeSpan.FromMinutes(5)||!turn.Wait(0))return;try{engine?.Dispose();engine=null;}finally{turn.Release();}}
 public void Dispose(){if(disposed)return;disposed=true;_=Task.Run(async()=>{await turn.WaitAsync();engine?.Dispose();engine=null;turn.Release();});}
}
