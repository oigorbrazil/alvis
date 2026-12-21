using System.Collections.Specialized;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alvis.Native;

// Only these three formats cross the connection. Never deserialize an OLE object
// or accept a path supplied by the other device.
internal sealed partial record ClipboardContent(string? Text=null,BitmapSource? Image=null,string[]? Files=null) : IDisposable
{
    internal const int Limit=MaxPixels+1024*1024;
    const int MaxPixels=128*1024*1024;
    const int LegacyFiles=32,LegacyBytes=32*1024*1024,MaxText=2*1024*1024;
    static readonly UTF8Encoding Utf8=new(false,true);
    const string Private="ExcludeClipboardContentFromMonitorProcessing";
    string? temporary;
    internal static ClipboardContent? Read()
    {
        if(Clipboard.ContainsData(Private) || Clipboard.ContainsData("Clipboard Viewer Ignore")
           || Clipboard.ContainsData("CanIncludeInClipboardHistory") || Clipboard.ContainsData("CanUploadToCloudClipboard"))
            return null;
        if(Clipboard.ContainsFileDropList())return new(Files:Clipboard.GetFileDropList().Cast<string>().ToArray());
        if(Clipboard.ContainsImage() && Clipboard.GetImage() is {} image)
        {
            Dimensions(image.PixelWidth,image.PixelHeight);
            var copy=new FormatConvertedBitmap(image,PixelFormats.Bgr24,null,0);
            copy.Freeze();
            return new(Image:copy);
        }
        if(Clipboard.ContainsText())return new(Text:Clipboard.GetText());
        return null;
    }
    internal void Publish()=>Clipboard.SetDataObject(ForPaste(),true);
    internal DataObject ForPaste()
    {
        var item=new DataObject();
        if(Text!=null)item.SetText(Text);
        else if(Image!=null)item.SetImage(Image);
        else if(Files!=null)
        {
            var list=new StringCollection();
            list.AddRange(Files);
            item.SetFileDropList(list);
            item.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes(1)));
        }
        item.SetData(Private,new MemoryStream(BitConverter.GetBytes(1)));
        return item;
    }

    static void Require(bool ok){if(!ok)throw new InvalidDataException();}
    static int Dimensions(int width,int height)
    {
        Require(width is >0 and <=16384 && height is >0 and <=16384 && (long)width*height*3<=MaxPixels);
        return width*height*3;
    }
    static void SafeName(string name,HashSet<string> names)
    {
        Require(name.Length is >0 and <=255 && !name.EndsWith('.') && name==name.Trim()
            && name.IndexOfAny(Path.GetInvalidFileNameChars())<0 && names.Add(name));
        string stem=name.Split('.')[0].TrimEnd().ToUpperInvariant();
        Require(stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$")
            && !(stem.Length==4 && (stem.StartsWith("COM")||stem.StartsWith("LPT")) && "0123456789¹²³".Contains(stem[3])));
    }
    static void LocalFile(string path)
    {
        Require(Path.IsPathFullyQualified(path) && path.Length>3 && path[1]==':' && path.IndexOf(':',2)<0
            && new DriveInfo(path[..3]).DriveType is DriveType.Fixed or DriveType.Removable);

        for(var parent=Directory.GetParent(path);parent!=null;parent=parent.Parent)
            Require(!parent.Attributes.HasFlag(FileAttributes.ReparsePoint));
        Require((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Device))==0);
    }

    internal byte[] Pack()
    {
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer,Utf8,true);
        if(Text!=null)
        {
            Require(Text.Length is >0 and <=MaxText && !Text.Contains('\0') && Utf8.GetByteCount(Text)<=MaxText);
            writer.Write((byte)1);
            writer.Write(Utf8.GetBytes(Text));
        }
        else if(Image!=null)
        {
            int w=Image.PixelWidth,h=Image.PixelHeight;
            byte[] pixels=new byte[Dimensions(w,h)];
            Image.CopyPixels(pixels,3*w,0);
            writer.Write((byte)2);writer.Write(w);writer.Write(h);
            using var compressed=new DeflateStream(buffer,CompressionLevel.Fastest,true);
            compressed.Write(pixels);
        }
        Require(buffer.Length is >0 and <=Limit);
        return buffer.ToArray();
    }

    internal static ClipboardContent Unpack(byte[] body)
    {
        Require(body.Length is >1 and <=Limit);
        using var buffer=new MemoryStream(body,false);
        using var reader=new BinaryReader(buffer,Utf8);
        switch(reader.ReadByte())
        {
            case 1:
                Require(body.Length<=MaxText+1);
                string text=Utf8.GetString(body,1,body.Length-1);
                Require(!text.Contains('\0'));
                return new(Text:text);
            case 2:
                int w=reader.ReadInt32(),h=reader.ReadInt32();
                var pixels=new byte[Dimensions(w,h)];
                using(var compressed=new DeflateStream(buffer,CompressionMode.Decompress))
                {
                    compressed.ReadExactly(pixels);
                    Require(compressed.ReadByte()==-1);
                }
                var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr24,null,pixels,w*3);
                image.Freeze();
                return new(Image:image);
            case 3: // Decode the previous version’s small file packets only.
                int count=reader.ReadByte(),remaining=LegacyBytes;
                Require(count is >0 and <=LegacyFiles);
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var files=new List<(string Name,int Offset,int Size)>();
                for(int i=0;i<count;i++)
                {
                    var name=reader.ReadString();
                    SafeName(name,names);
                    int size=reader.ReadInt32();
                    Require(size>=0 && size<=remaining && size<=buffer.Length-buffer.Position);
                    remaining-=size;
                    files.Add((name,(int)buffer.Position,size));buffer.Position+=size;
                }
                Require(buffer.Position==buffer.Length);
                var result=new ClipboardContent(Files:new string[count]);
                try
                {
                    result.temporary=Directory.CreateTempSubdirectory("Alvis-Clipboard-").FullName;
                    int i=0;
                    foreach(var file in files)
                    {
                        var path=Path.Combine(result.temporary,file.Name);
                        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                            output.Write(body,file.Offset,file.Size);
                        result.Files![i++]=path;
                        File.WriteAllText(path+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
                    }
                    return result;
                }
                catch{result.Dispose();throw;}
            default:throw new InvalidDataException();
        }
    }
    public void Dispose()
    {
        if(temporary==null)return;
        RemoveTree(temporary);
        temporary=null;
    }
}
