using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Drawing;

namespace Alvis.Native;

// Coordinates select the open folder, never a file path supplied by the viewer.
internal static class DropLocation
{
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint handle,uint mode);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint hwnd,StringBuilder name,int length);

    internal static string Relative(string root,string directory)
    {
        string rel=Path.GetRelativePath(root,directory);
        if(Path.IsPathRooted(rel)||rel==".."||rel.StartsWith(@"..\"))throw new UnauthorizedAccessException();
        return rel=="."?"":rel.Replace('\\','/');
    }
    static string Folder(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!Directory.Exists(path))
            throw new IOException("Escolha uma pasta local no Explorador.");
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Escolha uma pasta sem links.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    internal static (string Parent,string[] Names) LocalSelection(string[] files)
    {
        if(files.Length==0)throw new IOException("Selecione arquivos ou pastas no Explorador.");
        if(files.Any(p=>!Path.IsPathFullyQualified(p)||p.StartsWith(@"\\")||Path.GetFileName(p)==""))
            throw new IOException("Selecione arquivos locais.");
        var parent=Folder(Path.GetDirectoryName(files[0])!);
        if(files.Any(p=>!string.Equals(Path.GetDirectoryName(p),parent,StringComparison.OrdinalIgnoreCase)
            ||File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)))
            throw new IOException("Escolha itens da mesma pasta, sem links.");
        return (parent,files.Select(p=>Path.GetFileName(p)).ToArray());
    }

    internal static (string Parent,string[] Names) Explorer(Point point,bool selection,string? root=null)
    {
        var hwnd=GetAncestor(WindowFromPoint(point),2);
        var name=new StringBuilder(128);
        GetClassName(hwnd,name,name.Capacity);
        if(!selection && name.ToString() is "WorkerW" or "Progman")
            return (Folder(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),[]);
        if(name.ToString()!="CabinetWClass")throw new IOException("Solte em uma janela do Explorador de Arquivos.");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true)!)!;
        var matches=new List<object>();
        foreach(dynamic window in shell.Windows())
            if((int)window.HWND==hwnd.ToInt32())matches.Add(window);
        if(matches.Count!=1)throw new IOException("Use uma janela do Explorador com uma única aba.");
        dynamic document=((dynamic)matches[0]).Document;
        var folder=Folder((string)document.Folder.Self.Path);
        if(root!=null)Relative(root,folder);
        if(!selection)return (folder,[]);
        var paths=new List<string>();
        foreach(dynamic item in document.SelectedItems())paths.Add((string)item.Path);
        var result=LocalSelection(paths.ToArray());
        if(!folder.Equals(result.Parent,StringComparison.OrdinalIgnoreCase))throw new IOException();
        return result;
    }
    internal record Reply(string Root,string Folder,string[] Names,bool Fallback);
    internal static byte[] Describe(string root,Rectangle bounds,byte[] data)
    {
        var point=RemoteInput.Position(bounds,BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(1)),
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(3)));
        byte[] metadata=[];
        try
        {
            var info=Explorer(point,data[0]==16,root);
            metadata=JsonSerializer.SerializeToUtf8Bytes(new Reply(Path.GetFileName(root),Relative(root,info.Parent),info.Names,false));
        }
        catch(Exception)
        {
            // The client always confirms the actual destination before uploading.
            if(data[0]==15)metadata=JsonSerializer.SerializeToUtf8Bytes(new Reply(Path.GetFileName(root),"",[],true));
        }
        if(metadata.Length>32763)metadata=[];
        byte[] response=new byte[5+metadata.Length];
        response[0]=6;Array.Copy(data,5,response,1,4);metadata.CopyTo(response,5);
        return response;
    }
}
