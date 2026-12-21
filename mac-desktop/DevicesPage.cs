using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

public partial class MainWindow
{
    CancellationTokenSource remoteSession = new();
    string deviceOwner = "", deviceEmail = "";
    bool waitingLogin, discovering, deviceBusy;
    JsonNode? peers;
    int viewId;
    internal Func<object, CancellationToken, Action<string>?, Task<JsonNode>> Relay = DeviceLink.Request;
    internal Func<object,Task<JsonNode>>? TestAccount;
    Task<JsonNode> AccountCall(object body) => TestAccount?.Invoke(body) ?? api.Call("/api/opus-account", body);

    async Task ResumeDevices()
    {
        var state = await AccountCall(new { action = "state" });
        if (True(state,"signedIn") && deviceOwner == "") await SetDeviceAccount(state);
    }

    async Task SetDeviceAccount(JsonNode state)
    {
        var owner = S(state["user"],"id");
        if (owner != deviceOwner)
        {
            remoteSession.Cancel();
            remoteSession = new();
            peers = null;
            deviceOwner = owner;
            deviceEmail = S(state["user"],"email");
            viewId++;
        }
        waitingLogin = S(state["login"],"state") == "pending" && owner == "";
        if (owner != "") await RefreshDevices(false);
    }

    async Task CheckLogin()
    {
        var state = await AccountCall(new { action="state" });
        if (S(state["login"],"state") != "pending") await DevicesPage();
    }

    async Task RefreshDevices(bool paint)
    {
        if (discovering || deviceOwner == "") return;
        discovering = true;
        var token = remoteSession.Token;
        int current = viewId;
        try
        {
            var state = await AccountCall(new { action="refresh" });
            if (token.IsCancellationRequested) return;
            if (S(state["user"],"id") != deviceOwner) throw new IOException("Entre de novo na conta do Alvis.");
            var result = await Relay(new { discover=true, owner=deviceOwner }, token, null);
            if (token.IsCancellationRequested) return;
            peers = result;
            if (area == "devices" && current == viewId && (paint || showingPeers)) PaintDevices();
        }
        catch (Exception e) when (Expected(e))
        {
            if (!token.IsCancellationRequested)
            {
                peers = null;
                var state = await AccountCall(new { action="state" });
                if (!True(state,"signedIn") && !token.IsCancellationRequested)
                {
                    await SetDeviceAccount(state);
                    if (area == "devices") await DevicesPage();
                    return;
                }
                if (area == "devices" && current == viewId && showingPeers) { PaintDevices(); Say(e.Message); }
            }
        }
        finally { discovering = false; }
    }

    bool showingPeers;
    async Task DevicesPage()
    {
        int current = ++viewId;
        showingPeers = false;
        HideNotice();
        var state = await AccountCall(new { action="state" });
        if (current != viewId || area != "devices") return;
        if (True(state, "signedIn"))
        {
            showingPeers = true;
            if (deviceOwner == S(state["user"],"id")) { PaintDevices(); await RefreshDevices(true); }
            else
            {
                stage.Child = Text("Conectando à sua conta…");
                await SetDeviceAccount(state);
                if (area == "devices" && showingPeers) PaintDevices();
            }
            return;
        }
        await SetDeviceAccount(state);
        var (page, list) = Column("Dispositivos");
        stage.Child = page;
        var login = state["login"];
        var email = Field("E-mail da conta Alvis", S(login,"email"));
        var code = Field("Código do e-mail");
        async Task Login(object data)
        {
            if (deviceBusy) return;
            deviceBusy = true;
            try { await AccountCall(data); if (area == "devices") await DevicesPage(); }
            finally { deviceBusy = false; }
        }
        list.Children.Add(Card(Down(14, Across(10,Icon("laptop"),Text("Conectar ao Windows",17,strong:true)),
            Text(waitingLogin ? "Abra o link neste Mac ou informe o código enviado para " + S(login,"email") + "." :
                "Entre com o mesmo e-mail do Alvis no Windows. Os agentes e arquivos ficam no computador de origem.",14,"Muted",wrap:true),
            waitingLogin ? code : email,
            waitingLogin ? Across(8,Press("Confirmar código",()=>Run(()=>Login(new {action="code",code=code.Text})),"solid"),
                Press("Trocar e-mail",()=>Run(()=>Login(new {action="cancel"})))) :
                Across(8,Press("Enviar link de acesso",()=>Run(()=>Login(new {action="email",email=email.Text?.Trim(),create=false})),"solid")))));
        if (S(login,"error") is { Length: > 0 } error) list.Children.Add(Text(error,wrap:true));
    }

