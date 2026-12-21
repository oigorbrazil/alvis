using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Alvis.Native;

// Each session owns a separate pipe. No keys in command lines, preferences or logs.
internal sealed class PcLink : IDisposable
{
    readonly Process child;
    public static bool Local(IPAddress ip)
    {
        if(ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        var b=ip.GetAddressBytes();
        return b[0]==10 || b[0]==192&&b[1]==168 || b[0]==172&&b[1] is >=16 and <=31
            || b[0]==100&&b[1] is >=64 and <=127 || IPAddress.IsLoopback(ip);
    }

    public static string[] Addresses()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
        .Select(a=>a.Address).Where(ip=>Local(ip)&&!IPAddress.IsLoopback(ip))
        .Select(ip=>ip.ToString()).Distinct().ToArray();

    public static (string Address,string Key) Parse(string code,bool screen)
    {
        var parts=code.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=2 || !IPEndPoint.TryParse(parts[0],out var endpoint) || !Local(endpoint.Address)
           || endpoint.Port!=(screen?47801:47800) || parts[1].Length is <8 or >128)
            throw new IOException("Cole o convite completo de "+(screen?"tela":"pasta")+", com endereço e chave.");
        return (endpoint.ToString(),parts[1]);
    }

    static string Helper()
    {
        using var resource=typeof(PcLink).Assembly.GetManifestResourceStream("Alvis.Share.exe")
            ??throw new IOException("O componente de conexão está ausente. Reinstale o Alvis.");
        var hash=SHA256.HashData(resource);
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Alvis","Compartilhamento",Convert.ToHexString(hash));
        Directory.CreateDirectory(dir);
        var path=Path.Combine(dir,"Alvis-Share.exe");
        if(!File.Exists(path))
        {
            resource.Position=0;
            var tmp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                using(var output=File.Create(tmp))resource.CopyTo(output);
                File.Move(tmp,path);
            }
            finally { File.Delete(tmp); }
        }
        using var existing=File.OpenRead(path);
        if(!SHA256.HashData(existing).SequenceEqual(hash))throw new IOException("O componente de conexão foi alterado.");
        return path;
    }

    readonly string device="",peer="",scope="";
    public bool Internet=>device.Length>0;
    public PcLink(ProcessStartInfo? worker=null,string id="",string pin="",string scope="")
    {
        this.scope=scope;
        var info=new ProcessStartInfo(worker?.FileName??Helper()){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8};
        if(worker!=null)
        {
            device=id;peer=pin;
            info.WorkingDirectory=worker.WorkingDirectory;
            foreach(var name in new[]{"PYTHONPATH","OPUS_MOBILE_SCRIPTS","OPUS_MOBILE_POLICY"})
                info.Environment[name]=worker.Environment[name];
            if(worker.ArgumentList.Contains("-3"))info.ArgumentList.Add("-3");
            foreach(var arg in new[]{"-X","utf8","-u","pc_relay.py",Helper()})info.ArgumentList.Add(arg);
        }
        child=Process.Start(info)??throw new IOException("Não foi possível abrir a conexão.");
    }
    public Task Configure(bool screen,bool host,string address,string key,string folder,bool automatic=false,bool monitors=false,RemoteRights rights=0,string drop_root="")=>
        Send(JsonSerializer.Serialize(new{mode=screen?"screen":"folder",host,address,key,folder,device,peer,scope,automatic,monitors,drop_root,
            mouse=rights.HasFlag(RemoteRights.Mouse),keyboard=rights.HasFlag(RemoteRights.Keyboard),audio=rights.HasFlag(RemoteRights.Audio),clipboard=rights.HasFlag(RemoteRights.Clipboard)}));
    public Task Transfer(bool host,string folder,string address="",string key="")=>
        Send(JsonSerializer.Serialize(new{mode="transfer",host,folder,device,peer,scope,address,key}));
    public Task Hosted(object hosted)=>Send(JsonSerializer.Serialize(new{mode="agent",host=false,device,peer,scope,hosted}));
    public Task Agent(bool host,string prompt="")=>Send(JsonSerializer.Serialize(new{mode="agent",host,device,peer,scope,prompt}));
    readonly SemaphoreSlim sending=new(1,1);
    public async Task Send(string line)
    {
        await sending.WaitAsync();
        try{await child.StandardInput.WriteLineAsync(line);}
        finally{sending.Release();}
    }
    public Task<string?> Receive()=>child.StandardOutput.ReadLineAsync();

    public void Dispose()
    {
        try { child.StandardInput.Close(); }
        catch(InvalidOperationException) { child.StandardInput.BaseStream.Close(); }
        catch(IOException){}
        child.Dispose();
    }
}
