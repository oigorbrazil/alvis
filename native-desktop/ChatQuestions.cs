using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 // In the open conversation, or in the one that "place" names.
 UIElement QuestionCards(JsonNode turn,JsonObject? place=null,Func<Task>? after=null)
 {
  async Task Answer(string request,string interaction,string key,object value)
  {
   var call=place?.DeepClone().AsObject()??new JsonObject{["chat"]=chat};call["request"]=request;call["interaction"]=interaction;call[key]=System.Text.Json.JsonSerializer.SerializeToNode(value);
   if(call["token"] is not null){call["op"]="answer";await Workspace("split",call);return;}
   await Workspace("answer",call);await(after??RefreshChat)();
  }
  var list=new StackPanel();
  foreach(var card in Rows(turn,"questions")){
   if(S(card,"kind")=="approval"){list.Children.Add(ApprovalCard(card,value=>value==""?Answer(S(turn,"id"),S(card,"id"),"cancelled",true):Answer(S(turn,"id"),S(card,"id"),"answers",new Dictionary<string,string>{["choice"]=value})));continue;}
   var content=new StackPanel();foreach(var question in Rows(card,"questions")){content.Children.Add(Label(S(question,"question"),14,true));if(S(card,"state")!="pending")content.Children.Add(Muted(S(card["answers"],S(question,"id")),13));else if(Rows(question,"options").Any())content.Children.Add(Muted("Sugestões: "+string.Join(" · ",Rows(question,"options").Select(o=>o.ToString())),12));}
   if(S(card,"state")=="pending"){
    var request=S(turn,"id");var interaction=S(card,"id");
    var reply=Row(ActionButton("Responder","send",()=>Form("Resposta ao agente",Rows(card,"questions").Select(q=>new Field(S(q,"id"),S(q,"question"),"",Rows(q,"options").Any()?Rows(q,"options").Select(x=>x.ToString()).ToArray():null,false,true,true)).ToArray(),values=>Answer(request,interaction,"answers",values)),true),
     Button("Recusar",()=>Answer(request,interaction,"cancelled",true)));reply.Margin=new Thickness(0,14,0,-8);content.Children.Add(reply);
   }else if(S(card,"cancelled")=="true")content.Children.Add(Muted("Pergunta recusada.",12));else if(card["answers"] is null)content.Children.Add(Muted("Pergunta encerrada sem resposta.",12));
   var panel=Card(content,"Pane",16,12);panel.Margin=new Thickness(0,8,0,12);list.Children.Add(panel);
  }
  return list;
 }
 // What the first paragraph asks; what would be sent comes after it.
 static (string Ask,string Details) Approval(JsonNode card){var parts=S(Rows(card,"questions").FirstOrDefault(),"question").Split("\n\n",2);return(parts[0],parts.Length>1?parts[1]:"");}
 static string? PendingQuestion(JsonNode? turn)=>Rows(turn,"questions").FirstOrDefault(c=>S(c,"state")=="pending") is {} card?S(card,"kind")=="approval"?Approval(card).Ask:S(Rows(card,"questions").FirstOrDefault(),"question"):null;
 // An agent wants to change something in a connected service: it waits here for the person.
 Border ApprovalCard(JsonNode card,Func<string,Task> decide)
 {
  var (ask,details)=Approval(card);var content=Stack(Label(ask,14,true));
  if(details!=""){var sent=ReadableText(details);sent.FontSize=13;sent.Foreground=Tone("Muted");sent.MaxHeight=220;sent.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;sent.Margin=new Thickness(-2,8,0,0);System.Windows.Automation.AutomationProperties.SetName(sent,"O que será enviado");content.Children.Add(sent);}
  if(S(card,"state")=="pending"){
   var options=Rows(Rows(card,"questions").First(),"options").Select(o=>o.ToString()).ToList();var row=new WrapPanel{Margin=new Thickness(0,14,0,-8)};
   foreach(var option in options){var button=Button(option,()=>decide(option==options[^1]?"":option),option==options[0]);button.Margin=new Thickness(0,0,8,8);row.Children.Add(button);}
   content.Children.Add(row);
  }else{var end=Muted(S(card,"cancelled")=="true"?"Você recusou.":S(card["answers"],"choice") is {Length:>0} choice?choice=="Permitir sempre"?"Você permitiu, e esta ação não pergunta mais.":"Você permitiu desta vez.":"Encerrado sem resposta.",12.5);end.Margin=new Thickness(0,10,0,0);content.Children.Add(end);}
  var panel=Card(content,"Pane",16,12);panel.Margin=new Thickness(0,8,0,12);return panel;
 }
}
