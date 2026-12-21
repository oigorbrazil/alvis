using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Alvis.Native;

public sealed partial class MainWindow
{
 // Every picture the window shows while something changes, at half size, with the moment each one appeared.
 async Task<List<(double At,BitmapSource Picture,double Moved)>> Film(Func<Task> change)
 {
  var film=new List<(double,BitmapSource,double)>();byte[]? last=null;var clock=Stopwatch.StartNew();
  void Frame(object? sender,EventArgs e)
  {
   int width=(int)(frame.ActualWidth/2),height=(int)(frame.ActualHeight/2);var shot=new RenderTargetBitmap(width,height,48,48,PixelFormats.Pbgra32);shot.Render(frame);
   var now=new byte[width*height*4];shot.CopyPixels(now,width*4,0);if(last is not null&&last.AsSpan().SequenceEqual(now))return;
   int moved=0;if(last is not null&&last.Length==now.Length)for(int i=0;i<now.Length;i+=4)if(Math.Abs(now[i]-last[i])+Math.Abs(now[i+1]-last[i+1])+Math.Abs(now[i+2]-last[i+2])>24)moved++;
   shot.Freeze();film.Add((clock.Elapsed.TotalMilliseconds,shot,last is null?0:100.0*moved/(width*height)));last=now;
  }
  frame.IsHitTestVisible=false; // the row that lights up under a resting mouse is not a change of screen
  CompositionTarget.Rendering+=Frame;
  try{await Task.Delay(120);film.Clear();clock.Restart();await change();await Calm();await Task.Delay(450);}finally{CompositionTarget.Rendering-=Frame;frame.IsHitTestVisible=true;}
  return film;
 }
 async Task Calm(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
 // Moving between areas and tabs, the screen never shows a moment with less than both the one that left and the one that came.
 async Task ExerciseScreen()
 {
  var report=new List<string>();var empty=new List<string>();
  async Task Look(string name,Func<Task> change)
  {
   await Calm();await Task.Delay(250);using var watch=new ScreenWatch(new System.Windows.Interop.WindowInteropHelper(this).Handle,RailWidth/ActualWidth,44/ActualHeight);
   await Task.Delay(90);await change();await Calm();await Task.Delay(350);var seen=watch.Seen();if(seen.Count<8)throw new IOException("A tela não foi lida.");
   int least=Math.Min(seen[0].Ink,seen[^1].Ink);var gap=seen.Where(s=>s.Ink<least*.6).ToList();
   report.Add($"{name}: {seen.Count} leituras, {seen[0].Ink} > {seen[^1].Ink}, menor {seen.Min(s=>s.Ink)}, vazio {gap.Count} ({(gap.Count==0?0:gap[^1].At-gap[0].At):0} ms)");if(gap.Count>0){empty.Add(report[^1]);if(Array.IndexOf(args,"--switch-film") is >=0 and var to)watch.Save(Path.Combine(args[to+1],"vazio.png"));}
  }
  for(int round=0;round<2;round++){
   await Look("Seu Alvis",()=>Navigate("Voz"));foreach(var (id,name) in voiceTabs)await Look("Aba "+name,()=>VoicePage(id));
   foreach(var name in new[]{"Início","Voz","Agentes","Anotações","Tarefas","Biblioteca","Automações","Ideias","Início"})await Look(name,()=>Navigate(name));
  }
  voiceTab="assistant";shownAreas.Remove("Voz");
  if(Array.IndexOf(args,"--switch-film") is >=0 and var at)File.WriteAllLines(Path.Combine(args[at+1],"tela.txt"),report);
  if(empty.Count>0)throw new IOException("A tela ficou vazia no meio da troca: "+string.Join(" | ",empty));
 }
 async Task ExerciseSwitching()
 {
  var here=new JsonObject{["workspace"]=workspace,["project"]=project,["agent"]=agent,["id"]=chat};
  await ExerciseScreen();
  var index=Array.IndexOf(args,"--switch-film");var folder=index>=0?args[index+1]:"";var report=new List<string>();
  string[] order=["Início","Agentes","Anotações","Second Brain","Computadores","Automações","Tarefas","Ideias","Biblioteca","Voz"];
  for(int round=1;round<=2;round++)foreach(var name in order){
   var film=await Film(()=>Navigate(name));
   report.Add($"{round} {name}: "+string.Join(" | ",film.Select(f=>$"{f.At:0} ms {f.Moved:0.0}%")));
   if(folder!=""&&round>1)for(int i=0;i<film.Count;i++){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(film[i].Picture));using var file=File.Create(Path.Combine(folder,$"{round}-{name}-{i:00}.png"));png.Save(file);}
   // Back in an area, the window changes once: no empty screen, no other colour, nothing that goes and returns.
   if(round>1&&(film.Count(f=>f.Moved>4)>1||film.Any(f=>f.Moved>60)))throw new IOException($"A tela piscou ao voltar para {name}: "+string.Join(" | ",film.Select(f=>$"{f.At:0} ms {f.Moved:0.0}%")));
  }
  async Task Change(string name,Func<Task> change)
  {
   var film=await Film(change);if(film.Count(f=>f.Moved>4)>1)throw new IOException($"A tela piscou em {name}: "+string.Join(" | ",film.Select(f=>$"{f.At:0} ms {f.Moved:0.0}%")));
   report.Add($"{name}: "+string.Join(" | ",film.Select(f=>$"{f.At:0} ms {f.Moved:0.0}%")));
   if(folder!="")for(int i=0;i<film.Count;i++){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(film[i].Picture));using var file=File.Create(Path.Combine(folder,$"{name}-{i:00}.png"));png.Save(file);}
  }
  await OpenFoundChat(here);await Calm();var first=chat;var others=Rows(projectData,"chats").Select(c=>S(c,"id")).Where(c=>c!=first).ToList();
  JsonObject Other(){var other=(JsonObject)here.DeepClone();other["id"]=others.FirstOrDefault()??first;return other;}
  await Change("conversa-outra",()=>Run(()=>OpenFoundChat(Other())));await Change("conversa-volta",()=>Run(()=>OpenFoundChat(here)));
  await Navigate("Tarefas");await Change("tarefas-conversa",()=>Run(()=>OpenFoundChat(here)));
  await Change("config-abrir",()=>Run(()=>OpenAppSettings("appearance")));foreach(var section in new[]{"notifications","shortcuts","accounts","limits","appearance"})await Change("config-"+section,()=>Run(()=>OpenAppSettings(section)));
  await Change("config-fechar",()=>Run(CloseAppSettings));
  if(folder!="")File.WriteAllLines(Path.Combine(folder,"filme.txt"),report);
  await OpenFoundChat(here);await Calm();
 }
}
