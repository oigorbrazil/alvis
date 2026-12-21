using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using static Alvis.Native.ClipboardContent;

namespace Alvis.Native;

internal sealed partial class RemoteClipboard
{
    IEnumerator<byte[]>? source,working;
    Builder? builder;
    long sentParts,gotParts,treeBytes,lastReport;
    bool ending;
    void CloseTree()
    {
        var old=source;source=null;
        if(old!=working)old?.Dispose();
        builder?.Dispose();builder=null;
    }
    void ReportBytes(bool upload,int count)
    {
        treeBytes+=count;
        if(Environment.TickCount64-lastReport<500)return;
        lastReport=Environment.TickCount64;
        status((upload?"Enviando":"Recebendo")+$" · {treeBytes/1048576d:0.#} MiB");
    }
    static byte[] Mark(byte[] packet,int id,long part)
    {
        Put(packet,1,id);
        BinaryPrimitives.WriteInt64LittleEndian(packet.AsSpan(5),part);
        return packet;
    }
    Task TreeReply(int id,long part)
    {
        var packet=new byte[13];packet[0]=8;
        return Write(Mark(packet,id,part));
    }
    async Task SendTree()
    {
        if(source is not {} stream || working!=null || ending)return;
        int id=outgoingId;
        deadline=Environment.TickCount64+60000;
        working=stream;
        try
        {
            var batch=await Task.Run(()=>{
                var records=new List<byte[]>(TreeWindow);
                while(records.Count<TreeWindow && stream.MoveNext())records.Add(stream.Current);
                return records;
            });
            foreach(var packet in batch)
            {
                if(closed || source!=stream || sequence()!=seen)return;
                ending=packet[13]==(byte)Kind.End;
                if(packet[13]==(byte)Kind.Bytes)ReportBytes(true,packet.Length-TreeHeader);
                await Write(Mark(packet,id,++sentParts));
            }
        }
        catch(Exception)
        {
            if(!closed && source==stream){
                CloseTree();
                status("Cópia interrompida. Confira o acesso aos itens e evite links ou junções.");
                await Write(Mark(Record(Kind.Cancel),id,0));
            }
        }
        finally
        {
            working=null;
            if(stream!=source)stream.Dispose();
        }
    }
    async Task TreePacket(byte[] packet)
    {
        if(packet.Length<13 || packet.Length>32768)return;
        int id=Get(packet,1);
        long part=BinaryPrimitives.ReadInt64LittleEndian(packet.AsSpan(5));
        if(packet[0]==8){
            if(source==null || outgoingId!=id || part!=sentParts && part!=-1)return;
            if(part==-1 || ending){
                CloseTree();
                status(part==-1?"Cópia recusada pelo outro PC":"Pronto para colar no outro PC");
            }else await SendTree();
            return;
        }
        if(packet.Length<TreeHeader)return;
        Kind kind=(Kind)packet[13];
        if(kind==Kind.Cancel){
            if(builder!=null && incomingId==id){CloseTree();status("Cópia interrompida");}
            return;
        }
        ClipboardContent? result=null;
        try
        {
            if(kind==Kind.Start && part==1){
                if(sequence()!=seen || reading || (!host && (source!=null || outgoing!=null))){
                    await TreeReply(id,-1);return;
                }
                CloseTree();outgoing=incoming=null;
                builder=new Builder();incomingId=id;incomingSequence=seen;gotParts=treeBytes=0;
                status("Recebendo arquivos…");
            }
            if(builder is not {} batch || incomingId!=id)return;
            if(++gotParts!=part || incomingSequence!=sequence())throw new InvalidDataException();
            deadline=Environment.TickCount64+60000;
            if(part>1)result=batch.Add(kind,packet.AsSpan(TreeHeader));
            if(kind==Kind.Bytes)ReportBytes(false,packet.Length-TreeHeader);
            if(result!=null)
            {
                for(int attempt=0;;attempt++){
                    if(closed || batch!=builder || incomingSequence!=sequence())throw new IOException();
                    try{publish(result);break;}
                    catch(ExternalException)when(attempt<4){await Task.Delay(45);}
                }
                seen=sequence();
                var old=staged;staged=result;result=null;old?.Dispose();
                CloseTree();
                status("Pronto para colar · Ctrl+V");
            }
            if(kind==Kind.End || part%TreeWindow==0)await TreeReply(id,part);
        }
        catch(Exception)
        {
            result?.Dispose();
            if(closed)return;
            if(builder!=null && incomingId==id)CloseTree();
            status("Cópia cancelada. Confira os nomes e o espaço livre.");
            await TreeReply(id,-1);
        }
    }
}
