using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

public partial class MainWindow
{
    void RemoteChat(JsonNode pc, JsonNode item)
    {
        showingPeers=false;
        viewId++;
        var session = remoteSession.Token;
        var key=S(item,"key");
        var provider=S(item,"provider")=="claude"?"claude":"codex";
        var access="read";
        CancellationTokenSource? active=null;
        var status=Text("",13,"Muted",wrap:true);
        var messages=Down(14);
        var scroll=new ScrollViewer { Content=messages };
        var input=Field("Mensagem para "+S(item,"name"),many:true);
        input.MaxHeight=140;
        input.MaxLength=8000;
        var model=Select("Provedor remoto",remoteModels,provider,v=>provider=v);
        var permissions=Select("Permissões",[("read","Somente leitura"),("ask","Pedir aprovação"),("auto","Aprovar por mim"),("full","Acesso total")],access,v=>
        {
            access=v;
            status.Text=v switch {
                "full"=>"Pode alterar arquivos fora do projeto. Confirme cada pedido no Windows.",
                "auto"=>"O provedor avalia as ações no Windows.",
                "ask"=>"Aprove as ações solicitadas no Windows.",
                _=>"Somente leitura no projeto autorizado."
            };
        });
        var back=Press("Agentes",()=>Run(()=>DeviceAgents(pc)));
        Button refresh=null!,archive=null!,send=null!,stop=null!;
        refresh=Press("Atualizar",()=>Run(()=>Exchange("history")));
        archive=Press("Conversas transferidas",()=>Run(()=>Exchange("archive")));
        send=Press("Enviar",()=>Run(()=>Exchange("run")),"solid");
        stop=Press("Parar",()=>active?.Cancel());
        stop.IsEnabled=false;
        var header=Line(Across(10,Face(key),Down(3,Text(S(item,"name"),16,strong:true),Text(S(pc,"name"),13,"Muted"))),Across(6,back,refresh,archive));
        var foot=Down(8,status,Across(8,model,permissions),input,Line(Text("Enter envia · Shift+Enter quebra a linha",12,"Muted"),Across(6,stop,send)));
        var dock=new DockPanel { Margin=new Thickness(24,18),MaxWidth=920 };
        header.Margin=new Thickness(0,0,0,18);
        foot.Margin=new Thickness(0,12,0,0);
        DockPanel.SetDock(header,Dock.Top);
        DockPanel.SetDock(foot,Dock.Bottom);
        dock.Children.AddRange([header,foot,scroll]);
        stage.Child=dock;
        dock.DetachedFromVisualTree+=(_,_)=>active?.Cancel();
        input.KeyDown+=(_,e)=>{if (e.Key==Key.Enter && e.KeyModifiers==KeyModifiers.None) { e.Handled=true; Run(()=>Exchange("run")); }};
        void Add(string message) => messages.Children.Add(new SelectableTextBlock {Text=message,TextWrapping=Avalonia.Media.TextWrapping.Wrap,Foreground=Tone("Ink")});
        async Task Exchange(string op)
        {
            var prompt=input.Text?.Trim()??"";
            if (active!=null || op=="run" && prompt=="") return;
            using var cancel=CancellationTokenSource.CreateLinkedTokenSource(session);
            active=cancel;
            var buttons=new[]{model,permissions,refresh,archive,send,back};
            foreach (var button in buttons) button.IsEnabled=false;
            stop.IsEnabled=true;
            input.IsReadOnly=op=="run";
            status.Text="Conectando a "+S(pc,"name")+"…";
            try
            {
                var result=await Remote(pc,new {op,key,provider,access,prompt=op=="run"?prompt:""},cancel.Token,s=>status.Text=s);
                cancel.Token.ThrowIfCancellationRequested();
                var reply=S(result,"text");
                if (op=="archive")
                    Sheet("Conversas transferidas",new ScrollViewer { MaxHeight=340,Content=Text(reply==""?"Nenhuma conversa transferida.":reply,wrap:true) });
                else
                {
                    if (op=="history") messages.Children.Clear();
                    else { messages.Children.Add(Card(Text(prompt,wrap:true),"Selection",12)); input.Clear(); }
                    if (reply!="") Add(reply);
                    Avalonia.Threading.Dispatcher.UIThread.Post(scroll.ScrollToEnd);
                }
                status.Text=op=="history" && reply==""?"Envie a primeira mensagem.":"Conectado · "+S(pc,"name");
            }
            catch(OperationCanceledException) { status.Text="Parada solicitada. Atualize para conferir o histórico."; }
            catch(Exception e) when(Expected(e)) { status.Text=e.Message; }
            finally
            {
                active=null;
                foreach(var button in buttons) button.IsEnabled=true;
                stop.IsEnabled=input.IsReadOnly=false;
            }
        }
        Run(()=>Exchange("history"));
    }
}
