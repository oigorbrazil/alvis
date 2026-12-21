using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
    PcTab AgentTab(JsonNode pc)
    {
        var id=S(pc,"id");
        var input=new TextBox{AcceptsReturn=true,MinHeight=90,MaxHeight=180,MaxLength=8000,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        System.Windows.Automation.AutomationProperties.SetName(input,"Tarefa de leitura");
        var info=Muted("A origem precisa autorizar um projeto com agente Codex. A tarefa usa a cota do outro PC.");
        var output=ReadableText("");
        PcLink? link=null;
        Button send=null!,stop=null!;
        send=Button("Enviar tarefa",()=>{if(link==null&&input.Text.Trim()!="")_=Submit();return Task.CompletedTask;},true);
        stop=Button("Parar",()=>{Cancel();return Task.CompletedTask;});stop.IsEnabled=false;
        void Cancel(){
            if(link==null)return;
            var previous=link;link=null;previous.Dispose();
            LogPc(id,"Agente · parada solicitada");
            info.Text="Parada solicitada.";send.IsEnabled=input.IsEnabled=true;stop.IsEnabled=false;
        }
        async Task Submit(){
            PcLink? current=null;
            try{
                current=link=InternetLink(pc);
                stop.IsEnabled=true;send.IsEnabled=input.IsEnabled=false;output.Text="";info.Text="Conectando…";
                await current.Agent(false,input.Text.Trim());
                while(current==link&&await current.Receive() is string line){
                    if(current!=link)return;
                    var msg=JsonNode.Parse(line);
                    if(S(msg,"tipo")=="error"){info.Text=S(msg,"detail");return;}
                    if(S(msg,"tipo")!="task")continue;
                    info.Text=S(msg,"state");output.Text=S(msg,"text");
                    LogPc(id,"Agente · "+info.Text);
                    if(True(msg,"done"))return;
                }
                if(link==current)info.Text="Conexão encerrada.";
            }catch(Exception e){if(link==current)info.Text=e.Message;}
            finally{
                if(link==current){link=null;current?.Dispose();send.IsEnabled=input.IsEnabled=true;stop.IsEnabled=false;}
            }
        }
        var body=Stack(Label("O que o agente deve analisar?",15,true),input,Row(send,stop),info,output);
        return new PcTab(id,S(pc,"name"),"agent",CenteredPage("Agente de "+S(pc,"name"),"Somente leitura · Cada pedido inicia uma tarefa separada no projeto autorizado.",body,null),Cancel:Cancel);
    }
}
