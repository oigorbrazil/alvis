using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;
// Tarefas: hand a request to any agent, go on with the day and find each answer in the list. TaskPanel.cs shows one of them.
public partial class MainWindow
{
 // A request that can still be taken back: nothing reaches the agent before the pause ends.
 sealed class HeldTask(JsonNode agent,string text,bool edits,List<string> files,DateTime until)
 {
  public JsonNode Agent=agent;public DateTime Until=until;public Task<bool>? Sending;
  public readonly string Text=text,Chat=Guid.NewGuid().ToString(),Request=Guid.NewGuid().ToString();public readonly bool Edits=edits;public readonly List<string> Files=files;
 }
 const string PastedFolder="alvis-tarefa-";
 TimeSpan taskPause=TimeSpan.FromSeconds(6);
 string taskDraft="",taskAgent="",taskProblem="",tasksShown="";
 bool taskEdits,dictating;
 List<string> taskFiles=[];HeldTask? heldTask;JsonNode taskData=new JsonObject();
 readonly HashSet<string> wholeSections=[];
 StackPanel? taskList;ContentControl? taskIntro,taskLine;TextBox? taskInput;Action? paintTaskComposer;

 IEnumerable<JsonNode> TaskTeam=>Rows(taskData,"agents");
 JsonNode? TaskAgent=>TaskTeam.FirstOrDefault(a=>S(a,"id")==taskAgent);
 JsonNode? TaskOf(string identity)=>Rows(taskData,"tasks").FirstOrDefault(t=>S(t,"chat")==identity);
 static bool Expected(Exception e)=>e is IOException or HttpRequestException or OperationCanceledException;

