using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Alvis.Native;
public partial class MainWindow
{
    sealed partial class SharePage
    {
        readonly MainWindow app;
        readonly Window win;
        readonly TransferPage files;
        public readonly DockPanel Body=new();
        readonly Button Tab=new();
        readonly TextBlock state=Label("Conectando…",14,true),detail=Muted("");
        readonly Image image=new(){Stretch=Stretch.Uniform};
        readonly Border video=new(){Visibility=Visibility.Collapsed};
        string connectedId="";
        PcLink? link;
        public bool Ended=>link==null;
        public SharePage(MainWindow app,TransferPage files)
        {
            this.app=app;win=app;this.files=files;
            var stop=Action("Encerrar",()=>Stop("Conexão encerrada."));
            var header=new DockPanel{Margin=new Thickness(0,0,0,8)};
            DockPanel.SetDock(stop,Dock.Right);header.Children.Add(stop);
            header.Children.Add(Stack(state,detail));DockPanel.SetDock(header,Dock.Top);
            Body.Children.Add(header);video.Child=Viewer();Body.Children.Add(video);
            Body.IsVisibleChanged+=(_,_)=>{if(!Body.IsVisible){ReleaseInput();shareClip.IsChecked=false;listen.IsChecked=false;}};
        }
        void LostWindow(object? sender,EventArgs e)=>ReleaseInput();
        Button Action(string title,Action run,bool primary=false)
        {
            var b=new Button{Content=title,Padding=new Thickness(12,6,12,6),Margin=new Thickness(0),FontSize=13};
            System.Windows.Automation.AutomationProperties.SetName(b,title);
            b.Click+=(_,_)=>{try{run();}catch(Exception e){state.Text=e.Message;}};
            return b;
        }
        public void Connect(JsonNode pc,string address="",string key="")
        {
            connectedId=S(pc,"id");
            var current=link=app.Smoke&&address!=""?new PcLink():app.InternetLink(pc);
            detail.Text=S(pc,"name");
            _=Listen(current,address,key);
        }
        public void Stop(string reason="")
        {
            win.Deactivated-=LostWindow;
            files.CancelDrop(connectedId);
            pending=null;AbortPull();ReportDrop("");
            var old=link;link=null;
            if(old?.Internet==true)SystemEvents.SessionSwitch-=SessionChanged;
            if(image.Source!=null)app.LogPc(connectedId,"Fim · tela de saída");
            old?.Dispose();ResetViewer();
            video.Visibility=Visibility.Collapsed;state.Text=reason;detail.Text="";
        }
    }
}
