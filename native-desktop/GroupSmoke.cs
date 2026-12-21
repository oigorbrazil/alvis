using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 // The buttons of the foot of a window have one height and stand on one line.
 static void DialogFoot(Sheet window)
 {
  if(Application.Current.Windows.OfType<Window>().Any(w=>w.Owner is MainWindow&&w.IsVisible))throw new IOException(window.Title+" abriu fora do app.");
  if(!window.IsOpen||Window.GetWindow(window) is not MainWindow)throw new IOException(window.Title+" não abriu dentro do app.");
  window.UpdateLayout();var foot=Descendants<Button>(window).Where(b=>b.IsDefault||b.IsCancel).ToList();
  if(foot.Count<2)throw new IOException("A janela "+window.Title+" ficou sem os botões do rodapé.");
  double Bottom(Button b)=>b.TranslatePoint(new Point(0,b.ActualHeight),window).Y;
  if(foot.Any(b=>Math.Abs(b.ActualHeight-foot[0].ActualHeight)>.5||Math.Abs(Bottom(b)-Bottom(foot[0]))>.5))throw new IOException("Os botões de "+window.Title+" ficaram tortos: "+string.Join(", ",foot.Select(b=>$"{b.Content} {b.ActualHeight}/{Bottom(b)}")));
 }
 // A picture of a window that is open now, for the window tests.
 void Snap(string flag,Sheet window)
 {
  var index=Array.IndexOf(args,flag);if(index<0||index+1>=args.Length||window.Content is not FrameworkElement view)return;view.UpdateLayout();
  var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth),(int)Math.Ceiling(view.ActualHeight),96,96,System.Windows.Media.PixelFormats.Pbgra32);
  var back=new System.Windows.Media.DrawingVisual();using(var pen=back.RenderOpen())pen.DrawRectangle(window.Background,null,new Rect(0,0,view.ActualWidth,view.ActualHeight));bitmap.Render(back);bitmap.Render(view);
  var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var file=File.Create(args[index+1]);encoder.Save(file);
 }
 async Task ExerciseGroup()
 {
  async Task Wait(Func<bool> done){
   for(int i=0;i<260&&!done();i++)await Task.Delay(50);
   if(!done())throw new IOException("O grupo não avançou. "+status.Text+" "+string.Join(" ",Descendants<TextBlock>(page).Select(t=>t.Text).TakeLast(10)));
  }
  Button Find(string title)=>Descendants<Button>(page).First(b=>b.IsVisible&&(AutomationProperties.GetName(b)==title||b.Content?.ToString()==title));
  void Click(string title)=>Find(title).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
  var owner=agent;
  var partner=S(await Workspace("add-profile",new{name="Revisora",provider="codex"}),"id");
  await Agents();
  if(!RosterMenu().Items.OfType<MenuItem>().Select(i=>i.Header).SequenceEqual(new[]{"Novo agente","Novo grupo","Nova pasta"}))throw new IOException("Menu de criação incompleto.");
  var folder=S(await Workspace("group",new{op="folder",name="Produto"}),"id");
  formOpened=window=>{
   DialogFoot(window);Snap("--group-dialog-screenshot",window);
   var fields=Descendants<TextBox>(window).ToList();
   fields.First(f=>f.MaxLength==80).Text="Planejamento";
   foreach(var box in Descendants<CheckBox>(window).Where(b=>AutomationProperties.GetName(b).StartsWith("Planejador ·")||AutomationProperties.GetName(b).StartsWith("Revisora ·"))){
    box.IsChecked=true;box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   }
   var list=Descendants<ComboBox>(window).First();
   list.SelectedItem=list.Items.OfType<ComboBoxItem>().First(x=>x.Tag?.ToString()==partner);
   Descendants<Button>(window).First(x=>x.IsDefault).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
  };
  try{await EditTeam(null);}finally{formOpened=null;}
  // A window with nothing to fill in still explains itself, with its buttons in line.
  formOpened=window=>{DialogFoot(window);Snap("--add-computer-screenshot",window);if(!Descendants<TextBlock>(window).Any(t=>t.Text.Contains("mesma conta")))throw new IOException("Adicionar computador ficou sem os passos.");window.Close();};
  try{await AddComputer();}finally{formOpened=null;}
  formOpened=window=>{DialogFoot(window);Snap("--form-dialog-screenshot",window);window.Close();};
  // A question opens inside the app too, and Esc answers no.
  _=Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,()=>{var asked=sheets.LastOrDefault();if(asked is null)return;DialogFoot(asked);Snap("--ask-screenshot",asked);
   asked.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,PresentationSource.FromVisual(asked)!,0,System.Windows.Input.Key.Escape){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});});
  if(InApp.Show(this,"Excluir o grupo de teste? Os agentes serão mantidos.","Excluir grupo",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.No||SheetOpen)throw new IOException("A pergunta dentro do app não respondeu ao Esc.");
  try{await Form("Adicionar projeto",[new("name","Nome"),new("path","Pasta","",null,true,Hint:"Opcional.")],_=>Task.CompletedTask);}finally{formOpened=null;}
  var team=openTeam;
  if(team=="")throw new IOException("O editor de grupo não abriu o grupo.");
  await Organize(new{op="move",id=team,folder});
  await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  var spoken=readAloud.Count;
  Click("Chamada de voz");await Wait(()=>groupCalling);Click("Silenciar");
  voiceScript.Enqueue("Qual o próximo passo?");
  await Task.Delay(200);if(voiceScript.Count!=1)throw new IOException("Microfone silenciado processou uma fala.");
  Click("Ativar microfone");await Wait(()=>readAloud.Count>=spoken+2);
  if(!readAloud[spoken].StartsWith("Revisora.")||!readAloud[spoken+1].StartsWith("Planejador."))throw new IOException("Ordem da chamada incorreta.");
  await Screenshot("--group-screenshot");
  var picker=Descendants<ComboBox>(page).Single(c=>AutomationProperties.GetName(c)=="Quem responde");
  picker.SelectedIndex=2;voiceScript.Enqueue("E o prazo?");await Wait(()=>readAloud.Count==spoken+3);
  Click("Encerrar");await Wait(()=>!groupCalling);
  var saved=Rows(await Workspace("group",new{op="read",id=team}),"messages").ToList();
  if(saved.Count!=5||S(saved.Last(),"member")!=owner)throw new IOException("O destinatário individual não foi respeitado.");
  var field=Descendants<TextBox>(page).Single(c=>AutomationProperties.GetName(c)=="Mensagem ao grupo");
  field.Text="Por escrito";await Task.Delay(80);Click("Enviar ao grupo");
  await Wait(()=>field.IsEnabled&&field.Text=="");
  if(Rows(await Workspace("group",new{op="read",id=team}),"messages").Count()!=7)throw new IOException("O envio por texto falhou.");
  Click("Chamada de voz");await Wait(()=>groupCalling);await Agents();
  if(groupCalling||endTeamCall!=null)throw new IOException("A chamada continuou após sair.");
 }
}
