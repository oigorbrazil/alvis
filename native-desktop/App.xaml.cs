using System.Windows;
namespace OpusAgent.Native;
public partial class App : Application
{
 protected override void OnStartup(StartupEventArgs e)
 {
  base.OnStartup(e);
  if(e.Args.Contains("--check-runtime")){Shutdown(0);return;}
  if(e.Args.Contains("--register")){try{DesktopIntegration.Register();Shutdown(0);}catch{Shutdown(1);}return;}
  NativeTheme.Apply(e.Args.Contains("--dark-smoke")?"dark":e.Args.Contains("--light-smoke")?"light":null);
  var window = new MainWindow(e.Args);
  MainWindow = window;
  window.Show();
 }
}
