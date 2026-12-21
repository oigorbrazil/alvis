using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 static double Light(Color color){static double Part(byte v){double x=v/255d;return x<=.03928?x/12.92:Math.Pow((x+.055)/1.055,2.4);}return .2126*Part(color.R)+.7152*Part(color.G)+.0722*Part(color.B);}
 static double Contrast(SolidColorBrush a,SolidColorBrush b){double x=Light(a.Color),y=Light(b.Color);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
 async Task ExerciseAppearance(string owner,string talk)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  async Task Pick(string name,string value){await Idle();var box=Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)==name);box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==value);await Idle();Check(lastActionError is null,name+": "+lastActionError);}
  // How many screen points one point of the element takes: menus live in windows of their own and can miss the size.
  static double OnScreen(FrameworkElement view)=>(view.PointToScreen(new Point(100,0)).X-view.PointToScreen(new Point()).X)/100/VisualTreeHelper.GetDpi(view).DpiScaleX;
  var file=NativeTheme.AppearanceFile;var mode=NativeTheme.Mode;double least=MinWidth;
  var trial=Path.Combine(Path.GetTempPath(),"alvis-appearance-"+Guid.NewGuid().ToString("N"));NativeTheme.AppearanceFile=Path.Combine(trial,"appearance.json");
  try{
   void CheckInk(){
    var ink=Tone("Ink").Color;
    foreach(var role in new[]{"Primary","Accent","Link"})
     Check(Tone(role).Color==ink,"O aplicativo não deve ter cor própria: "+role);
    foreach(var ground in new[]{"Surface","Pane","InputSurface","ButtonSurface","Selection","Composer"})
     Check(Contrast(Tone("Accent"),Tone(ground))>=4.5,$"Contraste insuficiente em {NativeTheme.Mode} sobre {ground}.");
    Check(Contrast(Tone("PrimaryText"),Tone("Primary"))>=4.5,"Contraste insuficiente no botão.");
    // The colour of an agent holds the arrow of the button, the marks and the selected line, in every background.
    for(int i=0;i<coatTones.Length;i++){
     var id="tom-"+i;agentTones[id]=i;Check(AgentTone(id).Color==Brush(coatTones[i]).Color&&Contrast(Brush("#26221C"),AgentTone(id))>=4.5,"Contraste insuficiente no envio: "+coatTones[i]);
     foreach(var ground in new[]{"Surface","Pane"})Check(Contrast(AgentMark(id),Tone(ground))>=3,$"A marca some no fundo: {coatTones[i]} em {ground}, {Contrast(AgentMark(id),Tone(ground)):0.00}");
     foreach(var words in new[]{"Ink","Muted"})Check(Contrast(Tone(words),AgentSelection(id))>=4.5,$"O texto some na seleção: {coatTones[i]}, {words}, {NativeTheme.Mode}, {Contrast(Tone(words),AgentSelection(id)):0.00}");
     agentTones.Remove(id);
    }
   }
   foreach(string theme in new[]{"light","dark"}){
    NativeTheme.Apply(theme);CheckInk();
    // The black and warm backgrounds left the app: one saved before comes back as the neutral one.
    NativeTheme.Adopt(new(){["theme"]=theme,["accent"]="#FF00BB",["palette"]="black",["paletteLight"]="warm"},"");NativeTheme.Apply();CheckInk();
    Check(!NativeTheme.Shared().ContainsKey("accent")&&!NativeTheme.Shared().ContainsKey("palette")&&!NativeTheme.Shared().ContainsKey("paletteLight")&&NativeTheme.Palette.Key=="neutral"&&NativeTheme.Backgrounds.Length==1,"Um fundo que saiu do aplicativo deve voltar ao neutro.");
   }
   NativeTheme.Apply(mode);
   // Settings open over an area: frame, list, options and the picture behind must all follow the choice.
   void CheckColours(string when){
    int all=0;foreach(var part in Descendants<DependencyObject>(root))foreach(var (property,was,now) in Followed(part)){all++;if(was.Color!=now.Color)throw new IOException($"Uma cor do tema anterior ficou {when}: {part.GetType().Name}.{property.Name} {was.Color}");}
    Check(all>60&&settingsSheet!.IsVisible&&((SolidColorBrush)settingsSheet.Background).Color==Tone("Pane").Color,"A janela de configurações não acompanhou "+when+".");
    var photo=(System.Windows.Media.Imaging.BitmapSource)((Image)((Border)settingsBehind!).Child).Source;var dots=new byte[photo.PixelWidth*photo.PixelHeight*4];photo.CopyPixels(dots,photo.PixelWidth*4,0);
    double light=0;int seen=0;for(int i=0;i<dots.Length;i+=4*97)if(dots[i+3]>200){light+=dots[i+1];seen++;}
    Check(seen>0&&(NativeTheme.Dark?light/seen<90:light/seen>190),$"A tela de trás ficou no tema anterior {when}: {light/Math.Max(1,seen):0}");
   }
   if(route=="Configurações")await CloseAppSettings();await Navigate("Agentes");await Idle();await Task.Delay(120);
   await OpenAppSettings("appearance");
   Check(!Descendants<RadioButton>(page).Any()
    && !Descendants<TextBox>(page).Any(b=>AutomationProperties.GetName(b)=="Cor hexadecimal")
    && SettingsOptions().Where(o=>o.Section=="appearance").Select(o=>o.Name).SequenceEqual(new[]{"Tema","Tamanho do texto","Fonte do chat","Fonte do código"}),
    "A página de Aparência deve ter só tema, tamanho e fontes, com o destaque fixo.");
   Check(!FindSettings("preto").Any()&&!FindSettings("quente").Any(),"A busca ainda oferece um fundo que saiu.");
   foreach(var (name,id) in new[]{("Claro","light"),("Escuro","dark")}){
    await Pick("Tema",id);Check(NativeTheme.Mode==id,"A troca de tema falhou.");CheckInk();
    CheckColours("ao trocar para "+name);
    await Pick("Fonte do chat",id=="dark"?"Georgia":"Segoe UI");
    var question=Descendants<TextBlock>(root).Single(t=>AutomationProperties.GetName(t)=="Exemplo da fonte do chat");
    var reply=Descendants<RichTextBox>(root).Single(t=>AutomationProperties.GetName(t)=="Resposta de exemplo");
    Check(question.FontFamily.Source==NativeTheme.ChatFont&&reply.Document.FontFamily.Source==NativeTheme.ChatFont,"A prévia do chat não mudou.");
    await Screenshot("--appearance-"+id+"-screenshot");
   }
   if(mode=="dark")await Pick("Tema","light");
   await Pick("Tema",mode);CheckInk();
   await Pick("Fonte do chat","Consolas");
   await Pick("Fonte do chat","Georgia");
   var font=NativeTheme.InstalledCodeFonts().Last();await Pick("Fonte do código",font);
   Check(Descendants<TextBlock>(root).Single(t=>AutomationProperties.GetName(t)=="Exemplo da fonte do código").FontFamily.Source.StartsWith(font),"O exemplo não mostrou a fonte escolhida.");
   await Pick("Tamanho do texto","1.25");
   Check(Math.Abs(OnScreen(page)-1.25)<.01,"O conteúdo não aumentou: "+OnScreen(page));Check(MinWidth>=Math.Min(least*1.25,SystemParameters.WorkArea.Width),"A janela pode ficar menor que o conteúdo.");
   // The choices must survive a new start of the app.
   NativeTheme.Apply();CheckInk();Check(NativeTheme.Scale==1.25&&NativeTheme.ChatFont=="Georgia"&&NativeTheme.Shared()["chatFont"]?.ToString()=="Georgia"&&NativeTheme.CodeFont==font&&NativeTheme.Mode==mode,"As escolhas de Aparência não foram guardadas.");
   var sample=(System.Windows.Documents.Paragraph)((System.Windows.Documents.FlowDocument)((RichTextBox)MarkdownView.Render("`codigo`",chat:true)).Document).Blocks.First();
   Check(sample.Inlines.Any(i=>i.FontFamily.Source.StartsWith(font)),"A conversa não usou a fonte de código escolhida.");
   await Screenshot("--appearance-large-screenshot");
   var box=Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)=="Tamanho do texto");box.IsDropDownOpen=true;await Idle();await Task.Delay(120);
   var option=(ComboBoxItem)box.ItemContainerGenerator.ContainerFromIndex(0);double list=OnScreen(option);box.IsDropDownOpen=false;Check(Math.Abs(list-1.25)<.01,"A lista de opções ficou em outro tamanho: "+list);
   var menu=new ContextMenu{PlacementTarget=settingsButton};var entry=new MenuItem{Header="Teste"};menu.Items.Add(entry);menu.IsOpen=true;await Idle();await Task.Delay(120);double listed=OnScreen(entry);menu.IsOpen=false;Check(Math.Abs(listed-1.25)<.01,"O menu ficou em outro tamanho: "+listed);
   var tip=new ToolTip{Content="Teste",PlacementTarget=settingsButton};tip.IsOpen=true;await Idle();await Task.Delay(120);double hint=OnScreen(tip);tip.IsOpen=false;Check(Math.Abs(hint-1.25)<.01,"A dica ficou em outro tamanho: "+hint);
   double form=0;double high=0;formOpened=window=>{form=OnScreen((FrameworkElement)window.Content);high=window.ActualHeight;window.Close();};
   try{await Form("Teste",[new("name","Nome")],_=>Task.CompletedTask,height:440);}finally{formOpened=null;}
   Check(Math.Abs(form-1.25)<.01&&high<=SystemParameters.WorkArea.Height,$"O formulário ficou em outro tamanho: {form}, {high}");
   await Navigate("Agentes");await Idle();await Screenshot("--overview-large-screenshot");
   await ShowConversation(owner,talk);
   await Idle();await Screenshot("--chat-large-screenshot");
   foreach(var saved in new[]{"{\"scale\":\"90\",\"code\":\"Nada\",\"accent\":\"x\"}","{\"accent\":\"\"}","{\"accent\":\"graphite\",\"palette\":\"invalid\"}","{"}){
    File.WriteAllText(NativeTheme.AppearanceFile,saved);NativeTheme.Apply();CheckInk();
    Check(NativeTheme.Scale==1 && NativeTheme.CodeFont=="Consolas" && Tone("Surface").Color==Colors.White,"Padrão inválido para aparência antiga.");
   }
  }finally{NativeTheme.AppearanceFile=file;if(Directory.Exists(trial))Directory.Delete(trial,true);NativeTheme.Apply(mode);FitScale();BuildShell();DesktopIntegration.Caption(this);}
  await OpenAppSettings("appearance");await Screenshot("--appearance-screenshot");
 }
}
