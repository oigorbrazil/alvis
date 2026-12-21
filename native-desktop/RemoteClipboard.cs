using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Alvis.Native;

// One visible, authorized screen session owns the clipboard. An incoming item
// is published only after every chunk arrived and no newer local copy exists.
internal sealed partial class RemoteClipboard(bool host,Func<uint> sequence,Func<ClipboardContent?> read,
    Action<ClipboardContent> publish,Func<byte[],Task> send,Action<string> status,Action stop) : IDisposable
{
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    static RemoteClipboard? active;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(120)};
    const int Header=13,Chunk=32768-Header,Window=8;
    uint seen=sequence(),incomingSequence;
    bool closed,reading;
    int outgoingId,incomingId,sent,received;
    byte[]? outgoing,incoming;
    ClipboardContent? staged;
    long deadline;
    internal bool Pending=>source!=null || builder!=null || reading || outgoing!=null || incoming!=null || seen!=sequence();

    internal static RemoteClipboard? Start(PcLink link,bool origin,Func<bool> allowed,Action<string> report,Action end)
    {
        if(active!=null || !link.Internet || !allowed())return null;
        var bridge=new RemoteClipboard(origin,GetClipboardSequenceNumber,ClipboardContent.Read,item=>item.Publish(),
            bytes=>allowed()?link.Send("clip "+Convert.ToBase64String(bytes)):Task.FromException(new IOException()),report,end);
        active=bridge;
        bridge.timer.Tick+=async (_,_)=>{
            if(!allowed()){end();return;}
            await bridge.Poll();
        };
        bridge.timer.Start();
        return bridge;
    }
    internal async Task Poll()
    {
        if(closed || reading || working!=null)return;
        if((source!=null || builder!=null || outgoing!=null || incoming!=null) && Environment.TickCount64>deadline)
        {
            CloseTree();incoming=outgoing=null;
            status("Tempo esgotado. Atualize os dois PCs e copie novamente.");
        }
        uint stamp=sequence();
        if(stamp==seen)return;
        reading=true;
        int? cancelled=source!=null?outgoingId:null;
        int? refused=builder!=null?incomingId:null;
        CloseTree();seen=stamp;outgoing=incoming=null;
        staged?.Dispose();staged=null;
        try
        {
            if(cancelled is int previous)await Write(Mark(ClipboardContent.Record(ClipboardContent.Kind.Cancel),previous,0));
            if(refused is int receiving)await TreeReply(receiving,-1);
            ClipboardContent? item=null;
            for(int attempt=0;attempt<5;attempt++)
            {
                if(closed || stamp!=sequence())return;
                try{item=read();break;}
                catch(ExternalException)when(attempt<4){await Task.Delay(45);}
            }
            if(closed)return;
            if(item==null){status("Formato privado ou incompatível");return;}
            if(item.Files is {} files){
                source=ClipboardContent.Tree(files).GetEnumerator();
                outgoingId++;sentParts=treeBytes=0;ending=false;
                status("Enviando arquivos…");
                await SendTree();
                return;
            }
            var data=await Task.Run(item.Pack);
            if(closed || stamp!=sequence())return;
            outgoing=data;sent=0;outgoingId++;
            status("Enviando…");
            await SendWindow();
        }
        catch(Exception){if(!closed)status("Não foi possível copiar este conteúdo.");}
        finally{reading=false;}
    }
    async Task Write(byte[] packet)
    {
        if(closed)return;
        try{await send(packet);}
        catch(Exception){if(!closed)stop();}
    }
    static void Put(byte[] data,int offset,int value)=>BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset),value);
    static int Get(byte[] data,int offset)=>BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
    async Task SendWindow()
    {
        var data=outgoing;
        deadline=Environment.TickCount64+30000;
        if(data==null)return;
        for(int n=0;n<Window && !closed && outgoing==data && sent<data.Length;n++)
        {
            int size=Math.Min(Chunk,data.Length-sent);
            var packet=new byte[Header+size];
            packet[0]=1;Put(packet,1,outgoingId);Put(packet,5,sent);Put(packet,9,data.Length);
            Array.Copy(data,sent,packet,Header,size);
            sent+=size;
            await Write(packet);
        }
    }
    async Task Reply(int id,int offset)
    {
        var reply=new byte[9];
        reply[0]=2;Put(reply,1,id);Put(reply,5,offset);
        await Write(reply);
    }
    internal async Task Receive(byte[] packet)
    {
        if(closed || packet.Length<9)return;
        if(packet[0] is 7 or 8){await TreePacket(packet);return;}
        int id=Get(packet,1),offset=Get(packet,5);
        if(packet[0]==2)
        {
            if(outgoing==null || id!=outgoingId)return;
            if(offset<0){outgoing=null;status("Cópia recusada");return;}
            if(offset!=sent)return;
            if(sent==outgoing.Length){outgoing=null;status("Pronto para colar no outro PC");}
            else await SendWindow();
            return;
        }
        if(packet[0]!=1 || packet.Length<=Header)return;
        int size=Get(packet,9);
        if(size is <=0 or >ClipboardContent.Limit || offset<0 || offset>=size ||
            packet.Length-Header!=Math.Min(Chunk,size-offset))return;
        if(offset==0)
        {
            // If both copy at once, prefer the viewer. Never overwrite a fresh local change.
            if(sequence()!=seen || reading || ((outgoing!=null || source!=null) && !host)){await Reply(id,-1);return;}
            CloseTree();outgoing=null;
            incoming=new byte[size];received=0;incomingId=id;incomingSequence=seen;
            status("Recebendo…");
        }
        if(incoming==null || id!=incomingId || size!=incoming.Length || offset!=received)return;
        deadline=Environment.TickCount64+30000;
        Array.Copy(packet,Header,incoming,offset,packet.Length-Header);
        received+=packet.Length-Header;
        if(received<size)
        {
            if(received%(Window*Chunk)==0)await Reply(id,received);
            return;
        }
        var data=incoming;
        ClipboardContent? item=null;
        bool ok=false;
        try
        {
            item=await Task.Run(()=>ClipboardContent.Unpack(data));
            for(int attempt=0;attempt<5;attempt++)
            {
                if(closed || incoming!=data || incomingSequence!=sequence())break;
                try{publish(item);ok=true;break;}
                catch(ExternalException)when(attempt<4){await Task.Delay(45);}
            }
            if(ok)
            {
                seen=sequence();
                staged?.Dispose();staged=item.Files==null?null:item;
                status("Pronto para colar · Ctrl+V");
            }
        }
        catch(Exception){if(!closed)status("Não foi possível receber a cópia");}
        finally
        {
            if(!ok)item?.Dispose();
            if(incoming==data)incoming=null;
        }
        await Reply(id,ok?size:-1);
    }
    public void Dispose()
    {
        if(closed)return;
        closed=true;
        timer.Stop();CloseTree();
        if(active==this)active=null;
        outgoing=incoming=null;
        staged?.Dispose();staged=null;
    }
}
