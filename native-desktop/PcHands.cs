using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;

namespace Alvis.Native;

internal sealed record PcItem(string Name,string Kind,string Value,Rect Area,bool Password,bool Enabled)
{
 internal Point Middle=>new(Area.Left+Area.Width/2,Area.Top+Area.Height/2);
 internal string Called=>Name==""?Kind+" sem nome":Name;
}
internal sealed record PcView(IntPtr Window,string Title,string Program,List<PcItem> Items,List<string> Texts);
// Something that the agent can read and act on: never a crash of the app.
internal sealed class PcRefusal(string message):Exception(message);

// Reads the windows of other programs with the same service that screen readers use, and acts in them with a real mouse and keyboard.
// Idea from Open Ultron's Pilot (Apache 2.0, github.com/codeWithNitish01/OpenUltron); this code is written for Alvis.
internal static class PcHands
{
 const int MostItems=150,MostTexts=40;
 // The tests watch what would be sent instead of moving the person's mouse, and may point at a window of their own.
 internal static Action<int,int,int,int> Emit=RemoteInput.Windows;
 internal static Action<char> Letter=RemoteInput.Letter;
 internal static bool OwnWindows;

 static readonly Dictionary<int,string> kinds=new()
 {
  [ControlType.Button.Id]="botão",[ControlType.SplitButton.Id]="botão",[ControlType.Hyperlink.Id]="link",[ControlType.Edit.Id]="campo",[ControlType.ComboBox.Id]="lista de opções",
  [ControlType.CheckBox.Id]="caixa de seleção",[ControlType.RadioButton.Id]="opção",[ControlType.TabItem.Id]="aba",[ControlType.MenuItem.Id]="menu",[ControlType.ListItem.Id]="item",
  [ControlType.DataItem.Id]="item",[ControlType.TreeItem.Id]="item",[ControlType.Document.Id]="documento",[ControlType.Text.Id]="texto"
 };
 static readonly string[] typed=["campo","documento","lista de opções"];

