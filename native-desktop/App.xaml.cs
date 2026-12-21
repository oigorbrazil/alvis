using System.Windows;
namespace Alvis.Native;
public partial class App : Application
{
 protected override void OnStartup(StartupEventArgs e)
 {
  base.OnStartup(e);
  if(e.Args.Contains(Hearing.Flag)){ShutdownMode=ShutdownMode.OnExplicitShutdown;_=System.Threading.Tasks.Task.Run(()=>{try{Hearing.Serve(e.Args);}finally{Environment.Exit(0);}});return;}
  if(e.Args.Contains("--check-runtime")){Shutdown(0);return;}
  if(e.Args.Contains("--register")){try{DesktopIntegration.Register();Shutdown(0);}catch{Shutdown(1);}return;}
  bool smoke=e.Args.Contains("--smoke");
  if(!smoke&&RunningCopy.Answered(e.Args)){Shutdown(0);return;}
  if(!smoke)try{StartupEntry.Follow();}catch(Exception error)when(error is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException){}
  NativeTheme.Apply(e.Args.Contains("--dark-smoke")?"dark":e.Args.Contains("--light-smoke")||e.Args.Contains("--exercise")?"light":null);
  if(smoke)Emoji.Reload("");Emoji.Start();
  var window = new MainWindow(e.Args);
  MainWindow = window;
  SessionEnding+=(_,_)=>window.LetGo();window.Closed+=(_,_)=>RunningCopy.Stop();RunningCopy.Listen(window);
  window.Show();
 }
}
