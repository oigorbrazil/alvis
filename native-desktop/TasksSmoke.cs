using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Exercise the quota and responsive layout independently of voice and account setup.
 async Task ExerciseQueueAndTaskPanel()
 {
  if(!Smoke||S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("É preciso um serviço de teste.");
  workspace=S(await Workspace("add-workspace",new{name="Fila e tarefas"}),"id");
  var created=await Workspace("add-agent",new{name="Agente de teste",provider="codex",request=Guid.NewGuid().ToString(),path=""});
  await Agents();await OpenAgent(Rows(catalog,"bots").Single(x=>S(x,"id")==S(created,"id")));
  await ExerciseQuotaQueue();
  var worker=await Workspace("add-agent",new{name="Revisor de teste",provider="claude",request=Guid.NewGuid().ToString(),path=""});
  string identity=Guid.NewGuid().ToString();
  await Workspace("start-task",new{agent=S(worker,"id"),chat=identity,request=Guid.NewGuid().ToString(),prompt="Organize as referências",mode="read-only"});
  await InvokeNavigation("Tarefas");await OpenTask(identity);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  taskReply!.Text="Rascunho que precisa ficar";
  WindowState=WindowState.Minimized;
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await CheckTaskWidth();
  // Test both sides of the breakpoint without depending on monitor DPI or the rail width.
  foreach(double width in new[]{TaskListMin+TaskSideMin,TaskListMin+TaskSideMin-1,420,TaskListMin+TaskSideMin+1}){
   taskPlace!.Width=width;taskPlace.UpdateLayout();
   bool split=width>=TaskListMin+TaskSideMin;
   if(taskGrid!.Children[0].IsVisible!=split||taskGrid.Children[2].IsVisible!=split||
      !taskSide!.IsVisible||Math.Abs(taskGrid.ColumnDefinitions[0].ActualWidth+taskSide.ActualWidth-width)>1||
      (!split&&Math.Abs(taskSide.ActualWidth-width)>1))throw new IOException($"Largura incorreta para {width}.");
  }
  taskPlace!.ClearValue(WidthProperty);
  if(taskReply.Text!="Rascunho que precisa ficar"||taskOpen!=identity)throw new IOException("A mudança de largura perdeu o rascunho.");
 }
 async Task CheckTaskWidth()
 {
  async Task Until(Func<bool> ready,string message){for(int i=0;i<200&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message);}
  // A minimized window can report the previous layout until the restore completes.
  if(WindowState!=WindowState.Normal)WindowState=WindowState.Normal;
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var (wide,least)=(ActualWidth,MinWidth);
  try{
   MinWidth=600;Width=700;
   await Until(()=>Math.Abs(ActualWidth-700)<2,"A janela de teste não foi redimensionada.");
   bool Fits()=>taskSide!.IsVisible&&!taskGrid!.Children[0].IsVisible&&!taskGrid.Children[2].IsVisible
    &&taskPlace!.ActualWidth>0&&Math.Abs(taskSide.ActualWidth-taskPlace.ActualWidth)<1;
   await Until(Fits,"O painel não ocupou a largura disponível.");
   await Screenshot("--tasks-narrow-screenshot");
  }catch(IOException e){
   throw new IOException($"{e.Message} Janela={WindowState}/{ActualWidth}, espaço={taskPlace!.ActualWidth}, lista={taskGrid!.Children[0].Visibility}, painel={taskSide!.ActualWidth}, zoom={NativeTheme.Scale}.",e);
  }finally{Width=wide;MinWidth=least;}
  await Until(()=>Math.Abs(ActualWidth-wide)<2,$"A janela não voltou ao tamanho de {wide}.");
  if(taskPlace!.ActualWidth>=TaskListMin+TaskSideMin)
   await Until(()=>taskGrid!.Children[0].IsVisible&&taskGrid.Children[2].IsVisible&&taskSide!.ActualWidth>=TaskSideMin,"A lista não voltou ao alargar a janela.");
 }
 // The page with a team and no task yet.
 async Task ExerciseEmptyTasks()
 {
  await InvokeNavigation("Tarefas");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);var words=string.Join(" ",Descendants<TextBlock>(page).Select(t=>t.Text));
  if(!words.Contains("Passe o trabalho")||!words.Contains("Somente leitura"))throw new IOException("A tela de tarefas vazia não abriu: "+words);await Screenshot("--tasks-empty-screenshot");
  var pitch=Descendants<TextBlock>(page).Single(t=>t.Text.StartsWith("Passe o trabalho"));
  var submit=Descendants<Button>(page).Single(b=>AutomationProperties.GetName(b)=="Passar a tarefa");
  if(pitch.FontSize!=24||taskInput?.FontSize!=14||submit.Height!=28)
   throw new IOException("Medidas inesperadas no título, no campo ou no envio de Tarefas.");
  await InvokeNativeButton(Descendants<Button>(page).First(b=>AutomationProperties.GetName(b).StartsWith("Usar a ideia: ")));if(taskDraft==""||taskInput!.Text!=taskDraft)throw new IOException("A ideia não foi para o campo.");
  taskDraft="";await Navigate("Agentes");
 }
 // A task from the request to the archive: taken back, sent, asked about, read, continued and filed.
 async Task ExerciseTasks(JsonNode writer)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Select(b=>string.Concat(b.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text))+" "+(b.Inlines.Count==0?b.Text:"")));
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+lastActionError);}
  async Task Press(string name){await Until(()=>operations==0&&Descendants<Button>(page).Any(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name),"Falta o botão "+name);await InvokeNativeButton(Descendants<Button>(page).First(b=>AutomationProperties.GetName(b)==name));await Until(()=>operations==0,"A ação não terminou: "+name);}
  JsonNode? Task1(string title)=>Rows(taskData,"tasks").FirstOrDefault(t=>S(t,"title")==title);
  async Task Section(string title,string section){for(int i=0;i<300;i++){if(Task1(title) is JsonNode found&&SectionOf(found)==section)return;await RefreshTasks();await Task.Delay(40);}throw new IOException($"“{title}” não chegou em {section}: "+Task1(title)?.ToJsonString());}
  async Task Row(string title){var identity=S(Task1(title),"chat");await Until(()=>operations==0&&TaskButton(identity) is not null,"Falta a linha "+title);await InvokeNativeButton(TaskButton(identity)!);await Until(()=>operations==0,"A linha não respondeu: "+title);}

  // What Alvis handed over is already here.
  var pause=taskPause;taskPause=TimeSpan.FromMinutes(1);await InvokeNavigation("Tarefas");Check(Seen(page).Contains("Precisa de você")&&Seen(page).Contains("Respondida"),"As tarefas passadas pelo Alvis não apareceram: "+Seen(page));int had=Rows(taskData,"tasks").Count();
  // The agent is chosen in the field, whatever its profile, and brings its own permission.
  ChooseTaskAgent(TaskTeam.Single(a=>S(a,"id")==S(writer,"id")));await Until(()=>Seen(page).Contains("Para Escritor")&&Seen(page).Contains("Somente leitura"),"O agente escolhido não aparece no campo.");
  await Press("Permissão da tarefa");Check(taskEdits&&Seen(page).Contains("Pode alterar arquivos"),"A permissão não mudou.");await Press("Permissão da tarefa");Check(!taskEdits,"A permissão não voltou.");
  voiceScript.Enqueue("Organize as referências");await Press("Ditar a tarefa");await Until(()=>taskInput!.Text=="Organize as referências"&&!dictating,"A fala não foi para o campo.");
  var note=Path.Combine(Path.GetTempPath(),$"alvis-{Guid.NewGuid():N}.md");await File.WriteAllTextAsync(note,"Referências do projeto.");
  try{
   AddTaskFiles([note]);await Press("Passar a tarefa");Check(heldTask is not null&&taskInput!.Text==""&&taskFiles.Count==0&&Seen(taskLine).Contains("Escritor vai receber “Organize as referências”"),"A tarefa não ficou em espera: "+Seen(taskLine));Check(!Descendants<Button>(page).First(b=>AutomationProperties.GetName(b)=="Passar a tarefa").IsEnabled,"O botão de envio ficou ligado com o campo vazio.");
   await Screenshot("--tasks-held-screenshot");await Press("Desfazer");Check(heldTask is null&&taskInput!.Text=="Organize as referências"&&taskFiles.Count==1,"Desfazer não devolveu o pedido.");
   await RefreshTasks();Check(Rows(taskData,"tasks").Count()==had,"Uma tarefa desfeita foi enviada.");
   // The pause ends by itself, even on another page.
   taskPause=TimeSpan.FromMilliseconds(250);await Press("Passar a tarefa");await Navigate("Ideias");await Until(()=>heldTask is null,"A tarefa não saiu da espera.");Check(taskProblem=="","A tarefa não foi enviada: "+taskProblem);
   await InvokeNavigation("Tarefas");await Section("Organize as referências","needs_you");
  }finally{File.Delete(note);}
  // Refused by the service: the text comes back and the reason is in the page.
  taskDraft="Leia o arquivo";paintTaskComposer!();taskFiles.Add(note);await Press("Passar a tarefa");await Until(()=>taskProblem!=""&&taskInput!.Text=="Leia o arquivo"&&Seen(taskLine).Contains("A tarefa não foi enviada"),"A falha do envio não foi contada.");
  await Press("Dispensar aviso");taskFiles.Clear();taskDraft="";paintTaskComposer();

  // At work and then with a question, answered beside the list.
  taskInput!.Text="wait pela lista de fornecedores";await Press("Passar a tarefa");await Section("wait pela lista de fornecedores","working");
  taskInput.Text=":ask-native: Prepare o cadastro";await Press("Passar a tarefa");await Section(":ask-native: Prepare o cadastro","needs_you");Check(Seen(taskList).Contains("Tem uma pergunta")&&Seen(taskList).Contains("Trabalhando"),"Os estados não aparecem na lista: "+Seen(taskList));
  await Row(":ask-native: Prepare o cadastro");await Until(()=>Seen(taskSide).Contains("Qual banco usar?"),"A pergunta não apareceu no painel.");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Screenshot("--tasks-question-screenshot");
  await Press("Recusar");await Until(()=>Seen(taskSide).Contains("Pergunta recusada."),"A resposta não chegou ao agente.");for(int i=0;i<200&&taskActive!="";i++){await RefreshTasks();await Task.Delay(40);}Check(taskActive=="","A tarefa não terminou depois da pergunta.");
  await Row("wait pela lista de fornecedores");await Press("Interromper execução");await Section("wait pela lista de fornecedores","done");

  // Reading marks it as seen, but the row only moves after the panel closes.
  await Row("Organize as referências");await Until(()=>Seen(taskSide).Contains("nota")||Seen(taskSide).Contains("Anexo"),"O anexo não aparece na tarefa.");Check(Descendants<RichTextBox>(taskSide!).Any()||Seen(taskSide).Contains("Resposta de teste"),"A resposta não aparece no painel.");
  await RefreshTasks();Check(S(Task1("Organize as referências"),"section")=="done"&&SectionOf(Task1("Organize as referências")!)=="needs_you","A tarefa lida mudou de lugar com o painel aberto.");
  Check(taskSide!.ActualWidth>=TaskSideMin&&taskGrid!.Children[0].IsVisible==taskPlace!.ActualWidth>=TaskListMin+TaskSideMin,"O painel não respeita a largura.");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Screenshot("--tasks-screenshot");
  taskReply!.Text="Inclua os prazos";await Press("Enviar ao agente");await Until(()=>Descendants<TextBox>(taskSide!).Any(b=>b.Text=="Inclua os prazos"&&b.IsReadOnly),"A continuação não apareceu.");for(int i=0;i<200&&taskActive!="";i++){await RefreshTasks();await Task.Delay(40);}
  await CheckTaskWidth();
  taskReply!.Focus();var escape=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Escape){RoutedEvent=Keyboard.KeyDownEvent};taskReply.RaiseEvent(escape);Check(taskOpen==""&&!taskSide!.IsVisible,"Esc não fechou o painel.");await Section("Organize as referências","done");

  // Archived, taken back with one click, and archived again.
  await Row("Organize as referências");await Press("Arquivar tarefa");Check(taskOpen==""&&undoBar.IsVisible,"Arquivar não fechou o painel nem ofereceu desfazer.");await Section("Organize as referências","archived");
  await InvokeNativeButton(undoButton);await Section("Organize as referências","done");await FileTask(S(Task1("Organize as referências"),"chat"));HideUndo();await Section("Organize as referências","archived");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Screenshot("--tasks-list-screenshot");
  await Row("Organize as referências");await Press("Abrir na conversa");Check(route=="Agentes"&&agent==S(writer,"id")&&chat==S(Task1("Organize as referências"),"chat"),"A conversa da tarefa não abriu.");
  taskPause=pause;
 }
}
