using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;

public partial class MainWindow
{
    sealed partial class TransferPage
    {
        readonly MainWindow app;
        readonly Window window;
        public Button Tab=new();
        string pinned="";
        public void Connect(string id){pinned=id;Open();if(S(Selected,"id")==id)Toggle();}
        public readonly DockPanel Body=new();
        readonly ComboBox computers=new(){Margin=new Thickness(0,0,8,0),MinWidth=0};
        readonly TextBlock status=OneLine(Muted("",12.5)),hint=Muted("",12);
        readonly ProgressBar meter=new(){Minimum=0,Maximum=1,Height=4,Margin=new Thickness(0,7,0,0),Visibility=Visibility.Collapsed,Foreground=Tone("Accent")};
        readonly Button connect,refresh,send,receive;
        readonly Pane left,right;
        string local="",remote="",peer="",result="",rootName="";
        PcLink? link;
        bool connected,busy,copying,loading;
        int revision;
        static string Size(long n)=>n switch{
            >=1073741824=>$"{n/1073741824d:0.##} GiB",>=1048576=>$"{n/1048576d:0.##} MiB",
            >=1024=>$"{n/1024d:0.#} KiB",_=>$"{n} B"};
        internal sealed record Entry(string Name,bool Dir,long Bytes)
        {
            public string Detail=>Dir?"":Size(Bytes);
            public override string ToString()=>Name;
        }
        sealed class Pane
        {
            public readonly ListBox List=new(){SelectionMode=SelectionMode.Extended,BorderThickness=new Thickness(0),
                Background=Brushes.Transparent,ItemContainerStyle=(Style)Application.Current.Resources["TransferItem"]};
            public readonly TextBlock PathText=OneLine(Muted("",12)),Empty=Muted("",13),Count=Muted("",12);
            public readonly Button Up,Reload;
            public readonly Border View;
            public Pane(TransferPage page,bool here,Button action)
            {
                string name=here?"Este computador":"Outro computador";
                AutomationProperties.SetName(List,here?"Arquivos locais":"Arquivos remotos");
                ScrollViewer.SetHorizontalScrollBarVisibility(List,ScrollBarVisibility.Disabled);
                ScrollViewer.SetVerticalScrollBarVisibility(List,ScrollBarVisibility.Auto);
                VirtualizingPanel.SetVirtualizationMode(List,VirtualizationMode.Recycling);
                List.SelectionChanged+=(_,_)=>{Counts();page.Update();};
                void OpenItem(){
                    if(List.SelectedItems.Count==1 && List.SelectedItem is Entry{Dir:true} item)page.Navigate(here,item.Name);
                }
                List.MouseDoubleClick+=(_,e)=>{
                    if(e.OriginalSource is DependencyObject target && ItemsControl.ContainerFromElement(List,target) is ListBoxItem)OpenItem();
                };
                List.PreviewKeyDown+=(_,e)=>{
                    if(e.Key==Key.Enter){OpenItem();e.Handled=true;}
                    if(e.Key==Key.Back){page.Navigate(here,null);e.Handled=true;}
                };
                var head=new DockPanel();
                if(here){
                    var choose=page.Action("Escolher pasta local",page.Pick);
                    choose.Content=Across(Symbol("folder",18,Tone("Ink")),Label("  Escolher",12));
                    choose.MinHeight=28;choose.Padding=new Thickness(8,3,8,3);choose.ToolTip="Escolher outra pasta";
                    DockPanel.SetDock(choose,Dock.Right);head.Children.Add(choose);
                }
                Reload=page.Small("Atualizar "+(here?"pasta local":"pasta remota"),"refresh",()=>page.Navigate(here,""));
                DockPanel.SetDock(Reload,Dock.Right);head.Children.Add(Reload);
                head.Children.Add(Label(name,14,true));
                Up=page.Small("Subir na pasta "+(here?"local":"remota"),"back",()=>page.Navigate(here,null));
                var location=new DockPanel{Margin=new Thickness(0,2,0,7)};
                DockPanel.SetDock(Up,Dock.Left);location.Children.Add(Up);location.Children.Add(PathText);
                var header=Stack(head,location);
                DockPanel.SetDock(header,Dock.Top);
                var foot=new DockPanel{Margin=new Thickness(2,9,0,0)};
                DockPanel.SetDock(action,Dock.Right);foot.Children.Add(action);foot.Children.Add(Count);
                DockPanel.SetDock(foot,Dock.Bottom);
                Empty.TextAlignment=TextAlignment.Center;Empty.Margin=new Thickness(16);
                Empty.IsHitTestVisible=false;
                var body=new Border{Child=new Grid{Children={List,Empty}},Background=Tone("Surface"),BorderBrush=Tone("Edge"),
                    BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(4)};
                View=Card(new DockPanel{Children={header,foot,body}},"Pane",10,10);
            }
            public void Fill(string path,IReadOnlyList<Entry> items,string empty="Pasta vazia")
            {
                PathText.Text=path.Length>40?"…"+path[^39..]:path;PathText.ToolTip=path;
                List.ItemsSource=items;
                Empty.Text=empty;Empty.Visibility=items.Count==0?Visibility.Visible:Visibility.Collapsed;
                Counts();
            }
            void Counts()
            {
                int n=List.SelectedItems.Count;
                Count.Text=n switch{0=>List.Items.Count==1?"1 item":$"{List.Items.Count} itens",1=>"1 selecionado",_=>$"{n} selecionados"};
            }
        }
        public TransferPage(MainWindow app,Window window)
        {
            this.app=app;this.window=window;
            AutomationProperties.SetName(computers,"Computador para transferência");
            connect=Action("Conectar",Toggle,true);
            refresh=Small("Atualizar computadores","refresh",()=>_=app.SyncPhones());
            refresh.Margin=new Thickness(0,0,8,0);
            var selector=new DockPanel();
            DockPanel.SetDock(connect,Dock.Right);selector.Children.Add(connect);
            DockPanel.SetDock(refresh,Dock.Right);selector.Children.Add(refresh);
            selector.Children.Add(computers);
            hint.Margin=new Thickness(0,8,0,12);
            var top=Stack(selector,hint);DockPanel.SetDock(top,Dock.Top);Body.Children.Add(top);
            var bottom=Stack(meter,status);bottom.Margin=new Thickness(0,10,0,0);
            DockPanel.SetDock(bottom,Dock.Bottom);Body.Children.Add(bottom);
            send=Action("Enviar →",()=>Copy(true),true);receive=Action("← Receber",()=>Copy(false),true);
            left=new Pane(this,true,send);right=new Pane(this,false,receive);
            left.View.Margin=new Thickness(0,0,5,0);right.View.Margin=new Thickness(5,0,0,0);
            Body.Children.Add(new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Children={left.View,right.View}});
            left.Fill("Escolha uma pasta",[],"Escolha uma pasta neste computador.");
            right.Fill("Sem conexão",[],"Conecte o outro PC para ver os arquivos autorizados.");
            RefreshComputers();
        }

