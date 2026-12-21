using System.Buffers.Binary;
using System.IO;

namespace Alvis.Native;

internal sealed partial record ClipboardContent
{
    // The authenticated channel guarantees ordering and integrity. Each record
    // carries one component, never an absolute path. Lengths and counters are 64-bit.
    internal const int TreeHeader=14,TreeWindow=16;
    internal enum Kind:byte { Start,Enter,Leave,File,Bytes,End,Cancel }
    internal static byte[] Record(Kind kind,int payload=0)
    {
        var packet=new byte[TreeHeader+payload];
        packet[0]=7;packet[13]=(byte)kind;
        return packet;
    }
    internal static IEnumerable<byte[]> Tree(string[] paths)
    {
        Require(paths.Length>0);
        yield return Record(Kind.Start);
        foreach(var packet in Children(paths,0))yield return packet;
        yield return Record(Kind.End);
    }
    static IEnumerable<byte[]> Children(IEnumerable<string> paths,int depth)
    {
        Require(depth<=256);
        var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string path in paths)
        {
            LocalFile(path);
            var name=Path.GetFileName(path);
            SafeName(name,used);
            byte[] bytes=Utf8.GetBytes(name);
            if(Directory.Exists(path))
            {
                var enter=Record(Kind.Enter,bytes.Length);
                bytes.CopyTo(enter,TreeHeader);
                yield return enter;
                foreach(var part in Children(Directory.EnumerateFileSystemEntries(path),depth+1))yield return part;
                yield return Record(Kind.Leave);
                continue;
            }
            using var source=File.OpenRead(path);
            long left=source.Length;
            var file=Record(Kind.File,8+bytes.Length);
            BinaryPrimitives.WriteInt64LittleEndian(file.AsSpan(TreeHeader),left);
            bytes.CopyTo(file,TreeHeader+8);
            yield return file;
            while(left>0)
            {
                int count=(int)Math.Min(32768-TreeHeader,left);
                var part=Record(Kind.Bytes,count);
                source.ReadExactly(part.AsSpan(TreeHeader));
                left-=count;
                yield return part;
            }
        }
    }
    internal sealed class Builder:IDisposable
    {
        readonly Stack<(string Path,HashSet<string> Names)> dirs=new();
        readonly List<string> roots=[];
        string? temp;
        long left;
        FileStream? output;
        internal Builder()
        {
            temp=Directory.CreateTempSubdirectory("Alvis-Clipboard-").FullName;
            dirs.Push((temp,new(StringComparer.OrdinalIgnoreCase)));
        }
        void CloseFile()
        {
            var file=output!;
            output=null;
            file.Dispose();
            File.WriteAllText(file.Name+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
        }
        internal ClipboardContent? Add(Kind kind,ReadOnlySpan<byte> payload)
        {
            if(kind==Kind.Bytes)
            {
                Require(output!=null && payload.Length>0 && payload.Length<=left);
                output!.Write(payload);
                left-=payload.Length;
                if(left==0)CloseFile();
                return null;
            }
            Require(output==null);
            if(kind==Kind.End){
                Require(payload.IsEmpty && dirs.Count==1 && roots.Count>0);
                var result=new ClipboardContent(Files:roots.ToArray()){temporary=temp};
                temp=null;
                return result;
            }
            if(kind==Kind.Leave){
                Require(payload.IsEmpty && dirs.Count>1);
                dirs.Pop();
                return null;
            }
            Require(kind is Kind.Enter or Kind.File);
            if(kind==Kind.File){
                Require(payload.Length>8);
                left=BinaryPrimitives.ReadInt64LittleEndian(payload);
                Require(left>=0);
                payload=payload[8..];
            }
            var (parent,used)=dirs.Peek();
            var name=Utf8.GetString(payload);
            SafeName(name,used);
            string path=Path.Combine(parent,name);
            if(dirs.Count==1)roots.Add(path);
            if(kind==Kind.Enter){
                Require(dirs.Count<=256 && !Directory.Exists(path));
                Directory.CreateDirectory(path);
                dirs.Push((path,new(StringComparer.OrdinalIgnoreCase)));
            }else{
                output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536);
                if(left==0)CloseFile();
            }
            return null;
        }
        public void Dispose()
        {
            try{output?.Dispose();}catch(IOException){}
            if(temp!=null)RemoveTree(temp);
            temp=null;
        }
    }
    static void RemoveTree(string temp)
    {
        try{Directory.Delete(temp,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
