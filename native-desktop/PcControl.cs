using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
internal sealed record PcQuestion(string Who,string Ask,string Where,string Details,string Warning,bool Whole=false);

// Lets an agent use the programs of this computer. The questions are asked here, by the app, and never on the side of the agent:
// whoever reaches the pipe still needs the person to allow the request, and each action that may do harm.
internal sealed class PcControl:IDisposable
{
 // Once the request is allowed, this is what still asks. The names come without accents and in small letters.
 static readonly Regex risky=new(@"\b(exclu\w*|apag\w*|delet\w*|remov\w*|limp(ar|e)|format(ar|e)?|desinstal\w*|instal(ar|e)|envi(ar|e|a)|encaminhar|responder|compartilh\w*|convid\w*|post(ar|e)?|public(ar|que)|compr(ar|e)|pag(ar|ue)|pagamento|pedido|assin(ar|e)|inscrev\w*|finaliz\w*|conclu(ir|a)|confirm\w*|transfer\w*|pix|aceit\w*|concord\w*|permitir|autoriz\w*|conceder|redefin\w*|reinici\w*|deslig\w*|encerr\w*|sair|substituir|esvaziar|sim|ok|yes|erase|clear|uninstall|install|send|reply|forward|share|invite|publish|submit|subscribe|buy|pay|payment|purchase|order|checkout|empty|replace|accept|allow|grant|agree|reset|restart|shut ?down|sign ?out|log ?out)\b|\.(exe|msi|bat|cmd|ps1|vbs|js|reg|scr|lnk)\b",RegexOptions.CultureInvariant);
 // Enter in one of these only looks something up.
 static readonly Regex looksUp=new(@"\b(pesquis\w*|busc(a|ar|que)|procur(ar|e)|search|barra de endereco|address( and search)? bar)\b",RegexOptions.CultureInvariant);
 const string MayHarm="Esta ação pode enviar, apagar, comprar ou mudar algo.",NoAnswer="A pessoa não aprovou esta ação. Não tente de novo sem um novo pedido.",Stopped="A pessoa parou o controle do PC neste pedido. Não tente de novo.";
 internal readonly string Name="Alvis.Pc."+Guid.NewGuid().ToString("N");
 internal static TimeSpan Patience=TimeSpan.FromSeconds(120),Rest=TimeSpan.FromSeconds(15),Trust=TimeSpan.FromMinutes(10);
 readonly Func<PcQuestion,CancellationToken,Task<bool>> ask;readonly Action<string> tell;readonly Func<bool> free;
 readonly CancellationTokenSource life=new();readonly SemaphoreSlim turn=new(1);readonly object gate=new();
 readonly Dictionary<string,PcView> seen=new();readonly HashSet<string> stopped=new();
 // The requests the person allowed, with the last use of each, and the search field where the last text went.
 readonly Dictionary<string,DateTime> allowed=new();(string Run,IntPtr Window) search;
 CancellationTokenSource? current;string lastRun="";DateTime lastUse;bool watching;long quietUntil;
 // ask: a question to the person. tell: what the small notice says, or "" to close it. free: the person chose not to be asked.
 internal PcControl(Func<PcQuestion,CancellationToken,Task<bool>> ask,Action<string> tell,Func<bool> free){this.ask=ask;this.tell=tell;this.free=free;}
 internal void Start()=>_=Task.Run(Listen);
 public void Dispose(){life.Cancel();tell("");}

 async Task Listen()
 {
  while(!life.IsCancellationRequested){
   var pipe=new NamedPipeServerStream(Name,PipeDirection.InOut,NamedPipeServerStream.MaxAllowedServerInstances,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
   try{await pipe.WaitForConnectionAsync(life.Token);}catch(Exception e)when(e is IOException or OperationCanceledException){pipe.Dispose();continue;}
   _=Answer(pipe);
  }
 }
 async Task Answer(NamedPipeServerStream pipe)
 {
  using(pipe)using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(life.Token))try{
   var received=new MemoryStream();var block=new byte[8192];
   using(var late=CancellationTokenSource.CreateLinkedTokenSource(life.Token)){late.CancelAfter(10000);do{int read=await pipe.ReadAsync(block,late.Token);if(read==0)return;received.Write(block,0,read);if(received.Length>65536)return;}while(block.AsSpan().IndexOf((byte)'\n')<0&&received.GetBuffer().AsSpan(0,(int)received.Length).IndexOf((byte)'\n')<0);}
   var work=Task.Run(()=>Handle(JsonNode.Parse(Encoding.UTF8.GetString(received.ToArray())) as JsonObject??new(),cancel));
   // An empty line now and then: the agent's side checks whether it was stopped, and this side whether the other is still there.
   while(await Task.WhenAny(work,Task.Delay(400))!=work)try{await pipe.WriteAsync("\n"u8.ToArray());}catch(IOException){cancel.Cancel();}
   JsonObject reply;
   try{reply=new(){["ok"]=true,["result"]=await work};}
   catch(OperationCanceledException){reply=Failed(Stopped);}
   catch(PcRefusal e){reply=Failed(e.Message);}
   catch(Exception e){reply=Failed("Não consegui usar o PC: "+e.Message);}
   await pipe.WriteAsync(Encoding.UTF8.GetBytes(reply.ToJsonString()+"\n"));pipe.WaitForPipeDrain();
  }catch(Exception e)when(e is IOException or OperationCanceledException or ObjectDisposedException){}
 }
 static JsonObject Failed(string message)=>new(){["ok"]=false,["error"]=message};

