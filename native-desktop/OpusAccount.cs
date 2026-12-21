using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
// The person's own Alvis account: creating it and entering. Configurações → Conta is in ProfilePage.cs. The service behind it comes with the app.
// It is separate from the logins of Claude and Codex. This window only receives the profile, never a key.
public partial class MainWindow
{
 JsonNode? opusData;string opusProblem="",opusEmail="",opusCode="",opusFollowing="";bool opusStale,opusNew=true;
 static readonly (string Id,string Name)[] opusOutside=[("google","Google"),("azure","Microsoft"),("github","GitHub"),("apple","Apple"),("discord","Discord")];
 bool OpusIn=>True(opusData,"signedIn");
 JsonNode? OpusEntry=>S(opusData?["login"],"state")=="pending"?opusData!["login"]:null;
 string OpusName()=>S(opusData?["user"],"name") is {Length:>0} name?name:S(opusData?["user"],"email");
 // A refresh started before sign-out can arrive after the local session is gone.
 int accountGeneration;
 async Task<JsonNode> ApplyAccountResponse(Task<JsonNode> pending)
 {
  int generation=accountGeneration;
  var result=await pending;
  if(generation==accountGeneration)opusData=result;
  return result;
 }
 Task<JsonNode> Alvis(object request,bool read=false)=>ApplyAccountResponse(api.Call("/api/opus-account",request,read));
 async Task SignOutAlvis()
 {
  await RevokePhone();
  var result=await api.Call("/api/opus-account",new{action="leave"});
  if(True(result,"signedIn"))throw new IOException("A conta continua conectada. Tente sair novamente.");
  accountGeneration++;
  opusData=result;
  opusFollowing=opusCode=opusProblem="";
  opusStale=false;
  appearanceRound++;
  appearanceWaiting=null;
  PaintAccounts();
  status.Text="Você saiu da conta do Alvis. As conversas continuam neste computador.";
 }
 async Task LoadOpus()
 {
  try{await Alvis(new{action="state"},true);}catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){}
 }
 // The profile and the devices come from the internet; until then, and without it, the page shows the last ones.
 async Task RefreshOpus()
 {
  if(!OpusIn){if(True(opusData,"configured")&&opusData?["methods"] is null)try{await Alvis(new{action="methods"},true);}catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){opusProblem=Reason(e);}}
  else try{await Alvis(new{action="refresh"},true);opusStale=false;}
  catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){await LoadOpus();opusStale=OpusIn;}
  PaintAccounts();PaintLogin();
 }
 void OpenOpusPlace(string address)
 {
  // The sign-in page belongs to the service that came with the app.
  if(S(opusData,"project") is not {Length:>0} project||!address.StartsWith(project+"/auth/v1/",StringComparison.Ordinal))throw new IOException("O serviço de contas enviou um endereço inválido.");
  accountWent=address;if(!Smoke)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address){UseShellExecute=true})?.Dispose();
 }

 // --- Configurações → Conta --------------------------------------------------------------------------
 // Someone entered here before: the app proposes entering instead of creating.
 bool OpusKnown()=>S(opusData,"ended")!=""||Prefers("opus-known");
 Border OpusFace(double size)
 {
  string name=OpusName();return new(){Width=size,Height=size,CornerRadius=new CornerRadius(size/2),Background=Tone("Selection"),VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock{Text=name==""?"":System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant(),FontSize=size*.42,FontWeight=FontWeights.SemiBold,Foreground=Tone("Ink"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
 }
 Task RenameOpus()=>Form("Nome da conta",[new("name","Como você quer ser chamado",S(opusData?["user"],"name"))],async values=>{await Alvis(new{action="rename",name=(string)values["name"]});Told("Nome da conta alterado.");PaintAccounts();},height:300);
 // --- The login screen -------------------------------------------------------------------------------
 async Task OpenOpusLogin(bool? create=null)
 {
  await LoadOpus();opusProblem="";opusNew=create??!OpusKnown();if(opusEmail=="")opusEmail=S(opusData,"ended");OpenLoginStage("opus");if(True(opusData,"configured")&&opusData?["methods"] is null)_=RefreshOpus();
 }
 void PaintOpusLogin()
 {
  if(OpusIn){
   loginTitle!.Text="Tudo certo";loginAbout!.Text="Você entrou no Alvis neste computador.";
   var line=new DockPanel{Margin=new Thickness(0,0,0,16)};var face=OpusFace(40);face.Margin=new Thickness(0,0,12,0);DockPanel.SetDock(face,Dock.Left);line.Children.Add(face);string name=S(opusData?["user"],"name");
   var words=Stack(OneLine(Label(OpusName(),14.5,true)));if(name!="")words.Children.Add(OneLine(Muted(S(opusData?["user"],"email"),12.5)));words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);loginRows!.Children.Add(line);
   bool alone=accountDetails is not null&&!loginProviders.Any(p=>AccountState(p) is "in" or "unknown" or "");
   loginRows.Children.Add(Forward(alone?"Conectar o Claude ou o Codex":"Continuar",()=>{if(!alone)return CloseLogin();loginStage="ai";PaintLogin();return Task.CompletedTask;}));return;
  }
  var entry=OpusEntry;string kind=S(entry,"kind");
  if(kind=="email"){
   string email=S(entry,"email");loginTitle!.Text="Confira o seu e-mail";loginAbout!.Text=$"Enviamos um link para {email}. Abra o link neste computador e volte para cá.";
   Button? confirm=null;var code=LoginField("Se o e-mail trouxer um código, digite aqui",opusCode,v=>{opusCode=v;if(confirm is not null)confirm.IsEnabled=v.Trim()!="";},Send);
   async Task Send(){if(opusCode.Trim()=="")return;opusProblem="";try{await Alvis(new{action="code",code=opusCode});opusCode="";await EnteredOpus();}catch(Exception e)when(e is IOException or HttpRequestException){opusProblem=Reason(e);}PaintLogin();}
   loginRows!.Children.Add(code);ShowOpusProblem();confirm=LoginWide(Button("Confirmar código",Send));confirm.Tag=(Action)(()=>confirm.IsEnabled=opusCode.Trim()!="");confirm.IsEnabled=opusCode.Trim()!="";loginRows.Children.Add(confirm);
   loginFoot!.Children.Add(LoginQuiet("Usar outro e-mail",async()=>{opusProblem=opusCode="";await Alvis(new{action="cancel"});PaintLogin();}));return;
  }
  if(kind!=""){
   string name=opusOutside.FirstOrDefault(o=>o.Id==kind).Name??"",address=S(entry,"url");loginTitle!.Text="Continue no navegador";loginAbout!.Text=$"Entre com a sua conta do {name} na página que abriu e volte para cá.";
   loginRows!.Children.Add(LoginWide(Button("Abrir a página de novo",()=>{OpenOpusPlace(address);return Task.CompletedTask;},true)));loginFoot!.Children.Add(LoginQuiet("Cancelar",async()=>{await Alvis(new{action="cancel"});PaintLogin();}));return;
  }
  // Creating and entering look the same. Entering refuses an address without an account, so a typing mistake does not create another one.
  loginTitle!.Text=opusNew?"Crie sua conta":"Entre na sua conta";loginAbout!.Text=opusNew?"Use o seu e-mail ou um login que você já tem.":"Use o mesmo e-mail ou login de quando criou a conta.";
  bool open=True(opusData,"configured");var methods=opusData?["methods"];bool mail=methods is null||True(methods,"email");var outside=opusOutside.Where(o=>open?True(methods,o.Id):o.Id=="google").ToList();
  if(!open){var soon=Label("As contas ainda não foram abertas nesta versão. Por enquanto, use o Alvis sem conta.",13);soon.Margin=new Thickness(0,0,0,16);loginRows!.Children.Add(soon);}
  if(mail){
   Button? next=null;var field=LoginField("E-mail",opusEmail,v=>{opusEmail=v;Ready();},Ask,"nome@exemplo.com");field.IsEnabled=open;loginRows!.Children.Add(field);
   void Ready(){if(next is not null)next.IsEnabled=open&&opusEmail.Trim()!="";}
   Task Ask()=>!open||opusEmail.Trim()==""?Task.CompletedTask:EnterOpus(new{action="email",email=opusEmail,create=opusNew});
   ShowOpusProblem();next=Forward("Continuar com e-mail",Ask);next.Tag=(Action)Ready;Ready();loginRows.Children.Add(next);
  }else ShowOpusProblem();
  if(outside.Count>0){
   if(mail){loginRows!.Children.Add(new Border{Height=1,Background=Tone("Edge"),Margin=new Thickness(0,16,0,12)});var or=Muted("Ou continue com",13);or.Margin=new Thickness(0,0,0,10);loginRows.Children.Add(or);}
   // Two in each line; the one left over takes the whole line.
   var grid=new Grid{Margin=new Thickness(0,0,0,-10)};grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new(){Width=new GridLength(10)});grid.ColumnDefinitions.Add(new());
   for(int i=0;i<outside.Count;i++){
    var (id,name)=outside[i];if(i%2==0)grid.RowDefinitions.Add(new(){Height=GridLength.Auto});var way=Button("Continuar com "+name,()=>EnterOpus(new{action="outside",provider=id}));way.Content=WithIcon(id,name,Tone("Ink"),13.5);LoginWide(way);way.Margin=new Thickness(0,0,0,10);way.IsEnabled=open;
    Grid.SetRow(way,i/2);if(i%2==1)Grid.SetColumn(way,2);else if(i==outside.Count-1)Grid.SetColumnSpan(way,3);grid.Children.Add(way);
   }
   loginRows!.Children.Add(grid);
  }
  var other=Plain(Across(Muted(opusNew?"Já tem uma conta?":"Ainda não tem uma conta?",13.5),Label(opusNew?" Entrar":" Criar conta",13.5,true)),opusNew?"Entrar":"Criar conta",()=>{opusNew=!opusNew;opusProblem="";PaintLogin();return Task.CompletedTask;});
  other.HorizontalAlignment=HorizontalAlignment.Center;other.Padding=new Thickness(10,5,10,5);loginFoot!.Children.Add(other);
  var note=Muted("Você entra por um link no e-mail, sem criar senha. O serviço guarda o seu nome, o seu e-mail e o nome deste computador.",12);note.TextAlignment=TextAlignment.Center;note.Margin=new Thickness(0,10,0,0);loginFoot.Children.Add(note);loginFoot.Children.Add(LoginQuiet("Continuar sem conta",CloseLogin));

  void ShowOpusProblem(){if(opusProblem=="")return;var text=Label(opusProblem,13);text.Foreground=Tone("Warn");text.Margin=new Thickness(0,0,0,12);AutomationProperties.SetLiveSetting(text,AutomationLiveSetting.Polite);loginRows!.Children.Add(text);}
 }
 // The main way on: the words at the left and where it goes at the right.
 Button Forward(string text,Func<Task> go)
 {
  var button=LoginWide(Button(text,go,true));var line=new DockPanel();var arrow=Symbol("next",16,Tone("PrimaryText"));DockPanel.SetDock(arrow,Dock.Right);line.Children.Add(arrow);line.Children.Add(new TextBlock{Text=text,FontSize=13.5,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
  button.Content=line;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new Thickness(14,0,14,0);return button;
 }
 // With an example, the field needs no label above it.
 StackPanel LoginField(string name,string value,Action<string> changed,Func<Task> enter,string example="")
 {
  var field=new TextBox{Text=value,MinHeight=44,Margin=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center};field.CaretIndex=value.Length;AutomationProperties.SetName(field,name);var area=new StackPanel{Margin=new Thickness(0,0,0,12)};
  if(example==""){var label=Label(name,13);label.Margin=new Thickness(0,0,0,6);area.Children.Add(label);area.Children.Add(field);}
  else{
   field.Padding=new Thickness(13,0,13,0);var hint=Muted(example,14);hint.Margin=new Thickness(15,0,15,0);hint.IsHitTestVisible=false;void Show()=>hint.Visibility=field.Text==""?Visibility.Visible:Visibility.Collapsed;Show();field.TextChanged+=(_,_)=>Show();
   var both=new Grid();both.Children.Add(field);both.Children.Add(hint);area.Children.Add(both);
  }
  field.TextChanged+=(_,_)=>changed(field.Text);field.KeyDown+=async(_,e)=>{if(e.Key!=Key.Enter)return;e.Handled=true;await Run(enter);};return area;
 }
 async Task EnterOpus(object request)
 {
  opusProblem=opusCode="";
  try{await Alvis(request);if(S(OpusEntry,"url") is {Length:>0} address)OpenOpusPlace(address);}catch(Exception e)when(e is IOException or HttpRequestException){opusProblem=Reason(e);PaintLogin();return;}
  PaintLogin();FollowOpus(S(OpusEntry,"id"));
 }
 async Task EnteredOpus()
 {
  opusFollowing="";if(!Prefers("opus-known"))KeepChoice("opus-known",true);if(True(behavior,"opus-skip"))KeepChoice("opus-skip",false);if(accountDetails is null)await LoadAccountDetails();await RefreshOpus();
  ResumePhone();await SyncAppearance();await ApplyAccountAppearance();
 }
 // The look follows the account: the newest choice wins, of this computer or of the account. Without internet the change waits for the next time.
 JsonObject? appearanceWaiting;string appearanceWaitingChanged="";int appearanceRound;bool appearanceTrial;
 async Task SyncAppearance()
 {
  if(!OpusIn||Smoke&&!appearanceTrial)return;  // a test never writes the look of this computer
  string sent=NativeTheme.Changed;int round=appearanceRound;JsonNode? found;
  try{found=(await Alvis(new{action="appearance",appearance=NativeTheme.Shared(),changed=sent}))["appearance"];}
  catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){return;}
  if(S(found,"from")!="account"||found?["values"] is not JsonObject values||NativeTheme.Changed!=sent||round!=appearanceRound)return;  // a newer choice was made here meanwhile, or the answer came too late
  if(!NativeTheme.Differs(values)){NativeTheme.Adopt(values,S(found,"changed"));return;}
  appearanceWaiting=values;appearanceWaitingChanged=S(found,"changed");
 }
 // Draws the window again only where nothing is lost: before the first page and when the login screen closes.
 async Task ApplyAccountAppearance(bool reopen=true)
 {
  if(appearanceWaiting is not {} values||LoginOpen)return;appearanceWaiting=null;
  if(!NativeTheme.Adopt(values,appearanceWaitingChanged))return;
  FitScale();BuildShell();DesktopIntegration.Caption(this);if(!reopen)return;
  if(route=="Configurações")await OpenAppSettings(settingsSection);else await Navigate(route);
  status.Text="A aparência da sua conta foi aplicada.";
 }
 // Waits for the link to be opened, also with another page open or the login screen closed.
 async void FollowOpus(string id)
 {
  if(id==""||opusFollowing==id)return;opusFollowing=id;
  while(opusFollowing==id){
   await Task.Delay(Smoke?60:1000);if(opusFollowing!=id)return;
   try{await Alvis(new{action="state"},true);}catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){continue;}
   var entry=opusData?["login"];string state=S(entry,"id")==id?S(entry,"state"):"cancelled";if(state=="pending")continue;
   if(opusFollowing!=id)return;opusFollowing="";
   if(state=="complete"){await EnteredOpus();if(!IsActive&&!Smoke)Attention.Flash(this);status.Text="Você entrou no Alvis.";}
   else if(state=="error")opusProblem=S(entry,"error");
   PaintLogin();PaintAccounts();return;
  }
 }
}
