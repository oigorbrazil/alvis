using System.IO;
using System.IO.Pipes;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 // The real path from the pipe to the click, over a window of the test. What would move the mouse is only written down.
 async Task ExercisePcControl()
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Controle do PC: "+message);}
  await Navigate("Voz");await VoicePage("access");await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  var option=Descendants<CheckBox>(page).Single(b=>AutomationProperties.GetName(b)=="Permitir que o Alvis e os agentes usem os programas deste PC");
  Check(option.IsChecked==false&&pcControl is null,"deve vir desligado.");
  var sent=new List<string>();var typedText="";var (emit,letter,rest)=(PcHands.Emit,PcHands.Letter,PcControl.Rest);
  var secret=new PasswordBox{Width=200};AutomationProperties.SetName(secret,"Senha da conta");
  var field=new TextBox{Width=200,Text="antes"};AutomationProperties.SetName(field,"Mensagem");
  var search=new TextBox{Width=200};AutomationProperties.SetName(search,"Pesquisar músicas");
  var target=new Window{Title="Janela de teste do PC "+Environment.ProcessId,Width=320,Height=340,Left=0,Top=0,ShowActivated=false,ShowInTaskbar=false,
   Content=Stack(new Button{Content="Enviar mensagem"},new Button{Content="Abrir menu"},new Button{Content="Parado",IsEnabled=false},field,secret,new TextBlock{Text="O resultado é 42"},search)};
  async Task<JsonNode> Call(object request)
  {
   using var line=new NamedPipeClientStream(".",pcControl!.Name,PipeDirection.InOut,PipeOptions.Asynchronous);await line.ConnectAsync(5000);
   await line.WriteAsync(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(request)+"\n"));
   using var reader=new StreamReader(line);string? answer;do answer=await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));while(answer=="");return JsonNode.Parse(answer??"{}")!;
  }
  Button? Choice(string name)=>pcWindow is null||!pcWindow.IsVisible?null:Descendants<Button>(pcWindow).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  bool Asking()=>Choice("Recusar") is not null;const string Once="Permitir só isto",Whole="Permitir neste pedido";
  async Task<JsonNode> Quiet(object request,string message){var reply=await Call(request);Check(!Asking()&&S(reply,"ok")=="true",message+" "+reply.ToJsonString());return reply;}
  async Task<string> Decide(string name)
  {
   for(int i=0;i<200&&Choice(name) is null;i++)await Task.Delay(25);var button=Choice(name)??throw new IOException("Controle do PC: a pergunta não apareceu.");
   var asked=string.Join(" ",Descendants<TextBlock>(pcWindow!).Select(b=>b.Text).Concat(Descendants<TextBox>(pcWindow!).Select(b=>b.Text)));
   button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));return asked;
  }
  static string Items(JsonNode reply)=>string.Join("\n",Rows(reply["result"],"items").Select(i=>i.ToString()));
  static int Id(JsonNode reply,string name)=>Rows(reply["result"],"items").Select((i,n)=>(i.ToString(),n+1)).First(x=>x.Item1.Contains(name)).Item2;
  try{
   PcHands.Emit=(op,x,y,_)=>{lock(sent)sent.Add(op is 1?"move":op+":"+x);};PcHands.Letter=c=>{lock(sent)typedText+=c;};PcControl.Rest=TimeSpan.FromSeconds(60);
   await SavePcControl(true);Check(Prefers("pc-control"),"a escolha não foi guardada.");target.Show();await Task.Delay(300);
   var hidden=await Call(new{op="screen",run="a",agent="Ana",window=target.Title});Check(S(hidden,"ok")=="false","leu uma janela do próprio Alvis.");
   PcHands.OwnWindows=true;
   Check(S(await Call(new{op="click",run="a",id=1}),"error").Contains("Veja a tela"),"clicou sem ver a tela.");
   var screen=await Call(new{op="screen",run="a",agent="Ana",window="janela de teste"});var items=Items(screen);
   Check(items.Contains("botão “Enviar mensagem”")&&items.Contains("campo “Mensagem” = “antes”")&&items.Contains("“Parado” (desativado)")&&items.Contains("“Senha da conta” (senha"),"não leu a janela. "+screen.ToJsonString());
   Check(screen.ToJsonString().Contains("42"),"não leu o texto da janela.");Check(sent.Count==0&&!Asking(),"ler a tela não deve agir nem perguntar.");
   // Nothing happens before the answer, and the question warns about what may harm.
   var click=Call(new{op="click",run="a",agent="Ana",id=Id(screen,"Enviar mensagem")});await Task.Delay(700);Check(sent.Count==0,"clicou antes da aprovação.");
   Check(Descendants<TextBlock>(pcWindow!).Single(b=>b.Text.StartsWith("Clicar em")).Foreground.ToString()==Tone("Ink").ToString(),"a pergunta saiu em uma cor difícil de ler.");
   var asked=await Decide("Recusar");Check(asked.Contains("Ana quer:")&&asked.Contains("Clicar em “Enviar mensagem”")&&asked.Contains("pode enviar"),"a pergunta não explica o clique. "+asked);
   Check(S(await click,"error").Contains("não aprovou")&&sent.Count==0,"clicou sem aprovação.");
   click=Call(new{op="click",run="a",agent="Ana",id=Id(screen,"Enviar mensagem")});await Decide(Once);var after=await click;
   Check(S(after,"ok")=="true"&&sent.SequenceEqual(["move","2:0","3:0"])&&Items(after).Contains("Enviar mensagem"),"o clique aprovado não aconteceu. "+after.ToJsonString());sent.Clear();
   click=Call(new{op="click",run="a",id=Id(screen,"“Parado”")});asked=await Decide(Whole);Check(asked.Contains("até o fim deste pedido"),"a pergunta não diz até quando vale. "+asked);Check(S(await click,"error").Contains("desativado")&&sent.Count==0,"clicou em um botão desativado.");
   // Text: shown in full, with a warning for Enter, and never a password.
   var type=Call(new{op="type",run="a",text="olá\n",id=Id(screen,"“Mensagem”")});asked=await Decide(Once);Check(asked.Contains("olá ↵")&&asked.Contains("inclui Enter"),"a pergunta não mostra o texto. "+asked);
   Check(S(await type,"ok")=="true"&&typedText=="olá"&&sent.Contains("9:13"),"não digitou.");
   Check(S(await Call(new{op="type",run="a",text="x",id=Id(screen,"Senha da conta")}),"error").Contains("senha"),"aceitou digitar uma senha.");
   // One yes covers the rest of the request, except for what may do harm.
   await Quiet(new{op="press",run="a",keys="ctrl + s"},"perguntou de novo no mesmo pedido.");Check(string.Join(" ",sent).EndsWith("9:17 9:83 10:83 10:17"),"não apertou as teclas. "+string.Join(" ",sent));
   typedText="";await Quiet(new{op="type",run="a",text="jazz",id=Id(screen,"Pesquisar músicas")},"perguntou antes de digitar na busca.");await Quiet(new{op="press",run="a",keys="enter"},"perguntou antes de pesquisar.");Check(typedText=="jazz","não digitou na busca.");
   await Quiet(new{op="type",run="a",text="rock\n",id=Id(screen,"Pesquisar músicas")},"perguntou antes de pesquisar.");
   sent.Clear();click=Call(new{op="click",run="a",id=Id(screen,"Enviar mensagem")});await Decide("Recusar");Check(S(await click,"error").Contains("não aprovou")&&sent.Count==0,"clicou em Enviar sem perguntar.");
   await Quiet(new{op="type",run="a",text="oi",id=Id(screen,"“Mensagem”")},"perguntou antes de digitar.");var enter=Call(new{op="press",run="a",keys="enter"});await Decide("Recusar");Check(S(await enter,"error").Contains("não aprovou"),"apertou Enter fora da busca sem perguntar.");
   screen=await Call(new{op="screen",run="c",window="janela de teste"});
   // What changed while the person was thinking is not touched.
   sent.Clear();click=Call(new{op="click",run="c",id=Id(screen,"Abrir menu")});await Task.Delay(100);((StackPanel)target.Content).Children.RemoveAt(1);await Decide(Whole);Check(S(await click,"error").Contains("mudou de lugar")&&sent.Count==0,"clicou em algo que saiu da tela.");
   // Whoever chose not to be asked is not asked, not even for what may do harm. Passwords and Esc stay as they were.
   await SavePcFree(true);Check(Prefers("pc-free"),"a escolha de não confirmar não foi guardada.");
   await Navigate("Voz");await VoicePage("access");await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);var free=Descendants<CheckBox>(page).Single(b=>AutomationProperties.GetName(b)=="Usar sem pedir confirmação");
   Check(free.IsVisible&&free.IsChecked==true,"a opção de não confirmar não apareceu ligada.");free.BringIntoView();await Task.Delay(200);await Screenshot("--pc-free-screenshot");screen=await Call(new{op="screen",run="f",window="janela de teste"});
   sent.Clear();await Quiet(new{op="click",run="f",id=Id(screen,"Enviar mensagem")},"perguntou com a confirmação desligada.");Check(sent.Contains("2:0"),"não clicou sem confirmação.");
   await Quiet(new{op="press",run="f",keys="enter"},"perguntou antes do Enter com a confirmação desligada.");
   Check(S(await Call(new{op="type",run="f",text="x",id=Id(screen,"Senha da conta")}),"error").Contains("senha"),"digitou uma senha sem confirmação.");
   pcControl!.Escape();Check(S(await Call(new{op="screen",run="f",window="janela de teste"}),"error").Contains("parou"),"Esc não parou o pedido sem confirmação.");
   await SavePcFree(false);screen=await Call(new{op="screen",run="a",window="janela de teste"});
   // Esc ends the request for good, and only that one.
   sent.Clear();click=Call(new{op="click",run="a",id=Id(screen,"Enviar mensagem")});for(int i=0;i<200&&!Asking();i++)await Task.Delay(25);pcControl!.Escape();Check(S(await click,"error").Contains("parou")&&sent.Count==0,"Esc não parou.");
   Check(S(await Call(new{op="screen",run="a",window="janela de teste"}),"error").Contains("parou"),"o pedido parado continuou.");
   Check(S(await Call(new{op="screen",run="b",window="janela de teste"}),"ok")=="true","Esc parou também outro pedido.");
   PcControl.Patience=TimeSpan.FromMilliseconds(300);Check(S(await Call(new{op="click",run="b",id=1}),"error").Contains("não aprovou")&&sent.Count==0,"sem resposta, o clique deve ser recusado.");
   Check(PcHands.Site("example.com/a")=="https://example.com/a"&&PcHands.Site("file:///c:/x") is null&&PcHands.Site("calc.exe /x") is null&&PcHands.Site("https://a@b.com") is null,"aceitou um endereço que não é de site.");
   Check(PcHands.Called("Calculadora").Contains("calculator")&&PcHands.Called("Notepad").Contains("bloco de notas"),"não reconheceu o programa no outro idioma.");
   var name=pcControl.Name;await SavePcControl(false);Check(pcControl is null&&pcWindow is null&&!File.Exists(@"\\.\pipe\"+name),"desligar não fechou o canal.");
  }finally{
   PcHands.OwnWindows=false;(PcHands.Emit,PcHands.Letter,PcControl.Rest)=(emit,letter,rest);PcControl.Patience=TimeSpan.FromSeconds(120);target.Close();if(pcControl is not null)await SavePcControl(false);
  }
 }
}
