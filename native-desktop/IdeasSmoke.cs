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
 // From the first suggestions to work under way: dismissed, explained, thought up by Alvis and started in each way.
 async Task ExerciseIdeas(JsonNode writer)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Select(b=>string.Concat(b.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text))+" "+(b.Inlines.Count==0?b.Text:"")));
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+lastActionError);}
  Button? Named(string name)=>Descendants<Button>(page).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  async Task Press(string name){await Until(()=>operations==0&&Named(name) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name)!);await Until(()=>operations==0,"A ação não terminou: "+name);await Settle();}
  JsonNode? Titled(string title)=>Rows(ideaData,"ideas").FirstOrDefault(i=>S(i,"title")==title);
  async Task Back(){await InvokeNavigation("Ideias");await Until(()=>route=="Ideias"&&ideaList is not null&&operations==0,"A página de ideias não voltou.");await Settle();}

  // The app's own ideas are there at once, by theme, without any request.
  await Back();var first=Seen(page);foreach(var part in new[]{"Ideias","Separei o que seus agentes","Resumo da manhã","Encontre o que ficou para depois","Projetos","Seu Alvis"})Check(first.Contains(part),"Falta em Ideias: "+part+" -> "+first);
  Check(!IdeasThinking&&!True(ideaData,"auto"),"A página pediu ideias sozinha.");await Screenshot("--ideas-first-screenshot");
  await Press("Por agente");
  ComboBox Filter()=>Descendants<ComboBox>(ideaHead!).Single(b=>AutomationProperties.GetName(b)=="Filtrar por agente");
  Filter().SelectedItem=Filter().Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,S(writer,"id")));await Settle();
  Check(Descendants<PetView>(ideaList!).Any()&&Rows(ideaData,"ideas").Where(IdeaVisible).All(i=>S(i,"agent")==S(writer,"id")),"O filtro não isolou o agente.");
  if(args.Contains("--exercise-ideas")){
   await Press("Pensar em novas");await Until(()=>!IdeasThinking,"A rodada individual não terminou.");
   Check(Rows(ideaData,"ideas").Any(i=>True(i,"by_opus")&&S(i,"scope")=="agent"&&IdeaVisible(i)),"A ideia individual não foi para o filtro escolhido.");
  }
  await Screenshot("--ideas-agents-screenshot");
  await Press("Em equipe");
  if(IdeaTeam.Count()>1){
   if(args.Contains("--exercise-ideas")){
    await Press("Pensar em novas");await Until(()=>!IdeasThinking,"A rodada em dupla não terminou.");
    Check(Rows(ideaData,"ideas").Any(i=>True(i,"by_opus")&&S(i,"scope")=="team"&&IdeaVisible(i)),"A sugestão da dupla não apareceu.");
   }
   var pair=Rows(ideaData,"ideas").First(IdeaVisible);
   Check(S(pair,"reviewer")!=S(pair,"agent"),"O mesmo agente apareceu nos dois passos.");
   await Until(()=>Named("Ver a ideia: "+S(pair,"title")) is Button row&&Descendants<PetView>(row).Count()==2,"Faltaram os dois pets.");
   await Screenshot("--ideas-team-screenshot");
   await Press("Ver a ideia: "+S(pair,"title"));
   var drafts=Descendants<TextBox>(ideaLayer!).ToList();Check(drafts.Count==2,"Faltam os dois pedidos.");
   drafts[1].Text="";Check(Named("Criar fluxo")==null,"A revisão em branco foi aceita.");
   drafts[1].Text="Verifique os prazos propostos e ajuste a entrega.";await Screenshot("--ideas-pair-screenshot");
   await Press("Criar fluxo");await Until(()=>route=="Automações"&&flowBoard!=null,"O fluxo da dupla não abriu.");
   Check(!True(flowPage["workflow"],"enabled"),"A dupla começou sem confirmação.");
   await Back();await Flow("remove",flowOpen);flowOpen="";
  }
  await Press("Para você");
  // Not interested: the line turns into the question, the reason is kept and undo brings it back.
  const string risks="Procure riscos antes da próxima entrega";await Press("Ver a ideia: "+risks);Check(closeIdea is not null&&Seen(ideaLayer).Contains("Como funciona"),"A ideia não abriu.");await Press("Não me interessa");
  Check(closeIdea is null&&Titled(risks) is null&&Seen(ideaList).Contains("Ideia dispensada."),"A ideia não foi dispensada.");await Press("Motivo: Específica demais");Check(Seen(ideaList).Contains("Anotado."),"O motivo não foi guardado.");
  await Press("Desfazer: "+risks);Check(Titled(risks) is not null&&!Seen(ideaList).Contains("Anotado."),"A ideia não voltou.");
  // A gap in the request has to be filled before it can leave. Escape closes and nothing is sent.
  await Press("Ver a ideia: Chegue pronto à próxima reunião");Check(Named("Vamos lá") is null&&Seen(ideaLayer).Contains("Complete o trecho"),"O pedido incompleto podia ser enviado.");
  var box=Descendants<TextBox>(ideaLayer!).Single();box.Text=box.Text.Replace("[assunto]","os fornecedores");Check(Named("Vamos lá") is not null,"O pedido completo não foi aceito.");
  box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});Check(closeIdea is null&&ideaLayer!.Visibility!=Visibility.Visible,"Esc não fechou a ideia.");

  // Alvis thinks when asked, and its ideas lead the page.
  await Press("Pensar em novas");Check(IdeasThinking&&Seen(ideaHead).Contains("Pensando em ideias"),"A página não mostra que o Alvis está pensando.");
  for(int i=0;i<300&&IdeasThinking;i++){await RefreshIdeas();await Task.Delay(40);}await Settle();
  const string guide="Transforme as anotações do frete em um guia",waiting="Receba os pedidos parados toda manhã",step="Converse sobre o próximo passo da loja";
  Check(S(ideaData,"problem")==""&&new[]{guide,waiting,step}.All(t=>True(Titled(t),"featured"))&&Seen(ideaHead).Contains("Últimas ideias em"),"As ideias do Alvis não chegaram: "+S(ideaData,"problem"));
  if(Named("Ver mais em Projetos") is not null){await Press("Ver mais em Projetos");Check(Named("Ver menos em Projetos") is not null,"O tema não abriu inteiro.");await Press("Ver menos em Projetos");}
  await Screenshot("--ideas-screenshot");
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=700;await Settle();Check(Named("Ver a ideia: "+guide)!.ActualWidth>300,"A linha não cabe na janela estreita.");await Screenshot("--ideas-narrow-screenshot");Width=wide;MinWidth=least;await Until(()=>Math.Abs(ActualWidth-wide)<2,"A janela não voltou ao tamanho.");

  // One becomes a task, with what was reviewed here.
  await Press("Ver a ideia: "+guide);Check(Seen(ideaLayer).Contains("Quem faz")&&Seen(ideaLayer).Contains(S(writer,"name"))&&Seen(ideaLayer).Contains("Uma tarefa"),"A ideia não diz quem faz: "+Seen(ideaLayer));await Screenshot("--idea-task-screenshot");
  Descendants<TextBox>(ideaLayer!).Single().Text="Escreva o guia do frete";await Press("Vamos lá");await Until(()=>route=="Tarefas"&&taskOpen!=""&&S(TaskOf(taskOpen),"title")=="Escreva o guia do frete","A ideia não virou tarefa.");
  Check(S(TaskOf(taskOpen),"agent")==S(writer,"id")||S(TaskOf(taskOpen),"name")==S(writer,"name"),"A tarefa foi para outro agente.");await Back();Check(Titled(guide) is null,"A ideia usada continuou na página.");
  // Another becomes a workflow, paused.
  await Press("Ver a ideia: "+waiting);Check(Seen(ideaLayer).Contains("dias úteis às 08:00"),"O horário não aparece.");await Screenshot("--idea-routine-screenshot");await Press("Vamos lá");
  await Until(()=>route=="Automações"&&flowBoard is not null&&S(flowPage["workflow"],"name")==waiting,"A ideia não virou workflow.");Check(!True(flowPage["workflow"],"enabled"),"A agenda começou ligada.");await Back();await Flow("remove",flowOpen);flowOpen="";
  // A talk with Alvis, and a conversation picked up where it stopped.
  await Press("Ver a ideia: "+step);await Press("Vamos lá");await Until(()=>route=="Agentes"&&VoiceChat&&chat!="","A conversa com o Alvis não abriu.");await WaitForFakeTurn();var (talk,talkProject,talkAgent)=(chat,project,agent);await Back();
  OpenIdea(new JsonObject{["id"]="app-voice",["kind"]="chat",["title"]="Retome a conversa",["text"]="Ela está parada há dias.",["group"]="projetos",["icon"]="chat",["prompt"]="Resuma em que ponto paramos.",["place"]=new JsonObject{["workspace"]=workspace,["project"]=talkProject,["agent"]=talkAgent,["chat"]=talk}},null);await Settle();
  await Press("Vamos lá");await Until(()=>route=="Agentes"&&chat==talk&&prompt?.Text=="Resuma em que ponto paramos.","A conversa não voltou com o pedido no campo.");prompt!.Text="";
  await Back();Check(Titled("Chame o Alvis sem tocar no teclado") is null,"A ideia usada continuou na página.");
  await Navigate("Biblioteca");
 }
}