        Button Action(string name,Action run,bool primary=false)
        {
            var b=new Button{Content=name,MinHeight=32,Padding=new Thickness(12,5,12,5),Margin=new Thickness(0),FontSize=13};
            AutomationProperties.SetName(b,name);
            if(primary){b.Background=Tone("Primary");b.Foreground=Tone("PrimaryText");b.BorderThickness=new Thickness(0);}
            b.Click+=(_,_)=>{try{run();}catch(Exception e){Notice(e.Message,true);}};
            return b;
        }
        Button Small(string name,string icon,Action action)
        {
            var b=Action(name,action);b.Content=Symbol(icon,18,Tone("Ink"));b.ToolTip=name;
            b.Background=Brushes.Transparent;b.Padding=new Thickness(6);b.MinHeight=28;b.Width=31;b.BorderThickness=new Thickness(0);
            return b;
        }
        void Notice(string message,bool error=false)
        {
            status.Foreground=Tone(error?"Danger":"Muted");status.Text=message;status.ToolTip=message;
            dropReport?.Invoke(message);
        }
        public void Open()
        {
            RefreshComputers();
            if(local==""&&!loading&&!app.Smoke)LoadLocal(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        }
        JsonNode? Selected=>(computers.SelectedItem as ComboBoxItem)?.Tag as JsonNode;
        public void RefreshComputers()
        {
            if(link!=null)return;
            var previous=S(Selected,"id");computers.Items.Clear();
            foreach(var pc in app.computers.Where(c=>pinned==""||S(c,"id")==pinned).OrderByDescending(d=>True(d,"online")).ThenBy(d=>S(d,"name"))){
                string id=S(pc,"id");
                var item=new ComboBoxItem{Tag=pc,Content=S(pc,"name")+"  ·  "+id[..Math.Min(8,id.Length)]+
                    (True(pc,"online")?"  ·  Online":"  ·  Sem contato recente")};
                computers.Items.Add(item);
                if(previous==id)computers.SelectedItem=item;
            }
            if(computers.Items.Count==0)computers.Items.Add(new ComboBoxItem{Content=app.OpusIn?"Nenhum outro PC encontrado":"Entre na conta do Alvis",IsEnabled=false});
            if(computers.SelectedIndex<0)computers.SelectedIndex=0;
            Update();
        }
        void Update()
        {
            computers.IsEnabled=refresh.IsEnabled=link==null;
            connect.IsEnabled=link!=null||Selected!=null;
            string title=link==null?"Conectar":copying||!connected?"Cancelar":"Desconectar";
            connect.Content=title;AutomationProperties.SetName(connect,title+" transferência");
            hint.Text=connected?"Abra pastas com dois cliques. Use Ctrl ou Shift para selecionar vários itens. Nomes repetidos serão ignorados.":
                "No outro PC, abra Dispositivos → Permissões e ative Transferir arquivos.";
            left.View.IsEnabled=!loading&&!copying;
            right.List.IsEnabled=right.Reload.IsEnabled=connected&&!busy;
            left.Up.IsEnabled=local!="" && Directory.GetParent(local)!=null;
            right.Up.IsEnabled=remote!=""&&connected&&!busy;
            bool ready=connected&&!busy&&!loading&&local!="";
            send.IsEnabled=ready&&left.List.SelectedItems.Count>0;
            receive.IsEnabled=ready&&right.List.SelectedItems.Count>0;
            meter.Visibility=copying?Visibility.Visible:Visibility.Collapsed;
        }
        void Pick()
        {
            var dialog=new OpenFolderDialog{Title="Pasta neste computador",InitialDirectory=local};
            if(dialog.ShowDialog(window)==true)LoadLocal(dialog.FolderName);
        }
        static IReadOnlyList<Entry> Contents(string path)
        {
            var folder=new DirectoryInfo(path);
            if(!folder.Exists || (folder.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Escolha uma pasta local sem links.");
            return folder.EnumerateFileSystemInfos().Where(i=>(i.Attributes&FileAttributes.ReparsePoint)==0 &&
                !i.Name.Equals(".systemshare",StringComparison.OrdinalIgnoreCase)&&!i.Name.StartsWith(".alvis-part-",StringComparison.OrdinalIgnoreCase)
                && i.Name is not ("desktop.ini" or "Thumbs.db" or ".DS_Store") && !i.Name.StartsWith("._",StringComparison.Ordinal))
                .Select(i=>new Entry(i.Name,i is DirectoryInfo,i is FileInfo f?f.Length:0))
                .OrderByDescending(i=>i.Dir).ThenBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        async void LoadLocal(string path)
        {
            int id=++revision;
            loading=true;Update();
            try{
                var entries=await Task.Run(()=>Contents(path));
                if(id!=revision)return;
                local=path;left.Fill(path,entries);
            }
            catch(Exception e){if(id==revision)Notice("Não foi possível abrir a pasta. "+e.Message,true);}
            finally{if(id==revision){loading=false;Update();}}
        }
        void Navigate(bool here,string? name)
        {
            if(copying)return;
            if(here){
                if(local==""){Pick();return;}
                if(!loading)LoadLocal(name==null?Directory.GetParent(local)?.FullName??local:Path.Combine(local,name));
            }
            else if(connected&&!busy){
                string path=name switch{null=>remote.Contains('/')?remote[..remote.LastIndexOf('/')]:"",""=>remote,_=>remote==""?name:remote+"/"+name};
                RequestList(path);
            }
        }
        void Toggle()
        {
            if(link!=null){Stop(copying?"Transferência interrompida. Cópias concluídas foram mantidas.":"Conexão encerrada.");return;}
            if(Selected is {} selected){
                peer=S(selected,"id");
                Start(app.InternetLink(selected));
            }
        }
        void Start(PcLink current,string address="",string key="")
        {
            link=current;Update();Notice("Conectando…");Tab.Background=Tone("Selection");
            AutomationProperties.SetItemStatus(Tab,"Em uso");
            _=Listen(current,address,key);
        }
        async void Submit(object data)
        {
            if(link is not {} current)return;
            try{await current.Send(JsonSerializer.Serialize(data));}
            catch(Exception){if(link==current)Stop("Conexão interrompida.",true);}
        }
        void RequestList(string path)
        {
            busy=true;Update();Notice("Lendo a pasta remota…");
            Submit(new{action="list",remote=path});
        }
        void Copy(bool sending)
        {
            if(busy||!connected||loading||local=="")return;
            var list=sending?left.List:right.List;
            var selected=list.SelectedItems.Cast<Entry>().ToArray();
            if(selected.Length==0)return;
            if(!app.Smoke && selected.Any(e=>e.Dir) && InApp.Show(window,
                "Copiar os itens selecionados com todo o conteúdo das pastas, inclusive arquivos ocultos?",
                "Transferir pastas",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(!connected||link==null)return;
            copying=busy=true;meter.Value=0;meter.IsIndeterminate=true;Update();
            Notice(sending?"Enviando…":"Recebendo…");
            Submit(new{action=sending?"send":"receive",remote,local,names=selected.Select(e=>e.Name).ToArray()});
        }
        async Task Listen(PcLink current,string address,string key)
        {
            string reason="Conexão encerrada pelo outro PC.";
            try{
                await current.Transfer(false,"",address,key);
                while(link==current && await current.Receive() is string line){
                    if(link!=current)return;
                    var msg=JsonNode.Parse(line);
                    switch(S(msg,"tipo")){
                        case "ready":
                            rootName=S(msg,"root");connected=true;app.LogPc(peer,"Arquivos · saída");
                            if(waitingDrop is {} job)BeginDrop(job);else RequestList("");
                            break;
                        case "items":
                            remote=S(msg,"remote");
                            var rows=Rows(msg,"items").Select(e=>new Entry(S(e,"name"),True(e,"dir"),e["size"]!.GetValue<long>())).ToArray();
                            right.Fill(remote==""?rootName:rootName+" / "+remote.Replace("/"," / "),rows);
                            busy=false;Update();
                            Notice(result!=""?result:"Conectado. Só os itens selecionados serão copiados.");result="";
                            break;
                        case "progress":
                            long n=msg!["bytes"]!.GetValue<long>(),total=msg["size"]!.GetValue<long>();
                            meter.IsIndeterminate=false;meter.Value=total>0?(double)n/total:1;
                            Notice($"{S(msg,"name")}   ·   {Size(n)} de {Size(total)}   ·   {meter.Value:P0}");break;
                        case "done":
                            copying=false;
                            result=$"Concluído   ·   {Whole(msg,"files")} arquivos   ·   {Whole(msg,"folders")} pastas   ·   {Whole(msg,"skipped")} ignorados por nome repetido";
                            if(dropReport!=null){
                                var done=dropReport;dropReport=null;done(result);result="";
                                if(ownDrop){Stop();break;}
                            }
                            if(local!="")LoadLocal(local);
                            RequestList(remote);break;
                        case "error":reason=S(msg,"detail");return;
                    }
                }
            }
            catch(Exception e){reason="A conexão foi interrompida. "+e.Message;}
            finally{if(link==current)Stop(reason,true);}
        }
        public void Stop(string message="",bool error=false)
        {
            waitingDrop=null;ownDrop=false;
            var notify=dropReport;dropReport=null;notify?.Invoke(message==""?"Transferência encerrada.":message);
            var old=link;link=null;old?.Dispose();
            if(connected)app.LogPc(peer,"Fim · arquivos de saída");
            bool reload=copying&&window.IsVisible&&local!="";
            connected=busy=copying=false;peer=remote=result=rootName="";
            right.Fill("Sem conexão",[],"Conecte o outro PC para ver os arquivos autorizados.");
            AutomationProperties.SetItemStatus(Tab,"");
            RefreshComputers();Notice(message,error);
            if(reload)LoadLocal(local);
        }
        public void Disconnected(string id){if(peer==id)Stop("O outro PC saiu da conta ou mudou de identidade.",true);}
        public void ResetAccount(){if(link!=null)Stop("A conta foi desconectada.");else RefreshComputers();}
    }
}