 async Task TasksPage()
 {
  var data=await Workspace("tasks");if(route!="Tarefas")return;
  taskOpen=taskKept="";taskData=data;LearnCrew(TaskTeam);if(TaskAgent is null)ChooseTaskAgent(LastUsed(TaskTeam));
  taskIntro=new(){Focusable=false};taskLine=new(){Focusable=false};taskList=new();
  var column=Stack(taskIntro,TaskComposer(),taskLine,taskList);column.MaxWidth=720;
  var listing=new Grid{Background=Brushes.Transparent};listing.Children.Add(new ScrollViewer{Content=new Border{Padding=new Thickness(24,24,24,32),Child=column}});listing.Children.Add(AcceptDrop(listing,AttachToTask));
  var grid=TaskSplit(listing);tasksShown="";PaintTasks();PaintTaskLine();ArrangeTasks();Show(grid);
  if(TaskAgent is not null)_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{taskInput?.Focus();});
 }
 void ChooseTaskAgent(JsonNode? who){taskAgent=S(who,"id");taskEdits=S(who,"mode")=="write";paintTaskComposer?.Invoke();}
 // The list and the open task follow the agents. What is being written stays.
 async Task RefreshTasks()
 {
  var data=await Workspace("tasks");if(route!="Tarefas"||taskList is null)return;
  taskData=data;LearnCrew(TaskTeam);PaintTasks();if(taskOpen!="")await RefreshTask();
 }

 // One field: who does it, what to do, and the permission right below.
 UIElement TaskComposer()
 {
  var input=taskInput=new TextBox{Text=taskDraft,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=34,MaxHeight=180,FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Center};
  AutomationProperties.SetName(input,"Nova tarefa");var field=PromptField(input,"O que você quer que seja feito?");input.Margin=new Thickness(0);field.Margin=new Thickness(4,0,6,0);
  var face=new ContentControl{Focusable=false};Button who=null!;
  who=Plain(Across(face,Symbol("chevron-down",11)),"Escolher o agente",()=>{OpenTaskTeam(who,taskAgent,a=>{ChooseTaskAgent(a);taskInput?.Focus();});return Task.CompletedTask;});
  who.HorizontalAlignment=HorizontalAlignment.Left;who.VerticalAlignment=VerticalAlignment.Bottom;who.Padding=new Thickness(5,4,7,4);((FrameworkElement)((Panel)who.Content).Children[1]).Margin=new Thickness(6,0,0,0);
  var attach=IconButton("plus","Anexar arquivos · até 5 arquivos de 8 MB. Também dá para colar ou arrastar",()=>{AddTaskFiles(PickFiles());return Task.CompletedTask;},32);
  var (talk,bars)=DictateButton(input,"Ditar a tarefa");foreach(var round in new[]{attach,talk})Corner.SetRadius(round,new CornerRadius(17));
  var go=SendButton("Passar a tarefa",StartTask);go.Margin=new Thickness(4,0,0,0);void Ready()=>go.IsEnabled=TaskAgent is not null&&taskDraft.Trim()!="";go.Tag=(Action)Ready;
  var tools=Across(bars,attach,talk,go);tools.VerticalAlignment=VerticalAlignment.Bottom;
  var line=new DockPanel();DockPanel.SetDock(who,Dock.Left);DockPanel.SetDock(tools,Dock.Right);line.Children.Add(who);line.Children.Add(tools);line.Children.Add(field);
  var files=new StackPanel{Margin=new Thickness(8,0,0,0)};var card=ComposerCard(Stack(files,line));card.CornerRadius=new CornerRadius(24);card.Padding=new Thickness(8,5,8,5);
  var name=OneLine(Muted("",12.5));name.Margin=new Thickness(0,0,10,0);name.MaxWidth=320;var permission=TaskPermission(()=>taskEdits,on=>taskEdits=on);
  var foot=Across(name,permission);foot.Margin=new Thickness(16,6,0,0);foot.HorizontalAlignment=HorizontalAlignment.Left;
  paintTaskComposer=()=>{
   var agent=TaskAgent;face.Content=Avatar(agent,26);name.Text=agent is null?"Nenhum agente ainda":"Para "+TeamName(agent,TaskTeam);who.ToolTip=agent is null?null:S(agent,"name")+" · "+S(agent,"profile");
   AutomationProperties.SetName(who,"Escolher o agente: "+S(agent,"name"));PaintPermission(permission,taskEdits);if(input.Text!=taskDraft)input.Text=taskDraft;
   Ready();PaintSend(go,S(agent,"id"));go.ToolTip="Passar a tarefa · "+SendKey;who.IsEnabled=input.IsEnabled=permission.IsEnabled=attach.IsEnabled=talk.IsEnabled=agent is not null;
   files.Children.Clear();foreach(var path in taskFiles)files.Children.Add(FileLine(path,()=>{taskFiles.Remove(path);DropPasted([path]);paintTaskComposer?.Invoke();}));
  };
  input.TextChanged+=(_,_)=>{taskDraft=input.Text;Ready();};
  input.PreviewKeyDown+=async(_,e)=>{if(!SendsMessage(e))return;e.Handled=true;if(!e.IsRepeat&&go.IsEnabled)await Run(StartTask);};
  AcceptPaste(input,AttachToTask);paintTaskComposer();return Stack(card,foot);
 }
 void OpenTaskTeam(Button from,string current,Action<JsonNode> choose,Action? closed=null,IEnumerable<JsonNode>? team=null)
 {
  var menu=new ContextMenu{PlacementTarget=from,Placement=PlacementMode.Bottom,MaxHeight=420};string place="";
  foreach(var agent in team??TaskTeam){
   if(S(agent,"profile")!=place&&place!="")menu.Items.Add(new Separator());place=S(agent,"profile");
   var name=OneLine(Label(S(agent,"name"),13,S(agent,"id")==current));name.Margin=new Thickness(10,0,10,0);name.MaxWidth=220;
   var item=new MenuItem{Header=Across(Avatar(agent,24),name,Muted(place,12))};AutomationProperties.SetName(item,S(agent,"name")+", "+place);item.Click+=(_,_)=>choose(agent);menu.Items.Add(item);
  }
  if(closed is not null)menu.Closed+=(_,_)=>closed();menu.IsOpen=true;
 }
 Button TaskPermission(Func<bool> edits,Action<bool> change,string name="Permissão da tarefa")
 {
  Button button=null!;button=Plain(new TextBlock(),name,()=>{change(!edits());PaintPermission(button,edits());return Task.CompletedTask;});
  button.HorizontalAlignment=HorizontalAlignment.Left;button.VerticalAlignment=VerticalAlignment.Center;button.Padding=new Thickness(8,4,8,4);PaintPermission(button,edits());return button;
 }
 static void PaintPermission(Button button,bool edits)
 {
  var title=edits?"Pode alterar arquivos":"Somente leitura";var text=OneLine(Label(title,12.5));text.Foreground=Tone(edits?"Accent":"Muted");text.Margin=new Thickness(6,0,0,0);
  button.Content=Across(Symbol(edits?"pencil":"shield",13,Tone(edits?"Accent":"Muted")),text);button.ToolTip=edits?"Clique para somente leitura":"Clique para o agente poder criar e editar arquivos";AutomationProperties.SetHelpText(button,title);
 }

 // Files wait here until the task leaves. The service makes its own copy then.
 UIElement FileLine(string path,Action drop)
 {
  var name=OneLine(Muted(Path.GetFileName(path),12));name.MaxWidth=260;name.Margin=new Thickness(8,0,4,0);name.ToolTip=path;
  FrameworkElement mark=Thumbnail(path) is ImageSource picture?new Border{Width=44,Height=32,CornerRadius=new CornerRadius(6),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),Background=new ImageBrush(picture){Stretch=Stretch.UniformToFill}}:(FrameworkElement)Symbol("file",15);
  var remove=IconButton("close","Remover anexo "+Path.GetFileName(path),()=>{drop();return Task.CompletedTask;},26);remove.VerticalAlignment=VerticalAlignment.Center;
  var row=Across(mark,name,remove);row.Margin=new Thickness(0,2,0,6);return row;
 }
 void AddTaskFiles(IReadOnlyList<string> paths)
 {
  var added=paths.Where(p=>!taskFiles.Contains(p)).ToList();if(added.Count==0)return;CheckFiles(added,taskFiles.Count);taskFiles.AddRange(added);paintTaskComposer?.Invoke();
 }
 Task AttachToTask(IDataObject data){KeepOffered(data,AddTaskFiles);return Task.CompletedTask;}
 // Files pasted or dropped before there is a conversation to hold them. A picture is saved first.
 static void KeepOffered(IDataObject data,Action<IReadOnlyList<string>> add)
 {
  var files=OfferedFiles(data);if(files.Length>0){add(files);return;}
  if(!OffersPicture(data))return;
  var path=Path.Combine(Directory.CreateTempSubdirectory(PastedFolder).FullName,$"imagem-colada-{DateTime.Now:HHmmss}.png");
  try{SavePicture(data,path);add([path]);}catch{DropPasted([path]);throw;}
 }
 static void DropPasted(IEnumerable<string> paths)
 {
  foreach(var folder in paths.Select(Path.GetDirectoryName).OfType<string>().Where(f=>Path.GetFileName(f).StartsWith(PastedFolder,StringComparison.Ordinal)))try{Directory.Delete(folder,true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }

 // Speech goes to the field as text, to be read before it is sent.
 async Task Dictate(TextBox field,Action<bool> show)
 {
  if(dictating){voiceStep++;return;}
  int step=++voiceStep;dictating=true;show(true);
  try{
   Hush();if(ears is null&&!Smoke)StartListening(VoiceOn&&WakeWord.Available);
   var heard=await HearReply(step);if(step!=voiceStep||heard is null)return;
   if(heard==""){Warn("Não ouvi nada. Clique no microfone e fale em seguida.");return;}
   int at=field.CaretIndex;var gap=at>0&&!char.IsWhiteSpace(field.Text[at-1])?" ":"";field.Text=field.Text.Insert(at,gap+heard);field.CaretIndex=at+gap.Length+heard.Length;field.Focus();
  }catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException){Warn(e.Message);}
  finally{dictating=false;if(step==voiceStep)voiceBars=null;show(false);if(!VoiceOn&&!VoiceOpen)StopListening();}
 }

 async Task StartTask()
 {
  var text=taskDraft.Trim();if(text==""||TaskAgent is not JsonNode agent)return;
  if(heldTask is not null&&!await SendHeld())return; // the one before goes now
  var held=heldTask=new(agent.DeepClone(),text,taskEdits,taskFiles,DateTime.UtcNow+taskPause);taskDraft="";taskFiles=[];taskProblem="";paintTaskComposer?.Invoke();PaintTaskLine();_=HoldTask(held);
 }
 async Task HoldTask(HeldTask held)
 {
  while(heldTask==held&&DateTime.UtcNow<held.Until)await Task.Delay(60);
  if(heldTask==held)await SendHeld();
 }
 Task<bool> SendHeld()=>heldTask is not {} held?Task.FromResult(true):held.Sending??=DeliverHeld(held);
 async Task<bool> DeliverHeld(HeldTask held)
 {
  await Task.Yield();PaintTaskLine();bool sent=false; // "Sending" is set by now
  try{
   await Workspace("start-task",new{workspace=S(held.Agent,"workspace"),agent=S(held.Agent,"id"),prompt=held.Text,mode=held.Edits?"write":"read-only",chat=held.Chat,request=held.Request,files=held.Files});
   sent=true;DropPasted(held.Files);heldTask=null;
  }catch(Exception e)when(Expected(e)){
   heldTask=null;ReturnHeld(held);taskProblem=e.Message;if(route!="Tarefas")Warn("A tarefa não foi enviada e voltou para o campo de Tarefas. "+e.Message);
  }
  if(route=="Tarefas"){PaintTaskLine();try{await RefreshTasks();}catch(Exception e)when(Expected(e)){Warn(e.Message);}}
  return sent;
 }
 // Back to the field, before anything written since.
 void ReturnHeld(HeldTask held)
 {
  taskDraft=string.Join("\n\n",new[]{held.Text,taskDraft.Trim()}.Where(t=>t!=""));taskFiles=[..held.Files,..taskFiles];taskAgent=S(held.Agent,"id");taskEdits=held.Edits;paintTaskComposer?.Invoke();
 }
 void PaintTaskLine()
 {
  if(taskLine is null)return;
  if(heldTask is {} held){
   bool going=held.Sending is not null;Button who=null!;who=Plain(Across(Avatar(held.Agent,24),Symbol("chevron-down",10)),"Dar a tarefa para outro agente",()=>{
    held.Until=DateTime.MaxValue;OpenTaskTeam(who,S(held.Agent,"id"),a=>{held.Agent=a.DeepClone();PaintTaskLine();},()=>held.Until=DateTime.UtcNow+taskPause);return Task.CompletedTask;});
   who.IsEnabled=!going;who.HorizontalAlignment=HorizontalAlignment.Left;who.Padding=new Thickness(4,3,6,3);who.ToolTip="Dar a tarefa para outro agente";((FrameworkElement)((Panel)who.Content).Children[1]).Margin=new Thickness(5,0,0,0);DockPanel.SetDock(who,Dock.Left);
   var text=OneLine(Label("",13.5));text.Margin=new Thickness(8,0,12,0);text.Inlines.Add(new Run(S(held.Agent,"name")){FontWeight=FontWeights.SemiBold});text.Inlines.Add(new Run((going?" está recebendo “":" vai receber “")+OneRow(held.Text)+"”"));AutomationProperties.SetLiveSetting(text,AutomationLiveSetting.Polite);
   var undo=Button("Desfazer",()=>{if(heldTask==held&&held.Sending is null){heldTask=null;ReturnHeld(held);PaintTaskLine();taskInput?.Focus();}return Task.CompletedTask;});
   var open=Button("Abrir",async()=>{if(await SendHeld()&&route=="Tarefas")await OpenTask(held.Chat);});
   foreach(var button in new[]{undo,open}){button.Margin=new Thickness(0,0,6,0);button.Padding=new Thickness(12,5,12,5);button.IsEnabled=!going;}var actions=Across(undo,open);DockPanel.SetDock(actions,Dock.Right);
   var line=new DockPanel();line.Children.Add(who);line.Children.Add(actions);line.Children.Add(text);
   taskLine.Content=new Border{Child=line,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(8,7,4,7),Margin=new Thickness(0,14,0,0)};return;
  }
  if(taskProblem==""){taskLine.Content=null;return;}
  var close=IconButton("close","Dispensar aviso",()=>{taskProblem="";PaintTaskLine();return Task.CompletedTask;},28);close.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(close,Dock.Right);
  var title=Label("A tarefa não foi enviada",13.5,true);title.Foreground=Tone("Danger");var reason=Label(taskProblem,13);reason.Margin=new Thickness(0,3,8,0);AutomationProperties.SetLiveSetting(reason,AutomationLiveSetting.Assertive);
  var box=new DockPanel();box.Children.Add(close);box.Children.Add(Stack(title,reason));var card=Card(box,"Pane",12,14);card.Margin=new Thickness(0,14,0,0);taskLine.Content=card;
 }
 static string OneRow(string text)=>string.Join(" ",text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));

 static readonly (string Key,string Title,int Shown)[] taskSections=[("needs_you","Precisa de você",int.MaxValue),("working","Trabalhando",int.MaxValue),("waiting","Na fila",int.MaxValue),("done","Vistas",6),("archived","Arquivadas",2)];
 // An answer being read stays where it was found: it only moves after the person leaves it.
 string SectionOf(JsonNode task)=>S(task,"chat")==taskOpen&&taskKept=="needs_you"&&S(task,"section")=="done"?taskKept:S(task,"section");
 void PaintTasks()
 {
  if(taskList is null||taskIntro is null)return;if(taskOpen!=""&&TaskOf(taskOpen) is null){CloseTask(false);return;} // it went to the trash
  var all=Rows(taskData,"tasks").ToList();var shown=taskData.ToJsonString()+taskOpen+taskKept+string.Join(",",wholeSections);if(shown==tasksShown)return;tasksShown=shown;
  if(TaskAgent is null)ChooseTaskAgent(LastUsed(TaskTeam));else paintTaskComposer?.Invoke();
  var kind=all.Count>0?"list":TaskTeam.Any()?"empty":"alone";if(taskIntro.Tag as string!=kind){taskIntro.Tag=kind;taskIntro.Content=kind=="list"?TasksTitle():TasksPitch();}
  var focused=(Keyboard.FocusedElement as FrameworkElement)?.Tag as string;taskList.Children.Clear();
  if(all.Count==0){taskList.Children.Add(TaskIdeas());return;}
  foreach(var (key,title,limit) in taskSections){
   var rows=all.Where(t=>SectionOf(t)==key).ToList();if(rows.Count==0)continue;bool whole=wholeSections.Contains(key);
   var name=Label(title,13,true);AutomationProperties.SetHeadingLevel(name,AutomationHeadingLevel.Level2);var count=Muted(rows.Count.ToString(),12.5);count.Margin=new Thickness(8,0,0,0);
   var head=Across(name,count);head.Margin=new Thickness(12,28,0,6);head.HorizontalAlignment=HorizontalAlignment.Left;taskList.Children.Add(head);
   foreach(var task in whole?rows:rows.Take(limit))taskList.Children.Add(TaskRow(task,key));
   if(rows.Count<=limit)continue;
   var more=Plain(Muted(whole?"Mostrar menos":$"Mostrar todas ({rows.Count})",12.5),(whole?"Mostrar menos: ":"Mostrar todas: ")+title,()=>{if(!wholeSections.Remove(key))wholeSections.Add(key);PaintTasks();return Task.CompletedTask;});
   more.HorizontalAlignment=HorizontalAlignment.Left;more.Padding=new Thickness(12,6,12,6);taskList.Children.Add(more);
  }
  if(focused is not null)_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{TaskButton(focused)?.Focus();});
 }
 Button? TaskButton(string identity)=>taskList?.Children.OfType<Button>().FirstOrDefault(b=>b.Tag as string==identity);
 static UIElement TasksTitle(){var title=Label("Tarefas",22,true);title.Margin=new Thickness(12,0,0,18);AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);return title;}
 UIElement TasksPitch()
 {
  bool team=TaskTeam.Any();var title=Label("Passe o trabalho e siga com o seu dia",24,true);title.TextAlignment=TextAlignment.Center;AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);
  var note=Muted(team?"Cada tarefa é uma conversa própria. A resposta fica esperando você aqui.":"Crie um agente para passar a primeira tarefa.",14);note.TextAlignment=TextAlignment.Center;note.Margin=new Thickness(0,10,0,0);
  var pitch=Stack(title,note);pitch.Margin=new Thickness(0,48,0,22);if(team)return pitch;
  var create=ActionButton("Criar agente","plus",async()=>{await Navigate("Agentes");await CreateAgent();},true);create.HorizontalAlignment=HorizontalAlignment.Center;create.Margin=new Thickness(0,18,0,0);pitch.Children.Add(create);return pitch;
 }
 UIElement TaskIdeas()
 {
  var list=new StackPanel{Margin=new Thickness(0,20,0,0)};if(!TaskTeam.Any())return list;
  foreach(var idea in new[]{"Resuma os arquivos da pasta e destaque o que mudou","Liste o que ficou pendente e sugira por onde começar","Escreva um rascunho de e-mail a partir das minhas notas"}){
   var text=OneLine(Label(idea,14));text.Margin=new Thickness(12,0,0,0);var row=Plain(Across(Symbol("bulb",18),text),"Usar a ideia: "+idea,()=>{taskDraft=idea;paintTaskComposer?.Invoke();if(taskInput is not null){taskInput.Focus();taskInput.CaretIndex=idea.Length;}return Task.CompletedTask;});
   row.HorizontalContentAlignment=HorizontalAlignment.Left;row.Padding=new Thickness(10,8,10,8);Corner.SetRadius(row,new CornerRadius(12));list.Children.Add(row);
  }
  return list;
 }
 static (string Text,string Tone,string Icon) TaskState(JsonNode task)=>S(task,"state") switch{
  "needs_input"=>("Tem uma pergunta","Warn","chat"),"limit"=>("Cota acabou","Warn","gauge"),"queued"=>("Na fila","Muted","clock"),"succeeded"=>("Respondida",S(task,"section")=="needs_you"?"Accent":"Muted","check"),
  "failed"=>("Falhou","Danger","close"),"stopped"=>("Interrompida","Muted","stop"),var state when Underway(state)=>("Trabalhando","Accent","refresh"),_=>("Interrompida","Danger","close")};
 FrameworkElement TaskMark(JsonNode task)
 {
  var (text,tone,icon)=TaskState(task);var mark=(FrameworkElement)Symbol(icon,18,Tone(tone));mark.ToolTip=text;
  if(icon=="refresh"&&SystemParameters.ClientAreaAnimation&&!Smoke)mark.BeginAnimation(OpacityProperty,new DoubleAnimation(1,.35,TimeSpan.FromMilliseconds(900)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase()});
  return mark;
 }
 Button TaskRow(JsonNode task,string section)
 {
  string identity=S(task,"chat"),title=S(task,"title");var (state,tone,_)=TaskState(task);bool selected=identity==taskOpen;
  var grid=new Grid();foreach(var width in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,GridLength.Auto})grid.ColumnDefinitions.Add(new(){Width=width});
  var name=OneLine(Label(title,14,section=="needs_you"));name.Margin=new Thickness(12,0,12,0);var words=OneLine(Muted(state,12.5));words.Foreground=Tone(tone);var face=Avatar(new JsonObject{["id"]=S(task,"agent")},24);face.Margin=new Thickness(12,0,0,0);
  UIElement[] cells=[TaskMark(task),name,words,face];for(int i=0;i<cells.Length;i++){Grid.SetColumn(cells[i],i);grid.Children.Add(cells[i]);}
  var row=Plain(grid,$"{title}, {S(task,"name")}, {state}",()=>{if(!selected)return OpenTask(identity);CloseTask();return Task.CompletedTask;});row.Tag=identity;row.Padding=new Thickness(12,9,10,9);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(row,new CornerRadius(12));if(selected)row.Background=AgentSelection(S(task,"agent"));
  var about=string.Join(" · ",new[]{S(task,"name"),S(task,"profile"),True(task,"by_opus")?"a pedido de "+CallName:"",DateLabel(S(task,"when"),true)}.Where(p=>p!=""));row.ToolTip=new TextBlock{Text=S(task,"preview")==""?about:about+"\n"+S(task,"preview"),TextWrapping=TextWrapping.Wrap,MaxWidth=380};
  var menu=new ContextMenu();void Add(string label,Func<Task> action,bool enabled=true){var item=new MenuItem{Header=label,IsEnabled=enabled};AutomationProperties.SetName(item,label);item.Click+=async(_,_)=>await Run(action);menu.Items.Add(item);}
  Add("Abrir na conversa",()=>OpenTaskChat(identity));Add(True(task,"archived")?"Restaurar":"Arquivar",()=>FileTask(identity),CanFile(task));row.ContextMenu=menu;return row;
 }
}
