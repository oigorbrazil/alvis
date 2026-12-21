using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Display = System.Windows.Forms.Screen;

namespace Alvis.Native;

public partial class MainWindow
{
    readonly Dictionary<(string Id,string Mode),ComputerHost> pcHosts=new();
    List<JsonNode> computers=[];

    void ComputerPermissions(JsonNode device,WrapPanel actions,StackPanel options)
    {
        string id=S(device,"id"),peer=S(device,"pc")!=""?S(device,"pc"):S(device,"peer"),name=S(device,"name")+(S(device,"email")==""?"":" · "+S(device,"email"));
        actions.Children.Add(PermissionsToggle(id,S(device,"name"),options));
        var monitors=Option("Trocar de monitor à distância","Permitir que este PC veja todos os monitores, um por vez.",True(device,"monitors"),_=>Task.CompletedTask);
        monitors.IsEnabled=(True(device,"screen")&&True(device,"automatic"));
        monitors.Margin=new Thickness(24,0,0,0);
        var mouse=Option("Controlar o mouse","Mover, clicar, arrastar e rolar na tela compartilhada.",True(device,"mouse"),_=>Task.CompletedTask);
        var keyboard=Option("Usar o teclado","Digitar e usar atalhos no aplicativo em foco, inclusive em outros monitores.",True(device,"keyboard"),_=>Task.CompletedTask);
        var audio=Option("Ouvir o áudio do computador","Transmitir os sons da saída padrão do Windows, inclusive chamadas. O microfone fica de fora.",True(device,"audio"),_=>Task.CompletedTask);
        var clipboard=Option("Compartilhar área de transferência","Durante a sessão de tela, permitir que o outro PC ative a troca de novas cópias nos dois sentidos. Inclui textos, imagens, arquivos e pastas inteiras com itens ocultos, mesmo fora da pasta compartilhada. Evite copiar senhas.",True(device,"clipboard"),_=>Task.CompletedTask);
        var extra=new[]{monitors,mouse,keyboard,audio,clipboard};
        foreach(var item in extra){item.IsEnabled=(True(device,"screen")&&True(device,"automatic"));item.Margin=monitors.Margin;}
        var screen=Option("Ver a tela","Acesso direto ao monitor principal sem pedir novamente. Use Parar na barra visível para encerrar. Controle, áudio e área de transferência exigem permissões separadas.",(True(device,"screen")&&True(device,"automatic")),on=>{
            foreach(var item in extra){item.IsEnabled=on;if(!on)item.IsChecked=false;}
            return Task.CompletedTask;
        });
        var transferPath=Muted(S(device,"transfer"));
        var chooseTransfer=Button("Escolher pasta de transferência",()=>{
            var dialog=new OpenFolderDialog{Title="Pasta para transferir arquivos com "+name};
            if(dialog.ShowDialog(this)==true)transferPath.Text=dialog.FolderName;
            return Task.CompletedTask;
        });
        var transfer=Option("Transferir arquivos","Permitir que este PC navegue na pasta escolhida, leia arquivos e adicione cópias. Inclui subpastas, itens ocultos e arrastar arquivos pela tela ao vivo.",transferPath.Text!="",on=>{
            chooseTransfer.IsEnabled=on;
            transferPath.Visibility=on?Visibility.Visible:Visibility.Collapsed;
            return Task.CompletedTask;
        });
        chooseTransfer.IsEnabled=transfer.IsChecked==true;
        chooseTransfer.Margin=new Thickness(0,12,0,0);
        transferPath.Margin=new Thickness(0,5,0,15);
        options.Children.Add(screen);
        foreach(var item in extra)options.Children.Add(item);
        options.Children.Add(transfer);
        options.Children.Add(chooseTransfer);
        options.Children.Add(transferPath);
        var projects=new ComboBox{MaxWidth=400,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,12)};
        projects.Items.Add(new ComboBoxItem{Content="Desativado",Tag=""});
        projects.SelectedIndex=0;
        foreach(var project in pcProjects){
            var entry=new ComboBoxItem{Content=S(project,"label"),Tag=S(project,"token")};
            projects.Items.Add(entry);
            if(S(device,"agent")==S(project,"token"))projects.SelectedItem=entry;
        }
        System.Windows.Automation.AutomationProperties.SetName(projects,"Projeto do agente remoto");
        options.Children.Add(SettingLine("Agente remoto","Escolha o projeto. Tarefas avulsas continuam em leitura. O uso de IA é cobrado neste PC.",projects));
        var hosted=Option("Criar agentes neste PC","Permite a este dispositivo criar, transferir e conversar com agentes Codex e Claude do projeto. Inclui o histórico compartilhado por PCs autorizados.",True(device,"hosted"),_=>Task.CompletedTask);
        var ceiling=HostedLevels("Limite de acesso remoto",S(device,"agentAccess"));
        if(S(device,"scope")==""){
            options.Children.Add(hosted);
            options.Children.Add(SettingLine("Limite de acesso remoto","Permissão máxima para agentes deste dispositivo. Acesso total exige confirmação aqui a cada pedido.",ceiling));
        }
        options.Children.Add(Button("Salvar permissões",async()=>{
            string chosen=(string)((ComboBoxItem)projects.SelectedItem).Tag;
            bool allowHosting=hosted.IsChecked==true&&S(device,"scope")=="";
            string agentAccess=allowHosting?HostedChoice(ceiling):"read";
            if(allowHosting&&chosen=="")throw new IOException("Escolha o projeto em Agente remoto ou desative a criação de agentes.");
            if(pcHosts.Values.Any(h=>h.Controlling) && ((!(True(device,"screen")&&True(device,"automatic")) && screen.IsChecked==true) ||
                (transfer.IsChecked==true && transferPath.Text!=S(device,"transfer")) ||
                (!True(device,"mouse") && mouse.IsChecked==true) || (!True(device,"keyboard") && keyboard.IsChecked==true) ||
                (!True(device,"clipboard") && clipboard.IsChecked==true) || (!True(device,"audio") && audio.IsChecked==true) || (!True(device,"monitors") && monitors.IsChecked==true) ||
                chosen!=S(device,"agent")||agentAccess!="read"||allowHosting&&!True(device,"hosted")))
                throw new IOException("Pare o controle remoto antes de ampliar as permissões.");
            string shared=transfer.IsChecked==true?transferPath.Text:"";
            if(transfer.IsChecked==true && !Directory.Exists(shared))throw new IOException("Escolha a pasta de transferência.");
            bool automatic=screen.IsChecked==true;
            bool multi=screen.IsChecked==true && monitors.IsChecked==true;
            bool pointer=screen.IsChecked==true&&mouse.IsChecked==true,keys=screen.IsChecked==true&&keyboard.IsChecked==true,
                sound=screen.IsChecked==true&&audio.IsChecked==true,clips=screen.IsChecked==true&&clipboard.IsChecked==true;
            if(!Smoke && (automatic || multi || pointer || keys || sound || clips || shared!="" || chosen!=""))
            {
                string summary=(automatic?"\n• Iniciar a sessão de tela com as permissões abaixo sem nova confirmação.":"")
                    +(multi?"\n• Alternar entre todos os monitores deste computador.":"")
                    +(pointer?"\n• Mover o mouse e clicar.":"")
                    +(keys?"\n• Digitar e usar atalhos no Windows.":"")
                    +(pointer||keys?"\nO controle permite abrir aplicativos, alterar arquivos e agir em seu nome.":"")
                    +(sound?"\n• Ouvir o áudio do computador.":"")
                    +(clips?"\n• Trocar novas cópias de texto, imagens, arquivos e pastas com itens ocultos nos dois sentidos, inclusive conteúdo confidencial e arquivos fora da pasta autorizada.":"")
                    +(shared!=""?"\n• Consultar, receber e adicionar arquivos em "+shared+" e suas subpastas, sem sincronização automática.":"")
                    +(agentAccess=="full"?"\n• Acesso total após confirmação por pedido. Pode executar comandos e alterar ou excluir arquivos até fora do projeto.":agentAccess=="auto"?"\n• Permitir edições e comandos com avaliação automática de risco.":agentAccess=="ask"?"\n• Permitir ações mediante aprovação neste PC.":"")
                    +(allowHosting?"\n• Criar agentes com instruções próprias no projeto e conversar com eles em leitura.":"")
                    +(chosen!=""?"\n• Enviar tarefas de leitura e receber respostas do projeto "+((ComboBoxItem)projects.SelectedItem).Content+".":"");
                if(InApp.Show(this,$"Autorizar {name} ({id[..Math.Min(8,id.Length)]}) pela internet?{summary}\n\nO acesso continua válido ao reabrir o Alvis. Você pode revogá-lo em Dispositivos.",
                    "Permissões deste computador",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }
            await Alvis(new{action="pc-rights",device=id,peer,screen=screen.IsChecked==true,automatic,monitors=multi,mouse=pointer,keyboard=keys,audio=sound,clipboard=clips,
                folder="",transfer=shared,agent=chosen,hosted=allowHosting,agentAccess,confirmAgentAccess=agentAccess!="read",scope=S(device,"scope")});
            StopComputer(id);
            if(route=="Computadores")await ComputersPage();else {PaintAccounts();await SyncPhones();}
            status.Text="Permissões de "+name+" atualizadas neste computador.";
        },true));
    }

    PcLink InternetLink(JsonNode peer)
    {
        if(!OpusIn || phoneWorker is not {HasExited:false})throw new IOException("Aguardando conexão com a conta. Atualize os computadores.");
        return new PcLink(phoneWorker.StartInfo,S(peer,"id"),S(peer,"peer"),S(peer,"scope"));
    }

    void StopComputer(string id)
    {
        foreach(var host in pcHosts.Values.Where(h=>h.Id==id).ToArray())host.Stop();
        foreach(var tab in pcTabs.Where(t=>t.Id==id).ToArray())ClosePcTab(tab);
    }

    void ResetComputers()
    {
        foreach(var host in pcHosts.Values.ToArray())host.Stop();
        ClosePcTabs();
        pcProjects=[];
        computers=[];phones=[];
        if(route=="Computadores")PaintComputers();
    }

    void UpdateComputers(List<JsonNode> rows)
    {
        foreach(var old in computers)
            if(!rows.Any(d=>S(d,"id")==S(old,"id")&&S(d,"peer")==S(old,"peer")&&S(d,"scope")==S(old,"scope")))StopComputer(S(old,"id"));
        bool changed=!computers.Select(PcSignature).SequenceEqual(rows.Select(PcSignature));
        computers=rows;
        if(changed && route=="Computadores" && activePc==null && (!editingPc||!rows.Any()))PaintComputers();
        foreach(var row in rows)
        {
            foreach(string mode in new[]{"screen","transfer","agent"})
            {
                var key=(S(row,"id"),mode);
                bool enabled=mode=="screen"?True(row,"screen")&&True(row,"automatic"):S(row,mode)!="";
                if(pcHosts.TryGetValue(key,out var old))
                {
                    if(enabled && old.Matches(row))continue;
                    old.Stop();
                }
                if(!enabled)continue;
                var host=pcHosts[key]=new ComputerHost(this,row,mode=="screen",mode);
                _=host.Listen();
            }
        }
    }

    // A listener is created only for a grant saved on this PC. No pixels are
    // captured until the encrypted peer has arrived and the stop bar is visible.
    sealed class ComputerHost(MainWindow app,JsonNode row,bool screen,string mode)
    {
        static RemoteRights Rights(JsonNode pc)=>(True(pc,"mouse")?RemoteRights.Mouse:0)|
            (True(pc,"keyboard")?RemoteRights.Keyboard:0)|(True(pc,"audio")?RemoteRights.Audio:0)|
            (True(pc,"clipboard")?RemoteRights.Clipboard:0)|(S(pc,"transfer")!=""?RemoteRights.Drag:0);
        readonly string dropRoot=screen?S(row,"transfer"):"";
        readonly RemoteRights rights=screen?Rights(row):0;
        readonly RemoteInput remote=new(screen?Rights(row):0,RemoteInput.Windows);
        RemoteClipboard? clipboard;
        string clipStatus="";
        RemoteSound? audio;
        bool failedAudio;
        int pendingAudio;
        public bool Controlling=>allowed && (rights&(RemoteRights.Mouse|RemoteRights.Keyboard))!=0;
        string Features=>string.Join(" · ",new[]{
            rights.HasFlag(RemoteRights.Mouse)?"mouse":"",
            rights.HasFlag(RemoteRights.Keyboard)?"teclado":"",
            rights.HasFlag(RemoteRights.Clipboard)?clipboard==null?"área de transferência permitida":"área de transferência ativa"+clipStatus:"",
            rights.HasFlag(RemoteRights.Audio)?failedAudio?"áudio indisponível":audio!=null?"áudio ativo":"áudio permitido":""
        }.Where(s=>s!=""));
        readonly string folder=screen?"":S(row,mode);
        readonly bool automatic=screen&&True(row,"automatic");
        readonly bool multi=screen&&True(row,"monitors");
        public string Id=>S(row,"id");
        string Name=>S(row,"name")+(S(row,"email")==""?"":" · "+S(row,"email"))+" · "+Id[..Math.Min(8,Id.Length)];
        PcLink? link;
        Window? bar;
        Display? display;
        bool allowed,approving;
        string agentStatus="Agente em leitura";
        public bool Matches(JsonNode peer)=>S(peer,"peer")==S(row,"peer")&&S(peer,"name")==S(row,"name")
            && (mode!="agent"||True(row,"hosted")==True(peer,"hosted")&&S(row,"agentAccess")==S(peer,"agentAccess"))
            && (screen?automatic==True(peer,"automatic") && multi==True(peer,"monitors") && rights==Rights(peer) && dropRoot==S(peer,"transfer"):S(peer,mode)==folder);

        public void Stop()
        {
            if(app.pcHosts.GetValueOrDefault((Id,mode))!=this)return;
            app.pcHosts.Remove((Id,mode));
            if(bar!=null)app.LogPc(Id,"Fim · "+(screen?"tela":mode=="agent"?"agente":"arquivos"));
            allowed=false;
            remote.Release();
            clipboard?.Dispose();clipboard=null;
            var sound=audio;audio=null;sound?.Dispose();
            SystemEvents.SessionSwitch-=Switched;
            var window=bar;bar=null;
            window?.Close();
            link?.Dispose();
            link=null;
        }

        void Switched(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect
               or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.SessionLogoff)
                app.Dispatcher.BeginInvoke(Stop);
        }

        void ShowStatus()
        {
            if(bar==null)
            {
                bar=new Window{Title="Alvis · "+Name,Topmost=true,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                    SizeToContent=SizeToContent.WidthAndHeight,ShowInTaskbar=false,ShowActivated=false,Background=Tone("Pane"),
                    Left=SystemParameters.WorkArea.Left+12,Top=SystemParameters.WorkArea.Top+10+65*app.pcHosts.Values.Count(h=>h.bar!=null)};
                bar.Closed+=(_,_)=>{if(bar!=null){bar=null;Stop();}};
            }
            var line=new WrapPanel{MaxWidth=Math.Max(260,SystemParameters.WorkArea.Width-50)};
            line.Children.Add(Symbol(screen?"laptop":"folder",18,Tone("Accent")));
            var title=Label("  "+(screen?"Tela visível para ":mode=="transfer"?"Arquivos disponíveis para ":agentStatus+" para ")+Name,13,true);
            if(mode=="transfer")title.ToolTip=folder;
            title.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(title);
            void Add(string title,Action click)
            {
                var btn=new Button{Content=title,Margin=new Thickness(12,0,0,0),Padding=new Thickness(13,7,13,7)};
                btn.Click+=(_,_)=>click();
                line.Children.Add(btn);
            }
            if(rights!=0){
                var features=Label("  ·  "+Features,12,true);features.VerticalAlignment=VerticalAlignment.Center;
                line.Children.Add(features);
            }
            if(screen && display!=null)line.Children.Add(DisplayChoices(display,s=>{remote.Release();display=s;}));
            Add("Parar",Stop);
            bar.Content=Card(line,"Pane",9);
            if(!bar.IsVisible)bar.Show();
        }

        async Task Allow()
        {
            if(link==null || allowed)return;
            if((rights&(RemoteRights.Mouse|RemoteRights.Keyboard))!=0 && app.pcHosts.Values.Any(other=>other.Controlling||other.approving))
            {Stop();return;}
            try
            {
                display=Display.PrimaryScreen??throw new IOException();
                ShowStatus();
                allowed=true;
                app.LogPc(Id,"Tela · entrada");
                await link.Send("allow");
            }
            catch(Exception){Stop();}
        }

        void InvalidSound(RemoteSound source)
        {
            if(source!=audio)return;
            audio=null;failedAudio=true;source.Dispose();ShowStatus();
        }

        async Task DescribeDrop(PcLink current,byte[] response)
        {
            try{if(current==link && allowed)await current.Send("clip "+Convert.ToBase64String(response));}
            catch(Exception){if(current==link)Stop();}
        }

        async Task ClipApproval(PcLink current,bool enabled)
        {
            try{await current.Send(enabled?"clip BA==":"clip BQ==");}
            catch(Exception){if(current==link)Stop();}
        }

        void Control(PcLink current,byte[] data)
        {
            if(!allowed || bar?.IsVisible!=true || display==null || data.Length==0 || current!=link)return;
            if(bar.WindowState==WindowState.Minimized){Stop();return;}
            if(data.Length==9 && data[0] is 15 or 16)
            {
                if(dropRoot!="" && rights.HasFlag(RemoteRights.Drag))
                    _=DescribeDrop(current,DropLocation.Describe(dropRoot,display.Bounds,data));
                return;
            }
            if(data.Length==1 && data[0] is 13 or 14)
            {
                if(!rights.HasFlag(RemoteRights.Clipboard))return;
                clipboard?.Dispose();clipboard=null;clipStatus="";
                if(data[0]==13)
                {
                    clipboard=RemoteClipboard.Start(current,true,()=>allowed && link==current && bar?.IsVisible==true && bar.WindowState!=WindowState.Minimized,
                        text=>{clipStatus=" · "+text;ShowStatus();},Stop);
                    _=ClipApproval(current,clipboard!=null);
                }
                ShowStatus();
                return;
            }
            if(data[0] is 11 or 12)
            {
                if(!rights.HasFlag(RemoteRights.Audio) || failedAudio)return;
                if(data[0]==12){var old=audio;audio=null;old?.Dispose();ShowStatus();return;}
                if(audio!=null)return;
                var source=audio=new RemoteSound();
                try{
                    source.Start(packet=>{
                        if(Interlocked.Increment(ref pendingAudio)>5){Interlocked.Decrement(ref pendingAudio);return;}
                        app.Dispatcher.InvokeAsync(async()=>{
                            try{
                                if(source==audio && current==link && allowed && bar?.IsVisible==true)
                                    await current.Send("sound "+Convert.ToBase64String(packet));
                            }
                            catch(Exception){Stop();}
                            finally{Interlocked.Decrement(ref pendingAudio);}
                        });
                    },()=>app.Dispatcher.InvokeAsync(()=>InvalidSound(source)));
                    ShowStatus();
                }catch(Exception){InvalidSound(source);}
                return;
            }
            if(!Display.AllScreens.Any(s=>s.Bounds==display.Bounds && s.DeviceName==display.DeviceName)){Stop();return;}
            remote.Accept(data,display.Bounds);
        }

        // Keep receiving key-up and mouse-up events while the next JPEG is being prepared.
        async Task NextFrame(PcLink current,ScreenStream stream,int prefs)
        {
            try
            {
                await Task.Delay(stream.Delay(prefs));
                if(link!=current)return;
                if(!allowed || bar?.IsVisible!=true || bar.WindowState==WindowState.Minimized || display is not {} selected){Stop();return;}
                var available=failedAudio?rights&~RemoteRights.Audio:rights;
                var frame=await Task.Run(()=>stream.Capture(selected,prefs,multi,available));
                if(link==current && allowed && bar?.IsVisible==true)await current.Send(frame);
            }
            catch(Exception){Stop();}
        }

        public async Task Listen()
        {
            try
            {
                var current=link=app.InternetLink(row);
                var stream=new ScreenStream(true);
                Task sending=Task.CompletedTask;
                if(mode=="agent")await current.Agent(true);
                else if(mode=="transfer")await current.Transfer(true,folder);
                else await current.Configure(screen,true,"","",folder,automatic,multi,rights,dropRoot);
                while(link==current && await current.Receive() is string line)
                {
                    if(link!=current)return;
                    var msg=JsonNode.Parse(line);
                    switch(S(msg,"tipo"))
                    {
                        case "connected":
                            if(!screen){ShowStatus();if(mode=="agent"){SystemEvents.SessionSwitch+=Switched;await current.Send("visible");}app.LogPc(Id,mode=="agent"?"Agente · entrada":"Arquivos · entrada");}
                            break;
                        case "approval" when screen:
                            SystemEvents.SessionSwitch+=Switched;
                            if(automatic)await Allow();else Stop();
                            break;
                        case "clip" when screen && allowed && clipboard!=null:
                            await clipboard.Receive(Convert.FromBase64String(S(msg,"data")));
                            break;
                        case "control" when screen:
                            Control(current,Convert.FromBase64String(S(msg,"data")));
                            break;
                        case "ready" when screen:
                            if(!allowed || bar?.IsVisible!=true || display is not {} selected || !sending.IsCompleted)return;
                            int prefs=Whole(msg,"prefs");
                            if(multi && (prefs&32)!=0)
                            {
                                var screens=Display.AllScreens;
                                int index=Array.FindIndex(screens,s=>s.DeviceName==selected.DeviceName);
                                if(index<0)return;
                                remote.Release();display=screens[(index+1)%screens.Length];
                                ShowStatus();
                            }
                            sending=NextFrame(current,stream,prefs);
                            break;
                        case "host-approval" when mode=="agent":
                            string requestId=S(msg,"id");
                            bool full=requestId=="full";
                            bool yes=false;
                            if(!app.pcHosts.Values.Any(h=>h.Controlling||h.approving)){
                                approving=true;
                                try{
                                    string warning=full?"Acesso total neste pedido. Pode executar comandos e alterar ou excluir arquivos de todo o computador sem novas confirmações.":"Autorizar esta ação uma vez?";
                                    yes=InApp.Show(app,warning+"\n\n"+Name+" · "+ProviderName(S(msg,"provider"))+"\n\n"+S(msg,"detail"),
                                        full?"Permitir acesso total?":"Aprovação de agente remoto",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
                                }finally{approving=false;}
                            }
                            if(link!=current)return;
                            await current.Send((yes?"yes:":"no:")+requestId);
                            break;
                        case "host-mode" when mode=="agent":
                            agentStatus=ProviderName(S(msg,"provider"))+" · "+HostedLevelName(S(msg,"access"));
                            ShowStatus();app.LogPc(Id,agentStatus);
                            break;
                        case "task":
                            if(mode=="agent")app.LogPc(Id,"Agente · "+S(msg,"state"));
                            break;
                        case "error": return;
                    }
                }
            }
            catch(Exception e)when(e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception
                or UnauthorizedAccessException or System.Text.Json.JsonException or System.Runtime.InteropServices.ExternalException
                or ArgumentException or OperationCanceledException)
            {
                app.phoneError="Não foi possível compartilhar com "+Name+". Verifique a conexão e as permissões.";
            }
            finally{Stop();}
        }
    }
}
