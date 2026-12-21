using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // The steps of a request, from the first thought to the summary, with no provider: each stage is drawn as a reading of the chat.
 async Task ExerciseActivity()
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Atividade do agente: "+message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  var kept=page.Content;var body=new StackPanel{Width=620,Margin=new Thickness(40),VerticalAlignment=VerticalAlignment.Top};
  static JsonObject Step(int n,string state="done",string kind="read")=>new(){["id"]="s"+n,["kind"]=kind,["text"]=kind=="run"?state=="running"?"Executando":state=="failed"?"Executou com erro":"Executou":state=="running"?"Lendo":"Leu",["detail"]=kind=="run"?"npm test":$"src/arquivo-{n}.cs",["state"]=state};
  void Stage(string state,JsonObject[] steps,int summed=0,bool live=false,string answer=""){
   var flow=new JsonArray();if(summed>0){var item=new JsonObject{["group"]=$"Leu {summed} arquivos",["steps"]=new JsonArray(steps.Take(summed).Select(s=>(JsonNode?)S(s,"id")).ToArray())};if(live)item["live"]=true;flow.Add(item);}
   var turn=new JsonObject{["id"]="activity-test",["state"]=state,["created"]=DateTimeOffset.UtcNow.AddSeconds(-12).ToUnixTimeSeconds(),["tail"]=answer,["steps"]=new JsonArray(steps),["flow"]=flow};
   body.Children.Clear();AddFlow(body,turn);AddActivity(body,turn,agent,"");
  }
  string[] Texts()=>Descendants<TextBlock>(body).Where(t=>t.IsVisible).Select(t=>new TextRange(t.ContentStart,t.ContentEnd).Text).ToArray();
  try{
   Show(body);Stage("running",[]);await Idle();Check(Texts().Contains("Pensando…")&&Texts().Any(t=>t.EndsWith(" s")),"faltou o começo: "+string.Join(" | ",Texts()));
   var pet=Descendants<PetView>(body).Single();
   Check(pet.State==PetMood.Thinking&&pet.Look==LookFor(agent==""?AssistantPet:agent),"pet incorreto no começo da resposta.");
   Stage("running",[Step(1,"running")]);await Idle();Check(Texts().Contains("Lendo os arquivos…")&&Texts().Contains("Lendo src/arquivo-1.cs"),"o passo atual não apareceu.");
   var view=liveActivities["activity-test"];var first=Descendants<DockPanel>(view.List).First();double one=view.List.ActualHeight;
   Check(view.Pose==PetMood.Reading,"o pet não abriu o livro.");
   Stage("running",[Step(1),Step(2,"running")],1,true);await Idle();
   Check(liveActivities["activity-test"]==view&&Texts().Contains("Leu src/arquivo-1.cs")&&!Texts().Contains("Leu 1 arquivos")&&view.List.ActualHeight>one,"a lista não continuou na mesma leitura.");
   var many=Enumerable.Range(1,9).Select(n=>Step(n)).Append(Step(10,"failed","run")).Append(Step(11,"running","run")).ToArray();
   Stage("running",many,10,true);await Idle();await Idle();
   Check(Texts().Contains("Trabalhando…")&&view.List.ActualHeight==208&&view.List.OpacityMask is not null,"a lista passou do limite de altura.");
   var last=Descendants<DockPanel>(view.List).Last();double foot=last.TranslatePoint(new Point(0,last.ActualHeight),view.List).Y;Check(foot is >180 and <=208.5,"o passo atual ficou fora da lista: "+foot);
   await Screenshot("--activity-screenshot",body);
   showMotion=true;liveActivities.Clear();Stage("running",many.Take(9).Select(s=>(JsonObject)s.DeepClone()).ToArray(),8,true);await Task.Delay(500);
   Stage("running",Enumerable.Range(1,9).Select(n=>Step(n)).Append(Step(10,"running","run")).ToArray(),9,true);await Task.Delay(90);await Screenshot("--activity-sliding-screenshot",body);await Task.Delay(400);
   var list=liveActivities["activity-test"].List;Stage("running",Enumerable.Range(1,10).Select(n=>Step(n)).ToArray(),10,false,"Encontrei o motivo.");await Task.Delay(60);
   Check(body.Children.Contains(list)&&Texts().Contains("Leu 10 arquivos")&&Texts().Contains("Escrevendo…"),"o trecho encerrado não virou resumo.");
   for(int i=0;i<60&&body.Children.Contains(list);i++)await Task.Delay(25);Check(!body.Children.Contains(list),"a lista encerrada continuou na tela.");
   foreach(var (kind,mood) in new[]{("search",PetMood.Searching),("web",PetMood.Searching),("memory",PetMood.Reading),("list",PetMood.Reading),("edit",PetMood.Working)}){
    Stage("running",[Step(1),Step(2,"running",kind),Step(3)],3,true);await Idle();
    Check(liveActivities["activity-test"].Pose==mood,"gesto incorreto durante "+kind);
   }
   Stage("needs_input",[]);await Idle();
   Check(liveActivities["activity-test"].Pose==PetMood.Waiting,"o pet não pediu atenção.");
   Stage("running",[Step(1,"running","web")]);await Idle();
   Stage("succeeded",Enumerable.Range(1,10).Select(n=>Step(n)).ToArray(),10,false,"Pronto.");await Idle();Check(liveActivities.Count==0&&!Texts().Any(t=>t.EndsWith("…")),"a resposta pronta ainda mostra trabalho: "+string.Join(" | ",Texts()));
   Check(Texts().Contains("Concluído")==Lively,"faltou a comemoração ao terminar.");
   Stage("succeeded",[],answer:"Pronto.");await Idle();
   Check(!Texts().Contains("Concluído"),"o histórico repetiu a comemoração.");
   foreach(var end in new[]{"failed","cancelled","stopped"}){
    Stage("running",[]);Stage(end,[]);await Idle();
    Check(!Texts().Contains("Concluído"),"comemorou sem sucesso: "+end);
   }
  }finally{showMotion=false;liveActivities.Clear();workingClock=null;page.Content=kept;}
  await Idle();
 }
}
