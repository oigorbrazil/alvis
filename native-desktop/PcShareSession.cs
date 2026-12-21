using Microsoft.Win32;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;

public partial class MainWindow
{
    sealed partial class SharePage
    {
        async Task Listen(PcLink current,string address,string key)
        {
            string reason="A conexão foi encerrada.";
            try
            {
                await current.Configure(true,false,address,key,"");
                if(link!=current)return;
                if(current.Internet)SystemEvents.SessionSwitch+=SessionChanged;

                while(current==link && await current.Receive() is string line)
                {
                    if(current!=link)return;
                    if(line.StartsWith("frame ",StringComparison.Ordinal))
                    {
                        var picture=await Task.Run(()=>ScreenUpdate.Decode(line[6..]));
                        if(current!=link)return;
                        if(image.Source==null)
                        {
                            state.Text="Ao vivo · somente visualização";
                            app.LogPc(connectedId,"Tela · saída");
                            video.Visibility=Visibility.Visible;
                        }
                        await current.Send(Render(picture));
                        continue;
                    }
                    var msg=JsonNode.Parse(line);
                    switch(S(msg,"tipo"))
                    {
                        case "clip" when current.Internet:
                            await ReceiveClipboard(current,Convert.FromBase64String(S(msg,"data")));
                            break;
                        case "sound" when current.Internet:
                            PlaySound(S(msg,"data"));
                            break;
                        case "error":
                            reason=S(msg,"detail");
                            return;
                    }
                }
            }
            catch(Exception e)
            {
                reason=e is IOException?e.Message:"A conexão foi interrompida. Conecte de novo.";
            }
            finally { if(link==current)Stop(reason); }
        }

        void SessionChanged(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect
                or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.SessionLogoff)
                win.Dispatcher.BeginInvoke(()=>Stop("A sessão do Windows foi interrompida."));
        }
    }
}
