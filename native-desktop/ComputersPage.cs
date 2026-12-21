using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
    sealed record PcTab(string Id,string Name,string Mode,FrameworkElement Body,TransferPage? Files=null,SharePage? Viewer=null,Action? Cancel=null);
    readonly List<PcTab> pcTabs=[];
    PcTab? activePc;
    bool editingPc,pcHistory;
    List<JsonNode> pcProjects=[];
    string PcKey(string prefix)=>prefix+"-"+S(opusData?["user"],"id");
    string FavoriteKey(JsonNode pc)=>PcKey("favorite")+"-"+S(pc,"id")+"-"+S(pc,"peer");
    bool IsFavorite(JsonNode pc)=>Prefers(FavoriteKey(pc));
    static string PcSignature(JsonNode pc)=>string.Join("|",new[]{"id","peer","name","online","ready","scope","agent","screen","transfer"}.Select(k=>S(pc,k)));
    void LogPc(string id,string action)
    {
        var pc=computers.Concat(phones).FirstOrDefault(c=>S(c,"id")==id);
        if(pc==null||Smoke||!OpusIn)return;
        var key=PcKey("pcHistory");
        var history=new JsonArray(new JsonObject{["name"]=S(pc,"name"),["email"]=S(pc,"email"),["id"]=id,
            ["event"]=action,["time"]=DateTimeOffset.Now.ToString("dd/MM/yyyy HH:mm:ss")});
        if(behavior[key] is JsonArray old)foreach(var item in old.Take(99))history.Add(item?.DeepClone());
        try{SaveBehavior(key,history);}catch(IOException){status.Text="Não foi possível registrar o acesso.";}
        catch(UnauthorizedAccessException){status.Text="Histórico sem permissão de gravação.";}
    }

    async Task ComputersPage()
    {
        editingPc=false;activePc=null;pcHistory=false;
        if(!Smoke){
            await LoadOpus();
            if(OpusIn){if(phoneTimer?.IsEnabled!=true)ResumePhone();else await SyncPhones();}
        }
        if(route=="Computadores")PaintComputers();
    }

    void PaintComputers()
    {
        if(route!="Computadores")return;
        var frame=new DockPanel{Margin=new Thickness(18,12,18,12)};
        var tabs=Row();
        Button Pick(string name,bool selected,Action select){
            var button=ViewTab(name,name,()=>{select();editingPc=false;PaintComputers();return Task.CompletedTask;});
            PaintTab(button,selected);tabs.Children.Add(button);return button;
        }
        Pick("Meus dispositivos",activePc==null&&!pcHistory,()=>{activePc=null;pcHistory=false;});
        Pick("Histórico",pcHistory,()=>{activePc=null;pcHistory=true;});
        foreach(var tab in pcTabs){
            var btn=Pick(tab.Name+" · "+(tab.Mode is "screen" or "phone"?"Tela":tab.Mode=="agent"?"Agente":"Arquivos"),activePc==tab,()=>{activePc=tab;pcHistory=false;});
            btn.MaxWidth=225;
            tabs.Children.Add(IconButton("close","Fechar "+tab.Name,()=>{ClosePcTab(tab);PaintComputers();return Task.CompletedTask;}));
        }
        DockPanel.SetDock(tabs,Dock.Top);frame.Children.Add(tabs);
        if(activePc is {} current){
            if(current.Body.Parent is Panel previous)previous.Children.Remove(current.Body);
            frame.Children.Add(current.Body);Show(frame);return;
        }
        var body=Stack();
        if(!OpusIn){
            frame.Children.Add(EmptyPanel("devices","Seus dispositivos","Entre na mesma conta do Alvis no computador e no celular para começar.",
                Row(Button("Entrar",()=>OpenOpusLogin(false),true),Button("Atualizar",ComputersPage))));
        }else if(pcHistory){
            foreach(var entry in Rows(behavior,PcKey("pcHistory")))
                body.Children.Add(SettingLine(S(entry,"name")+" · "+S(entry,"event"),S(entry,"email")+"  "+S(entry,"id")[..Math.Min(8,S(entry,"id").Length)],Muted(S(entry,"time"))));
            if(body.Children.Count==0)body.Children.Add(Muted("Nenhum acesso registrado neste computador."));
            frame.Children.Add(CenteredPage("Histórico de acessos","Últimos 100 eventos desta conta neste PC. O conteúdo das sessões fica fora do histórico.",body,null));
        }else{
            var here=Rows(opusData,"devices").FirstOrDefault(d=>True(d,"here"));
            var host=S(here,"name");
            if(host=="")host=Environment.MachineName;
            if(phoneError!="")body.Children.Add(Muted(phoneError));
            var rows=computers.OrderByDescending(IsFavorite).ThenByDescending(p=>True(p,"online")).ThenBy(p=>S(p,"name")).ToList();
            var mobile=phones.OrderByDescending(p=>True(p,"ready")).ThenBy(p=>S(p,"name")).ToList();
            void Group(string name,int count){
                var title=Label(name,15,true);title.Margin=new Thickness(0,0,9,0);
                var heading=Across(title,Muted(count.ToString(),13));
                heading.Margin=new Thickness(0,12,0,10);body.Children.Add(heading);
            }
            Group("Celulares",mobile.Count);
            if(mobile.Count==0)body.Children.Add(DeviceGuide(true));
            foreach(var phone in mobile)body.Children.Add(PhoneCard(phone,host));
            Group("Outros computadores",rows.Count);
            if(rows.Count==0)body.Children.Add(DeviceGuide(false));
            foreach(var pc in rows)body.Children.Add(PcRow(pc));
            frame.Children.Add(CenteredPage("Dispositivos","Este computador · "+host,
                body,Across(IconButton("refresh","Atualizar dispositivos",ComputersPage),ActionButton("Adicionar","plus",AddComputer,true))));
        }
        Show(frame);
    }

    FrameworkElement DeviceGuide(bool mobile)
    {
        var line=new DockPanel();
        var icon=Symbol(mobile?"phone":"laptop",23);icon.Margin=new Thickness(2,0,16,0);
        DockPanel.SetDock(icon,Dock.Left);line.Children.Add(icon);
        var title=Label(mobile?"Ver a tela do Android":"Conectar outro computador",15,true);
        title.Margin=new Thickness(0,0,0,4);
        var steps=Muted(mobile?"Entre na mesma conta no Alvis para Android. Quando o celular aparecer aqui, clique em Ver tela e confirme no celular.":
            "Abra o Alvis no outro PC com a mesma conta. Em Dispositivos, use Permissões para liberar a tela, os arquivos ou o agente.");
        line.Children.Add(Stack(title,steps));
        var card=Card(line,"Pane",18);card.Margin=new Thickness(0,0,0,10);return card;
    }

    Task AddComputer()
    {
        var android=DialogSteps("Abra o Alvis no Android e entre na mesma conta deste computador.",
            "No PC, clique em Ver tela ao lado do celular.",
            "No Android, abra Sessões, toque em Mostrar minha tela no PC escolhido e autorize a transmissão.");
        var pc=DialogSteps("Entre com a mesma conta no outro PC e mantenha o Alvis aberto nos dois.",
            "No outro PC, abra Dispositivos e use Permissões ao lado deste computador.",
            "Volte aqui e clique em Ver tela no dispositivo que deseja acessar.");
        var title=Label("Outro computador",15,true);title.Margin=new Thickness(0,16,0,0);
        return Form("Adicionar dispositivo",[],_=>ComputersPage(),"Atualizar","Os aparelhos da sua conta aparecem automaticamente.",icon:"devices",
            extra:Stack(Label("Celular Android",15,true),android,title,pc));
    }

    FrameworkElement PhoneCard(JsonNode phone,string host)
    {
        string name=S(phone,"name"),id=S(phone,"id");
        var line=new DockPanel();
        var icon=Symbol("phone",22);icon.Margin=new Thickness(2,0,15,0);
        DockPanel.SetDock(icon,Dock.Left);line.Children.Add(icon);
        var watch=Button("Ver tela",()=>{OpenPhone(phone,host);return Task.CompletedTask;},true);
        watch.VerticalAlignment=VerticalAlignment.Center;
        watch.IsEnabled=True(phone,"ready");
        watch.Margin=new Thickness(12,0,0,0);watch.Height=RowControl;
        DockPanel.SetDock(watch,Dock.Right);line.Children.Add(watch);
        var title=Label(name,15,true);title.Margin=new Thickness(0,0,0,4);
        line.Children.Add(Stack(title,Muted("Android  ·  "+id[..Math.Min(8,id.Length)]+"  ·  "+
            (watch.IsEnabled?"Confirme no celular a cada sessão":"Aguardando conexão com a conta"))));
        var card=Card(line,"Pane",16);card.Margin=new Thickness(0,0,0,10);return card;
    }

    UIElement PcRow(JsonNode pc)
    {
        string name=S(pc,"name"),id=S(pc,"id");
        bool online=True(pc,"online"),star=IsFavorite(pc);
        var label=Label(online?"Online":"Offline",13,true);
        label.Foreground=Tone(online?"Accent":"Muted");
        label.Margin=new Thickness(10,0,0,0);
        var top=new DockPanel();
        var fav=IconButton("star",(star?"Remover favorito ":"Favoritar ")+name,()=>{
            if(Smoke)behavior[FavoriteKey(pc)]=!star;else SaveBehavior(FavoriteKey(pc),!star);
            editingPc=false;PaintComputers();return Task.CompletedTask;
        });
        if(star)fav.Background=Tone("Selection");
        DockPanel.SetDock(fav,Dock.Right);top.Children.Add(fav);
        var pcName=Label(name,15,true);pcName.Margin=new Thickness(8,0,0,0);
        var identity=Stack(new WrapPanel{Children={Symbol("laptop",17),pcName,label}},
            Muted(string.Join(" · ",new[]{star?"Favorito":"",S(pc,"email"),"Windows",id[..Math.Min(8,id.Length)],
                !online&&S(pc,"seen")!=""?"Último contato "+DateLabel(S(pc,"seen"),true):""}.Where(s=>s!=""))));
        top.Children.Add(identity);
        var actions=Row();
        void Start(string title,string mode){
            var btn=Button(title,()=>{OpenPcTab(pc,mode);return Task.CompletedTask;},mode=="screen");
            btn.IsEnabled=online;actions.Children.Add(btn);
        }
        Start("Ver tela","screen");Start("Arquivos","transfer");Start("Agente","agent");
        var options=Stack();options.Visibility=Visibility.Collapsed;
        options.IsVisibleChanged+=(_,_)=>editingPc=Descendants<ComboBox>(page).Any(b=>b.IsVisible&&System.Windows.Automation.AutomationProperties.GetName(b)=="Projeto do agente remoto");
        ComputerPermissions(pc,actions,options);
        var badges=new List<string>();
        if(True(pc,"screen")&&True(pc,"automatic"))badges.Add("tela");
        if(S(pc,"transfer")!="")badges.Add("arquivos");
        if(S(pc,"agent")!="")badges.Add(S(pc,"agentAccess") is "auto" or "ask" or "full"?"agente · "+HostedLevelName(S(pc,"agentAccess")):"agente em leitura");
        var grants=Muted("Acesso a este PC · "+(badges.Count==0?"Nenhum":string.Join(", ",badges)),12);
        foreach(var button in actions.Children.OfType<Button>()){button.Height=RowControl;button.Padding=new Thickness(12,0,12,0);button.Margin=new Thickness(0,0,6,8);}
        var card=Card(Stack(top,actions,grants,options),"Pane",15);card.Margin=new Thickness(0,0,0,10);return card;
    }

    PcTab OpenPcTab(JsonNode pc,string mode,bool connect=true)
    {
        string id=S(pc,"id"),name=S(pc,"name");
        var old=pcTabs.FirstOrDefault(t=>t.Id==id&&t.Mode==mode);
        if(old?.Viewer?.Ended==true){ClosePcTab(old);old=null;}
        if(old==null){
            if(mode=="agent")old=AgentTab(pc);
            else{
                var files=pcTabs.FirstOrDefault(t=>t.Id==id&&t.Files!=null)?.Files??new TransferPage(this,this);
                var viewer=mode=="screen"?new SharePage(this,files):null;
                old=new PcTab(id,name,mode,viewer?.Body??files.Body,files,viewer);
                try{if(!Smoke){if(viewer!=null)viewer.Connect(pc);else if(connect)files.Connect(id);}}
                catch{viewer?.Stop();throw;}
            }
            pcTabs.Add(old);
        }
        activePc=old;pcHistory=editingPc=false;PaintComputers();return old;
    }
    void ClosePcTab(PcTab tab)
    {
        if(!pcTabs.Remove(tab))return;
        tab.Viewer?.Stop();tab.Cancel?.Invoke();
        if(tab.Mode=="transfer"||!pcTabs.Any(t=>t.Files==tab.Files))tab.Files?.Stop();
        if(activePc==tab){activePc=null;PaintComputers();}
        else if(tab.Mode=="phone")PaintComputers();
    }
    void ClosePcTabs(){foreach(var tab in pcTabs.ToArray())ClosePcTab(tab);}
}
