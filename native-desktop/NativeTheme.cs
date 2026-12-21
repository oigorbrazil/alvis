using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Alvis.Native;
internal static class NativeTheme
{
 internal const string DarkInk="#F1F1EF"; // also on the island, which is always black
 internal sealed record Background(string Backdrop,string Pane,string Surface,string Input,string Button,
  string Edge,string Selection,string Bubble,string Composer,string Ink,string Muted);
 internal sealed record Option(string Key,string Name,Background? Light,Background? Dark)
 {
  internal Background Preview=>(NativeTheme.Dark?Dark:Light)!;
 }
 // The app itself has no colour: the main buttons, the links and the focus use the ink. Colour belongs to the agents.
 static readonly Option[] backgrounds=[
  new("neutral","Neutro",
   new("#E9E9E7","#F5F5F4","#FFFFFF","#FAFAF9","#ECECEA","#E2E2DF","#E3E3E0","#F2F2F0","#FAFAF9","#1D1D1F","#636366"),
   new("#101011","#1F1F22","#18181A","#28282B","#3D3D41","#313135","#3D3D41","#28282B","#2C2C30",DarkInk,"#A9A9AC"))
 ]; // Only system, light and dark: the black and warm backgrounds left, and a saved one falls back to this.
 // Each theme has its own second background and remembers its own choice.
 static bool Offers(Option option,string key)=>(key=="palette"?option.Dark:option.Light) is not null;
 internal static string PaletteKey=>Dark?"palette":"paletteLight";
 internal static Option[] Backgrounds=>backgrounds.Where(p=>Offers(p,PaletteKey)).ToArray();
 internal static Option Palette=>Backgrounds.FirstOrDefault(p=>p.Key==S(PaletteKey))??backgrounds[0];
 static bool Fits(string key,string value)=>key is not("palette" or "paletteLight")||backgrounds.Any(p=>p.Key==value&&Offers(p,key));
 // What each brush stands for, so that what is already on screen can take the colours of another theme.
 static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Brush,Func<SolidColorBrush>> remakes=new();
 internal static SolidColorBrush Follow(SolidColorBrush brush,Func<SolidColorBrush> remake){remakes.AddOrUpdate(brush,remake);return brush;}
 internal static SolidColorBrush? Remake(Brush brush)=>remakes.TryGetValue(brush,out var remake)?remake():null;
 static void Set(string key,string value){var r=Application.Current.Resources;r[key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));Follow((SolidColorBrush)r[key],()=>(SolidColorBrush)Application.Current.Resources[key]);}
 static readonly string[] codeFonts=["Consolas","Cascadia Code","Cascadia Mono","JetBrains Mono","Fira Code","Source Code Pro","IBM Plex Mono","Lucida Console","Courier New"];
 internal static bool Dark { get; private set; }
 internal static string Mode=>S("theme")=="" ?"light":S("theme");
 // Sizes out of this range would leave the window unusable, whatever the file says.
 internal static double Scale=>double.TryParse(S("scale"),NumberStyles.Float,CultureInfo.InvariantCulture,out var scale)&&scale is >=.8 and <=1.5?scale:1;
 internal static Transform Zoom=>Scale==1?Transform.Identity:new ScaleTransform(Scale,Scale);
 internal static readonly (string Value,string Label)[] ChatFonts=[
  ("Inter","Padrão (Inter)"),("Segoe UI","Sem serifa (Segoe UI)"),("Georgia","Com serifa (Georgia)"),("Consolas","Monoespaçada (Consolas)")];
 internal static string ChatFont=>S("chatFont") is var name&&ChatFonts.Any(f=>f.Value==name)?name:"Inter";
 internal static string CodeFont=>S("code") is var font&&installedCodeFonts.Value.Contains(font)?font:codeFonts[0];
 internal static FontFamily Code=>new(CodeFont+", Consolas");
 static readonly Lazy<string[]> installedCodeFonts=new(()=>{var installed=Fonts.SystemFontFamilies.Select(f=>f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);return codeFonts.Where(f=>f==codeFonts[0]||installed.Contains(f)).ToArray();});
 internal static string[] InstalledCodeFonts()=>installedCodeFonts.Value;
 internal static string AppearanceFile=Path.Combine(AppFolder.Home,"appearance.json");
 static JsonObject choices=new();
 static string S(string key)=>choices[key]?.ToString()??"";
 // A test asks for a theme and keeps the other choices of this computer out of it.
 internal static void Apply(string? requested=null)
 {
  if(requested is not null)choices=new(){["theme"]=requested};
  else try{choices=JsonNode.Parse(File.ReadAllText(AppearanceFile)) as JsonObject??new();}catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){choices=new();}
  // Older desktop versions stored color choices locally and in the account.
  choices.Remove("accent");
  foreach(var key in new[]{"palette","paletteLight"})if(!Fits(key,S(key)))choices.Remove(key);
  Paint();
 }
 static void Paint()
 {
  Dark = !SystemParameters.HighContrast && (Mode=="dark" || Mode=="system" && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int n && n==0);
  var r=Application.Current.Resources;
  r["ChatFont"]=ChatFont=="Inter"?new FontFamily(new Uri("pack://application:,,,/"),"./Fonts/#Inter Text"):new FontFamily(ChatFont);
  var bg=SystemParameters.HighContrast?backgrounds[0].Light!:Palette.Preview;
  foreach(var (key,value) in new Dictionary<string,string>{
   ["Ink"]=bg.Ink,["Muted"]=bg.Muted,["Backdrop"]=bg.Backdrop,["Pane"]=bg.Pane,["Surface"]=bg.Surface,
   ["InputSurface"]=bg.Input,["ButtonSurface"]=bg.Button,["Popup"]=Dark?bg.Pane:bg.Surface,
   ["Composer"]=bg.Composer,["Edge"]=bg.Edge,["Selection"]=bg.Selection,["Bubble"]=bg.Bubble
  })Set(key,value);
  foreach(var entry in new Dictionary<string,(string light,string dark)>{
   ["Link"]=(bg.Ink,bg.Ink),["Primary"]=(bg.Ink,bg.Ink),["PrimaryText"]=("#FFFFFF","#18181A"),["Accent"]=(bg.Ink,bg.Ink),
   ["SwitchOn"]=(bg.Ink,bg.Ink),["SwitchOff"]=("#848484","#4B4B4B"),
   ["Good"]=("#4F7F52","#8CBB8B"),["Warn"]=("#9A6A12","#DDB056"),["Danger"]=("#B3372F","#F09A8E"),
   // The parts of one measure, told apart also by people who do not see every colour. Always with their names beside them.
   ["Part1"]=("#257DE0","#338CED"),["Part2"]=("#F47230","#E76624"),["Part3"]=("#00B894","#00A888"),["Part4"]=("#F2A600","#D28E05")
  })Set(entry.Key,Dark?entry.Value.dark:entry.Value.light);
  r["SwitchThumb"]=Brushes.White;
  r["SwitchThumbOn"]=r["PrimaryText"];
  if(SystemParameters.HighContrast){
   r["SwitchOn"]=SystemColors.HighlightBrush;
   r["SwitchOff"]=SystemColors.WindowTextBrush;
   r["SwitchThumb"]=SystemColors.WindowBrush;
   r["SwitchThumbOn"]=SystemColors.HighlightTextBrush;
  }
  // Menus and tips open in windows of their own, outside the scaled content.
  r["Zoom"]=Zoom;
 }
 internal static void Save(string key,string value)
 {
  var next=(JsonObject)choices.DeepClone();next[key]=value;next["changed"]=DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",CultureInfo.InvariantCulture);
  Write(next);Paint();
 }
 static void Write(JsonObject next)
 {
  Directory.CreateDirectory(Path.GetDirectoryName(AppearanceFile)!);var draft=AppearanceFile+".new";File.WriteAllText(draft,next.ToJsonString());File.Move(draft,AppearanceFile,true);
  choices=next;
 }
 // The parts that follow the Alvis account, and when this computer last changed one of them.
 static readonly string[] shared=["theme","scale","code","palette","paletteLight","chatFont"];
 internal static string Changed=>S("changed");
 internal static JsonObject Shared(){var values=new JsonObject();foreach(var key in shared)if(S(key)!="")values[key]=S(key);return values;}
 // A value this window no longer offers, such as the black background, counts as none: it never asks to draw the window again.
 static string Kept(JsonObject values,string key)=>values[key]?.ToString() is {Length:>0 and <=40} value&&Fits(key,value)?value:"";
 internal static bool Differs(JsonObject values)=>shared.Any(key=>Kept(values,key)!=S(key));
 // Takes the look of the account. Says whether the window has to be drawn again.
 internal static bool Adopt(JsonObject values,string changed)
 {
  bool differs=Differs(values);var next=(JsonObject)choices.DeepClone();
  foreach(var key in shared){next.Remove(key);if(Kept(values,key) is {Length:>0} value)next[key]=value;}
  if(changed!="")next["changed"]=changed;Write(next);if(differs)Paint();return differs;
 }
}
