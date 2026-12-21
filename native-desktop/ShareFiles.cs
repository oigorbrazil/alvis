using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Alvis.Native;

public partial class MainWindow
{
    // Stage under the local index, which is excluded from both scan and
    // notifications. A sync round can see only the completed file.
    static async Task<string> StageFile(string root,string source,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        string name=Path.GetFileName(source);
        if(name is "" or ".DS_Store" or "Thumbs.db" or "desktop.ini" ||
           name.Equals(".systemshare",StringComparison.OrdinalIgnoreCase) || name.StartsWith("._",StringComparison.Ordinal))
            throw new IOException("Nome reservado pela sincronização. Renomeie "+name+".");
        var index=Path.Combine(root,".systemshare");
        var target=Path.Combine(root,name);
        if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0 ||
           (File.GetAttributes(index)&FileAttributes.ReparsePoint)!=0 ||
           (File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Escolha um arquivo e uma pasta locais sem links.");
        if(File.Exists(target) || Directory.Exists(target))throw new IOException(name+" já existe na pasta. Renomeie a cópia antes de enviar.");
        string temp=Path.Combine(index,Guid.NewGuid().ToString("N")+".part");
        await using var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,81920,true);
        var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
        try
        {
            await using(output)await input.CopyToAsync(output,cancel);
            cancel.ThrowIfCancellationRequested();
            File.Move(temp,target,false);
            return name;
        }
        finally{File.Delete(temp);}
    }

}
