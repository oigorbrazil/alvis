using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// Workflows: one board at a time, saved by itself. WorkflowCards.cs draws each block, BoardView.cs moves and links them.
public partial class MainWindow
{
 record FlowKind(string Kind,string Name,string Icon,bool Takes,bool Gives,double Width,string About);
 // In the order of the add menu.
 static readonly FlowKind[] flowKinds=[new("trigger","Gatilho","zap",false,true,280,"Começa quando você quiser ou em um horário"),new("text","Texto","file",false,true,300,"Um texto fixo para os blocos seguintes"),
  new("agent","Agente","bot",true,true,330,"Um agente seu lê o que chegou e responde"),new("condition","Condição","branch",true,true,310,"Segue por Sim ou por Não"),new("approval","Aprovação","shield",true,true,300,"Espera você aprovar"),
  new("output","Saída","bell",true,false,290,"Avisa no Windows ou guarda no Cérebro"),new("note","Nota","pencil",false,false,240,"Um lembrete seu no quadro")];
 static readonly (string Id,string Title,string About,string Icon)[] flowModels=[("morning","Resumo da manhã","Um agente lê suas notas e pendências e avisa o que merece atenção.","bell"),("watch","Avisar só quando importa","O agente confere o projeto e só avisa se houver uma decisão para você.","branch"),
  ("weekly","Fechamento da semana","Na sexta, reúne o que foi decidido e guarda uma nota no Cérebro.","brain"),("draft","Rascunho com aprovação","O agente escreve, você aprova, e a versão final vai para o Cérebro.","shield")];
 static FlowKind KindOf(JsonNode? node)=>flowKinds.First(k=>k.Kind==S(node,"kind"));
 static string FlowName(JsonNode? node)=>S(node,"name")!=""?S(node,"name"):KindOf(node).Name;

 JsonNode flowList=new JsonObject(),flowPage=new JsonObject();JsonObject flowDoc=new(){["nodes"]=new JsonArray(),["edges"]=new JsonArray()};
 string flowOpen="",flowOld="",flowSeen="",flowTyping="",flowProblem="",flowResult="";int flowRevision,flowChange,flowKept;bool flowClock=true;DateTime flowTyped;
 readonly List<string> flowPast=[],flowFuture=[];readonly Dictionary<string,(double,Point)> flowPlaces=[];
 readonly DispatcherTimer flowTimer=new(){Interval=TimeSpan.FromMilliseconds(600)};Task? flowSaving;bool flowWatching;
 BoardView? flowBoard;ContentControl? flowTitle,flowTools,flowStrip;Border? flowSide,flowMake;Button? flowUndo,flowRedo,flowZoom;

 IEnumerable<JsonNode> FlowTeam=>Rows(flowPage["agents"] is null?flowList:flowPage,"agents");
 IEnumerable<JsonObject> FlowNodes=>Rows(flowDoc,"nodes").Cast<JsonObject>();
 JsonObject? FlowNode(string id)=>FlowNodes.FirstOrDefault(n=>S(n,"id")==id);
 JsonNode? FlowStep(string id)=>flowPage["run"]?["steps"]?[id];
 bool FlowDirty=>flowChange!=flowKept;
 bool FlowBusy=>flowOld==""&&S(flowPage["run"],"state") is "running" or "approval";
 Task<JsonNode> Flow(string operation,string id,JsonObject? extras=null){var call=extras??new();call["operation"]=operation;call["id"]=id;return Workspace("workflow",call);}
 static int Whole(JsonNode? node,string key)=>int.TryParse(S(node,key),out var value)?value:0;

 async Task WorkflowsPage()
 {
  // What could not be saved is still here, and comes before what the service has.
  if(FlowDirty)try{await SaveFlow();}catch(Exception e)when(Expected(e)){BuildFlow();return;}
  var data=await Workspace("workflows");if(route!="Automações")return;flowList=data;LearnCrew(Rows(data,"agents"));
  var last=flowOpen!=""?flowOpen:S(behavior,"workflow");var first=Rows(data,"workflows").FirstOrDefault(w=>S(w,"id")==last)??Rows(data,"workflows").FirstOrDefault();
  if(first is null){flowOpen="";ShowFlowModels();}else await OpenFlow(S(first,"id"));
 }
 async Task OpenFlowPage(string id){if(FlowDirty)await SaveFlow();flowOpen=id;await Navigate("Automações");}

