using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alvis.Native;

public partial class MainWindow
{
    List<JsonNode> phones=[];

    void UpdatePhones(List<JsonNode> next)
    {
        if(phones.Select(PcSignature).SequenceEqual(next.Select(PcSignature)))return;
        phones=next;
        foreach(var tab in pcTabs.Where(t=>t.Mode=="phone").ToArray())
            if(!phones.Any(p=>S(p,"id")==tab.Id && True(p,"ready")))ClosePcTab(tab);
        if(route=="Computadores" && activePc==null && !editingPc)PaintComputers();
    }

    // Use the existing private worker pipe. Never interleave reads with directory refreshes.
    async Task<JsonNode> PhonePicture(string owner,string phone,string viewer,string op)
    {
        if(Smoke)return SimulatedPhone(op);
        await phoneLock.WaitAsync();
        try{
            if(phoneClosing || phoneWorker is not {HasExited:false} child || !OpusIn || owner!=S(opusData?["user"],"id"))
                throw new IOException();
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{action="watch-phone",phone,owner,viewer,op}));
            var line=await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
            return JsonNode.Parse(line??throw new IOException())??throw new IOException();
        }catch(TimeoutException){ReleasePhonePipe();throw;}
        finally{phoneLock.Release();}
    }

    static BitmapSource DecodePhone(string jpg)
    {
        if(jpg.Length>90000)throw new InvalidDataException();
        using var stream=new MemoryStream(Convert.FromBase64String(jpg),false);
        var decoder=new JpegBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        if(frame.PixelWidth is <1 or >1152 || frame.PixelHeight is <1 or >1152)
            throw new InvalidDataException();
        var picture=new WriteableBitmap(frame);
        picture.Freeze();
        return picture;
    }

    void OpenPhone(JsonNode phone,string host)
    {
        string id=S(phone,"id"),name=S(phone,"name"),owner=S(opusData?["user"],"id"),viewer=Guid.NewGuid().ToString("N");
        foreach(var old in pcTabs.Where(t=>t.Mode=="phone").ToArray())ClosePcTab(old);
        var panel=new DockPanel{Margin=new Thickness(0,12,0,0)};
        var title=Label(name,15,true);
        var state=Muted("Aguardando confirmação no Android");
        var image=new Image{Stretch=Stretch.Uniform};
        var heading=Label("Confirme no celular",20,true);
        heading.Margin=new Thickness(0,0,0,14);
        var instructions=Stack(heading,
            DialogSteps("No Alvis do Android, abra Sessões.",
                "Toque em Mostrar minha tela em "+host+".",
                "Escolha o que compartilhar e confirme no Android."),
            Muted("Só para visualização. Ao sair desta aba, a transmissão será encerrada."));
        instructions.MaxWidth=470;instructions.Margin=new Thickness(20);
        instructions.HorizontalAlignment=HorizontalAlignment.Center;
        instructions.VerticalAlignment=VerticalAlignment.Center;
        var surface=new Grid{Children={image,instructions}};
        bool closed=false,shown=false;
        var tab=new PcTab(id,name,"phone",panel,Cancel:()=>{closed=true;image.Source=null;});
        var stop=Button("Parar",()=>{ClosePcTab(tab);return Task.CompletedTask;});
        stop.Margin=new Thickness(10,0,0,0);
        var bar=new DockPanel{Margin=new Thickness(12,2,12,14)};
        DockPanel.SetDock(stop,Dock.Right);bar.Children.Add(stop);
        bar.Children.Add(Stack(title,state));DockPanel.SetDock(bar,Dock.Top);
        panel.Children.Add(bar);panel.Children.Add(Card(surface,"Pane",0));
        pcTabs.Add(tab);activePc=tab;pcHistory=editingPc=false;PaintComputers();
        _=View();
        async Task View()
        {
            bool Visible()=>!closed && !phoneClosing && route=="Computadores" && activePc==tab && OpusIn &&
                S(opusData?["user"],"id")==owner;
            try{
                var op="open";
                while(Visible()){
                    var reply=await PhonePicture(owner,id,viewer,op);
                    op="read";
                    if(!Visible())return;
                    if(S(reply,"state") is not ("waiting" or "live"))break;
                    string jpg=S(reply,"jpeg");
                    if(jpg!=""){
                        var picture=await Task.Run(()=>DecodePhone(jpg));
                        if(!Visible())return;
                        image.Source=picture;instructions.Visibility=Visibility.Collapsed;
                        if(!shown){
                            shown=true;state.Text="Ao vivo · Android · Somente visualização";
                            LogPc(id,"Tela do celular");
                        }
                    }
                    await Task.Delay(shown?115:360);
                }
            }catch(Exception e)when(e is IOException or InvalidDataException or JsonException or TimeoutException
                or OperationCanceledException or InvalidOperationException or FormatException or NotSupportedException
                or ArgumentException or System.Runtime.InteropServices.COMException){}
            finally{
                image.Source=null;
                if(Visible()){
                    state.Text=shown?"Transmissão encerrada":"Conexão encerrada ou tempo de confirmação esgotado";
                    instructions.Children.Clear();
                    instructions.Children.Add(Button("Tentar novamente",()=>{OpenPhone(phone,host);return Task.CompletedTask;}));
                    instructions.Visibility=Visibility.Visible;
                    stop.Content="Fechar";
                }else if(!closed)ClosePcTab(tab);
                if(!phoneClosing && (Smoke || phoneWorker!=null)){
                    try{await PhonePicture(owner,id,viewer,"stop");}
                    catch(Exception e)when(e is IOException or TimeoutException or InvalidOperationException or OperationCanceledException or JsonException){}
                }
            }
        }
    }
}
