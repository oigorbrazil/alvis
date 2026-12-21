using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;

public partial class MainWindow
{
    // The helper owns no window and has no independent startup registration.
    // Its stdin belongs to this instance, including while the window is in the tray.
    Process? phoneWorker;
    readonly SemaphoreSlim phoneLock=new(1,1);
    DispatcherTimer? phoneTimer;
    bool phoneBusy, phoneClosing;
    string phoneError="";

    JsonNode? PhoneLauncher()=>File.Exists(Launcher())?JsonNode.Parse(File.ReadAllText(Launcher())):null;

    void ResumePhone()
    {
        if(Smoke||!OpusIn||phoneClosing)return;
        if(phoneTimer is null)
        {
            phoneTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
            phoneTimer.Tick+=async(_,_)=>await SyncPhones();
        }
        phoneTimer.Start();
        _=SyncPhones();
    }

    void ClosePhoneWorker()
    {
        phoneClosing=true;
        phoneTimer?.Stop();
        ReleasePhonePipe();
    }

    void ReleasePhonePipe()
    {
        ResetComputers();
        var child=phoneWorker;
        phoneWorker=null;
        if(child is null)return;
        try{child.StandardInput.Close();}catch(IOException){}
        child.Dispose();
    }

    async Task<Process> StartPhoneWorker()
    {
        var asm=typeof(MainWindow).Assembly;
        var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpusAgent-Android");
        var dir=Path.Combine(home,"assistant",asm.ManifestModule.ModuleVersionId.ToString("N"));
        Directory.CreateDirectory(dir);
        foreach(var filename in new[]{"bridge.py","project_tools.py","internet.py","phone_service.py","pc_relay.py"})
        {
            using var resource=asm.GetManifestResourceStream("Mobile."+filename)??throw new IOException();
            using var file=File.Create(Path.Combine(dir,filename));
            resource.CopyTo(file);
        }
        var config=PhoneLauncher();
        var runtime=S(config,"python");
        bool embedded=File.Exists(runtime)&&Directory.Exists(Path.Combine(Path.GetDirectoryName(runtime)!,"pc-libs"));
        ProcessStartInfo Python(params string[] command)
        {
            var start=new ProcessStartInfo(embedded?runtime:"py.exe"){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true};
            if(!embedded)start.ArgumentList.Add("-3");
            foreach(var part in command)start.ArgumentList.Add(part);
            start.Environment["PYTHONPATH"]=Path.Combine(home,"libs");
            start.Environment["OPUS_MOBILE_SCRIPTS"]=Path.GetDirectoryName(S(config,"script"));
            start.Environment["OPUS_MOBILE_POLICY"]=S(config,"policy");
            return start;
        }
        using(var probe=Process.Start(Python("-c","import cryptography.x509, websockets.sync.client"))!)
        {
            await probe.WaitForExitAsync();
            if(probe.ExitCode!=0 && !phoneClosing)
            {
                if(embedded)throw new IOException("Reinstale o Alvis para reparar o componente de conexão.");
                using var install=Process.Start(Python("-m","pip","install","--disable-pip-version-check",
                    "--only-binary=:all:","--target",Path.Combine(home,"libs"),"cryptography==51.0.1","websockets==15.0.1"))!;
                await install.WaitForExitAsync();
                if(install.ExitCode!=0)throw new IOException();
            }
        }
        if(phoneClosing)throw new OperationCanceledException();
        var start=Python("-X","utf8","-u","phone_service.py");
        start.RedirectStandardInput=start.RedirectStandardOutput=true;
        start.StandardInputEncoding=new UTF8Encoding(false);
        start.StandardOutputEncoding=Encoding.UTF8;
        return Process.Start(start)??throw new IOException();
    }

    async Task SyncPhones()
    {
        if(Smoke||phoneClosing||phoneBusy||!OpusIn||phoneTimer?.IsEnabled!=true)return;
        await phoneLock.WaitAsync();
        var before=phoneError;
        try
        {
            if(phoneClosing||!OpusIn||phoneTimer?.IsEnabled!=true)return;
            phoneBusy=true;
            if(phoneWorker is {HasExited:true})ReleasePhonePipe();
            phoneWorker??=await StartPhoneWorker();
            var child=phoneWorker;
            await child.StandardInput.WriteLineAsync("""{"action":"computers"}""");
            var line=await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(55))??throw new IOException();
            var answer=JsonNode.Parse(line)??throw new IOException();
            phoneError=S(answer,"error")+S(answer,"directoryError");
            pcProjects=Rows(answer,"projects").ToList();
            if(!phoneClosing && OpusIn && phoneTimer?.IsEnabled==true)
            {
                UpdatePhones(Rows(answer,"phones").ToList());
                UpdateComputers(Rows(answer,"computers").Where(c=>S(c,"scope")=="").ToList());
            }
            await LeaveTeams(Rows(answer,"shared"));
            if(True(answer,"unlinked"))
            {
                await RefreshOpus();
                if(!OpusIn){phoneTimer?.Stop();ReleasePhonePipe();}
            }
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
            or TimeoutException or OperationCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            ReleasePhonePipe();
            phoneError="Não foi possível conectar os aparelhos. Confira o Python 3 e a conexão do PC.";
        }
        finally
        {
            phoneBusy=false;
            phoneLock.Release();
            if(!phoneClosing&&before!=phoneError&&route=="Computadores"&&!editingPc&&activePc==null)PaintComputers();
            if(!phoneClosing&&before!=phoneError&&route=="Configurações"&&settingsSection=="accounts")PaintAccounts();
        }
    }

    // Earlier versions could show this PC to a team. There is no screen for it anymore, so it stops being shown.
    async Task LeaveTeams(IEnumerable<JsonNode> teams)
    {
        foreach(var team in teams)
            try{await api.Call("/api/opus-account",new{action="pc-team",actor=S(opusData?["user"],"id"),team=team.ToString(),op="hide"});}
            catch(Exception e)when(Expected(e)){return;} // the next look tries again
    }

    async Task RevokePhone()
    {
        ResetComputers();
        phoneTimer?.Stop();
        await phoneLock.WaitAsync();
        try { ReleasePhonePipe();phoneError=""; }
        finally { phoneLock.Release(); }
    }
}