 async Task OpenFlow(string id,string run="")
 {
  if(FlowDirty&&id!=flowOpen)await SaveFlow();
  TakeFlow(await Flow("open",id,new(){["run"]=run}),id,run);if(route!="Automações")return;BuildFlow();await ReadScheduler();
 }
 void TakeFlow(JsonNode data,string id,string run="")
 {
  if(id!=flowOpen){flowPast.Clear();flowFuture.Clear();flowResult="";}
  flowOpen=id;flowOld=run;flowPage=data;flowDoc=data["workflow"]!["doc"]!.DeepClone().AsObject();flowRevision=Whole(data["workflow"],"revision");flowTimer.Stop();flowKept=flowChange;flowProblem=flowTyping="";LearnCrew(FlowTeam);
  if(!Smoke&&S(behavior,"workflow")!=id)try{SaveBehavior("workflow",id);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
 async Task ReadScheduler()
 {
  if(S(flowPage["workflow"],"schedule")=="")return;bool on=True(await api.Call("/api/automations"),"running");if(on==flowClock)return;flowClock=on;PaintFlow();
 }

 // The first page, and the one behind "Novo workflow".
 void ShowFlowModels()
 {
  flowBoard=null;flowSide=null;bool some=Rows(flowList,"workflows").Any();var cards=new UniformGrid{Columns=2,Margin=new Thickness(-5,0,-5,0)};
  foreach(var model in flowModels){
   var mark=new Border{Width=32,Height=32,CornerRadius=new CornerRadius(10),Background=Tone("Selection"),Child=Symbol(model.Icon,18,Tone("Ink")),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,12)};
   var about=Muted(model.About,13);about.Margin=new Thickness(0,5,0,0);about.LineHeight=19;var content=Stack(mark,Label(model.Title,15,true),about);
   var card=Plain(content,"Usar o modelo "+model.Title,()=>CreateFlow(model.Id));card.Background=Tone("Pane");card.BorderBrush=Tone("Edge");card.BorderThickness=new Thickness(1);card.Padding=new Thickness(14);card.Margin=new Thickness(5);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.VerticalContentAlignment=VerticalAlignment.Top;card.VerticalAlignment=VerticalAlignment.Stretch;Corner.SetRadius(card,new CornerRadius(14));cards.Children.Add(card);
  }
  var blank=ActionButton("Começar com o quadro vazio","plus",()=>CreateFlow("blank"));blank.Margin=new Thickness(0,14,0,0);blank.HorizontalAlignment=HorizontalAlignment.Left;
  SettingsPage(some?"Novo workflow":"Workflows","Ligue agentes, decisões e avisos em um quadro. Ele roda quando você quiser ou no horário que escolher.",Stack(cards,blank),some?ActionButton("Voltar ao quadro","back",WorkflowsPage):null);
 }
 async Task CreateFlow(string model)
 {
  var id=Guid.NewGuid().ToString();var page=await Flow("create",id,new(){["model"]=model,["agent"]=S(LastUsed(FlowTeam),"id")});
  flowList=await Workspace("workflows");TakeFlow(page,id);if(route=="Automações"){BuildFlow();await ReadScheduler();}
 }

 void BuildFlow()
 {
  var board=flowBoard=new BoardView(Tone);AutomationProperties.SetName(board,"Quadro do workflow");
  board.Choosing=()=>{flowTyping="";PaintFlow();};board.Viewed=()=>{if(flowBoard!=board)return;flowPlaces[flowOpen]=board.Place;if(flowZoom is not null)flowZoom.Content=Muted($"{board.Zoom*100:0}%",12.5);};
  board.Moved=id=>{var at=board.Blocks[id].At;EditFlow(()=>{var node=FlowNode(id)!;node["x"]=(int)at.X;node["y"]=(int)at.Y;},draw:false);};
  board.Linked=link=>JoinFlow(link.From,link.To,link.Branch);board.Cut=CutFlow;board.Dropped=(from,branch,at)=>AddMenu(null,at,from,branch);board.MenuAt=at=>AddMenu(null,at);board.KeyDown+=FlowKeys;
  flowTitle=new(){Focusable=false,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(16,14,0,0)};
  flowTools=new(){Focusable=false,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,14,16,0)};
  flowStrip=new(){Focusable=false,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,66,0,0)};
  Task Do(Action act){act();return Task.CompletedTask;}
  flowZoom=Plain(Muted("100%",12.5),"Zoom em 100%",()=>Do(()=>board.ZoomTo(1)));flowZoom.Width=48;flowZoom.Height=32;flowZoom.HorizontalContentAlignment=HorizontalAlignment.Center;
  var sight=Float(IconButton("minus","Diminuir o zoom",()=>Do(()=>board.ZoomTo(board.Zoom/1.2))),flowZoom,IconButton("plus","Aumentar o zoom",()=>Do(()=>board.ZoomTo(board.Zoom*1.2))),IconButton("fit","Ver o quadro todo",()=>Do(()=>board.Fit())),IconButton("tidy","Organizar os blocos",()=>Do(TidyFlow)));
  sight.HorizontalAlignment=HorizontalAlignment.Left;sight.VerticalAlignment=VerticalAlignment.Bottom;sight.Margin=new Thickness(16,0,0,16);
  flowUndo=IconButton("undo","Desfazer · Ctrl+Z",()=>Do(()=>StepFlow(flowPast,flowFuture)));flowRedo=IconButton("redo","Refazer · Ctrl+Y",()=>Do(()=>StepFlow(flowFuture,flowPast)));
  flowUndo.Tag=(Action)PaintFlowSteps;flowRedo.Tag=(Action)PaintFlowSteps;
  Button add=null!;add=ActionButton("Adicionar bloco","plus",()=>Do(()=>AddMenu(add)),true);add.Margin=new Thickness(6,0,0,0);add.Padding=new Thickness(12,6,14,6);
  var make=flowMake=Float(flowUndo,flowRedo,add);make.VerticalAlignment=VerticalAlignment.Bottom;
  flowSide=new Border{Background=Tone("Surface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1,0,0,0),HorizontalAlignment=HorizontalAlignment.Right,Visibility=Visibility.Collapsed};
  var page=new Grid{ClipToBounds=true};foreach(var part in new UIElement[]{board,sight,make,flowTitle,flowTools,flowStrip,flowSide})page.Children.Add(part);
  page.SizeChanged+=(_,_)=>{flowSide.Width=Math.Min(420,page.ActualWidth);ArrangeFlow();};
  DrawFlow();Show(page);bool known=flowPlaces.TryGetValue(flowOpen,out var place);if(known)board.Place=place;
  _=Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{if(flowBoard!=board)return;if(!known)board.Fit(.8);board.Focus();});
  if(FlowBusy)_=WatchFlow();
 }
 // An open answer takes the right side: what was there moves left, or waits when there is no room for both.
 void ArrangeFlow()
 {
  if(flowBoard is not {} board||flowSide is not {} side||flowTools is null||flowStrip is null||flowMake is null||side.Parent is not FrameworkElement page)return;
  double taken=side.Visibility==Visibility.Visible?side.Width:0;bool room=taken==0||page.ActualWidth-taken>=700;
  flowTools.Margin=new Thickness(0,14,16+(room?taken:0),0);flowTools.Visibility=room?Visibility.Visible:Visibility.Hidden;flowStrip.Margin=new Thickness(0,66,taken,0);
  // With little space the two groups below would meet in the middle.
  bool tight=page.ActualWidth-taken<760;flowMake.HorizontalAlignment=tight?HorizontalAlignment.Right:HorizontalAlignment.Center;flowMake.Margin=new Thickness(0,0,taken+(tight?16:0),16);flowMake.Visibility=taken>0&&page.ActualWidth-taken<460?Visibility.Hidden:Visibility.Visible;
  board.Covered=new(40,84,40+(page.ActualWidth-taken>=400?taken:0),84);
 }
 static Border Float(params UIElement[] parts){foreach(var part in parts.OfType<Button>())part.VerticalAlignment=VerticalAlignment.Center;return new(){Child=Across(parts),Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(4),MinHeight=42};}
 void DrawFlow()
 {
  if(flowBoard is not {} board)return;flowPaint.Clear();var place=board.Place;
  board.Draw(FlowNodes.Select(FlowCard).ToList(),Rows(flowDoc,"edges").Select(e=>new BoardView.Link(S(e,"from"),S(e,"to"),S(e,"branch"))));board.Place=place;PaintFlow();
 }

