using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 string lastTurnId="",followedTurn="";
 bool limitHoldsQueue,limitResumePaused;
 TextBlock? limitNote;
 JsonNode? limitShown;
 static string ExecutorLabel(JsonNode profile)=>S(profile,"name")==ProviderName(S(profile,"provider"))?S(profile,"name"):S(profile,"name")+" · "+OptionLabel(S(profile,"provider"));
 static string ProviderName(string value)=>value switch{"claude"=>"Claude","agy"=>"Antigravity",_=>"Codex"};
 // The quota ended in the middle of an answer: say so and offer to go on with the other provider.
 UIElement LimitCard(JsonNode turn)
 {
  var limit=turn["limit"]!;var from=S(limit,"provider");var next=S(limit,"next");var request=S(turn,"id");
  if(request!=lastTurnId)return Muted($"O limite do {ProviderName(from)} acabou nesta resposta.",12);
  var automatic=True(turn,"quota_resume");limitShown=limit.DeepClone();limitShown["automatic"]=automatic;limitNote=Muted("",13);limitNote.Margin=new Thickness(0,4,0,14);UpdateLimitNote();
  var again=Button("Tentar de novo com "+ProviderName(from),()=>ContinueTurn(request,from));
  var actions=next==""?Row(again):Row(Button("Continuar com "+ProviderName(next),()=>ContinueTurn(request,next),true),again);actions.Margin=new Thickness(0,0,0,-8);
  if(automatic){
   var skip=Button("Cancelar retomada",()=>QueueAction(new{chat,operation="skip-resume",turn=request}));
   skip.ToolTip="Manter as mensagens na fila sem retomar esta resposta.";skip.Margin=new Thickness(0,0,4,8);actions.Children.Add(skip);
  }
  var card=Card(Stack(Label($"O limite do {ProviderName(from)} acabou",14,true),limitNote,actions),"Pane",16,12);card.Margin=new Thickness(0,8,0,12);return card;
 }
 void UpdateLimitNote()
 {
  if(limitNote is null||limitShown is null)return;
  var next=S(limitShown,"next");var words=new List<string>();var renewal=Renewal(S(limitShown,"provider"));
  if(renewal!="")words.Add($"Renova em {renewal}.");
  if(True(limitShown,"automatic"))
   words.Add(limitResumePaused?"Fila pausada. Ao retomá-la, o agente vai terminar este pedido primeiro, assim que houver cota.":"Quando a cota voltar, vou continuar de onde parei antes de responder às mensagens da fila.");
  else words.Add("Você pode retomar este pedido manualmente. As novas mensagens continuam na fila.");
  if(next=="")words.Add("O outro provedor também atingiu o limite.");
  else{
   words.Add($"O {ProviderName(next)} pode continuar do ponto em que a resposta parou"+(agentQuota?["providers"]?[next]?["remainingPercent"] is JsonNode left?$" e tem {Percent(left)} de cota.":"."));
   if(limitHoldsQueue)words.Add($"Se continuar com {ProviderName(next)}, os pedidos em espera também vão para ele.");
  }
  limitNote.Text=string.Join(" ",words);
 }
 // Every exhausted window must renew before the provider answers again.
 string Renewal(string name)
 {
  var dates=Rows(agentQuota?["providers"]?[name],"windows").Where(w=>S(w,"id")!="opus"&&S(w,"resetsAt")!=""&&double.TryParse(S(w,"remainingPercent"),NumberStyles.Float,CultureInfo.InvariantCulture,out var left)&&left<1).Select(w=>S(w,"resetsAt")).OrderBy(d=>DateTimeOffset.TryParse(d,out var at)?at:DateTimeOffset.MinValue).ToList();
  return dates.Count==0?"":DateLabel(dates[^1],true);
 }
 async Task ContinueTurn(string turn,string with)
 {
  await Workspace("continue",new{chat,turn,provider=with,request=Guid.NewGuid().ToString()});
  projectData=await Workspace("project");
  await RefreshChat();UpdateChatTabs();
 }
 // After a continuation, the next messages go to whoever is answering now.
 void FollowContinuation(List<JsonNode> turns)
 {
  var moved=turns.LastOrDefault(t=>S(t,"continued")!="");
  if(moved is null||followedTurn==S(moved,"id")||S(turns[^1],"profile_id")!=S(moved,"profile_id"))return;
  followedTurn=S(moved,"id");
  if(ProfileOf(S(moved,"profile_id")) is not null)ChooseExecutor(S(moved,"profile_id"));
 }
}
