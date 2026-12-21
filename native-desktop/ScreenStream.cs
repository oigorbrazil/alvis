using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Buffers.Binary;
using Display = System.Windows.Forms.Screen;

namespace Alvis.Native;

// The initial image is a plain JPEG with a capability trailer. Only a viewer
// that understands the trailer may ask for patches. A single frame is in flight.
internal sealed class ScreenStream(bool internet)
{
    static readonly ImageCodecInfo Jpeg=ImageCodecInfo.GetImageEncoders().Single(x=>x.FormatID==ImageFormat.Jpeg.Guid);
    int[] previous=[],current=[];
    int width,height,lastMode=-1,autoMode=1;
    long started,lastFull;
    int fast;
    string device="";
    RemoteRights lastRights;
    public int Delay(int prefs)
    {
        int limit=((prefs>>2)&3) switch{1=>5,2=>15,3=>30,_=>internet?10:20};
        long elapsed=Environment.TickCount64-started;
        if(elapsed>550){autoMode=0;fast=0;}
        else if(elapsed<240 && ++fast>=8)autoMode=1;
        return (int)Math.Max(0,(1000+limit-1)/limit-elapsed);
    }

    public string Capture(Display chosen,int prefs,bool multi=false,RemoteRights rights=0)
    {
        var screens=Display.AllScreens;
        int index=Array.FindIndex(screens,s=>s.DeviceName==chosen.DeviceName&&s.Bounds==chosen.Bounds);
        if(index<0)
            throw new IOException("A configuração dos monitores mudou. Compartilhe de novo.");
        var bounds=chosen.Bounds;
        using var pixels=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppRgb);
        using(var draw=Graphics.FromImage(pixels))
        {
            draw.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);
            DrawPointer(draw,bounds);
        }
        return Encode(pixels,prefs,chosen.DeviceName,index+1,multi?screens.Length:1,rights);
    }

    internal string Encode(Bitmap pixels,int prefs,string monitor="",int number=1,int count=1,RemoteRights rights=0)
    {
        started=Environment.TickCount64;
        bool modern=prefs is >=128 and <=191;
        int mode=modern?prefs&3:2;
        var (maxW,maxH,quality)=(mode==0?autoMode+1:mode) switch{
            1=>(1024,768,50),3=>(2560,1600,90),_=>(1600,1200,74)};
        double scale=Math.Min(1,Math.Min((double)maxW/pixels.Width,(double)maxH/pixels.Height));
        int w=Math.Max(1,(int)(pixels.Width*scale)),h=Math.Max(1,(int)(pixels.Height*scale));
        using var small=scale<1?new Bitmap(pixels,w,h):null;
        var source=small??pixels;
        var all=new Rectangle(0,0,w,h);
        bool full=!modern || (prefs&16)!=0 || monitor!=device || w!=width || h!=height || mode!=lastMode || started-lastFull>15000 || rights!=lastRights;
        lastRights=rights;
        if(current.Length!=w*h){previous=new int[w*h];current=new int[w*h];}
        var data=source.LockBits(all,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try
        {
            if(data.Stride!=w*4)throw new IOException("Formato de monitor incompatível.");
            Marshal.Copy(data.Scan0,current,0,w*h);
        }
        finally{source.UnlockBits(data);}
        var rect=full?all:Changed(w,h);
        (previous,current)=(current,previous);
        width=w;height=h;lastMode=mode;device=monitor;
        if(rect.IsEmpty)return "QUxWMg=="; // ALV2 heartbeat
        bool patch=rect!=all;
        if(!patch)lastFull=started;
        using var crop=patch?source.Clone(rect,PixelFormat.Format32bppRgb):null;
        using var output=new MemoryStream();
        for(;;quality-=15)
        {
            output.SetLength(0);
            using var options=new EncoderParameters(1);
            options.Param[0]=new EncoderParameter(Encoder.Quality,(long)quality);
            (crop??source).Save(output,Jpeg,options);
            if(!patch && rights!=0){output.Write("ALVR"u8);output.WriteByte((byte)rights);}
            if(!patch && count is >1 and <=255)
            {
                output.WriteByte((byte)number);
                output.WriteByte((byte)count);
                output.Write("ALVM"u8);
            }
            else if(!patch)output.Write("ALV2"u8);
            if(output.Length+8<=2097152)
            {
                if(!patch)return Convert.ToBase64String(output.GetBuffer(),0,(int)output.Length);
                var bytes=new byte[8+output.Length];
                "ALV2"u8.CopyTo(bytes);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4),(ushort)rect.X);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6),(ushort)rect.Y);
                output.GetBuffer().AsSpan(0,(int)output.Length).CopyTo(bytes.AsSpan(8));
                return Convert.ToBase64String(bytes);
            }
            if(quality<=25)throw new IOException("Imagem muito grande. Reduza a resolução.");
        }
    }

    Rectangle Changed(int w,int h)
    {
        int left=w,top=h,right=0,bottom=0;
        for(int y=0;y<h;y++)
        {
            var a=current.AsSpan(y*w,w);
            var b=previous.AsSpan(y*w,w);
            if(a.SequenceEqual(b))continue;
            top=Math.Min(top,y);
            bottom=y+1;
            int x=0;
            while(x<left && a[x]==b[x])x++;
            left=x;
            x=w;
            while(x>right && a[x-1]==b[x-1])x--;
            right=x;
        }
        if(bottom==0)return Rectangle.Empty;
        // Align to JPEG blocks to avoid shifting the compression grid.
        return Rectangle.FromLTRB(left&~15,top&~15,Math.Min(w,(right+15)&~15),Math.Min(h,(bottom+15)&~15));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CursorInfo{public int Size,Flags;public IntPtr Handle;public Point Position;}
    [StructLayout(LayoutKind.Sequential)]
    struct IconInfo{public int Icon,X,Y;public IntPtr Mask,Color;}
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon,out IconInfo info);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr icon,int w,int h,int step,IntPtr brush,int flags);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    static void DrawPointer(Graphics drawing,Rectangle bounds)
    {
        var info=new CursorInfo{Size=Marshal.SizeOf<CursorInfo>()};
        if(!GetCursorInfo(ref info)||info.Flags!=1||!bounds.Contains(info.Position)||!GetIconInfo(info.Handle,out var icon))return;
        try
        {
            var dc=drawing.GetHdc();
            try{DrawIconEx(dc,info.Position.X-bounds.Left-icon.X,info.Position.Y-bounds.Top-icon.Y,info.Handle,0,0,0,IntPtr.Zero,3);}
            finally{drawing.ReleaseHdc(dc);}
        }
        finally
        {
            if(icon.Mask!=IntPtr.Zero)DeleteObject(icon.Mask);
            if(icon.Color!=IntPtr.Zero)DeleteObject(icon.Color);
        }
    }
}
