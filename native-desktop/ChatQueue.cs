using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 StackPanel? queuePanel;
 ScrollViewer? queueScroll;
 string lastQueue="";
 bool queueOpen=true;
 void UpdateQueue(JsonNode? data)
 {
  if(queuePanel is null)return;
  var rows=Rows(data,"items").ToList();var paused=S(data,"paused")=="true";limitResumePaused=paused;
  var waitingForQuota=rows.Any(item=>S(item,"limit")!="");
  bool heldHere=rows.Any(item=>S(item,"limit")==ChatProvider&&S(item,"limit")!=""&&S(item,"chat_id")==chat);
  if(send is not null){const string now="Parar e enviar agora",later="Adicionar à fila";var purpose=heldHere?later:Interrupts?now:Guides?"Orientar o agente":activeRequest!=""||paused?later:"Enviar";send.ToolTip=purpose+" · "+SendKey+(activeRequest!=""?$"\n{(Interrupts?later:now)} · Ctrl+Shift+Enter":"");System.Windows.Automation.AutomationProperties.SetName(send,purpose);}
  var signature=data?.ToJsonString()??"";if(lastQueue==signature)return;lastQueue=signature;queuePanel.Children.Clear();
  if(rows.Count==0&&!paused)return;
  var content=new StackPanel{Margin=new Thickness(0,0,14,0)};
  var pause=Button(paused?"Retomar fila":"Pausar fila",()=>QueueAction(new{chat,operation=paused?"resume":"pause"}));pause.Margin=new Thickness(12,0,0,0);pause.FontSize=12;
  var note=waitingForQuota&&!paused?"Envio automático quando a cota voltar. Você pode editar ou cancelar os pedidos.":"Pedidos mantêm o provedor e a permissão escolhidos.";
  var intro=new DockPanel();DockPanel.SetDock(pause,Dock.Right);intro.Children.Add(pause);intro.Children.Add(Muted(note,12));bool onTheWay=!paused&&rows.All(r=>S(r,"state")=="steering");if(!onTheWay)content.Children.Add(intro);
  var queued=rows.Where(r=>S(r,"state")=="queued").ToList();
  foreach(var item in rows.Where(r=>S(r,"state")=="steering")){
   var said=Label(S(item,"prompt"),13);said.MaxHeight=36;said.TextTrimming=TextTrimming.CharacterEllipsis;said.ToolTip=S(item,"prompt");
   var way=Stack(said,Muted("A caminho: o agente lê no próximo passo",12));way.Margin=new Thickness(0,8,0,2);content.Children.Add(way);
  }
  foreach(var item in rows.Where(r=>S(r,"state")!="steering")){
   var id=S(item,"id");var text=S(item,"prompt");var index=queued.FindIndex(r=>S(r,"id")==id);bool urgent=True(item,"urgent");
   var provider=S(item,"limit");var renewal=S(item,"limitResetsAt");
   var heading=Label(text,13);heading.MaxHeight=36;heading.ToolTip=text;heading.TextTrimming=TextTrimming.CharacterEllipsis;
   var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   if(index>=0){
    if(True(item,"guides"))tools.Children.Add(SmallTool(Button("Orientar",()=>QueueAction(new{chat,operation="steer",delivery=id})),"Entregar ao agente sem parar o trabalho"));
    if(!urgent){
     var retry=provider!="";
     var tip=Rows(item,"stops").Any()?"Parar o agente e enviar este pedido agora":retry?"Tentar sem esperar a renovação da cota":"Passar este pedido na frente";
     tools.Children.Add(SmallTool(Button(retry?"Tentar agora":"Enviar agora",()=>SendNow(item)),tip));
    }
    tools.Children.Add(IconButton("pencil","Editar pedido na fila",()=>Form("Editar pedido",[new("prompt","Pedido",text,null,false,true)],async values=>await QueueAction(new{chat,operation="edit",delivery=id,prompt=values["prompt"]})),28));
    if(queued.Count>1)foreach(var delta in new[]{-1,1}){var direction=delta;var move=IconButton(direction<0?"send":"arrow-down",direction<0?"Subir":"Descer",async()=>{var order=queued.Select(r=>S(r,"id")).ToArray();(order[index],order[index+direction])=(order[index+direction],order[index]);await QueueAction(new{chat,operation="reorder",ids=order});},28);move.Content=Symbol(direction<0?"send":"arrow-down",14);move.IsEnabled=index+direction>=0&&index+direction<queued.Count&&!urgent;tools.Children.Add(move);}
   }else tools.Children.Add(SmallTool(Button("Tentar novamente",()=>QueueAction(new{chat,operation="retry",delivery=id})),"Pôr este pedido de volta na fila"));
   tools.Children.Add(IconButton("close","Cancelar pedido na fila",()=>QueueAction(new{chat,operation="cancel",delivery=id}),28));
   var permission=S(item,"mode")=="write"?"Pode alterar arquivos":"Somente leitura";
   var status=paused||Waiting(item)==""?S(item,"title"):Waiting(item);
   if(provider!=""){
    var when=renewal!=""?DateLabel(renewal,true):Renewal(provider);
    status=$"Aguardando cota do {ProviderName(provider)}"+(when!=""?$" · Renova em {when}":" · Sem previsão");
   }
   var detail=Muted(urgent?"Vai assim que o agente parar":provider!=""?status+" · "+permission:permission+" · "+status,12);
   if(urgent)detail.Foreground=Tone("Accent");
   detail.ToolTip=detail.Text;var words=Stack(heading,OneLine(detail));words.VerticalAlignment=VerticalAlignment.Center;words.Margin=new Thickness(0,0,12,0);
   if(S(item,"error")!="")words.Children.Add(Muted(S(item,"error"),11));
   var row=new DockPanel{Margin=new Thickness(0,8,0,2)};DockPanel.SetDock(tools,Dock.Right);row.Children.Add(tools);row.Children.Add(words);content.Children.Add(row);
  }
  queueScroll=new ScrollViewer{Content=content,MaxHeight=queuePanel.ActualWidth<520?100:180};
  var fold=new Expander{Header=onTheWay?"Mensagem para o agente":$"Fila · {rows.Count} {(rows.Count==1?"pedido":"pedidos")}"+(paused?" · Pausada":waitingForQuota?" · Aguardando cota":""),Content=queueScroll,IsExpanded=queueOpen};fold.Expanded+=(_,_)=>queueOpen=true;fold.Collapsed+=(_,_)=>queueOpen=false;
  var queue=Card(fold,"Pane",8,14);queue.Padding=new Thickness(16,6,12,8);queue.Margin=new Thickness(0,0,0,8);queuePanel.Children.Add(queue);
 }
 static Button SmallTool(Button button,string hint){button.FontSize=12;button.Padding=new Thickness(9,4,9,4);button.Margin=new Thickness(0,0,4,0);button.ToolTip=hint;return button;}
 // Reads share the project; only a change, or the same conversation, makes a request wait.
 static string Waiting(JsonNode item)=>S(item,"waits") switch{
  "change"=>$"espera {S(item,"waitsFor")} terminar de alterar arquivos","reads"=>"espera as leituras em andamento","full"=>"espera uma das leituras em andamento terminar",
  "order"=>"espera o pedido que está antes neste projeto",_=>""};
 // The agent may be answering other conversations: stopping them is never a surprise.
 async Task SendNow(JsonNode item)
 {
  var others=Rows(item,"stops").Where(s=>S(s,"agent")==agent&&S(s,"chat")!=chat).Select(s=>"“"+S(s,"title")+"”").ToList();
  if(others.Count>0&&InApp.Show(this,$"O agente está respondendo em {string.Join(" e ",others)}. Parar {(others.Count==1?"essa resposta":"essas respostas")} para enviar este pedido agora?","Enviar agora",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
  await QueueAction(new{chat,operation="now",delivery=S(item,"id")});
 }
 // From the composer: the request joins the queue and, when it has to wait, goes first.
 async Task SendWithoutWaiting()
 {
  if(prompt is null||sending||string.IsNullOrWhiteSpace(prompt.Text))return;
  await Send();var request=lastSent;if(request=="")return;
  var waiting=Rows((await Workspace("chat",new{chat}))["queue"],"items").FirstOrDefault(i=>S(i,"id")==request&&S(i,"state")=="queued");
  if(waiting is not null&&S(waiting,"limit")=="")await SendNow(waiting);
 }
 async Task QueueAction(object data){await Workspace("queue",data);await RefreshChat();}
}
