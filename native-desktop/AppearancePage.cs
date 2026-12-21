using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Media;

namespace Alvis.Native;
// Configurações → Aparência. A size changes everything on screen together, so no text outgrows its button.
public partial class MainWindow
{
 readonly Border frame=new();
 void FitScale()
 {
  root.LayoutTransform=NativeTheme.Zoom;
  if(WindowChrome.GetWindowChrome(this) is {IsFrozen:false} chrome)chrome.CaptionHeight=BarHeight*NativeTheme.Scale;
  MinWidth=Math.Min(860*NativeTheme.Scale,SystemParameters.WorkArea.Width);MinHeight=Math.Min(600*NativeTheme.Scale,SystemParameters.WorkArea.Height);
 }
 UIElement AppearanceOptions()
 {
  // The whole window takes the new colours, and the keyboard stays on the same choice.
  async Task ChangeLook(string key,string value,string name)
  {
   NativeTheme.Save(key,value);_=SyncAppearance();BuildShell();DesktopIntegration.Caption(this);await OpenAppSettings("appearance");
   _=Dispatcher.InvokeAsync(()=>Descendants<ComboBox>(page).FirstOrDefault(b=>AutomationProperties.GetName(b)==name)?.Focus(),
    System.Windows.Threading.DispatcherPriority.Input);
  }
  var themes=SavedChoice("Tema",[("light","Claro"),("dark","Escuro"),("system","Acompanhar Windows")],NativeTheme.Mode,value=>ChangeLook("theme",value,"Tema"));
  var size=SavedChoice("Tamanho do texto",[("0.9","Pequeno"),("1","Padrão"),("1.1","Grande"),("1.25","Muito grande")],NativeTheme.Scale.ToString(CultureInfo.InvariantCulture),value=>{NativeTheme.Save("scale",value);FitScale();return SyncAppearance();});
  var chat=SavedChoice("Fonte do chat",NativeTheme.ChatFonts,NativeTheme.ChatFont,value=>{NativeTheme.Save("chatFont",value);return SyncAppearance();});
  var question=Label("Por onde começamos?",14);
  question.SetResourceReference(TextBlock.FontFamilyProperty,"ChatFont");
  AutomationProperties.SetName(question,"Exemplo da fonte do chat");
  var bubble=new Border{Child=question,Background=AskTone(mainAgent),Padding=new Thickness(16,10,16,10),CornerRadius=new CornerRadius(12),HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,6)};
  var answer=MarkdownView.Render("Vamos escolher a **primeira tarefa** do dia e dividir o trabalho em etapas.",chat:true);
  AutomationProperties.SetName(answer,"Resposta de exemplo");
  var sample=Label("git status --short   // 0O 1lI {} [] =>",13);sample.FontFamily=NativeTheme.Code;AutomationProperties.SetName(sample,"Exemplo da fonte do código");
  var code=SavedChoice("Fonte do código",NativeTheme.InstalledCodeFonts().Select(name=>(name,name)).ToArray(),NativeTheme.CodeFont,value=>{NativeTheme.Save("code",value);sample.FontFamily=NativeTheme.Code;return SyncAppearance();});
  sample.Margin=new Thickness(0,12,0,0);sample.Foreground=Tone("Muted");
  return Stack(SettingLine("Tema","",themes),
   SettingLine("Tamanho do texto","Os botões e ícones acompanham o tamanho do texto.",size),
   SettingLine("Fonte do chat","Aplica-se às suas mensagens e às respostas dos agentes.",chat),bubble,answer,
   SettingLine("Fonte do código","Aplica-se a trechos de código, comandos e arquivos alterados.",code),sample);
 }
}
