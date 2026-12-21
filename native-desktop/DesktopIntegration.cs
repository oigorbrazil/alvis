using System.IO;
using System.Runtime.InteropServices;

namespace Alvis.Native;
internal static class DesktopIntegration
{
 [DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
 internal static void Caption(System.Windows.Window window)
 {
  int dark=NativeTheme.Dark?1:0;
  var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
  DwmSetWindowAttribute(handle,20,ref dark,sizeof(int));
  // Windows 11 lets the caption share the frame colour; Windows 10 ignores the attribute.
  if(System.Windows.SystemParameters.HighContrast)return;
  var frame=((System.Windows.Media.SolidColorBrush)System.Windows.Application.Current.Resources["Backdrop"]).Color;
  int caption=frame.R|frame.G<<8|frame.B<<16;
  DwmSetWindowAttribute(handle,35,ref caption,sizeof(int));
 }
 internal static void Register()
 {
  var programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
  var path=Path.Combine(programs,"Alvis.lnk");
  var type=Type.GetTypeFromProgID("WScript.Shell") ?? throw new IOException("O menu Iniciar não está disponível.");
  dynamic shell=Activator.CreateInstance(type)!;
  dynamic link=shell.CreateShortcut(path);
  try {
   string target=link.TargetPath;
   var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Coding Opus","Editor")+Path.DirectorySeparatorChar;
   var alvis=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Alvis")+Path.DirectorySeparatorChar;
   var installed=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Coding Opus")+Path.DirectorySeparatorChar;
   if(File.Exists(path)&&!string.Equals(target,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)&&!Path.GetFullPath(target).StartsWith(root,StringComparison.OrdinalIgnoreCase)&&!Path.GetFullPath(target).StartsWith(alvis,StringComparison.OrdinalIgnoreCase)&&!Path.GetFullPath(target).StartsWith(installed,StringComparison.OrdinalIgnoreCase))throw new IOException("Já existe um atalho Alvis de outra instalação.");
   link.TargetPath=Environment.ProcessPath;link.WorkingDirectory=AppContext.BaseDirectory;link.Arguments="";link.Description="Alvis";link.IconLocation=Environment.ProcessPath+",0";link.Save();StartupEntry.Follow();
  } finally { Marshal.FinalReleaseComObject(link);Marshal.FinalReleaseComObject(shell); }
 }
}
