using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 StackPanel? queuePanel;
 ScrollViewer? queueScroll;
 string lastQueue="";
 void UpdateQueue(JsonNode? data)
 {
  if(queuePanel is null)return;
  var rows=Rows(data,"items").ToList();var paused=S(data,"paused")=="true";
  if(send is not null){var purpose=activeRequest!=""||paused?"Adicionar à fila":"Enviar";send.ToolTip=purpose+" · Enter";System.Windows.Automation.AutomationProperties.SetName(send,purpose);}
  var signature=data?.ToJsonString()??"";if(lastQueue==signature)return;lastQueue=signature;queuePanel.Children.Clear();
  if(rows.Count==0&&!paused)return;
  var content=new StackPanel();
  var pause=Button(paused?"Retomar fila":"Pausar fila",()=>QueueAction(new{chat,operation=paused?"resume":"pause"}));pause.Margin=new Thickness(12,0,0,0);pause.FontSize=12;
  var intro=new DockPanel();DockPanel.SetDock(pause,Dock.Right);intro.Children.Add(pause);intro.Children.Add(Muted("Pedidos mantêm o provedor e a permissão escolhidos.",12));content.Children.Add(intro);
  var queued=rows.Where(r=>S(r,"state")=="queued").ToList();
  foreach(var item in rows){
   var id=S(item,"id");var text=S(item,"prompt");var index=queued.FindIndex(r=>S(r,"id")==id);
   var heading=Label(text,13);heading.MaxHeight=42;
   var tools=new StackPanel{Orientation=Orientation.Horizontal};
   if(index>=0){
    tools.Children.Add(IconButton("pencil","Editar pedido na fila",()=>Form("Editar pedido",[new("prompt","Pedido",text,null,false,true)],async values=>await QueueAction(new{chat,operation="edit",delivery=id,prompt=values["prompt"]})),28));
    foreach(var delta in new[]{-1,1}){var direction=delta;var move=Button(direction<0?"Subir":"Descer",async()=>{var order=queued.Select(r=>S(r,"id")).ToArray();(order[index],order[index+direction])=(order[index+direction],order[index]);await QueueAction(new{chat,operation="reorder",ids=order});});move.Margin=new Thickness(0,0,6,0);move.FontSize=12;move.Padding=new Thickness(9,4,9,4);move.IsEnabled=index+direction>=0&&index+direction<queued.Count;tools.Children.Add(move);}
   }else{tools.Children.Add(Button("Tentar novamente",()=>QueueAction(new{chat,operation="retry",delivery=id})));}
   tools.Children.Add(IconButton("close","Cancelar pedido na fila",()=>QueueAction(new{chat,operation="cancel",delivery=id}),28));
   var row=Stack(heading,Muted((S(item,"mode")=="write"?"Pode alterar arquivos":"Somente leitura")+" · "+S(item,"title"),11));
   if(S(item,"error")!="")row.Children.Add(Muted(S(item,"error"),11));tools.Margin=new Thickness(-6,6,0,0);row.Children.Add(tools);row.Margin=new Thickness(0,10,0,4);content.Children.Add(row);
  }
  queueScroll=new ScrollViewer{Content=content,MaxHeight=queuePanel.ActualWidth<800?100:180};
  var queue=Card(new Expander{Header=$"Fila · {rows.Count} pedido(s)"+(paused?" · Pausada":""),Content=queueScroll},"Pane",8,14);queue.Padding=new Thickness(16,6,12,8);queue.Margin=new Thickness(0,0,0,8);queuePanel.Children.Add(queue);
 }
 async Task QueueAction(object data){await Workspace("queue",data);await RefreshChat();}
}