 async Task<JsonObject> Handle(JsonObject request,CancellationTokenSource cancel)
 {
  string run=Text(request,"run",80);if(run=="")throw new PcRefusal("Pedido inválido.");
  await turn.WaitAsync(cancel.Token);
  try{
   lock(gate){if(stopped.Contains(run))throw new PcRefusal(Stopped);current=cancel;lastRun=run;lastUse=DateTime.UtcNow;if(!watching){watching=true;new Thread(Watch){IsBackground=true,Name="Alvis.PcStop"}.Start();}}
   tell("Alvis está usando o PC · Esc para parar");
   return await Act(request,run,cancel.Token);
  }finally{lock(gate){current=null;lastUse=DateTime.UtcNow;}turn.Release();}
 }
 async Task<JsonObject> Act(JsonObject request,string run,CancellationToken stop)
 {
  string op=Text(request,"op",20),who=PcHands.Clean(Text(request,"agent",60),40);if(who=="")who="Um agente";
  if(op=="screen"){
   int wait=Math.Clamp(Number(request,"wait")??0,0,5000);if(wait>0)await Task.Delay(wait,stop);
   string wanted=Text(request,"window",120);
   return await Outside(()=>{
    var found=PcHands.Find(wanted);
    if(found==IntPtr.Zero)throw new PcRefusal(wanted==""?"Não há nenhuma janela aberta.":$"Não encontrei a janela “{PcHands.Clean(wanted,60)}”. Abertas: {string.Join("; ",PcHands.Names())}.");
    var shown=Show(run,PcHands.Read(found));if(wanted=="")shown["open"]=new JsonArray([..PcHands.Names().Select(n=>(JsonNode)n)]);return shown;
   });
  }
  if(op=="open"){
   string target=Text(request,"target",2000);var site=PcHands.Site(target);var program=site is null?await Outside(()=>PcHands.Installed(target)):default;
   await Allow(new(who,site is null?$"Abrir {PcHands.Clean(program.Name,80)}":$"Abrir o site {new Uri(site).IdnHost}","",site??"",""),run,stop);
   return await Outside(()=>{var opened=PcHands.Open(site,program,stop);if(opened==IntPtr.Zero)throw new PcRefusal("O programa ainda não apareceu. Veja a tela em alguns segundos.");stop.WaitHandle.WaitOne(700);return Show(run,PcHands.Read(opened));});
  }
  PcView view;lock(gate)if(!seen.TryGetValue(run,out view!))throw new PcRefusal("Veja a tela antes, com pc.screen.");
  string where=$"{view.Title} · {view.Program}";PcItem? item=null;
  if(Number(request,"id") is int id)item=id>=1&&id<=view.Items.Count?view.Items[id-1]:throw new PcRefusal($"Não existe o item {id}. Veja a tela outra vez.");
  Action act;bool looking=search==(run,view.Window);search=default;
  switch(op){
   case "click":
    if(item is null)throw new PcRefusal("Informe o id do item.");
    bool twice=Flag(request,"double"),right=Flag(request,"right");
    await Allow(new(who,$"Clicar{(twice?" duas vezes":"")}{(right?" com o botão direito":"")} em “{item.Called}”",item.Kind+" · "+where,"",risky.IsMatch(PcHands.Plain(item.Name))?MayHarm:""),run,stop);
    act=()=>PcHands.Click(view,item,twice,right,stop);break;
   case "type":
    string text=Text(request,"text",2001).Replace("\r\n","\n");
    if(text=="")throw new PcRefusal("Informe o texto.");if(text.Length>2000)throw new PcRefusal("Digite no máximo 2000 caracteres por vez.");
    if(text.Any(c=>c!='\n'&&(char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)))throw new PcRefusal("O texto tem caracteres invisíveis.");
    if(item is not null&&!PcHands.Typed(item))throw new PcRefusal($"“{item.Called}” não é um campo de texto.");
    if(item?.Password==true)throw new PcRefusal("Este é um campo de senha. A pessoa precisa digitar.");
    bool lookup=item is not null&&looksUp.IsMatch(PcHands.Plain(item.Name));
    await Allow(new(who,item is null?"Digitar no campo selecionado":$"Digitar em “{item.Called}”",where,text.Replace("\n"," ↵\n"),text.Contains('\n')&&!(lookup&&text.IndexOf('\n')==text.Length-1)?"O texto inclui Enter, que pode enviar ou confirmar.":""),run,stop);
    act=()=>{PcHands.Type(view,item,text,stop);if(lookup)search=(run,view.Window);};break;
   case "press":
    var (codes,shown)=PcHands.Combination(Text(request,"keys",40));
    await Allow(new(who,"Pressionar "+shown,where,"",codes[^1] is 0x0D&&!(looking&&codes.Length==1)||codes[^1] is 0x20 or 0x2E or 0x73 or 0x57 or 0x51||codes.Contains(0x5B)?"Esta tecla pode enviar, apagar, confirmar ou fechar algo.":""),run,stop);
    act=()=>{if(codes.Contains(0x1B))Interlocked.Exchange(ref quietUntil,Environment.TickCount64+700);PcHands.Press(view,codes,stop);};break;
   case "scroll":
    bool up=Text(request,"direction",10)=="up";act=()=>PcHands.Scroll(view,up);break;
   default:throw new PcRefusal("Ação desconhecida.");
  }
  return await Outside(()=>{
   act();stop.WaitHandle.WaitOne(450);stop.ThrowIfCancellationRequested();
   // A click may open another window: what the person sees now is what the agent gets.
   return Show(run,PcHands.Read(PcHands.After(view.Window)));
  });
 }
 // One yes covers the rest of the request. What may do harm asks every time, and its yes is only for itself.
 async Task Allow(PcQuestion question,string run,CancellationToken stop)
 {
  if(free()){tell(question.Ask+" · Esc para parar");return;}
  bool whole=question.Warning=="",known;lock(gate)known=allowed.TryGetValue(run,out var last)&&DateTime.UtcNow-last<Trust;
  if(known){lock(gate)allowed[run]=DateTime.UtcNow;if(whole){tell(question.Ask+" · Esc para parar");return;}}
  using var late=CancellationTokenSource.CreateLinkedTokenSource(stop);late.CancelAfter(Patience);bool yes;
  try{yes=await ask(question with{Whole=whole},late.Token);}catch(OperationCanceledException)when(!stop.IsCancellationRequested){yes=false;}
  stop.ThrowIfCancellationRequested();if(!yes)throw new PcRefusal(NoAnswer);
  if(whole)lock(gate){foreach(var old in allowed.Where(a=>DateTime.UtcNow-a.Value>Trust).Select(a=>a.Key).ToList())allowed.Remove(old);allowed[run]=DateTime.UtcNow;}
  tell("Alvis está usando o PC · Esc para parar");
 }
 JsonObject Show(string run,PcView view)
 {
  lock(gate){if(seen.Count>=20&&!seen.ContainsKey(run))seen.Remove(seen.Keys.First());seen[run]=view;}
  var items=view.Items.Select((item,n)=>(JsonNode)($"#{n+1} {item.Kind} “{item.Called}”"+(item.Value==""?"":$" = “{item.Value}”")+(item.Password?" (senha: só a pessoa digita)":"")+(item.Enabled?"":" (desativado)")));
  return new(){["window"]=view.Title,["program"]=view.Program,["items"]=new JsonArray([..items]),["text"]=new JsonArray([..view.Texts.Select(t=>(JsonNode)t)])};
 }
 // Reading another program can hang with it, so the agent does not wait forever. Screen positions are in real pixels.
 static async Task<T> Outside<T>(Func<T> work)
 {
  try{return await Task.Run(()=>{var before=SetThreadDpiAwarenessContext(-4);try{return work();}finally{if(before!=0)SetThreadDpiAwarenessContext(before);}}).WaitAsync(TimeSpan.FromSeconds(60));}
  catch(TimeoutException){throw new PcRefusal("O programa não respondeu.");}
 }

