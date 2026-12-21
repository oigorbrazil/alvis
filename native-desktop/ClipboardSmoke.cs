using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alvis.Native;

public partial class MainWindow
{
    // Simulate both desktops without touching the user's Windows clipboard.
    static async Task ClipboardSmoke()
    {
        static void Check(bool ok){if(!ok)throw new IOException("Falha no teste da área de transferência.");}
        uint left=10,right=20;
        ClipboardContent? a=new("antes"),b=new("before");
        Queue<byte[]> toLeft=new(),toRight=new();
        static Task Add(Queue<byte[]> queue,byte[] data){queue.Enqueue(data);return Task.CompletedTask;}
        void Fail()=>throw new IOException("Falha no envio.");
        using var origin=new RemoteClipboard(true,()=>left,()=>a,i=>{left++;a=i;},p=>Add(toRight,p),_=>{},Fail);
        using var viewer=new RemoteClipboard(false,()=>right,()=>b,i=>{right++;b=i;},p=>Add(toLeft,p),_=>{},Fail);
        async Task Exchange()
        {
            await viewer.Poll();await origin.Poll();
            int rounds=0;
            while(toLeft.Count+toRight.Count>0)
            {
                Check(++rounds<10000);
                if(toLeft.TryDequeue(out var p))await origin.Receive(p);
                if(toRight.TryDequeue(out var q))await viewer.Receive(q);
            }
            await viewer.Poll();await origin.Poll();
            Check(!viewer.Pending && !origin.Pending && toLeft.Count+toRight.Count==0);
        }
        await Exchange();Check(a.Text=="antes" && b.Text=="before");
        a=new("Olá, mundo! 🪐\r\n"+new string('z',515000));left++;
        await Exchange();Check(a.Text==b.Text && b.ForPaste().GetText()==a.Text);
        byte[] pixels=[17,23,25,87,31,17];
        var bitmap=BitmapSource.Create(2,1,96,96,PixelFormats.Bgr24,null,pixels,6);
        bitmap.Freeze();b=new(Image:bitmap);right++;
        await Exchange();byte[] arrived=new byte[6];
        a.ForPaste().GetImage()!.CopyPixels(arrived,6,0);Check(arrived.SequenceEqual(pixels));
        string root=Directory.CreateTempSubdirectory("Alvis-Clip-Test-").FullName;
        string one=Path.Combine(root,"cópia.txt"),two=Path.Combine(root,"vazio.bin");
        try
        {
            File.WriteAllText(one,"teste");File.WriteAllBytes(two,[]);
            b=new(Files:[one,two]);right++;await Exchange();
            var received=a.Files!;
            Check(a.ForPaste().GetFileDropList().Count==2 && received.Length==2 && received[0]!=one && Path.GetFileName(received[0])=="cópia.txt"
                && File.ReadAllText(received[0])=="teste" && new FileInfo(received[1]).Length==0
                && File.ReadAllText(received[0]+":Zone.Identifier").Contains("ZoneId=3"));
            a=new("nova");left++;await Exchange();
            Check(!File.Exists(received[0]) && File.Exists(one));
            var folder=Directory.CreateDirectory(Path.Combine(root,"coleção")).FullName;
            Directory.CreateDirectory(Path.Combine(folder,"sub","vazia"));
            var big=Path.Combine(folder,"sub","grande.bin");
            using(var file=File.Create(big)){file.Position=40*1024*1024;file.WriteByte(92);}
            for(int i=0;i<35;i++)File.WriteAllText(Path.Combine(folder,i+".txt"),"conteúdo");
            File.WriteAllText(Path.Combine(folder,".config"),"dados");
            a=new(Files:Directory.GetFiles(folder));left++;await Exchange();
            Check(b.ForPaste().GetFileDropList().Count==36);
            a=new(Files:[folder,one]);left++;await Exchange();
            Check(b.Files?.Length==2 && Directory.Exists(Path.Combine(b.Files[0],"sub","vazia")));
            var tree=b.Files![0];
            Check(Directory.GetFiles(tree).Length==36 && File.ReadAllText(Path.Combine(tree,".config"))=="dados" && File.ReadAllText(Path.Combine(tree,"34.txt"))=="conteúdo");
            using(var file=File.OpenRead(Path.Combine(tree,"sub","grande.bin"))){
                file.Position=40*1024*1024;Check(file.ReadByte()==92);
            }
            b=new(Files:[big]);right++;await Exchange();
            Check(!Directory.Exists(tree) && a.Files?.Length==1 && new FileInfo(a.Files[0]).Length==41943041);
            b=new("nova");right++;await Exchange();
            a=new(Files:[folder]);left++;await origin.Poll();
            while(toRight.TryDequeue(out var part))await viewer.Receive(part);
            Check(b.Text=="nova");
            a=new("cancelada");left++;await Exchange();Check(b.Text=="cancelada");
            a=new("nova");left++;await Exchange();
            foreach(string name in new[]{@"..\a","a:b","NUL.txt","bad."})
            {
                using var builder=new ClipboardContent.Builder();
                try{builder.Add(ClipboardContent.Kind.Enter,System.Text.Encoding.UTF8.GetBytes(name));Check(false);}
                catch(InvalidDataException){}
                using var memory=new MemoryStream();
                using var writer=new BinaryWriter(memory);
                writer.Write((byte)3);writer.Write((byte)1);writer.Write(name);writer.Write(0);
                try{using var unsafeItem=ClipboardContent.Unpack(memory.ToArray());Check(false);}
                catch(InvalidDataException){}
            }
            using(var partial=new ClipboardContent.Builder()){
                var metadata=new byte[9];metadata[0]=20;metadata[8]=65;
                partial.Add(ClipboardContent.Kind.File,metadata);
                partial.Add(ClipboardContent.Kind.Bytes,[1,2,3]);
                try{partial.Add(ClipboardContent.Kind.End,[]);Check(false);}catch(InvalidDataException){}
            }
            a=new(new string('a',300000));left++;
            await origin.Poll();await viewer.Receive(toRight.Dequeue());
            Check(b.Text=="nova");
            viewer.Dispose();
            while(toRight.TryDequeue(out var packet))await viewer.Receive(packet);
            Check(b.Text=="nova");
        }
        finally{Directory.Delete(root,true);}
    }
}
