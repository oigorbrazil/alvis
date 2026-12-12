using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using System.IO;
using System.Text.Json.Nodes;

namespace OpusAgent.Native;
internal static class NativeTheme
{
 internal static bool Dark { get; private set; }
 internal static string Mode { get; private set; }="light";
 static readonly string Appearance=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Opus Agent","appearance.json");
 internal static void Apply(string? requested=null)
 {
  var mode=requested??"light";
  if(requested is null)try{mode=JsonNode.Parse(File.ReadAllText(Appearance))?["theme"]?.ToString()??"light";}catch(Exception e)when(e is IOException or System.Text.Json.JsonException){}
  Mode=mode;
  Dark = !SystemParameters.HighContrast && (mode=="dark" || mode=="system" && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int n && n==0);
  var r=Application.Current.Resources;
  // Warm neutrals with one terracotta accent. Provider and agent colours stay on the avatars.
  foreach(var entry in new Dictionary<string,(string light,string dark)>{
   ["Ink"]=("#1F1E1B","#F4F2EB"),["Muted"]=("#69655B","#ABA79C"),
   ["Backdrop"]=("#EFECE4","#171716"),["Pane"]=("#F5F3EC","#1F1E1D"),["Surface"]=("#FCFBF8","#262624"),
   ["InputSurface"]=("#FFFFFF","#30302E"),["ButtonSurface"]=("#FFFFFF","#30302E"),["Popup"]=("#FFFFFF","#30302E"),
   ["Edge"]=("#E0DCD0","#403F3B"),["Selection"]=("#E9E5DB","#3A3936"),["Bubble"]=("#F0EDE3","#363532"),
   ["Primary"]=("#AD5033","#DB8262"),["PrimaryText"]=("#FFFFFF","#241610"),["Accent"]=("#AD5033","#DB8262"),
   ["Good"]=("#4F7F52","#8CBB8B"),["Warn"]=("#9A6A12","#DDB056"),["Danger"]=("#B3372F","#F09A8E")
  })r[entry.Key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark?entry.Value.dark:entry.Value.light));
 }
 internal static void Save(string mode){Directory.CreateDirectory(Path.GetDirectoryName(Appearance)!);File.WriteAllText(Appearance,new JsonObject{["theme"]=mode}.ToJsonString());Apply(mode);}
}