 // ---- stopping
 internal void Stop()
 {
  CancellationTokenSource? now;lock(gate){if(lastRun!=""){stopped.Add(lastRun);allowed.Remove(lastRun);}now=current;}
  tell("Parado");try{now?.Cancel();}catch(ObjectDisposedException){}
 }
 internal void Escape(){if(Environment.TickCount64>Interlocked.Read(ref quietUntil))Stop();}
 // Esc counts in any window, but only while an agent is using the computer.
 void Watch()
 {
  GetAsyncKeyState(0x1B);
  while(!life.IsCancellationRequested){
   Thread.Sleep(20);if((GetAsyncKeyState(0x1B)&0x8001)!=0)Escape();
   lock(gate)if(current is null&&(DateTime.UtcNow-lastUse>Rest||stopped.Contains(lastRun)&&DateTime.UtcNow-lastUse>TimeSpan.FromSeconds(2))){watching=false;break;}
  }
  tell("");
 }
 static string Text(JsonObject data,string key,int limit){var text=data[key] is JsonValue value&&value.TryGetValue<string>(out var found)?found:"";return text.Length<=limit?text:text[..limit];}
 static int? Number(JsonObject data,string key)=>data[key] is JsonValue value&&value.TryGetValue<int>(out var found)?found:null;
 static bool Flag(JsonObject data,string key)=>data[key] is JsonValue value&&value.TryGetValue<bool>(out var found)&&found;
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] static extern nint SetThreadDpiAwarenessContext(nint context);
}

