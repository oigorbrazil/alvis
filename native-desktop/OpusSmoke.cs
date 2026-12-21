using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // The person's own account, against a service of the test on this computer: creating it, entering by link, by code
 // and with Google, the devices, another name, a session ended from another device and leaving.
 async Task ExerciseOpus()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Where(b=>b.IsVisible).Select(b=>b.Text).Concat(Descendants<TextBox>(view).Select(b=>b.Text)));
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" | "+lastActionError+" | "+opusProblem+" | "+Seen(settingsDetail)+" | "+Seen(loginLayer));await Settle();}
  Button? Named(string name,DependencyObject? view)=>view is null?null:Descendants<Button>(view).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  async Task Press(string name,bool login=false){DependencyObject? View()=>login?loginLayer:settingsDetail;await Until(()=>operations==0&&Named(name,View()) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name,View())!);await Until(()=>operations==0,"A ação não terminou: "+name);}
  async Task Type(string name,string value){TextBox? Field()=>Descendants<TextBox>(loginLayer).FirstOrDefault(b=>AutomationProperties.GetName(b)==name);await Until(()=>Field() is not null,"Falta o campo "+name);Field()!.Text=value;await Settle();}
  using var browser=new HttpClient();async Task<string> Mail(string part)=>S(await api.Call("/api/native-test/opus",new{action="mail"}),part);

  // One request right after the other: none may take the connection that the service is closing.
  for(int i=0;i<300;i++)await Mail("ok");

  // The service is not open yet: the screen shows itself, nothing in it can be used and the app does not offer it alone.
  await OfferLogin();Check(!LoginOpen,"O aplicativo ofereceu uma conta sem serviço.");
  if(args.Contains("--settings-notifications")){
   foreach(var section in new[]{"notifications","appearance","conversations","behavior"}){
    await OpenAppSettings(section);await Settle();await Screenshot("--settings-"+section);
   }
  }
  await OpenAppSettings("accounts");await Press("Criar conta");Check(LoginOpen&&Seen(loginLayer).Contains("Crie sua conta")&&Seen(loginLayer).Contains("ainda não foram abertas"),"A tela de criar conta não abriu.");
  await Type("E-mail","pessoa@example.com");Check(Named("Continuar com e-mail",loginLayer) is null&&Named("Continuar com Google",loginLayer) is null,"Um login sem serviço pode ser usado.");opusEmail="";await Screenshot("--opus-closed-screenshot");await Press("Continuar sem conta",true);
  await api.Call("/api/native-test/opus",new{action="open"});await Press("Criar conta");await Until(()=>Named("Continuar com Google",loginLayer) is not null,"Os logins não chegaram.");
  foreach(var (_,name) in opusOutside)Check(Named("Continuar com "+name,loginLayer) is not null,"Falta o login "+name);Check(Named("Continuar com e-mail",loginLayer) is null,"O e-mail vazio foi aceito.");await Screenshot("--opus-login-screenshot");
  await Press("Entrar",true);Check(Seen(loginLayer).Contains("Entre na sua conta"),"A tela não mudou para entrar.");await Type("E-mail","pessoa@example.com");await Press("Continuar com e-mail",true);await Until(()=>Seen(loginLayer).Contains("Não existe uma conta com este e-mail"),"A conta que não existe não foi explicada.");await Screenshot("--opus-enter-screenshot");
  await Press("Criar conta",true);Check(!Seen(loginLayer).Contains("Não existe uma conta"),"O aviso ficou na outra tela.");

  // By link, the way a new project sends it.
  await Press("Continuar com e-mail",true);await Until(()=>Seen(loginLayer).Contains("Enviamos um link para pessoa@example.com"),"O envio do e-mail não foi explicado.");await Screenshot("--opus-email-screenshot");
  await browser.GetStringAsync(await Mail("link"));await Until(()=>OpusIn&&Named("Continuar",loginLayer) is not null,"O link do e-mail não entrou.");await Screenshot("--opus-done-screenshot");await Press("Continuar",true);Check(!LoginOpen,"A tela de login não fechou.");
  await Until(()=>Seen(settingsDetail).Contains("Este aparelho")&&Seen(settingsDetail).Contains("Conta criada em"),"Os dados da conta do Alvis não chegaram.");Check(Named("Sair dos outros aparelhos",settingsDetail) is null,"Só há um aparelho.");
  Check(!Seen(settingsDetail).Contains("Acesso pelo celular")&&!Seen(settingsDetail).Contains("Aparência sincronizada"),"A página ainda exibe as seções antigas.");
  Check(Named("Remover",settingsDetail) is null,"O dispositivo local não pode remover a própria sessão.");
  Check(!Seen(settingsDetail).Contains("acesso-")&&!opusData!.ToJsonString().Contains("renova-"),"A página recebeu uma chave.");
  formOpened=window=>{formOpened=null;Descendants<TextBox>(window).First().Text="Pessoa de Teste";Descendants<Button>(window).First(b=>b.Content as string=="Salvar").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));};
  await Press("Editar perfil");await Until(()=>Seen(settingsDetail).Contains("Pessoa de Teste"),"O nome não mudou.");
  await api.Call("/api/native-test/opus",new{action="android"});await Press("Atualizar conta");await Until(()=>Seen(settingsDetail).Contains("Notebook de teste"),"O outro aparelho não apareceu.");await Screenshot("--opus-account-screenshot");
  await CloseAppSettings();
  // Outside the checks, an area that reads from the internet never holds the window, and it gives up when the person leaves.
  navigationWaits=false;
  try{
   await Navigate("Biblioteca");await Settle();
   var opening=Navigate("Computadores");Check(opening.IsCompleted&&route=="Computadores","Computadores prendeu a janela ao abrir.");
   await Navigate("Biblioteca");var stayed=page.Content;await Task.Delay(1200);
   Check(route=="Biblioteca"&&page.Content==stayed&&page.IsHitTestVisible,"Computadores tomou o lugar da aba aberta depois.");
   await Navigate("Computadores");await Until(()=>page.IsHitTestVisible&&page.Content!=stayed,"Computadores não abriu.");int at=placeIndex;
   await Navigate("Computadores");await Until(()=>page.IsHitTestVisible,"Computadores não voltou.");Check(placeIndex==at,"O histórico repetiu a aba.");
   Check(!navigationButtons.ContainsKey("Equipes"),"A aba Equipes voltou.");
  }finally{navigationWaits=true;}
  Check(SendsFile("Alvis, envie o último relatório em PDF para o João.",false),"Pedido de envio ignorado.");
  Check(!SendsFile("Pegue o arquivo que a Maria me enviou ontem e faça um resumo",false)&&!SendsFile("Como enviar o relatório para a Maria?",false),"Pergunta interpretada como comando.");
  // Without another computer online, a file can still become a task.
  var specimen=Directory.CreateTempSubdirectory();
  try{
   var sample=Path.Combine(specimen.FullName,"documento.txt");File.WriteAllText(sample,"teste");string offered="";
   formOpened=window=>{formOpened=null;offered=Seen(window)+string.Join(" ",Descendants<ComboBox>(window).SelectMany(c=>c.Items.Cast<object>()).Select(i=>i.ToString()));window.Close();};
   await ShareSelection([sample]);Check(offered.Contains("documento.txt")&&!offered.Contains("equipe",StringComparison.OrdinalIgnoreCase),"Compartilhar ainda fala em equipe: "+offered);
  }finally{formOpened=null;specimen.Delete(true);}
  await OpenAppSettings("accounts");await Settle();
  await Press("Permissões");await Settle();
  Check(Seen(settingsDetail).Contains("Editar arquivos"),"Faltam as permissões do dispositivo: "+Seen(settingsDetail));
  await Press("Salvar permissões");await Settle();
  await Press("Remover");await Until(()=>!Seen(settingsDetail).Contains("Notebook de teste"),"O aparelho removido continuou vinculado.");
  await api.Call("/api/native-test/opus",new{action="device"});await Press("Atualizar conta");await Until(()=>Seen(settingsDetail).Contains("Notebook de teste"),"O segundo aparelho não chegou.");
  await Press("Permissões");await Settle();
  Check(!Seen(settingsDetail).Contains("Sincronizar uma pasta"),"Sincronização antiga exposta.");
  var view=Descendants<CheckBox>(settingsDetail!).Single(c=>AutomationProperties.GetName(c)=="Ver a tela");
  void CheckSwitch(CheckBox option,bool on){
   option.ApplyTemplate();
   if(option.Template.FindName("track",option) is not Border track ||
      option.Template.FindName("thumb",option) is not System.Windows.Shapes.Ellipse thumb)
    throw new IOException("A opção ainda não usa um interruptor.");
   Check(track.Width==36&&track.Height==20&&thumb.Width==16&&thumb.Height==16,"Tamanho do interruptor incorreto.");
   Check(thumb.HorizontalAlignment==(on?HorizontalAlignment.Right:HorizontalAlignment.Left)
     &&track.Background==Tone(on?"SwitchOn":"SwitchOff"),"Estado visual do interruptor incorreto.");
  }
  CheckSwitch(view,false);
  Check(view.BorderThickness.Bottom==1&&view.Padding.Top==12&&view.Padding.Bottom==12,
   "As permissões precisam de divisórias e espaçamento vertical.");
  Check(Descendants<TextBlock>(view).Any(t=>t.Text=="Ver a tela"&&t.FontSize==14),
   "O tamanho do título da opção mudou.");
  Check(view.IsChecked==false,"A tela precisa começar desativada.");
   CheckBox Grant(string name)=>Descendants<CheckBox>(settingsDetail!).Single(c=>AutomationProperties.GetName(c)==name);
   var controls=new[]{"Controlar o mouse","Usar o teclado","Ouvir o áudio do computador","Compartilhar área de transferência"};
   Check(controls.All(name=>!Grant(name).IsEnabled&&Grant(name).IsChecked==false),"Controle habilitado sem tela.");
   Check(Grant("Transferir arquivos").IsChecked==false && Grant("Transferir arquivos").IsEnabled,"Transferência deve ser independente da tela.");
   Grant("Transferir arquivos").IsChecked=true;await Settle();

   Grant("Transferir arquivos").IsChecked=false;await Settle();
  view.IsChecked=true;await Settle();CheckSwitch(view,true);
   Check(controls.All(name=>Grant(name).IsEnabled&&Grant(name).IsChecked==false),"Acesso indevido ao ativar a tela.");
   Grant(controls[0]).IsChecked=true;Grant(controls[2]).IsChecked=true;
   Grant(controls[3]).IsChecked=true;Grant(controls[3]).BringIntoView();await Settle();await Screenshot("--pc-rights-screenshot");
  await Press("Salvar permissões");await Until(()=>Seen(settingsDetail).Contains("Tela sem confirmação"),"A autorização do PC não foi salva.");
  await Press("Permissões");await Settle();
   Check(Grant(controls[0]).IsChecked==true&&Grant(controls[1]).IsChecked==false&&Grant(controls[2]).IsChecked==true&&Grant(controls[3]).IsChecked==true,"As permissões individuais não persistiram.");
   Descendants<CheckBox>(settingsDetail!).Single(c=>AutomationProperties.GetName(c)=="Ver a tela").IsChecked=false;
   Check(controls.All(name=>!Grant(name).IsEnabled&&Grant(name).IsChecked==false),"Controle mantido ao remover a tela.");
  await Press("Salvar permissões");await Until(()=>Seen(settingsDetail).Contains("Sem acesso a este PC"),"O acesso não foi revogado.");
  await Press("Sair dos outros aparelhos");await Until(()=>!Seen(settingsDetail).Contains("Notebook de teste"),"O outro aparelho continuou.");

  // Ended from another device: the app says it and offers the same address.
  await api.Call("/api/native-test/opus",new{action="end"});await Press("Atualizar conta");await Until(()=>Seen(settingsDetail).Contains("A sessão de pessoa@example.com neste computador foi encerrada"),"O fim da sessão não foi explicado.");
  await OfferLogin();await Until(()=>LoginOpen&&Seen(loginLayer).Contains("Entre na sua conta")&&Descendants<TextBox>(loginLayer).Any(b=>b.Text=="pessoa@example.com"),"O aplicativo não ofereceu entrar de novo.");
  await Press("Continuar com e-mail",true);await Type("Se o e-mail trouxer um código, digite aqui","000000000");await Press("Confirmar código",true);await Until(()=>Seen(loginLayer).Contains("não aceitou este código"),"O código errado não foi explicado.");
  await Type("Se o e-mail trouxer um código, digite aqui",await Mail("code"));await Press("Confirmar código",true);await Until(()=>OpusIn&&Named("Continuar",loginLayer) is not null,"O código não entrou.");await Press("Continuar",true);

  // The look follows the account, in a file of the test: the newest choice wins and the window takes it on the same page.
  var lookFile=NativeTheme.AppearanceFile;var lookMode=NativeTheme.Mode;var lookTrial=Path.Combine(Path.GetTempPath(),"alvis-look-"+Guid.NewGuid().ToString("N"));
  NativeTheme.AppearanceFile=Path.Combine(lookTrial,"appearance.json");appearanceTrial=true;
  try{
   NativeTheme.Save("theme","dark");await SyncAppearance();Check(S(await api.Call("/api/native-test/opus",new{action="look"}),"theme")=="dark","A aparência não subiu para a conta.");
   await api.Call("/api/native-test/opus",new{action="look",theme="light"});  // another computer chose later
   await SyncAppearance();Check(appearanceWaiting is not null&&NativeTheme.Mode=="dark","A aparência da conta não ficou esperando.");
   await ApplyAccountAppearance();Check(NativeTheme.Mode=="light"&&!NativeTheme.Shared().ContainsKey("palette")&& !NativeTheme.Shared().ContainsKey("accent")&&route=="Configurações"&&settingsSection=="accounts"&&status.Text.Contains("aparência da sua conta"),"A aparência da conta não foi aplicada.");
   await SyncAppearance();Check(appearanceWaiting is null,"A mesma aparência foi aplicada de novo.");
  }finally{appearanceTrial=false;appearanceWaiting=null;NativeTheme.AppearanceFile=lookFile;if(Directory.Exists(lookTrial))Directory.Delete(lookTrial,true);NativeTheme.Apply(lookMode);FitScale();BuildShell();DesktopIntegration.Caption(this);await OpenAppSettings("accounts");}
  // Deliver a signed-in response deliberately late, even on a fast computer.
  var previousSession=opusData!;
  var delayed=new TaskCompletionSource<System.Text.Json.Nodes.JsonNode>();
  var refresh=ApplyAccountResponse(delayed.Task);
  await Press("Sair da conta");
  Check(!True(await api.Call("/api/opus-account",new{action="state"}),"signedIn"),"O serviço manteve a sessão depois do clique em Sair.");
  delayed.SetResult(previousSession);await refresh;
  await Until(()=>!OpusIn&&Named("Entrar",settingsDetail) is not null,"A saída não funcionou.");
  await Press("Entrar");await Press("Continuar com Google",true);await Until(()=>Seen(loginLayer).Contains("Continue no navegador"),"O login com Google não começou.");Check(accountWent.Contains("/auth/v1/authorize?provider=google"),"A página do Google não abriria: "+accountWent);
  await browser.GetStringAsync(accountWent);await Until(()=>OpusIn&&Seen(loginLayer).Contains("Pessoa do Google"),"O login com Google não terminou.");await Press("Continuar",true);await Press("Sair da conta");await Until(()=>!OpusIn,"A segunda saída não funcionou.");

  // Refused once, it is not offered again.
  await OfferLogin();Check(LoginOpen,"O login do Alvis não foi oferecido.");await Press("Continuar sem conta",true);Check(!LoginOpen&&Prefers("opus-skip"),"A recusa não foi guardada.");await OfferLogin();Check(!LoginOpen,"O login do Alvis foi oferecido outra vez.");
  await CloseAppSettings();
 }
}