 // --- Editing --------------------------------------------------------------------------------

 // Letters typed in a row are undone together.
 void EditFlow(Action change,string typing="",bool draw=true)
 {
  var before=flowDoc.ToJsonString();change();if(flowDoc.ToJsonString()==before)return;
  if(typing==""||typing!=flowTyping||DateTime.UtcNow-flowTyped>TimeSpan.FromSeconds(3)){flowPast.Add(before);if(flowPast.Count>80)flowPast.RemoveAt(0);}
  flowTyping=typing;flowTyped=DateTime.UtcNow;flowFuture.Clear();FlowChanged(draw);
 }
 void FlowChanged(bool draw){flowChange++;flowTimer.Stop();flowTimer.Start();if(draw)DrawFlow();PaintFlowTop();PaintFlowSteps();}
 void StepFlow(List<string> from,List<string> to)
 {
  if(from.Count==0)return;to.Add(flowDoc.ToJsonString());flowDoc=JsonNode.Parse(from[^1])!.AsObject();from.RemoveAt(from.Count-1);flowTyping="";FlowChanged(true);flowBoard?.Focus();
 }
 async void FlowPause(object? sender,EventArgs e){flowTimer.Stop();try{await SaveFlow();}catch(Exception problem)when(Expected(problem)){PaintFlowTop();}}
 async Task SaveFlow()
 {
  flowTimer.Stop();while(flowSaving is {} going)await going.ContinueWith(_=>{},TaskScheduler.FromCurrentSynchronizationContext());if(!FlowDirty)return;
  var save=flowSaving=PutFlow();try{await save;}finally{flowSaving=null;PaintFlowTop();}
 }
 async Task PutFlow()
 {
  int change=flowChange;var id=flowOpen;JsonNode saved;
  try{saved=(await Flow("save",id,new(){["revision"]=flowRevision,["doc"]=flowDoc.DeepClone()}))["workflow"]!;}catch(Exception e)when(Expected(e)){flowProblem=e.Message;throw;}
  flowProblem="";flowKept=change;flowRevision=Whole(saved,"revision");var all=flowPage["workflow"]!.AsObject();foreach(var (key,value) in saved.AsObject())all[key]=value?.DeepClone();PaintFlow();
 }
 void JoinFlow(string from,string to,string branch)
 {
  var edges=Rows(flowDoc,"edges").ToList();if(edges.Any(e=>S(e,"from")==from&&S(e,"to")==to&&S(e,"branch")==branch))return;
  var reach=new HashSet<string>{to};for(bool more=true;more;){more=false;foreach(var edge in edges)if(reach.Contains(S(edge,"from"))&&reach.Add(S(edge,"to")))more=true;}
  if(reach.Contains(from)){Warn("Esta ligação faria o workflow andar em círculo.");return;}
  status.Text="";EditFlow(()=>flowDoc["edges"]!.AsArray().Add(new JsonObject{["from"]=from,["to"]=to,["branch"]=branch}));
 }
 void CutFlow(BoardView.Link link)=>EditFlow(()=>Filter("edges",e=>S(e,"from")!=link.From||S(e,"to")!=link.To||S(e,"branch")!=link.Branch));
 void Filter(string list,Func<JsonNode,bool> keep)=>flowDoc[list]=new JsonArray(Rows(flowDoc,list).Where(keep).Select(n=>n.DeepClone()).ToArray());
 void RemoveBlock(string id){if(flowResult==id)CloseFlowResult();EditFlow(()=>{Filter("nodes",n=>S(n,"id")!=id);Filter("edges",e=>S(e,"from")!=id&&S(e,"to")!=id);});}
 void CopyBlock(string id)
 {
  if(FlowNode(id) is not {} node||S(node,"kind")=="trigger")return;var copy=node.DeepClone().AsObject();copy["id"]=Guid.NewGuid().ToString("N")[..12];copy["x"]=Whole(node,"x")+40;copy["y"]=Whole(node,"y")+40;
  EditFlow(()=>flowDoc["nodes"]!.AsArray().Add(copy));flowBoard?.Choose(S(copy,"id"));
 }
 // Beside the chosen block and already linked to it, when both fit together; otherwise in the middle of what is on screen.
 void AddBlock(FlowKind kind,Point? at=null,string from="",string branch="")
 {
  if(flowBoard is not {} board)return;var area=new Size(kind.Width,200);Point place;bool chosen=false;
  if(at is null&&from==""&&kind.Takes&&board.Blocks.TryGetValue(board.Selected,out var near)&&near.Gives.Length>0){from=near.Id;branch=near.Gives.FirstOrDefault(g=>!board.Links.Any(l=>l.From==near.Id&&l.Branch==g))??near.Gives[0];chosen=true;}
  if(chosen)place=new(board.Blocks[from].At.X+board.Blocks[from].Width+80,board.Blocks[from].At.Y+(branch=="no"?240:0));
  else if(at is {} point)place=from==""?point:new(point.X,point.Y-BoardView.Head-BoardView.PortTop);else place=new(board.Middle.X-kind.Width/2,board.Middle.Y-100);
  place=BoardView.Snap(place);for(int i=0;i<30&&board.Blocks.Values.Any(b=>Rect.Inflate(b.Area,10,10).IntersectsWith(new Rect(place,area)));i++)place.Y+=40;
  var node=new JsonObject{["id"]=Guid.NewGuid().ToString("N")[..12],["kind"]=kind.Kind,["name"]="",["x"]=(int)place.X,["y"]=(int)place.Y};
  if(kind.Kind=="agent")node["agent"]=S(LastUsed(FlowTeam),"id");
  EditFlow(()=>{flowDoc["nodes"]!.AsArray().Add(node);if(from!="")flowDoc["edges"]!.AsArray().Add(new JsonObject{["from"]=from,["to"]=S(node,"id"),["branch"]=branch});});
  board.Choose(S(node,"id"));board.Reveal(S(node,"id"));_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(flowBoard==board&&board.Blocks.TryGetValue(S(node,"id"),out var made))Descendants<TextBox>(made.Body).FirstOrDefault(b=>b.TemplatedParent is null)?.Focus();});
 }
 void AddMenu(Button? from,Point? at=null,string source="",string branch="")
 {
  var menu=new ContextMenu{MaxHeight=460};if(from is not null){menu.PlacementTarget=from;menu.Placement=PlacementMode.Top;menu.VerticalOffset=-6;}else menu.PlacementTarget=flowBoard;
  foreach(var kind in flowKinds){
   if(kind.Kind=="trigger"&&FlowNodes.Any(n=>S(n,"kind")=="trigger")||source!=""&&!kind.Takes)continue;if(kind.Kind=="note"&&menu.Items.Count>0)menu.Items.Add(new Separator());
   var words=Stack(Label(kind.Name,13.5,true),Muted(kind.About,12));words.Margin=new Thickness(12,0,12,0);var item=new MenuItem{Header=Across(Symbol(kind.Icon,18,Tone("Ink")),words)};AutomationProperties.SetName(item,kind.Name);item.Click+=(_,_)=>AddBlock(kind,at,source,branch);menu.Items.Add(item);
  }
  menu.IsOpen=true;
 }
 // Columns by how far each block is from the start.
 void TidyFlow()
 {
  if(flowBoard is not {} board||board.Blocks.Count==0)return;var depth=board.Blocks.Keys.ToDictionary(id=>id,_=>0);
  for(int i=0;i<depth.Count;i++)foreach(var link in board.Links)depth[link.To]=Math.Max(depth[link.To],depth[link.From]+1);
  // A fixed text stands just before the first block it feeds, and the notes go below everything.
  foreach(var node in FlowNodes.Where(n=>S(n,"kind")=="text"))if(board.Links.Where(l=>l.From==S(node,"id")).Select(l=>depth[l.To]).DefaultIfEmpty(1).Min() is var next)depth[S(node,"id")]=Math.Max(0,next-1);
  double x=0,lowest=0;var places=new Dictionary<string,Point>();
  foreach(var column in board.Blocks.Values.Where(b=>S(FlowNode(b.Id),"kind")!="note").GroupBy(b=>depth[b.Id]).OrderBy(g=>g.Key)){
   double y=0;foreach(var block in column.OrderBy(b=>S(FlowNode(b.Id),"kind")=="text").ThenBy(b=>b.At.Y)){places[block.Id]=BoardView.Snap(new(x,y));y+=block.Area.Height+40;}
   lowest=Math.Max(lowest,y);x+=column.Max(b=>b.Width)+80;
  }
  double side=0;foreach(var note in board.Blocks.Values.Where(b=>!places.ContainsKey(b.Id)).ToList()){places[note.Id]=BoardView.Snap(new(side,lowest+20));side+=note.Width+40;}
  EditFlow(()=>{foreach(var (id,at) in places){var node=FlowNode(id)!;node["x"]=(int)at.X;node["y"]=(int)at.Y;}});board.Fit();
 }
 void FlowKeys(object sender,KeyEventArgs e)
 {
  if(flowBoard is not {} board)return;
  if(e.Key==Key.Escape){if(flowResult!="")CloseFlowResult();else{board.Choose("");board.Focus();}e.Handled=true;return;}
  if(e.OriginalSource is TextBox or ComboBox or ComboBoxItem)return;bool control=Keyboard.Modifiers==ModifierKeys.Control;var id=board.Selected;
  if(control&&e.Key==Key.Z)StepFlow(flowPast,flowFuture);else if(control&&e.Key==Key.Y)StepFlow(flowFuture,flowPast);else if(control&&e.Key==Key.D0)board.ZoomTo(1);
  else if(control&&e.Key==Key.D&&id!="")CopyBlock(id);
  else if(e.Key is Key.Delete or Key.Back&&board.Picked is {} link)CutFlow(link);else if(e.Key is Key.Delete or Key.Back&&id!="")RemoveBlock(id);
  else if(e.OriginalSource==board&&id!=""&&!control&&e.Key is Key.Left or Key.Right or Key.Up or Key.Down&&board.Blocks.TryGetValue(id,out var block)){
   double step=BoardView.Dot;var to=block.At+new Vector(e.Key==Key.Left?-step:e.Key==Key.Right?step:0,e.Key==Key.Up?-step:e.Key==Key.Down?step:0);board.Move(id,to);EditFlow(()=>{var node=FlowNode(id)!;node["x"]=(int)to.X;node["y"]=(int)to.Y;},"move"+id,false);
  }else return;
  e.Handled=true;
 }

 // --- Running --------------------------------------------------------------------------------

 async Task RunFlow(string start="",bool only=false)
 {
  await SaveFlow();TakeRun(await Flow("run",flowOpen,new(){["run"]=Guid.NewGuid().ToString(),["start"]=start,["only"]=only}));if(start==""&&flowResult!="")CloseFlowResult();_=WatchFlow();
 }
 async Task StopFlow()=>TakeRun(await Flow("stop",flowOpen));
 async Task AnswerFlow(string node,bool approved){TakeRun(await Flow("answer",flowOpen,new(){["run"]=S(flowPage["run"],"id"),["node"]=node,["approved"]=approved}));_=WatchFlow();}
 void TakeRun(JsonNode data)
 {
  flowOld="";flowSeen="";flowPage["run"]=data["run"]?.DeepClone();foreach(var key in new[]{"enabled","next_run","missing","schedule"})flowPage["workflow"]![key]=data["workflow"]![key]?.DeepClone();PaintFlow();
 }
 // The window clock is too slow to follow a run that the person is looking at.
 async Task WatchFlow()
 {
  if(flowWatching)return;flowWatching=true;
  try{while(flowBoard is not null&&route=="Automações"&&S(flowPage["run"],"state")=="running"){await Task.Delay(700);await RefreshFlow();}}
  catch(Exception e)when(Expected(e)){Warn(e.Message);}finally{flowWatching=false;}
 }
 async Task RefreshFlow()
 {
  if(flowBoard is null||FlowDirty||flowSaving is not null||operations>0)return;var (id,old,change)=(flowOpen,flowOld,flowChange);
  JsonNode data;try{data=await Flow("open",id,new(){["run"]=old});}catch(IOException)when(flowOpen!=id||operations>0||route!="Automações"){return;} // it was removed or left in the meantime
  if(flowOpen!=id||flowOld!=old||flowChange!=change||operations>0||route!="Automações"||flowBoard is null)return;
  if(Whole(data["workflow"],"revision")!=flowRevision){TakeFlow(data,id,old);DrawFlow();return;}
  flowPage=data;PaintFlow();
 }
 async Task ToggleFlow()
 {
  await SaveFlow();bool on=!True(flowPage["workflow"],"enabled");TakeRun(await Flow("enable",flowOpen,new(){["enabled"]=on}));
  if(on){await FollowSavedFlow();await ReadScheduler();}
 }
 async Task StartScheduler(){await api.Call("/api/automations",new{action="start-scheduler"});Told("Agendador ligado.");await ReadScheduler();}

 // --- What floats over the board -------------------------------------------------------------

 static (string Text,string Ink) FlowState(string state)=>state switch{"running"=>("Trabalhando…","Accent"),"approval"=>("Espera sua aprovação","Warn"),"done"=>("Concluído","Good"),"failed"=>("Falhou","Danger"),"missed"=>("Horário perdido","Warn"),
  "rejected"=>("Recusado","Muted"),"stopped"=>("Interrompido","Muted"),"skipped"=>("Não passou por aqui","Muted"),"waiting"=>("Na espera","Muted"),_=>("","Muted")};
 void PaintFlow()
 {
  if(flowBoard is not {} board)return;PaintFlowTop();PaintFlowSteps();var seen=flowPage["run"]?.ToJsonString()+flowPage["workflow"]?["missing"]?.ToJsonString()+True(flowPage["workflow"],"enabled")+S(flowPage["workflow"],"next_run")+flowClock+board.Selected+flowPaint.Count;
  foreach(var paint in flowPaint.Values)paint();
  board.Working(board.Links.Where(l=>S(FlowStep(l.To),"state") is "running" or "approval"&&S(FlowStep(l.From),"state")=="done"));
  if(seen==flowSeen)return;flowSeen=seen;if(flowResult!="")_=PaintFlowResult();
 }
 void PaintFlowSteps(){if(flowUndo is null||flowRedo is null)return;flowUndo.IsEnabled=flowPast.Count>0;flowRedo.IsEnabled=flowFuture.Count>0;}
 void PaintFlowTop()
 {
  if(flowTitle is null||flowTools is null||flowStrip is null||flowBoard is null)return;var flow=flowPage["workflow"];var run=flowPage["run"];
  var name=OneLine(Label(S(flow,"name"),13.5,true));name.MaxWidth=230;name.Margin=new Thickness(9,0,7,0);Button open=null!;
  open=Plain(Across(Symbol("flow",18,Tone("Ink")),name,Symbol("chevron-down",11)),"Trocar ou organizar workflows",()=>{FlowMenu(open);return Task.CompletedTask;});open.Padding=new Thickness(9,6,10,6);
  var kept=Muted(flowProblem!=""?"Não foi salvo":FlowDirty?"Salvando…":"Salvo",12);kept.Margin=new Thickness(4,0,10,0);if(flowProblem!=""){kept.Foreground=Tone("Danger");kept.ToolTip=flowProblem;}AutomationProperties.SetLiveSetting(kept,AutomationLiveSetting.Polite);
  flowTitle.Content=Float(open,kept);
  var tools=new List<UIElement>();var (text,ink)=FlowState(S(run,"state"));
  if(text!=""&&flowOld==""){var state=OneLine(Label(text+(FlowBusy?"":" · "+ShortTime(S(run,"finished"))),12.5));state.Foreground=Tone(ink);state.Margin=new Thickness(10,0,8,0);state.ToolTip=S(run,"detail")==""?null:S(run,"detail");AutomationProperties.SetLiveSetting(state,AutomationLiveSetting.Polite);tools.Add(state);}
  Button past=null!;past=IconButton("clock","Execuções anteriores",()=>FlowHistory(past));tools.Add(past);
  if(S(flow,"schedule")!=""){
   bool on=True(flow,"enabled");var label=Label(on?"Ativo":"Pausado",12.5,true);label.Foreground=Tone(on?"Good":"Muted");label.Margin=new Thickness(6,0,0,0);
   var toggle=Plain(Across(Symbol("power",14,Tone(on?"Good":"Muted")),label),on?"Pausar a agenda":"Ativar a agenda",ToggleFlow);toggle.Padding=new Thickness(9,6,10,6);toggle.ToolTip=on?S(flow,"schedule")+" · clique para pausar":S(flow,"schedule")+" · clique para ativar";tools.Add(toggle);
  }
  var go=FlowBusy?ActionButton("Parar","stop",StopFlow):ActionButton("Executar","play",()=>RunFlow(),true);go.Margin=new Thickness(4,0,0,0);go.Padding=new Thickness(12,6,14,6);tools.Add(go);flowTools.Content=Float([..tools]);
  if(flowOld==""){flowStrip.Content=null;return;}
  var old=Label(DateLabel(S(run,"created"),true)+" · "+text,12.5);old.Margin=new Thickness(10,0,10,0);var back=Button("Voltar à última",()=>OpenRun(""));back.Margin=new Thickness(0);back.Padding=new Thickness(10,4,10,4);flowStrip.Content=Float(Symbol("clock",14),old,back);
 }
 async Task OpenRun(string id){if(FlowDirty)await SaveFlow();var data=await Flow("open",flowOpen,new(){["run"]=id});flowOld=id;flowPage=data;PaintFlow();}
 async Task FlowHistory(Button from)
 {
  var runs=Rows(await Flow("runs",flowOpen),"runs").ToList();var menu=new ContextMenu{PlacementTarget=from,Placement=PlacementMode.Bottom,VerticalOffset=8,MaxHeight=420};
  if(runs.Count==0)menu.Items.Add(new MenuItem{Header=Muted("Nenhuma execução ainda",13),IsEnabled=false});
  foreach(var run in runs){
   var (text,ink)=FlowState(S(run,"state"));var state=Label(text,13);state.Foreground=Tone(ink);state.Margin=new Thickness(0,0,14,0);state.MinWidth=118;
   var item=new MenuItem{Header=Across(state,Muted(DateLabel(S(run,"created"),true)+" · "+(S(run,"origin")=="schedule"?"agenda":"você"),12.5)),ToolTip=S(run,"detail")==""?null:S(run,"detail")};AutomationProperties.SetName(item,text+", "+DateLabel(S(run,"created"),true));
   item.Click+=async(_,_)=>await Run(()=>OpenRun(run==runs[0]?"":S(run,"id")));menu.Items.Add(item);
  }
  menu.IsOpen=true;
 }
 void FlowMenu(Button from)
 {
  var menu=new ContextMenu{PlacementTarget=from,Placement=PlacementMode.Bottom,VerticalOffset=8,MaxHeight=520};
  void Add(string title,string icon,Func<Task> action){var label=Label(title,13);label.Margin=new Thickness(10,0,0,0);var item=new MenuItem{Header=Across(Symbol(icon,15),label)};AutomationProperties.SetName(item,title);item.Click+=async(_,_)=>await Run(action);menu.Items.Add(item);}
  var id=flowOpen;var title=S(flowPage["workflow"],"name");
  foreach(var flow in Rows(flowList,"workflows")){
   bool here=S(flow,"id")==id;var name=OneLine(Label(here?title:S(flow,"name"),13,here));name.MaxWidth=230;name.Margin=new Thickness(0,0,12,0);var about=here||S(flow,"schedule")==""?"":True(flow,"enabled")?S(flow,"schedule"):"Agenda pausada";
   var item=new MenuItem{Header=Across(name,Muted(about,12)),IsChecked=here};AutomationProperties.SetName(item,S(flow,"name"));item.Click+=async(_,_)=>await Run(()=>OpenFlow(S(flow,"id")));menu.Items.Add(item);
  }
  menu.Items.Add(new Separator());Add("Novo workflow","plus",async()=>{await SaveFlow();ShowFlowModels();});menu.Items.Add(new Separator());
  Add("Renomear","pencil",()=>Form("Renomear workflow",[new("name","Nome",title)],async values=>{await Flow("rename",id,new(){["name"]=(string)values["name"]});flowPage["workflow"]!["name"]=((string)values["name"]).Trim();flowList=await Workspace("workflows");PaintFlowTop();},height:300));
  Add("Duplicar","copy",async()=>{await SaveFlow();var copy=Guid.NewGuid().ToString();var page=await Flow("duplicate",copy,new(){["source"]=id});flowList=await Workspace("workflows");TakeFlow(page,copy);BuildFlow();});
  Add("Excluir","trash",async()=>{
   flowTimer.Stop();flowKept=flowChange;await Flow("remove",id);flowOpen="";await WorkflowsPage();
   OfferUndo($"“{title}” foi excluído.",async()=>{await Flow("restore",id);await OpenFlowPage(id);});});
  menu.IsOpen=true;
 }
}
