using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Alvis.Native;

// Looks at the window the way the screen shows it, from another thread, so it also sees what is drawn between two states of the app.
internal sealed class ScreenWatch:IDisposable
{
 const int Wide=340,Tall=225;
 readonly List<(double At,int Ink)> seen=[];int fewest=int.MaxValue;int[] emptiest=new int[Wide*Tall];
 // The moment with less on it, for whoever looks into a failure.
 internal void Save(string path){var image=System.Windows.Media.Imaging.BitmapSource.Create(Wide,Tall,96,96,System.Windows.Media.PixelFormats.Bgr32,null,emptiest,Wide*4);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));using var file=System.IO.File.Create(path);png.Save(file);}
 readonly Thread thread;volatile bool stop;
 internal ScreenWatch(IntPtr window,double railPart,double barPart)
 {
  var clock=Stopwatch.StartNew();thread=new(()=>{
   var from=GetDC(window);var memory=CreateCompatibleDC(from);var info=new Info{Size=40,Width=Wide,Height=-Tall,Planes=1,Bits=32};
   var bitmap=CreateDIBSection(memory,ref info,0,out var bits,IntPtr.Zero,0);var old=SelectObject(memory,bitmap);SetStretchBltMode(memory,3);var dots=new int[Wide*Tall];
   while(!stop){
    GetClientRect(window,out var area);StretchBlt(memory,0,0,Wide,Tall,from,0,0,area.Right,area.Bottom,0xCC0020);GdiFlush();Marshal.Copy(bits,dots,0,dots.Length);
    // How much of the page is drawn over its own background.
    int left=(int)(railPart*Wide)+2,top=(int)(barPart*Tall)+2,ground=dots[(Tall-3)*Wide+Wide-6],ink=0;
    for(int y=top;y<Tall;y++)for(int x=left;x<Wide;x++){int dot=dots[y*Wide+x];if(Math.Abs((dot&255)-(ground&255))+Math.Abs((dot>>8&255)-(ground>>8&255))+Math.Abs((dot>>16&255)-(ground>>16&255))>18)ink++;}
    lock(seen){seen.Add((clock.Elapsed.TotalMilliseconds,ink));if(ink<fewest){fewest=ink;Array.Copy(dots,emptiest,dots.Length);}}Thread.Sleep(3);
   }
   SelectObject(memory,old);DeleteObject(bitmap);DeleteDC(memory);ReleaseDC(window,from);
  }){IsBackground=true};thread.Start();
 }
 internal List<(double At,int Ink)> Seen(){lock(seen)return [..seen];}
 public void Dispose(){stop=true;thread.Join(500);}

 [StructLayout(LayoutKind.Sequential)]struct Info{public int Size,Width,Height;public short Planes,Bits;public int Compression,Image,X,Y,Used,Important,Extra;}
 [StructLayout(LayoutKind.Sequential)]struct Area{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr window);
 [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr window,IntPtr context);
 [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr window,out Area area);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr context);
 [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr context);
 [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr context,ref Info info,uint usage,out IntPtr bits,IntPtr section,uint offset);
 [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr context,IntPtr item);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr item);
 [DllImport("gdi32.dll")]static extern int SetStretchBltMode(IntPtr context,int mode);
 [DllImport("gdi32.dll")]static extern bool StretchBlt(IntPtr to,int x,int y,int width,int height,IntPtr from,int left,int top,int wide,int tall,int operation);
 [DllImport("gdi32.dll")]static extern bool GdiFlush();
}
