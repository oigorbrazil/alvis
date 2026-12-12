using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 TextBlock? contextUsageLabel;
 UIElement QuestionCards(JsonNode turn)
 {
  var list=new StackPanel();
  foreach(var card in Rows(turn,"questions")){
   var content=new StackPanel();foreach(var question in Rows(card,"questions")){content.Children.Add(Label(S(question,"question"),14,true));if(S(card,"state")!="pending")content.Children.Add(Muted(S(card["answers"],S(question,"id")),13));else if(Rows(question,"options").Any())content.Children.Add(Muted("Sugestões: "+string.Join(" · ",Rows(question,"options").Select(o=>o.ToString())),12));}
   if(S(card,"state")=="pending"){
    var request=S(turn,"id");var interaction=S(card,"id");
    var reply=Row(ActionButton("Responder","send",()=>Form("Resposta ao agente",Rows(card,"questions").Select(q=>new Field(S(q,"id"),S(q,"question"),"",Rows(q,"options").Any()?Rows(q,"options").Select(x=>x.ToString()).ToArray():null,false,true,true)).ToArray(),async values=>{await Workspace("answer",new{chat,request,interaction,answers=values});await RefreshChat();}),true),
     Button("Recusar",async()=>{await Workspace("answer",new{chat,request,interaction,cancelled=true});await RefreshChat();}));reply.Margin=new Thickness(0,14,0,-8);content.Children.Add(reply);
   }else if(S(card,"cancelled")=="true")content.Children.Add(Muted("Pergunta recusada.",12));else if(card["answers"] is null)content.Children.Add(Muted("Pergunta encerrada sem resposta.",12));
   var panel=Card(content,"Pane",16,12);panel.Margin=new Thickness(0,8,0,12);list.Children.Add(panel);
  }
  return list;
 }
 void UpdateContextUsage(List<JsonNode> turns)
 {
  if(contextUsageLabel is null)return;
  var usage=turns.LastOrDefault()?["contextUsage"];
  if(S(usage,"compaction")=="running"){contextUsageLabel.Text="Contexto · compactando no provedor…";return;}
  if(S(usage,"stale")=="true"||!double.TryParse(S(usage,"windowTokens"),out var window)||window<=0||!double.TryParse(S(usage,"usedTokens"),out var used)){
   contextUsageLabel.Text=S(usage,"compaction")=="completed"?"Contexto compactado · aguardando nova medição":"Contexto · medição indisponível";return;
  }
  contextUsageLabel.Text=$"Contexto · {(S(usage,"estimated")=="true"?"≈ ":"")}{used:N0} / {window:N0} tokens · {used/window:P0}"+(S(usage,"compaction")=="failed"?" · compactação não confirmada":"");
  contextUsageLabel.ToolTip="Janela desta conversa. Este indicador é separado da cota de cinco horas ou semanal.";
 }
}