    void PaintDevices()
    {
        showingPeers = true;
        var (page,list) = Column("Dispositivos", Press("Atualizar",()=>Run(DevicesPage)), Press("Sair da conta",()=>Run(async () =>
        {
            await AccountCall(new {action="leave"});
            await DevicesPage();
        })));
        stage.Child = page;
        list.Children.Add(Card(Line(Across(12,Icon("laptop",24),Down(4,Text(Environment.MachineName,15,strong:true),
            Text(deviceEmail,13,"Muted"))),Text("Este Mac",13,"Muted"))));
        list.Children.Add(Text("Outros computadores",16,strong:true));
        list.Children.Add(Text("No Windows, abra Dispositivos → Permissões deste Mac. Escolha o projeto, ative Criar agentes neste PC e defina o limite de acesso remoto.",14,"Muted",wrap:true));
        if (peers == null) list.Children.Add(Text("Aguardando conexão. Use Atualizar para tentar de novo.",13,"Muted"));
        else if (!Rows(peers,"computers").Any()) list.Children.Add(Empty("monitor","Nenhum computador encontrado","Abra o Alvis no Windows com a mesma conta e atualize a lista."));
        foreach (var device in Rows(peers,"computers").OrderByDescending(pc=>True(pc,"online")))
        {
            var open = Press("Ver agentes",()=>Run(()=>DeviceAgents(device)),"solid");
            var add = Press("Novo agente",()=>CreateDeviceAgent(device));
            open.IsEnabled = add.IsEnabled = True(device,"online");
            list.Children.Add(Card(Line(Across(12, Icon("monitor",24), Down(4,Text(S(device,"name"),15,strong:true),
                Text(open.IsEnabled ? "Online" : "Offline",13,"Muted"))),Across(8,add,open))));
        }
    }

    async Task<JsonNode> Remote(JsonNode pc, object spec, CancellationToken token, Action<string>? progress=null)
    {
        token.ThrowIfCancellationRequested();
        return await Relay(new { owner=deviceOwner,device=S(pc,"id"),peer=S(pc,"peer"),spec },token,progress);
    }

    async Task DeviceAgents(JsonNode pc)
    {
        int current = ++viewId;
        showingPeers = false;
        var (page,list) = Column(S(pc,"name"), Press("Dispositivos",()=>Run(DevicesPage)), Press("Novo agente",()=>CreateDeviceAgent(pc),"solid"));
        stage.Child = page;
        list.Children.Add(Text("Buscando agentes no projeto autorizado…",14,"Muted"));
        try
        {
            var reply = await Remote(pc,new {op="list"},remoteSession.Token);
            if (current != viewId || area != "devices") return;
            list.Children.Clear();
            foreach (var item in Rows(reply,"agents"))
                list.Children.Add(Card(Line(Across(10,Face(S(item,"key")),Down(3,Text(S(item,"name"),15,strong:true),
                    Text(Provider(S(item,"provider")),13,"Muted"))),Press("Conversar",()=>RemoteChat(pc,item)))));
            if (list.Children.Count == 0) list.Children.Add(Text("Ainda não há agentes remotos neste projeto. Crie um aqui ou transfira um pelo Windows.",wrap:true));
        }
        catch (Exception e) when (Expected(e)) { list.Children.Clear(); list.Children.Add(Text(e.Message,wrap:true)); }
    }

    static readonly (string,string)[] remoteModels = [("codex","Codex"),("claude","Claude")];
    void CreateDeviceAgent(JsonNode pc)
    {
        var name = Field("Nome do agente");
        var purpose = Field("Instruções opcionais",many:true);
        string provider="codex", key=Guid.NewGuid().ToString("N");
        var token=remoteSession.Token;
        var create=Press("Criar no Windows",()=>Run(async () =>
        {
            if (deviceBusy) return;
            if (string.IsNullOrWhiteSpace(name.Text)) { Say("Informe o nome do agente."); return; }
            deviceBusy=true;
            try
            {
                var reply=await Remote(pc,new {op="create",key,name=name.Text.Trim(),instructions=purpose.Text?.Trim()??"",provider},token);
                if (area!="devices" || token.IsCancellationRequested) return;
                CloseSheet();
                RemoteChat(pc,new JsonObject {["name"]=S(reply,"name"),["key"]=key,["provider"]=provider});
            }
            finally { deviceBusy=false; }
        }),"solid");
        Sheet("Novo agente em "+S(pc,"name"),Down(10,name,purpose,Select("Provedor",remoteModels,provider,v=>provider=v),
            Text("O agente ficará salvo no projeto autorizado e começará em somente leitura.",13,"Muted",wrap:true)),create);
    }
}