 // ---- finding windows
 static int Owner(IntPtr window){GetWindowThreadProcessId(window,out int process);return process;}
 static string Title(IntPtr window){var text=new StringBuilder(300);GetWindowText(window,text,text.Capacity);return Clean(text.ToString(),120);}
 static string Class(IntPtr window){var text=new StringBuilder(80);GetClassName(window,text,text.Capacity);return text.ToString();}
 static string Program(IntPtr window){try{using var process=Process.GetProcessById(Owner(window));return process.ProcessName;}catch(Exception e)when(e is ArgumentException or InvalidOperationException or Win32Exception){return "";}}
 static bool Mine(IntPtr window)=>!OwnWindows&&Owner(window)==Environment.ProcessId;
 static bool Hidden(IntPtr window)=>!IsWindowVisible(window)||DwmGetWindowAttribute(window,14,out int cloaked,4)==0&&cloaked!=0;
 static List<IntPtr> Every(Func<IntPtr,bool> wanted){var found=new List<IntPtr>();EnumWindows((window,_)=>{if(wanted(window))found.Add(window);return true;},IntPtr.Zero);return found;}
 // From the front to the back. Alvis itself is never a target: an agent must not answer its own questions.
 internal static List<IntPtr> Windows()=>Every(w=>!Hidden(w)&&!Mine(w)&&GetWindowTextLength(w)>0&&(GetWindowLong(w,-20)&0x80)==0&&Class(w) is not ("Progman" or "Shell_TrayWnd"));
 internal static List<string> Names()=>[..Windows().Select(Title).Distinct().Take(12)];
 internal static string Plain(string text)=>string.Concat(text.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)).ToLowerInvariant().Trim();
 // The programs of Windows carry names in its language, which may not be the one the person speaks.
 static readonly string[][] sameProgram=[["calculadora","calculator"],["bloco de notas","notepad"],["configuracoes","settings"],["explorador de arquivos","file explorer"],["prompt de comando","command prompt"],["relogio","clock"],["fotos","photos"],["camera","camera"],["ferramenta de captura","snipping tool"],["loja","microsoft store"],["gerenciador de tarefas","task manager"],["painel de controle","control panel"],["calendario","calendar"],["mapas","maps"],["clima","weather"],["vs code","visual studio code"]];
 internal static string[] Called(string wanted)=>[wanted=Plain(wanted),..sameProgram.Where(names=>names.Contains(wanted)).SelectMany(names=>names).Where(name=>name!=wanted)];
 internal static IntPtr Find(string wanted)
 {
  var all=Windows();var names=Called(wanted);
  if(names[0]=="")return all.FirstOrDefault(w=>!IsIconic(w));
  int Match(IntPtr window){string title=Plain(Title(window)),program=Plain(Program(window));return names.Contains(title)?3:names.Contains(program)?2:names.Any(title.Contains)?1:0;}
  return all.Select(w=>(w,at:Match(w))).Where(x=>x.at>0).OrderByDescending(x=>x.at).FirstOrDefault().w;
 }
 // The window and what it opened on top of itself: menus, lists and dialogs.
 static List<IntPtr> Family(IntPtr window)
 {
  int process=Owner(window);var root=GetAncestor(window,3);bool shared=Class(window)=="ApplicationFrameWindow";
  return [window,..Every(w=>w!=window&&!Hidden(w)&&(GetAncestor(w,3)==root||!shared&&Owner(w)==process&&Class(w)=="#32768"))];
 }

 // ---- reading
 internal static string Clean(string? text,int limit)
 {
  // Names come from other programs: no line breaks and no invisible or direction marks in what the person approves.
  var line=string.Join(' ',string.Concat((text??"").Select(c=>char.IsControl(c)||CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.PrivateUse?' ':c)).Split(' ',StringSplitOptions.RemoveEmptyEntries));
  return line.Length<=limit?line:line[..(limit-1)].TrimEnd()+"…";
 }
 internal static PcView Read(IntPtr window)
 {
  var view=ReadOnce(window);
  // Browsers, and programs built on them, only describe their page after the first time someone asks.
  if(Class(window)=="Chrome_WidgetWin_1"&&view.Items.Count(i=>i.Kind!="documento")<12&&view.Texts.Count==0){Thread.Sleep(900);view=ReadOnce(window);}
  return view;
 }
 static PcView ReadOnce(IntPtr window)
 {
  if(window==IntPtr.Zero||!IsWindow(window))throw new PcRefusal("Esta janela não está mais aberta. Veja a tela outra vez.");
  var items=new List<PcItem>();var texts=new List<string>();
  var condition=new AndCondition(new PropertyCondition(AutomationElement.IsOffscreenProperty,false),
   new OrCondition([..kinds.Keys.Select(id=>(System.Windows.Automation.Condition)new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.LookupById(id)))]));
  var request=new CacheRequest{AutomationElementMode=AutomationElementMode.None,TreeFilter=Automation.RawViewCondition,TreeScope=TreeScope.Element};
  foreach(var property in new[]{AutomationElement.NameProperty,AutomationElement.ControlTypeProperty,AutomationElement.BoundingRectangleProperty,AutomationElement.IsPasswordProperty,AutomationElement.IsEnabledProperty,ValuePattern.ValueProperty})request.Add(property);
  foreach(var part in Family(window))try{
   var top=AutomationElement.FromHandle(part);AutomationElementCollection found;using(request.Activate())found=top.FindAll(TreeScope.Descendants,condition);
   foreach(AutomationElement element in found){
    var now=element.Cached;if(!kinds.TryGetValue(now.ControlType.Id,out var kind)||now.BoundingRectangle is {IsEmpty:true} or {Width:<2} or {Height:<2})continue;
    var name=Clean(now.Name,kind=="texto"?200:100);
    if(kind=="texto"){if(name.Any(char.IsLetterOrDigit)&&texts.Count<MostTexts&&!texts.Contains(name))texts.Add(name);continue;}
    if(items.Count>=MostItems||name==""&&!typed.Contains(kind))continue;
    var value=now.IsPassword||!typed.Contains(kind)?"":Clean(element.GetCachedPropertyValue(ValuePattern.ValueProperty) as string,300);
    items.Add(new(name,kind,value==name?"":value,now.BoundingRectangle,now.IsPassword,now.IsEnabled));
   }
  }catch(Exception e)when(e is ElementNotAvailableException or COMException){} // a menu that closes while it is read
  return new(window,Title(window),Program(window),items,texts);
 }
 // The same control in the window as it is now. The approval was for this name in this window, so a doubt means no.
 internal static PcItem Again(PcView seen,PcItem item)
 {
  var same=Read(seen.Window).Items.Where(i=>i.Name==item.Name&&i.Kind==item.Kind&&i.Password==item.Password).ToList();
  return same.FirstOrDefault(i=>Math.Abs(i.Middle.X-item.Middle.X)<=12&&Math.Abs(i.Middle.Y-item.Middle.Y)<=12)??(same.Count==1?same[0]:null)
   ??throw new PcRefusal($"“{item.Called}” mudou de lugar ou saiu da tela. Veja a tela outra vez.");
 }

 // ---- acting
 internal static bool Typed(PcItem item)=>typed.Contains(item.Kind);
 internal static IntPtr After(IntPtr window)=>IsWindow(window)&&!Hidden(window)&&(OwnWindows||InFront(window))?window:Find("");
 static bool InFront(IntPtr window){if(OwnWindows)return true;var front=GetForegroundWindow();return front==window||front!=IntPtr.Zero&&Family(window).Contains(front);}
 internal static void Front(IntPtr window)
 {
  if(OwnWindows)return;
  if(Mine(window))throw new PcRefusal("O Alvis não pode ser controlado por um agente.");
  if(IsIconic(window))ShowWindow(window,9);
  for(int attempt=0;attempt<2&&!InFront(window);attempt++){
   uint mine=GetCurrentThreadId(),front=GetWindowThreadProcessId(GetForegroundWindow(),out _);bool joined=attempt>0&&front!=mine&&AttachThreadInput(mine,front,true);
   try{RemoteInput.Touch();BringWindowToTop(window);SetForegroundWindow(window);}finally{if(joined)AttachThreadInput(mine,front,false);}
   for(int i=0;i<12&&!InFront(window);i++)Thread.Sleep(25);
  }
  if(!InFront(window))throw new PcRefusal("O Windows não deixou trazer esta janela para a frente.");
 }
 internal static void Click(PcView seen,PcItem item,bool twice,bool right,CancellationToken stop)
 {
  Front(seen.Window);item=Again(seen,item);if(!item.Enabled)throw new PcRefusal($"“{item.Called}” está desativado.");
  var at=new NativePoint{X=(int)item.Middle.X,Y=(int)item.Middle.Y};
  // Whatever is under the pointer gets the click, so it has to be this window.
  if(!OwnWindows&&!Family(seen.Window).Contains(GetAncestor(WindowFromPoint(at),2)))throw new PcRefusal($"Outra janela está sobre “{item.Called}”.");
  stop.ThrowIfCancellationRequested();Emit(1,at.X,at.Y,0);Thread.Sleep(40);int down=right?4:2;
  for(int i=0;i<(twice?2:1);i++){stop.ThrowIfCancellationRequested();Emit(down,0,0,0);Emit(down+1,0,0,0);Thread.Sleep(40);}
 }
 static void RefusePassword()
 {
  try{if(AutomationElement.FocusedElement is {} focused&&focused.Current.IsPassword)throw new PcRefusal("Este é um campo de senha. A pessoa precisa digitar.");}
  catch(Exception e)when(e is ElementNotAvailableException or COMException or InvalidOperationException){}
 }
 internal static void Type(PcView seen,PcItem? item,string text,CancellationToken stop)
 {
  if(item is null)Front(seen.Window);else{if(item.Password)throw new PcRefusal("Este é um campo de senha. A pessoa precisa digitar.");Click(seen,item,false,false,stop);Thread.Sleep(120);}
  RefusePassword();
  foreach(char c in text){
   stop.ThrowIfCancellationRequested();if(!InFront(seen.Window))throw new PcRefusal("Outra janela entrou na frente, e o texto parou no meio.");
   if(c=='\n'){Emit(9,0x0D,0,0);Emit(10,0x0D,0,0);}else Letter(c);
   Thread.Sleep(8);
  }
 }
 static readonly Dictionary<string,(int Code,string Shown)> keys=new()
 {
  ["ctrl"]=(0x11,"Ctrl"),["control"]=(0x11,"Ctrl"),["shift"]=(0x10,"Shift"),["alt"]=(0x12,"Alt"),["win"]=(0x5B,"Windows"),["enter"]=(0x0D,"Enter"),["return"]=(0x0D,"Enter"),["esc"]=(0x1B,"Esc"),["escape"]=(0x1B,"Esc"),
  ["tab"]=(9,"Tab"),["space"]=(0x20,"Espaço"),["espaco"]=(0x20,"Espaço"),["backspace"]=(8,"Backspace"),["delete"]=(0x2E,"Delete"),["del"]=(0x2E,"Delete"),["insert"]=(0x2D,"Insert"),
  ["up"]=(0x26,"↑"),["down"]=(0x28,"↓"),["left"]=(0x25,"←"),["right"]=(0x27,"→"),["pageup"]=(0x21,"Page Up"),["pagedown"]=(0x22,"Page Down"),["home"]=(0x24,"Home"),["end"]=(0x23,"End")
 };
 internal static (int[] Codes,string Shown) Combination(string text)
 {
  var parts=Plain(text).Replace(" ","").Split('+',StringSplitOptions.RemoveEmptyEntries);if(parts.Length is 0 or >4)throw new PcRefusal("Informe uma tecla ou combinação, como ctrl+s.");
  var found=parts.Select(part=>keys.TryGetValue(part,out var key)?key:part.Length==1&&char.IsAsciiLetterOrDigit(part[0])?(char.ToUpperInvariant(part[0]),part.ToUpperInvariant()):
   Regex.Match(part,"^f([1-9]|1[0-2])$") is {Success:true} f?(0x6F+int.Parse(f.Groups[1].Value),part.ToUpperInvariant()):throw new PcRefusal($"Tecla desconhecida: {Clean(part,20)}.")).ToArray();
  return([..found.Select(f=>f.Item1)],string.Join(" + ",found.Select(f=>f.Item2)));
 }
 internal static void Press(PcView seen,int[] codes,CancellationToken stop)
 {
  Front(seen.Window);stop.ThrowIfCancellationRequested();int held=0;
  try{foreach(int code in codes){Emit(9,code,0,0);held++;}}finally{while(held>0)Emit(10,codes[--held],0,0);}
 }
 // Scrolls without the mouse: the wheel over a list of options would change what is chosen.
 internal static void Scroll(PcView seen,bool up)
 {
  try{
   foreach(AutomationElement part in AutomationElement.FromHandle(seen.Window).FindAll(TreeScope.Subtree,new AndCondition(new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty,true),new PropertyCondition(ScrollPattern.VerticallyScrollableProperty,true),new PropertyCondition(AutomationElement.IsOffscreenProperty,false)))){
    ((ScrollPattern)part.GetCurrentPattern(ScrollPattern.Pattern)).ScrollVertical(up?ScrollAmount.LargeDecrement:ScrollAmount.LargeIncrement);return;
   }
  }catch(Exception e)when(e is ElementNotAvailableException or COMException or InvalidOperationException){}
  throw new PcRefusal("Não há o que rolar nesta janela.");
 }

 // ---- opening
 internal static string? Site(string text)=>Uri.TryCreate(Regex.IsMatch(text,@"^https?://",RegexOptions.IgnoreCase)?text:Regex.IsMatch(text,@"^[\w-]+(\.[\w-]+)+([/?#]\S*)?$")?"https://"+text:"",UriKind.Absolute,out var address)&&address.Scheme is "http" or "https"&&address!.UserInfo==""?address.AbsoluteUri:null;
 internal static List<(string Name,string Id)>? programs;
 // What the Start menu shows, and nothing else: never a path or a command line.
 static List<(string Name,string Id)> Programs()
 {
  if(programs is null){
   var found=new List<(string,string)>();
   var reader=new Thread(()=>{try{
    dynamic shell=Activator.CreateInstance(System.Type.GetTypeFromProgID("Shell.Application")!)!;foreach(dynamic item in shell.NameSpace("shell:AppsFolder").Items())found.Add(((string)item.Name,(string)item.Path));
   }catch(Exception e)when(e is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}});
   reader.SetApartmentState(ApartmentState.STA);reader.IsBackground=true;reader.Start();if(reader.Join(15000)&&found.Count>0)programs=found;else throw new PcRefusal("Não consegui ver a lista de programas do Windows.");
  }
  return programs;
 }
 // What the person asks for by name, to open at once: a program with that name, or a well-known site. Nothing close enough is nothing.
 static readonly (string Name,string Site)[] sites=[("youtube","www.youtube.com"),("google","www.google.com"),("navegador","www.google.com"),("gmail","mail.google.com"),("whatsapp","web.whatsapp.com"),("instagram","www.instagram.com"),("facebook","www.facebook.com"),("netflix","www.netflix.com"),("github","github.com"),("chatgpt","chatgpt.com"),("google drive","drive.google.com"),("google maps","maps.google.com"),("linkedin","www.linkedin.com"),("twitter","x.com"),("mercado livre","www.mercadolivre.com.br"),("wikipedia","pt.wikipedia.org")];
 internal static (string Name,string? Site,(string Name,string Id) Program)? Named(string wanted)
 {
  if(Site(wanted) is string address)return(wanted.Trim(),address,default);
  var names=Called(wanted);if(names[0].Length<2)return null;
  int Match(string name)
  {
   name=Plain(name);if(Regex.IsMatch(name,@"\b(?:uninstall|desinstalar|readme|help|ajuda|manual|documentation)\b"))return 0;if(names.Contains(name))return 3;
   if(names.Any(n=>n.Length>2&&$" {name} ".Contains($" {n} ")))return 2;
   return names[0].Length>4&&name.Split(' ').Append(name).Any(word=>word.Length>4&&VoiceWords.Distance(word,names[0])==1)?1:0; // as it was heard
  }
  var best=Programs().Select(p=>(p,at:Match(p.Name))).Where(x=>x.at>0).OrderByDescending(x=>x.at).ThenBy(x=>x.p.Name.Length).FirstOrDefault();
  if(best.at<3&&sites.FirstOrDefault(s=>s.Name==names[0]) is {Name:not null} known)return(wanted.Trim(),"https://"+known.Site,default);
  return best.at>0?(best.p.Name,null,best.p):null;
 }
 // In the browser that was said, or in the usual one when it is not installed.
 internal static void Launch(string address,string browser)
 {
  if(browser!="")try{Process.Start(new ProcessStartInfo(browser,address){UseShellExecute=true})?.Dispose();return;}catch(System.ComponentModel.Win32Exception){}
  Process.Start(new ProcessStartInfo(address){UseShellExecute=true})?.Dispose();
 }
 internal static void Launch(string? site,(string Name,string Id) program)
 {
  if(site is not null){Process.Start(new ProcessStartInfo(site){UseShellExecute=true})?.Dispose();return;}
  var start=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};start.ArgumentList.Add("shell:AppsFolder\\"+program.Id);Process.Start(start)?.Dispose();
 }
 internal static (string Name,string Id) Installed(string wanted)
 {
  var names=Called(wanted);int Match(string name){name=Plain(name);return names.Contains(name)?3:names.Any(name.StartsWith)?2:names.Any(name.Contains)?1:0;}
  var best=names[0]==""?default:Programs().Select(p=>(p,at:Match(p.Name))).Where(x=>x.at>0).OrderByDescending(x=>x.at).ThenBy(x=>x.p.Name.Length).FirstOrDefault().p;
  return best.Name is null?throw new PcRefusal($"Não encontrei “{Clean(wanted,60)}” no menu Iniciar."):best;
 }
 internal static IntPtr Open(string? site,(string Name,string Id) program,CancellationToken stop)
 {
  var before=Windows().ToHashSet();var front=GetForegroundWindow();stop.ThrowIfCancellationRequested();
  if(site is null&&Find(program.Name) is var open&&open!=IntPtr.Zero&&Plain(Title(open))==Plain(program.Name)){Front(open);return open;}
  Launch(site,program);
  for(int i=0;i<80;i++){
   stop.WaitHandle.WaitOne(100);stop.ThrowIfCancellationRequested();var now=GetForegroundWindow();
   if(Windows().FirstOrDefault(w=>!before.Contains(w)) is var added&&added!=IntPtr.Zero)return added;
   if(now!=front&&!Mine(now)&&GetWindowTextLength(now)>0&&i>5)return now;
  }
  return site is null?Find(program.Name):Find("");
 }

 [StructLayout(LayoutKind.Sequential)] struct NativePoint{public int X,Y;}
 delegate bool EachWindow(IntPtr window,IntPtr extra);
 [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each,IntPtr extra);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int process);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int size);
 [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr window);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder text,int size);
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
 [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
 [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int how);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
 [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr window);
 [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint which);
 [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativePoint point);
 [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from,uint to,bool join);
 [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window,int what,out int value,int size);
}
