using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Alvis.Native;
// The site of a space inside the app, drawn by the engine of Edge that comes with Windows. It stays at its own address: any other one opens in the browser.
sealed class SpaceSite : Grid, IDisposable
{
 static Task<CoreWebView2Environment>? shared;
 readonly Uri home;readonly Action<Uri> outside;readonly Action<string> failed;readonly Image cover=new(){Stretch=Stretch.Fill,Visibility=Visibility.Collapsed};
 WebView2? view;bool gone,hidden;int step;
 internal bool Ready{get;private set;}

 internal SpaceSite(Uri home,string name,string folder,Color back,bool dark,Action<Uri> outside,Action<string> failed)
 {
  this.home=home;this.outside=outside;this.failed=failed;AutomationProperties.SetName(this,"Site do espaço "+name);_=Start(folder,back,dark);
 }
 internal static bool Available(){try{return CoreWebView2Environment.GetAvailableBrowserVersionString() is {Length:>0};}catch(Exception e)when(e is WebView2RuntimeNotFoundException or DllNotFoundException or BadImageFormatException or System.Runtime.InteropServices.COMException){return false;}}

 async Task Start(string folder,Color back,bool dark)
 {
  try{
   if(shared is null||shared.IsFaulted)shared=CoreWebView2Environment.CreateAsync(null,folder,new CoreWebView2EnvironmentOptions{Language="pt-BR"});
   var place=await shared;if(gone)return;
   view=new WebView2{DefaultBackgroundColor=System.Drawing.Color.FromArgb(back.R,back.G,back.B)};Children.Add(view);Children.Add(cover);
   await view.EnsureCoreWebView2Async(place);if(gone||view is null)return;
   var core=view.CoreWebView2;var settings=core.Settings;
   settings.AreDevToolsEnabled=settings.IsStatusBarEnabled=settings.IsPasswordAutosaveEnabled=settings.IsGeneralAutofillEnabled=settings.AreHostObjectsAllowed=settings.IsWebMessageEnabled=settings.IsBuiltInErrorPageEnabled=false;
   core.Profile.PreferredColorScheme=dark?CoreWebView2PreferredColorScheme.Dark:CoreWebView2PreferredColorScheme.Light;
   core.NavigationStarting+=(_,e)=>{if(Mine(e.Uri))return;e.Cancel=true;if(e.IsUserInitiated)Leave(e.Uri);};
   core.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.IsUserInitiated)Leave(e.Uri);};
   core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
   core.NavigationCompleted+=(_,e)=>{if(gone)return;if(e.IsSuccess){Ready=true;return;}if(e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)failed("O site não abriu aqui.");};
   core.ProcessFailed+=(_,e)=>{if(!gone&&e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)Dispatcher.BeginInvoke(()=>{if(gone)return;if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited)shared=null;failed("O site parou de responder.");});};
   core.Navigate(home.AbsoluteUri);
  }catch(Exception e)when(e is WebView2RuntimeNotFoundException or DllNotFoundException or BadImageFormatException or System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException){if(!gone)failed("O site não abriu aqui.");}
 }
 bool Mine(string address)=>Uri.TryCreate(address,UriKind.Absolute,out var uri)&&(uri.Scheme==home.Scheme&&uri.Authority==home.Authority||uri.Scheme=="blob"&&address.StartsWith("blob:"+home.GetLeftPart(UriPartial.Authority)+"/",StringComparison.Ordinal));
 void Leave(string address){if(Uri.TryCreate(address,UriKind.Absolute,out var uri)&&uri.Scheme is "http" or "https")outside(new Uri(address));}
 internal void Reload(){if(Ready)view?.CoreWebView2?.Reload();}
 internal async Task<string> Run(string script)=>view?.CoreWebView2 is {} core?await core.ExecuteScriptAsync(script):"";

 // The engine draws over everything in the window. While something of the app is in front, a picture of the site takes its place.
 internal async Task Hide(bool hide)
 {
  if(hidden==hide)return;hidden=hide;int mine=++step;if(view is null)return;
  if(!hide){view.Visibility=Visibility.Visible;await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);if(mine==step){cover.Visibility=Visibility.Collapsed;cover.Source=null;}return;}
  var picture=await Picture();if(mine!=step||gone||view is null)return;
  cover.Source=picture;cover.Visibility=Visibility.Visible;view.Visibility=Visibility.Hidden;
 }
 internal async Task<BitmapImage?> Picture()
 {
  if(!Ready||view?.CoreWebView2 is not {} core||!view.IsVisible)return null;
  try{
   using var bytes=new MemoryStream();await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,bytes);bytes.Position=0;
   var picture=new BitmapImage();picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;picture.StreamSource=bytes;picture.EndInit();picture.Freeze();return picture;
  }catch(Exception e)when(e is System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException or FileFormatException){return null;}
 }
 public void Dispose(){if(gone)return;gone=true;Ready=false;Children.Clear();view?.Dispose();view=null;}
}