public partial class MainWindow
{
 PcControl? pcControl;PcWindow? pcWindow;volatile bool pcFree;
 async Task ArrangePcControl(bool on)
 {
  if(on==(pcControl is not null))return;
  pcFree=Prefers("pc-free");
  if(!on){pcControl!.Dispose();pcControl=null;pcWindow?.Close();pcWindow=null;await Workspace("pc-control",new{pipe=""});return;}
  var window=pcWindow=new PcWindow{Away=Smoke};
  var control=new PcControl((question,stop)=>Dispatcher.InvokeAsync(()=>{VoiceStepsAside();return window.Ask(question,stop);}).Task.Unwrap(),text=>Dispatcher.BeginInvoke(()=>{if(text!="")VoiceStepsAside();if(pcWindow==window)window.Tell(text);}),()=>pcFree);
  window.Stopped+=control.Stop;
  try{await Workspace("pc-control",new{pipe=control.Name,free=pcFree});}catch{window.Close();pcWindow=null;control.Dispose();throw;}
  control.Start();pcControl=control;
 }
 async Task SavePcControl(bool on){await ArrangePcControl(on);SaveBehavior("pc-control",on);}
 async Task StartPcControl()
 {
  // Off: an address left by an app that was closed by force would only make the agents try.
  try{if(Prefers("pc-control"))await ArrangePcControl(true);else await Workspace("pc-control",new{pipe=""});}catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException){Warn("O controle do PC não ligou. Abra Configurações, Permissões, e ligue de novo.");}
 }
 async Task SavePcFree(bool on)
 {
  if(pcControl is {} control)await Workspace("pc-control",new{pipe=control.Name,free=on});
  SaveBehavior("pc-free",on);pcFree=on;
 }
 UIElement PcControlOption()
 {
  var ask=Option("Usar sem pedir confirmação",
   "O Alvis e os agentes clicam, digitam, enviam, apagam e compram sem perguntar. Um erro, ou um texto enganoso em um site, também passa sem pergunta. Esc continua parando, e senhas só você digita.",
   Prefers("pc-free"),SavePcFree);
  void Show(bool on)=>ask.Visibility=on?Visibility.Visible:Visibility.Collapsed;Show(Prefers("pc-control"));
  return Stack(PcControlSwitch(async on=>{await SavePcControl(on);Show(on);}),ask);
 }
 CheckBox PcControlSwitch(Func<bool,Task> change)=>Option("Permitir que o Alvis e os agentes usem os programas deste PC",
  "Eles veem os nomes dos botões e os textos das janelas abertas, e isso vai para o Claude ou o Codex. O Alvis pede sua aprovação uma vez por pedido, e de novo antes do que pode enviar, apagar ou comprar, a não ser que você escolha usar sem confirmação. Aperte Esc para parar. Vale só para pedidos feitos neste computador, com o Alvis aberto.",
  Prefers("pc-control"),change);

 // Stays over the other programs while an agent uses them, and never takes the keyboard from them.
 sealed class PcWindow:Window
 {
  readonly ContentControl shown=new();TaskCompletionSource<bool>? waiting;internal bool Away;internal event Action? Stopped;
  internal PcWindow()
  {
   Style=null;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;Topmost=true;ShowInTaskbar=false;ShowActivated=false;Focusable=false;SizeToContent=SizeToContent.WidthAndHeight;
   Title="Alvis · controle do PC";FontFamily=new FontFamily(new Uri("pack://application:,,,/"),"./Fonts/#Inter Text");FontSize=14;UseLayoutRounding=true;Content=shown;
   SizeChanged+=(_,_)=>Arrange();
  }
  void Arrange(){var area=SystemParameters.WorkArea;Left=Away?-32000:area.Left+(area.Width-ActualWidth)/2;Top=area.Bottom-ActualHeight-18;}
  // While it only informs, clicks go through it to the program behind.
  void Through(bool on){var handle=new WindowInteropHelper(this).EnsureHandle();int style=GetWindowLong(handle,-20)|0x08000000|0x80;SetWindowLong(handle,-20,on?style|0x20:style&~0x20);}
  void Put(UIElement content,bool through){Foreground=Tone("Ink");shown.LayoutTransform=NativeTheme.Zoom;shown.Content=content;Through(through);if(!IsVisible)Show();Arrange();}
  internal void Tell(string text)
  {
   if(text==""){if(waiting is null)Hide();return;}if(waiting is not null&&text!="Parado")return;
   var note=Label(text,13,true);var pill=Card(note,"Surface",10,16);AutomationProperties.SetName(pill,text);AutomationProperties.SetLiveSetting(pill,AutomationLiveSetting.Polite);Put(pill,true);
  }
  internal async Task<bool> Ask(PcQuestion question,CancellationToken stop)
  {
   var answer=waiting=new(TaskCreationOptions.RunContinuationsAsynchronously);using var left=stop.Register(()=>answer.TrySetCanceled(stop));
   var body=Stack(Muted(question.Who+" quer:",12.5),Label(question.Ask,15,true));body.Width=420;
   if(question.Where!="")body.Children.Add(Muted(question.Where,12.5));
   if(question.Details!=""){var text=ReadableText(question.Details);text.MaxHeight=200;text.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;text.Margin=new Thickness(-2,8,0,0);AutomationProperties.SetName(text,"O que será usado");body.Children.Add(text);}
   if(question.Warning!=""){var care=Label(question.Warning,12.5,true);care.Foreground=Tone("Warn");care.TextWrapping=TextWrapping.Wrap;care.Margin=new Thickness(0,8,0,0);body.Children.Add(care);}
   if(question.Whole){var scope=Muted("Vale até o fim deste pedido. O que pode enviar, apagar ou comprar pergunta de novo.",12.5);scope.Margin=new Thickness(0,8,0,0);body.Children.Add(scope);}
   Button Choice(string name,Action act,bool primary=false){var b=new Button{Content=name,FontSize=13,Margin=new Thickness(0,0,8,0)};AutomationProperties.SetName(b,name);if(primary){b.Background=Tone("Primary");b.Foreground=Tone("PrimaryText");b.BorderThickness=new Thickness(0);}b.Click+=(_,_)=>act();return b;}
   var yes=Choice(question.Whole?"Permitir neste pedido":"Permitir só isto",()=>answer.TrySetResult(true),true);var row=Row(yes,Choice("Recusar",()=>answer.TrySetResult(false)),Choice("Parar (Esc)",()=>Stopped?.Invoke()));row.Margin=new Thickness(0,14,0,0);body.Children.Add(row);
   // It shows up without warning: a click that was already on its way must not allow anything.
   yes.IsEnabled=false;var ready=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};ready.Tick+=(_,_)=>{ready.Stop();yes.IsEnabled=true;};ready.Start();
   var card=Card(body,"Surface",18,14);AutomationProperties.SetName(card,$"{question.Who} quer: {question.Ask}. {question.Warning}");AutomationProperties.SetLiveSetting(card,AutomationLiveSetting.Assertive);Put(card,false);
   try{return await answer.Task;}finally{ready.Stop();if(waiting==answer){waiting=null;if(shown.Content==card)Hide();}}
  }
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
  [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window,int index,int value);
 }
}
