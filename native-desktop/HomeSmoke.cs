using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Talking from the dashboard happens in it: no island, a larger pet, and the words in the place of the request.
 async Task ExerciseHomeTalk(PetView ball)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject view)=>string.Join(" ",Descendants<TextBlock>(view).Where(b=>b.IsVisible).Select(b=>b.Text));
  async Task Until(Func<bool> ready,string message){for(int i=0;i<1000&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+Seen(page));}
  Button Named(string name)=>Descendants<Button>(page).First(b=>b.IsVisible&&AutomationProperties.GetName(b)==name);void Click(string name)=>Named(name).RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
  bool Writes()=>Descendants<TextBox>(page).Any(b=>b.IsVisible&&AutomationProperties.GetName(b)=="Pedido para Jarvis");
  atWindowInTest=true;voiceTalk=default;double size=ball.ActualWidth;var home=homeVoice!;Check(Writes()&&!VoiceOpen,"O início deveria esperar um pedido.");
  try{
   Click("Pet de Jarvis: clique para falar");await Until(()=>home.Open&&Seen(home.View).Contains("Ouvindo…"),"O início não passou a ouvir.");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   Check(island is not {Open:true}&&!Writes()&&ball.ActualWidth>size*1.2&&homePanels!.Opacity<.5,$"O Alvis não ganhou destaque ao falar: {size} -> {ball.ActualWidth}");for(int i=0;i<30;i++){ShowLoudness(.8);await Task.Delay(25);}await Screenshot("--home-listening-screenshot");
   // Esc gives the page back as it was.
   page.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,System.Windows.Input.Key.A){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});Check(home.Open,"Uma tecla qualquer encerrou a fala.");
   Named("Cancelar").RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,System.Windows.Input.Key.Escape){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   await Until(()=>!home.Open&&Writes()&&Math.Abs(ball.ActualWidth-size)<1&&homePanels!.Opacity==1,"Esc não devolveu o início.");
   Click("Pet de Jarvis: clique para falar");await Until(()=>home.Open,"O pet não abriu a fala no início.");var asked=VoiceHeard("Hey, Jarvis, o que falta fazer hoje?",true);await Until(()=>Seen(home.View).Contains("Pensando…")&&Seen(home.View).Contains("O que falta fazer hoje?"),"O pedido não apareceu no início.");
   await Until(()=>Seen(home.View).Contains("Resposta de teste"),"A resposta não chegou ao início.");await asked;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);Check(island is not {Open:true},"A ilha apareceu durante a fala no início.");await Screenshot("--home-answer-screenshot");
   // Leaving the page in the middle takes the answer along, on the island. Coming back later finds the page ready.
   await InvokeNavigation("Biblioteca");await Until(()=>!home.Open&&island is {Open:true,Resting:true}&&Seen((DependencyObject)island.Content).Contains("Resposta de teste"),"A resposta não seguiu para a ilha ao sair do início.");await Screenshot("--home-moved-screenshot",(FrameworkElement)island!.Content);
   voiceStep++;island.Leave();await Until(()=>!island.IsVisible,"A ilha não saiu.");await InvokeNavigation("Início");await Until(()=>operations==0&&homePanels?.ActualWidth>0&&Writes(),"O início não voltou.");
  }finally{atWindowInTest=null;voiceTalk=default;}
 }
 // What surrounds the request: the arrow only with something to send, files, who answers and how hard it thinks.
 async Task ExerciseHomeRequest(JsonNode writer)
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Pedido do início: "+message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  Button? Named(string name)=>Descendants<Button>(page).FirstOrDefault(b=>b.IsVisible&&AutomationProperties.GetName(b)==name);string Help(string name)=>AutomationProperties.GetHelpText(Named(name)!);
  TextBox Field()=>Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Pedido para Jarvis");
  await Idle();Check(Named("Enviar para Jarvis") is {IsEnabled:false}&&Named("Pedir para "+S(writer,"name")) is null&&homePlay is {IsVisible:true}&&Named("Ditar o pedido") is not null&&Named("Anexar arquivos") is not null,"os botões do campo vazio mudaram.");
  Check(Help("Modelo de quem responde").StartsWith("C"),"faltou dizer quem responde: "+Help("Modelo de quem responde"));
  var folder=Directory.CreateTempSubdirectory("alvis-inicio-").FullName;var note=System.IO.Path.Combine(folder,"pauta.txt");await File.WriteAllTextAsync(note,"Pauta de teste");
  try{
   AddHomeFiles([note]);Field().Text="Resuma a pauta";await Idle();
   Check(Named("Remover anexo pauta.txt") is not null&&Named("Enviar para Jarvis") is {IsEnabled:true},"o anexo ou a seta não apareceu.");
   PaintHomeNews([new JsonObject{["name"]="Escritor",["agent"]=S(writer,"id")}],[]);Check(homeState!.Text=="Escritor tem uma pergunta para você"&&Named(homeState.Text) is {IsHitTestVisible:true},"a pergunta do agente não abre a conversa.");
   PaintHomeNews([],[new JsonObject{["name"]="Escritor"},new JsonObject{["name"]="Revisor"}]);Check(homeState.Text=="Escritor e Revisor estão trabalhando agora."&&homeNews is null,"o que está acontecendo não aparece.");
   await Screenshot("--home-agent-screenshot");
   await Navigate("Biblioteca");await Navigate("Início");await Idle();Check(Field().Text=="Resuma a pauta"&&homeFiles.Count==1&&Named("Remover anexo pauta.txt") is not null,"trocar de tela perdeu o pedido.");
   homeFiles.Clear();Field().Text="";await Navigate("Início");await Idle();Check(Named("Modelo de quem responde") is not null,"o campo não voltou ao começo.");
  }finally{homeFiles.Clear();opusDraft="";Directory.Delete(folder,true);}
 }
 // The first page, and a task that goes to the agent named in writing.
 async Task ExerciseHome(string opus,JsonNode writer)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject view)=>string.Join(" ",Descendants<TextBlock>(view).Select(b=>string.Concat(b.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text))+" "+(b.Inlines.Count==0?b.Text:"")));
  async Task Until(Func<bool> ready,string message){for(int i=0;i<600&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message);}
  async Task Press(string name){await Until(()=>Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)==name),"Falta o botão "+name);await InvokeNativeButton(Descendants<Button>(page).First(b=>AutomationProperties.GetName(b)==name));}
  // The rail has every area in order, with its name when there is room, and the new ones open.
  Check(navigationButtons.Values.Select(AutomationProperties.GetName).SequenceEqual(["Seu Alvis","Dashboard","Agentes","Anotações","Cérebro","Dispositivos","Workflows","Tarefas","Ideias","Biblioteca","Criar um espaço"]),"A barra lateral mudou de ordem.");
  Check(areas[0].Icon=="mark"&&areas[1].Icon=="dashboard","A marca deve identificar Seu Alvis e o painel deve identificar o Dashboard.");
  await InvokeNavigation("Espaço");Check(Seen(page).Contains("O que você quer organizar?")&&Seen(page).Contains("Comece por uma sugestão"),"A área não abriu.");await Screenshot("--rail-screenshot");
  Check(railLine is {IsVisible:true,ActualWidth:1}&&railLine.ActualHeight==rail!.ActualHeight&&railLine.TranslatePoint(default,rail).X==56,"A barra lateral ficou sem contorno.");
  Check(((Grid)barLine!.Parent).Background.ToString()==rail.Background.ToString(),"A barra de cima e a lateral ficaram com tons diferentes.");
  bool Named()=>Seen(rail!).Contains("Biblioteca")&&Seen(rail!).Contains("Configurações");Check(!Named()&&rail!.ActualWidth==56,"A barra lateral não ficou só com os ícones.");
  var library=navigationButtons["Biblioteca"];Check(library.ToolTip?.ToString()=="Biblioteca"&&ToolTipService.GetPlacement(library)==System.Windows.Controls.Primitives.PlacementMode.Right&&ToolTipService.GetIsEnabled(library),"O nome da área não aparece ao lado do ícone.");
  var ring=Descendants<Button>(quotaRail!).First();Check(ring.ToolTip is UIElement card&&Seen(card).Contains("Uso")&&ToolTipService.GetPlacement(ring)==System.Windows.Controls.Primitives.PlacementMode.Right,"A cota não mostra o uso ao passar o cursor.");
  ring.ToolTip=null;var cardTip=new ToolTip{Content=QuotaCard("claude"),PlacementTarget=ring,Placement=System.Windows.Controls.Primitives.PlacementMode.Right,HorizontalOffset=8};cardTip.IsOpen=true;await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);await Screenshot("--rail-open-screenshot",cardTip);cardTip.IsOpen=false;UpdateQuotaRail();
  // The picture held during a change of area must show the screen as it is: not moved, not stretched.
  // A small mark away from the corner, like a centered page: a stretching picture would blow it up.
  {var kept=page.Content;var mark=new Border{Width=60,Height=30,Margin=new Thickness(220,140,0,0),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Background=System.Windows.Media.Brushes.OrangeRed};page.Content=new Grid{Background=System.Windows.Media.Brushes.White,Children={mark}};await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   var held=Snapshot() as Border??throw new IOException("A tela não gerou a imagem de espera.");var shot=(System.Windows.Media.Imaging.BitmapSource)((Image)held.Child).Source;
   var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(page);var at=mark.TranslatePoint(new Point(0,0),page);int w=shot.PixelWidth,h=shot.PixelHeight;var pixels=new byte[w*h*4];shot.CopyPixels(pixels,w*4,0);page.Content=kept;
   // OrangeRed is B=0,G=69,R=255: the mark must keep its 60×30 size and its place in the page.
   bool Orange(int x,int y){int i=(y*w+x)*4;return pixels[i]<40&&pixels[i+1]is>40 and<100&&pixels[i+2]>220;}
   int count=0;for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(Orange(x,y))count++;double expected=60*30*dpi.DpiScaleX*dpi.DpiScaleY;
   if(!Orange((int)((at.X+30)*dpi.DpiScaleX),(int)((at.Y+15)*dpi.DpiScaleY))||Orange((int)((at.X-10)*dpi.DpiScaleX),(int)((at.Y+15)*dpi.DpiScaleY))||Math.Abs(count-expected)>expected*.1){int first=0;while(first<w*h&&!Orange(first%w,first/w))first++;throw new IOException($"A imagem de espera não confere com a tela: a marca tem {count} pixels, e não {expected}, e começa em {first%w},{first/w}, e não em {at.X},{at.Y}.");}}
  if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal; // whoever is at the computer may have put the window away, and then the pet rests
  var here=S(CurrentProfile(),"name");await InvokeNavigation("Início");Check(route=="Início","O início não abriu.");await Until(()=>homePanels?.ActualWidth>0,"O painel não apareceu.");
  var shown=Seen(page);foreach(var part in new[]{Greeting(DateTime.Now,"Capitã"),"Peça algo, pergunte","Continuando “","Perfis e agentes",here,"perfil atual","Escritor","Cota restante","Claude","Codex","Pedidos por dia","em 14 dias","hoje","Últimas conversas","a pedido de Jarvis"})Check(shown.Contains(part),"Falta no início: "+part+" -> "+shown);
  Check(Descendants<Border>(page).Any(b=>AutomationProperties.GetName(b).Contains("pedido")&&AutomationProperties.GetName(b).Contains("Codex")),"O gráfico não mostra os pedidos de hoje.");
  PetView Hero()=>Descendants<PetView>(page).Single(p=>p.ActualWidth>150);
  var ball=Hero();
  Check(ball.Look==AssistantLook&&Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Pet de Jarvis: clique para falar"),"Falta o pet do Dashboard.");
  await Until(()=>ball.LastFrame>0,"O pet não foi desenhado.");
  voiceBars=new(Tone("Accent"),false);
  await Until(()=>ball.State==PetMood.Listening,"O pet não acompanhou a escuta.");
  await Screenshot("--home-voice-screenshot");voiceBars=null;
  await Until(()=>ball.State!=PetMood.Listening,"O pet não saiu da escuta.");
  await ExerciseHomeTalk(ball);ball=Hero();
  // The pet leads the page, over the request, and takes the size of the window.
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=700;Point At(FrameworkElement part)=>part.TranslatePoint(new Point(part.ActualWidth/2,part.ActualHeight/2),page);
  var field=Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Pedido para Jarvis");double size=ball.ActualWidth;Check(size*PetView.Outline>page.ActualHeight*.36,"O pet não tem destaque no início.");
  await Until(()=>At(field).Y-At(ball).Y>120&&Math.Abs(At(field).X-At(ball).X)<60,"O pet não está em cima do pedido.");await Screenshot("--home-narrow-screenshot");
  var tall=Height;Height=MinHeight;await Until(()=>ball.ActualWidth<size&&At(field).Y<page.ActualHeight,"O pedido não coube na janela baixa.");await Screenshot("--home-short-screenshot");
  var scroll=Descendants<ScrollViewer>(page).First(v=>v.Content is Border);scroll.ScrollToEnd();await Until(()=>ball.Away,"O pet não saiu da tela com a página.");double still=ball.LastFrame;await Task.Delay(200);Check(ball.LastFrame==still,"O pet continua sendo desenhada fora da tela.");
  scroll.ScrollToTop();await Until(()=>!ball.Away&&(ball.LastFrame>still||!SystemParameters.ClientAreaAnimation),"O pet não voltou com a página.");
  Height=tall;Width=wide;MinWidth=least;await Until(()=>ball.ActualWidth>=size,"O pet não voltou ao tamanho da janela.");
  var input=Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Pedido para Jarvis");input.Text="Revisa o texto :voice-named: com o Escritor";
  // The page is drawn again while the person writes, without losing the text.
  homeShown="";nextHome=DateTime.MinValue;await RefreshHome();Check(input.IsVisible&&opusDraft==input.Text,"A atualização apagou o pedido.");
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Screenshot("--home-screenshot");
  if(Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Nova conversa"))await Press("Nova conversa");
  await Press("Enviar para Jarvis");Check(opusDraft==""&&VoiceChat&&agent==opus,"O pedido não abriu a conversa com o agente principal.");
  await Until(()=>Seen(messages!).Contains("Tarefa enviada para Escritor"),"A tarefa com nome não foi passada sozinha: "+lastActionError+" "+Seen(messages!));Check(Descendants<TextBox>(messages!).Any(b=>b.Text=="Revise o texto da página.")&&!Seen(messages!).Contains("PARA:"),"A conversa mostrou a linha de envio.");await Screenshot("--home-chat-screenshot");
  await Navigate("Início");await Until(()=>Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Continuar a última conversa"),"As opções do pedido não voltaram.");
  Check(Seen(Descendants<Button>(page).First(b=>AutomationProperties.GetName(b)=="Continuar a última conversa")).Contains("Revisa o texto"),"A última conversa com o agente principal não apareceu.");
  // The next request goes on in it; a new one only when the person asks.
  Button Part(string name)=>Descendants<Button>(page).First(b=>AutomationProperties.GetName(b)==name);TextBox Wish()=>Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Pedido para Jarvis");
  var place=S((await Workspace("dashboard"))["assistant"],"project_id");
  async Task Settled(){for(int i=0;i<300;i++){var rows=Rows(await Workspace("chat",new{project=place,chat}),"turns").ToList();if(rows.Count>0&&!rows.Any(t=>Underway(S(t,"state"))))return;await Task.Delay(50);}throw new IOException("A resposta não terminou.");}
  Check(Seen(Part("Continuar a última conversa")).Contains("Continuando"),"O início não avisa que continua a conversa.");var lately=S((await Workspace("dashboard"))["assistant"],"continues");Check(lately!="","A conversa recente não foi oferecida.");
  Wish().Text="E depois?";await Press("Enviar para Jarvis");Check(chat==lately,"O pedido não continuou a última conversa.");await Settled();
  await Navigate("Início");await Until(()=>Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Nova conversa"),"Faltou Nova conversa.");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Screenshot("--home-continue-screenshot");
  await Press("Nova conversa");Check(!Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Nova conversa")&&!Seen(Part("Continuar a última conversa")).Contains("Continuando"),"Nova conversa não mudou o campo.");
  Wish().Text="Outro assunto";await Press("Enviar para Jarvis");Check(chat!=lately&&chat!="","O pedido não começou uma conversa nova.");await Settled();await Navigate("Início");
  await ExerciseHomeRequest(writer);
  await Press("Abrir Escritor");Check(route=="Agentes"&&agent==S(writer,"id"),"O agente não abriu pelo início.");
  await Navigate("Início");await Press("Abrir o perfil "+here);Check(route=="Agentes"&&messages is not null&&agent==S(writer,"id"),"O perfil não abriu no último agente.");
  await ExerciseTasks(writer);await ExerciseWorkflows(writer);await ExerciseIdeas(writer);await ExerciseLibrary(writer);
 }
}
