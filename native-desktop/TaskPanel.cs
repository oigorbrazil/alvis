using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// One task beside the list: read the answer, reply to a question, ask for more, archive it, or go to the whole conversation.
public partial class MainWindow
{
 const double TaskSideMin=340,TaskListMin=380;
 string taskOpen="",taskKept="",taskTurns="",taskActive="",taskRunner="";double taskWide=430;
 readonly Dictionary<string,(string Text,bool Edits)> taskReplies=[];
 Grid? taskGrid;Border? taskSide,taskPlace;StackPanel? taskTalk;ContentControl? taskHead;ScrollViewer? taskScroll;TextBox? taskReply;Button? taskStop;
 bool Watching=>IsActive||Smoke; // an answer drawn behind another window was not read by anyone

 // Choose columns before the previous minimum widths can influence the new layout.
 sealed class TaskPanelHost(Action<double> fit):Border
 {
  double measured=double.NaN;
  protected override Size MeasureOverride(Size available)
  {
   if(double.IsFinite(available.Width)&&available.Width!=measured){
    measured=available.Width;fit(measured);
   }
   return base.MeasureOverride(available);
  }
 }
 Border TaskSplit(UIElement listing)
 {
  var side=taskSide=new(){Background=Tone("Surface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1,0,0,0)};
  var splitter=new GridSplitter{Width=6,HorizontalAlignment=HorizontalAlignment.Left,ResizeBehavior=GridResizeBehavior.PreviousAndCurrent,Background=Brushes.Transparent};AutomationProperties.SetName(splitter,"Largura do painel da tarefa");
  splitter.MouseEnter+=(_,_)=>splitter.Background=Tone("Edge");splitter.MouseLeave+=(_,_)=>splitter.Background=Brushes.Transparent;splitter.DragCompleted+=(_,_)=>taskWide=side.ActualWidth;
  var grid=taskGrid=new(){Background=Tone("Surface")};grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new(){Width=new GridLength(0)});Grid.SetColumn(side,1);Grid.SetColumn(splitter,1);
  grid.Children.Add(listing);grid.Children.Add(side);grid.Children.Add(splitter);
  var host=taskPlace=new TaskPanelHost(width=>{if(taskGrid==grid)ArrangeTasks(width);}){Child=grid};
  grid.KeyDown+=(_,e)=>{if(e.Key!=Key.Escape||taskOpen=="")return;e.Handled=true;CloseTask();};return host;
 }
 // Side by side while both fit; in a narrow window the open task takes the place of the list.
 void ArrangeTasks(double? available=null)
 {
  if(taskGrid is null||taskSide is null||taskPlace is null)return;
  double width=available??taskPlace.ActualWidth;
  bool open=taskOpen!="",alone=open&&width<TaskListMin+TaskSideMin;
  var (list,side)=(taskGrid.ColumnDefinitions[0],taskGrid.ColumnDefinitions[1]);list.MinWidth=open&&!alone?TaskListMin:0;side.MinWidth=open&&!alone?TaskSideMin:0;
  list.Width=alone?new GridLength(0):new GridLength(1,GridUnitType.Star);taskGrid.Children[0].Visibility=alone?Visibility.Collapsed:Visibility.Visible;
  side.Width=!open?new GridLength(0):alone?new GridLength(1,GridUnitType.Star):new GridLength(Math.Max(TaskSideMin,width>0?Math.Min(taskWide,width-TaskListMin):taskWide));
  taskSide.Visibility=open?Visibility.Visible:Visibility.Collapsed;taskGrid.Children[2].Visibility=open&&!alone?Visibility.Visible:Visibility.Collapsed;
 }
 static bool CanFile(JsonNode task)=>True(task,"archived")||S(task,"section")=="done"||S(task,"section")=="needs_you"&&S(task,"state")!="needs_input";
 Task OpenTaskChat(string identity)=>TaskOf(identity) is JsonNode task?OpenFoundChat(new JsonObject{["workspace"]=S(task,"workspace"),["project"]=S(task,"project"),["agent"]=S(task,"agent"),["id"]=identity}):Task.CompletedTask;
 static JsonObject TaskCall(JsonNode task)=>new(){["workspace"]=S(task,"workspace"),["project"]=S(task,"project"),["chat"]=S(task,"chat")};
 Task<JsonNode> AboutTask(string action,JsonNode task,JsonObject extras){var call=TaskCall(task);foreach(var (key,value) in extras)call[key]=value?.DeepClone();return Workspace(action,call);}
 async Task FileTask(string identity)
 {
  if(TaskOf(identity) is not JsonNode found)return;var task=found.DeepClone();bool away=!True(task,"archived");Task Put(bool archived)=>AboutTask("archive-chat",task,new(){["archived"]=archived});
  await Put(away);if(away&&identity==taskOpen)CloseTask(false);
  if(away)OfferUndo($"“{S(task,"title")}” foi arquivada.",async()=>{await Put(false);if(route=="Tarefas")await RefreshTasks();});else HideUndo();
  await RefreshTasks();
 }
 async Task OpenTask(string identity)
 {
  if(TaskOf(identity) is null)await RefreshTasks();if(TaskOf(identity) is not JsonNode task)return;
  taskOpen=identity;taskKept=S(task,"section");taskTurns="";BuildTaskSide(task);ArrangeTasks();PaintTasks();await RefreshTask();
  if(taskReply is TextBox box)_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(box==taskReply)box.Focus();});
 }
 void CloseTask(bool focus=true)
 {
  var last=taskOpen;taskOpen=taskKept=taskTurns=taskActive="";taskTalk=null;taskHead=null;taskScroll=null;taskStop=null;taskReply=null;if(taskSide is not null)taskSide.Child=null;
  ArrangeTasks();PaintTasks();if(focus)TaskButton(last)?.Focus();
 }
 void BuildTaskSide(JsonNode task)
 {
  string identity=S(task,"chat");taskActive=taskRunner="";taskHead=new(){Focusable=false};taskTalk=new(){Margin=new Thickness(18,8,18,8)};taskScroll=new(){Content=taskTalk};
  var (saved,edits)=taskReplies.GetValueOrDefault(identity,("",S(task,"mode")=="write"));
  var input=taskReply=new TextBox{Text=saved,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=40,MaxHeight=150,FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};AutomationProperties.SetName(input,"Continuar a tarefa");
  void Keep()=>taskReplies[identity]=(input.Text,edits);
  async Task Reply()
  {
   var text=input.Text.Trim();if(text==""||TaskOf(identity) is not JsonNode now)return;
   await AboutTask("send",now,new(){["profile"]=taskRunner==""?S(now,"agent"):taskRunner,["request"]=Guid.NewGuid().ToString(),["prompt"]=text,["mode"]=edits?"write":"read-only",["model"]=""});
   input.Clear();if(taskOpen!=identity)return;taskKept="";await RefreshTasks();taskScroll?.ScrollToEnd();
  }
  var go=SendButton("Enviar ao agente",Reply);PaintSend(go,S(task,"agent"));go.ToolTip="Enviar · "+SendKey;void Ready()=>go.IsEnabled=input.Text.Trim()!="";go.Tag=(Action)Ready;Ready();input.TextChanged+=(_,_)=>{Keep();Ready();};
  input.PreviewKeyDown+=async(_,e)=>{if(!SendsMessage(e))return;e.Handled=true;if(!e.IsRepeat&&go.IsEnabled)await Run(Reply);};
  var stop=taskStop=IconButton("stop","Interromper execução",async()=>{if(taskActive==""||TaskOf(identity) is not JsonNode now)return;await AboutTask("stop",now,new(){["request"]=taskActive});await RefreshTasks();},34);
  stop.Content=Symbol("stop",14,Tone("Ink"));stop.Margin=new Thickness(0,0,6,0);stop.Visibility=Visibility.Collapsed;Corner.SetRadius(stop,new CornerRadius(17));
  var tools=Across(stop,go);var bar=new DockPanel();DockPanel.SetDock(tools,Dock.Right);bar.Children.Add(tools);bar.Children.Add(TaskPermission(()=>edits,on=>{edits=on;Keep();}));
  var foot=new Border{Child=ComposerCard(Stack(PromptField(input,"Continuar com "+S(task,"name")),bar)),Padding=new Thickness(16,6,16,14)};
  var head=new Border{Child=taskHead,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(16,10,8,10)};
  DockPanel.SetDock(head,Dock.Top);DockPanel.SetDock(foot,Dock.Bottom);var body=new DockPanel();body.Children.Add(head);body.Children.Add(foot);body.Children.Add(taskScroll);
  AutomationProperties.SetName(taskScroll,"Tarefa "+S(task,"title"));taskSide!.Child=body;PaintTaskHead(task);
 }
 void PaintTaskHead(JsonNode task)
 {
  if(taskHead is null)return;string identity=S(task,"chat");bool archived=True(task,"archived");
  var file=IconButton(archived?"refresh":"archive",archived?"Restaurar tarefa":"Arquivar tarefa",()=>FileTask(identity));file.IsEnabled=CanFile(task);
  var tools=Across(file,IconButton("chat","Abrir na conversa",()=>OpenTaskChat(identity)),IconButton("close","Fechar painel",()=>{CloseTask();return Task.CompletedTask;}));tools.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(tools,Dock.Right);
  var mark=TaskMark(task);mark.VerticalAlignment=VerticalAlignment.Top;mark.Margin=new Thickness(0,3,10,0);DockPanel.SetDock(mark,Dock.Left);
  var title=OneLine(Label(S(task,"title"),14.5,true));title.ToolTip=S(task,"title");AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level2);
  var detail=OneLine(Muted(string.Join(" · ",S(task,"name"),S(task,"profile"),TaskState(task).Text),12.5));detail.Margin=new Thickness(0,3,0,0);
  var line=new DockPanel();line.Children.Add(tools);line.Children.Add(mark);line.Children.Add(Stack(title,detail));taskHead.Content=line;
 }
 long taskRead,taskApplied;
 async Task RefreshTask()
 {
  var identity=taskOpen;if(identity==""||TaskOf(identity) is not JsonNode task)return;
  long serial=++taskRead;var panel=taskTalk;
  var data=await AboutTask("chat",task,new(){["seen"]=Watching});
  if(serial<taskApplied||panel!=taskTalk||taskOpen!=identity||taskTalk is not StackPanel talk||taskScroll is not ScrollViewer view||route!="Tarefas")return;
  taskApplied=serial;
  var turns=Rows(data,"turns").ToList();var waiting=Rows(data["queue"],"items").Where(i=>S(i,"chat_id")==identity).ToList();
  taskActive=S(turns.LastOrDefault(t=>Working(S(t,"state"))),"id");taskRunner=S(turns.LastOrDefault(),"profile_id");if(taskStop is not null)taskStop.Visibility=taskActive==""?Visibility.Collapsed:Visibility.Visible;
  var shown=data["turns"]?.ToJsonString()+string.Concat(waiting.Select(i=>i.ToJsonString()))+S(task,"state")+S(task,"archived");if(shown==taskTurns)return;bool first=taskTurns=="";taskTurns=shown;PaintTaskHead(task);
  double offset=view.VerticalOffset;bool stick=view.ScrollableHeight-offset<45;talk.Children.Clear();
  if(True(data,"hasOlder")){var all=Button("Ver a conversa inteira",()=>OpenTaskChat(identity));all.HorizontalAlignment=HorizontalAlignment.Center;talk.Children.Add(all);}
  FrameworkElement? last=null;foreach(var turn in turns)talk.Children.Add(last=TaskTurn(turn,task));
  foreach(var item in waiting){var note=Muted(S(item,"state")=="failed"?"Não iniciado. "+S(item,"error"):S(item,"limit") is {Length:>0} provider?"Aguardando cota do "+ProviderName(provider):"Na fila",12);note.HorizontalAlignment=HorizontalAlignment.Right;note.Margin=new Thickness(0,6,0,18);talk.Children.Add(Stack(TaskBubble(S(item,"prompt"),S(task,"agent")),note));}
  // A finished answer opens at its beginning; work in progress stays at the end.
  bool reading=first&&taskActive==""&&waiting.Count==0&&last is not null;
  await Dispatcher.InvokeAsync(()=>{if(taskScroll!=view)return;if(reading)view.ScrollToVerticalOffset(last!.TranslatePoint(new Point(),talk).Y);else if(first||stick)view.ScrollToEnd();else view.ScrollToVerticalOffset(offset);},DispatcherPriority.Loaded);
 }
 static bool Working(string state)=>state is "starting" or "running" or "stopping" or "needs_input";
 Border TaskBubble(string text,string owner){var bubble=AskBubble(text,owner,"Seu pedido");bubble.Margin=new Thickness(28,12,0,0);return bubble;}
 StackPanel TaskTurn(JsonNode turn,JsonNode task)
 {
  var body=Stack(TaskBubble(S(turn,"prompt"),S(task,"agent")));foreach(var file in Rows(turn,"attachments")){var name=Muted("Anexo · "+S(file,"name"),12);name.HorizontalAlignment=HorizontalAlignment.Right;name.Margin=new Thickness(0,6,0,0);body.Children.Add(name);}
  string state=S(turn,"state"),answer=AnswerOf(turn),error=S(turn,"error");bool working=Working(state),limited=turn["limit"] is not null;
  var reply=new StackPanel{Margin=new Thickness(0,12,0,14)};body.Children.Add(reply);AddFlow(reply,turn,"task:");
  if(answer!="")reply.Children.Add(MarkdownView.Render(answer,chat:true));
  AddActivity(reply,turn,S(turn,"profile_id") is {Length:>0} runner?runner:S(task,"agent"),"task:");
  void Note(string title,string text,UIElement? action=null){var words=Muted(text,13);words.Margin=new Thickness(0,4,0,0);var parts=Stack(Label(title,13.5,true),words);if(action is not null)parts.Children.Add(action);var card=Card(parts,"Pane",14,12);card.Margin=new Thickness(0,4,0,8);reply.Children.Add(card);}
  if(error!="")Note("Não foi possível concluir",error);
  if(limited){var go=ActionButton("Abrir na conversa","chat",()=>OpenTaskChat(S(task,"chat")));go.Margin=new Thickness(0,12,0,0);Note("A cota do provedor acabou","Na conversa você escolhe outro provedor para continuar.",go);}
  if(answer==""&&error==""&&!working&&!limited)reply.Children.Add(Muted(state is "stopped" or "cancelled"?"Execução interrompida.":"Execução encerrada.",13));
  reply.Children.Add(QuestionCards(turn,TaskCall(task),RefreshTasks));
  if(answer==""||working)return body;
  var copy=IconButton("copy","Copiar resposta",()=>{Clipboard.SetText(SaidIn(turn));status.Text="Resposta copiada.";return Task.CompletedTask;},28);var stamp=Muted(ProviderName(S(turn,"provider"))+" · "+DateLabel(S(turn,"created"),true),11);stamp.Margin=new Thickness(5,0,0,0);
  var line=Across(copy,stamp);line.Margin=new Thickness(-6,2,0,0);reply.Children.Add(line);return body;
 }
}
