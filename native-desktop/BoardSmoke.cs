using System.IO;
using Path=System.IO.Path;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Two boards from a model to the last block: edited, undone, run, approved, read, scheduled and removed.
 async Task ExerciseWorkflows(JsonNode writer)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Where(t=>t.IsVisible).Select(t=>t.Text));
  async Task Settle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+lastActionError+" "+status.Text);}
  async Task Press(string name,DependencyObject? place=null){await Until(()=>operations==0&&Descendants<Button>(place??page).Any(b=>b.IsEnabled&&b.IsVisible&&AutomationProperties.GetName(b)==name),"Falta o botão "+name);await InvokeNativeButton(Descendants<Button>(place??page).First(b=>b.IsEnabled&&b.IsVisible&&AutomationProperties.GetName(b)==name));await Until(()=>operations==0,"A ação não terminou: "+name);}
  async Task Kept(){await Until(()=>!FlowDirty&&flowSaving is null,"O quadro não foi salvo.");Check(flowProblem=="",flowProblem);}
  async Task Reach(string state){for(int i=0;i<400&&S(flowPage["run"],"state")!=state;i++){await RefreshFlow();await Task.Delay(30);}Check(S(flowPage["run"],"state")==state,$"O workflow não chegou em {state}: "+flowPage["run"]?.ToJsonString());await Settle();}
  string Named(string name)=>S(FlowNodes.Single(n=>FlowName(n)==name),"id");FrameworkElement Body(string name)=>flowBoard!.Blocks[Named(name)].Body;
  void Own()=>EditFlow(()=>{foreach(var node in FlowNodes.Where(n=>n["agent"] is not null))node["agent"]=S(writer,"id");});

  await InvokeNavigation("Automações");Check(flowBoard is null&&Seen(page).Contains("Rascunho com aprovação")&&!Seen(page).Contains("utomaç"),"A primeira tela de workflows não abriu: "+Seen(page));await Screenshot("--workflows-models-screenshot");
  await Press("Usar o modelo Rascunho com aprovação");Own();await Kept();Check(flowBoard!.Blocks.Count==6&&flowBoard.Links.Count==5&&Seen(page).Contains("Rascunho com aprovação"),"O modelo não montou o quadro.");
  await Until(()=>Seen(Body("Assunto")).Contains("Escreva o texto."),"O bloco incompleto não diz o que falta.");
  Descendants<TextBox>(Body("Assunto")).Single().Text="Frete grátis no Natal";await Kept();await Until(()=>!Seen(Body("Assunto")).Contains("Escreva o texto."),"O bloco completo ainda pede texto.");
  // Links, copies and steps back.
  int revision=flowRevision;JoinFlow(Named("Versão final"),Named("Escrever o rascunho"),"");Check(flowBoard.Links.Count==5&&status.Text.Contains("círculo"),"O quadro aceitou uma volta.");status.Text="";
  flowBoard.Choose(Named("Escrever o rascunho"));AddBlock(flowKinds.Single(k=>k.Kind=="output"));Check(flowBoard.Blocks.Count==7&&flowBoard.Links.Count==6,"O bloco novo não veio ligado ao escolhido.");
  CopyBlock(flowBoard.Selected);Check(flowBoard.Blocks.Count==8,"O bloco não foi duplicado.");RemoveBlock(flowBoard.Selected);await Press("Desfazer · Ctrl+Z");Check(flowBoard.Blocks.Count==8,"Desfazer não trouxe o bloco de volta.");
  for(int i=0;i<2;i++)await Press("Desfazer · Ctrl+Z");Check(flowBoard.Blocks.Count==6&&flowBoard.Links.Count==5,"Desfazer não voltou ao começo.");await Press("Refazer · Ctrl+Y");await Press("Desfazer · Ctrl+Z");
  CutFlow(flowBoard.Links[0]);Check(flowBoard.Links.Count==4,"A ligação não saiu.");StepFlow(flowPast,flowFuture);
  flowBoard.Choose(Named("Assunto"));double left=flowBoard.Blocks[Named("Assunto")].At.X;flowBoard.Focus();flowBoard.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Right){RoutedEvent=Keyboard.KeyDownEvent});Check(flowBoard.Blocks[Named("Assunto")].At.X==left+BoardView.Dot,"As setas não moveram o bloco.");
  // The same by hand: a block by its title, a link from its dot to a block and to an empty place, and the board itself.
  async Task Pull(UIElement from,Point start,Point end)
  {
   flowBoard.Pointer=start;from.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=Mouse.MouseDownEvent});flowBoard.Pointer=end;flowBoard.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,0){RoutedEvent=Mouse.PreviewMouseMoveEvent});
   flowBoard.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseUpEvent});await Settle();flowBoard.Pointer=null;
  }
  Point OnScreen(Point at)=>new(flowBoard.Place.Origin.X+at.X*flowBoard.Zoom,flowBoard.Place.Origin.Y+at.Y*flowBoard.Zoom);
  Ellipse Dot(Point at)=>Descendants<Ellipse>(flowBoard).Single(d=>d.Cursor==Cursors.Cross&&Math.Abs(Canvas.GetLeft(d)+11-at.X)<1&&Math.Abs(Canvas.GetTop(d)+15-at.Y)<1);
  flowBoard.ZoomTo(1);var topic=flowBoard.Blocks[Named("Assunto")];var was=topic.At;var grip=OnScreen(new(was.X+20,was.Y+8));await Pull(Descendants<DockPanel>(topic.Body).First(),grip,grip+new Vector(64,41));
  Check(flowBoard.Blocks[topic.Id].At==was+new Vector(60,40)&&Whole(FlowNode(topic.Id),"x")==(int)was.X+60,"O bloco não foi arrastado: "+flowBoard.Blocks[topic.Id].At);
  var draft=flowBoard.Blocks[Named("Escrever o rascunho")];var last=flowBoard.Blocks[Named("Versão final")];int links=flowBoard.Links.Count;await Pull(Dot(draft.Out("")),OnScreen(draft.Out("")),OnScreen(last.In+new Vector(60,30)));Check(flowBoard.Links.Count==links+1&&flowBoard.Links.Any(l=>l.From==draft.Id&&l.To==last.Id),"A ligação não foi feita com o mouse.");StepFlow(flowPast,flowFuture);
  (string,string) offered=("","");var drop=flowBoard.Dropped;flowBoard.Dropped=(from,branch,_)=>offered=(from,branch);draft=flowBoard.Blocks[draft.Id];await Pull(Dot(draft.Out("")),OnScreen(draft.Out("")),OnScreen(draft.Out("")+new Vector(30,600)));flowBoard.Dropped=drop;Check(offered==(draft.Id,"")&&flowBoard.Links.Count==links,"Soltar no vazio não ofereceu um bloco novo.");
  var origin=flowBoard.Place.Origin;await Pull(flowBoard,new(5,5),new(45,25));Check(flowBoard.Place.Origin==origin+new Vector(40,20)&&flowBoard.Selected==""&&Mouse.Captured is null,"O quadro não andou com o mouse.");
  flowBoard.ZoomTo(1.2);await Settle();Check(Seen(page).Contains("120%"),"O zoom não aparece.");await Press("Organizar os blocos");await Kept();Check(flowRevision>revision,"As mudanças não chegaram ao serviço.");

  // The run waits for the person, and the answer is read beside the board.
  NewNotices(await Workspace("activity"),new JsonObject(),out _); // what came before this board is already known
  await Press("Executar");await Reach("approval");Check(Seen(Body("Revisar")).Contains("Espera sua aprovação")&&Seen(Body("Escrever o rascunho")).Contains("Resposta de teste"),"O andamento não aparece nos blocos: "+Seen(flowBoard));
  var told=NewNotices(await Workspace("activity"),new JsonObject(),out _);Check(told.Any(n=>n.Kind=="questions"&&n.Text.Contains("O rascunho está bom")),"A aprovação não virou aviso.");Check(!told.Any(n=>n.Title=="Escritor"),"Um bloco terminado não é aviso.");
  flowBoard.Choose("");flowBoard.Fit();await Settle();await Screenshot("--workflows-approval-screenshot");
  await Press("Aprovar",Body("Revisar"));await Reach("done");Check(Seen(page).Contains("Concluído ·"),"O fim não aparece no alto.");
  await Press("Ler a resposta de Versão final");await Until(()=>flowSide!.IsVisible&&Seen(flowSide).Contains("Versão final")&&Descendants<Button>(flowSide).Any(b=>AutomationProperties.GetName(b)=="Abrir na conversa"),"A resposta não abriu ao lado.");await Settle();Check(flowBoard.TranslatePoint(new Point(flowBoard.Place.Origin.X+flowBoard.Blocks[Named("Versão final")].Area.Right*flowBoard.Zoom,0),page).X<=flowSide!.TranslatePoint(new Point(),page).X,"A resposta cobriu o próprio bloco.");await Screenshot("--workflows-result-screenshot");
  flowBoard.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Escape){RoutedEvent=Keyboard.KeyDownEvent});Check(!flowSide!.IsVisible,"Esc não fechou a resposta.");
  await RunFlow(Named("Versão final"),true);await Reach("done");Check(Seen(Body("Revisar")).Contains("Resposta anterior"),"O bloco sozinho devia usar a resposta anterior.");
  var runs=Rows(await Flow("runs",flowOpen),"runs").ToList();await OpenRun(S(runs[1],"id"));await Settle();Check(Seen(flowStrip).Contains("Voltar à última")&&Seen(Body("Revisar")).Contains("Concluído"),"A execução anterior não abriu.");await Press("Voltar à última");Check(flowOld=="","A última execução não voltou.");
  var first=flowOpen;

  // A decision made by an agent, on a schedule.
  ShowFlowModels();await Press("Usar o modelo Avisar só quando importa");Own();var ask=Descendants<TextBox>(Body("Precisa de mim?")).Single(b=>b.TemplatedParent is null);ask.Text="Há uma decisão minha para hoje? :answer-yes:";await Kept();
  Check(S(flowPage["workflow"],"schedule")=="Todo dia às 09:00"&&Seen(page).Contains("Agenda pausada"),"A agenda não começou pausada.");await Press("Ativar a agenda");await Until(()=>Seen(Body("Gatilho")).Contains("O agendador está desligado."),"O gatilho não avisou que o agendador está desligado.");await Press("Ligar o agendador",Body("Gatilho"));await Until(()=>Seen(Body("Gatilho")).Contains("Próxima:")&&Seen(page).Contains("Ativo"),"A agenda ativa não mostra a próxima vez: "+Seen(page));
  await Press("Executar");await Reach("done");Check(Seen(Body("Precisa de mim?")).Contains("Sim")&&NewNotices(await Workspace("activity"),new JsonObject(),out _).Any(n=>n.Title=="Avisar só quando importa"&&n.Text.Contains("Resposta de teste")),"O caminho do Sim não chegou ao aviso.");
  flowBoard!.Choose("");TidyFlow();await Kept();flowBoard.Fit();await Settle();await Screenshot("--workflows-screenshot");
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=760;await Settle();flowBoard.Fit();await Settle();await Screenshot("--workflows-narrow-screenshot");Width=wide;MinWidth=least;await Until(()=>Math.Abs(ActualWidth-wide)<2,"A janela não voltou ao tamanho.");
  await Navigate("Ideias");await InvokeNavigation("Automações");Check(flowBoard is not null&&S(flowPage["workflow"],"name")=="Avisar só quando importa","O quadro aberto por último não voltou.");
  await api.Call("/api/automations",new{action="stop-scheduler"});
  await Navigate("Ideias");foreach(var id in new[]{flowOpen,first})await Flow("remove",id);flowOpen="";
 }
}
