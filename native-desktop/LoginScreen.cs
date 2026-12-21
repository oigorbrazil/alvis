using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
// The login screen: one way in for each provider. The provider's own program signs in, in the browser.
public partial class MainWindow
{
 readonly Grid loginLayer=new(){Visibility=Visibility.Collapsed};StackPanel? loginRows,loginFoot;IInputElement? loginReturn;bool loginOffered;
 // "ai" connects Claude and Codex; "opus" creates or enters the app's own account.
 string loginStage="ai";TextBlock? loginTitle,loginAbout;
 readonly Dictionary<string,string> loginProblems=new(),loginCodes=new();
 bool LoginOpen=>loginLayer.Visibility==Visibility.Visible;
 JsonNode? LoginJob(string provider)=>Rows(accountData,"logins").FirstOrDefault(l=>S(l,"provider")==provider&&S(l,"state")=="pending");
 // Nobody signed in on this computer: without a login no agent works, so the app opens here. Once refused, it stays in Configurações → Provedores de IA.
 async Task OfferLogin()
 {
  await LoadOpus();
  if(True(opusData,"configured")&&!OpusIn&&!Prefers("opus-skip")&&!LoginOpen){await OpenOpusLogin();loginOffered=true;return;}
  if(OpusIn)_=RefreshOpus();
  if(Prefers("login-skip"))return;await LoadAccountDetails();
  if(accountDetails is null||LoginOpen||loginProviders.Any(p=>accountDetails[p] is not JsonObject all||all.Any(a=>S(a.Value,"state") is not("out" or "missing"))))return;
  loginOffered=true;await OpenLogin();
 }
 // With a provider it already starts; with a name, the same account signs in again.
 async Task OpenLogin(string provider="",string name="")
 {
  OpenLoginStage("ai",false);
  if(provider!="")await BeginLogin(provider,name);else{PaintLogin();if(accountDetails is null)_=LoadAccountDetails();}
 }
 void OpenLoginStage(string stage,bool paint=true)
 {
  if(!LoginOpen){loginReturn=Keyboard.FocusedElement;loginProblems.Clear();loginCodes.Clear();BuildLogin();loginLayer.Visibility=Visibility.Visible;}
  loginStage=stage;if(paint)PaintLogin();
  _=Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,()=>{if(LoginOpen&&!loginLayer.IsKeyboardFocusWithin)loginRows?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));});
 }
 void KeepChoice(string name,bool value)
 {
  try{if(Smoke)behavior[name]=value;else SaveBehavior(name,value);}catch(Exception e)when(e is System.IO.IOException or UnauthorizedAccessException){}
 }
 async Task CloseLogin()
 {
  if(!LoginOpen)return;loginLayer.Visibility=Visibility.Collapsed;loginLayer.Children.Clear();loginRows=loginFoot=null;loginReturn?.Focus();loginReturn=null;
  if(loginOffered){loginOffered=false;if(loginStage!="ai"){if(!OpusIn)KeepChoice("opus-skip",true);}else if(!loginProviders.Any(p=>AccountState(p)=="in"))KeepChoice("login-skip",true);}
  opusProblem="";if(OpusEntry is {} entry&&S(entry,"kind")!="email")await Alvis(new{action="cancel"});  // a link already sent keeps working
  foreach(var provider in loginProviders)if(LoginJob(provider) is not null)await StopLogin(provider);PaintAccounts();
  await ApplyAccountAppearance();
 }
 // One column in the middle: the title, a card with the ways in and, below it, what else can be done.
 void BuildLogin()
 {
  loginLayer.Children.Clear();loginLayer.Background=Tone("Surface");loginLayer.ClipToBounds=true;KeyboardNavigation.SetTabNavigation(loginLayer,KeyboardNavigationMode.Cycle);
  var face=NewPet(AssistantLook,()=>OpusEntry is not null||loginProviders.Any(p=>LoginJob(p) is not null)?PetMood.Thinking:PetMood.Idle);
  face.Width=face.Height=86;face.Margin=new Thickness(-8,-10,0,-6);
  face.IsHitTestVisible=false;
  var brand=Across(face,Label("Alvis",19,true));brand.Margin=new Thickness(0,0,0,12);
  var title=loginTitle=Label("",26,true);AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);
  var about=loginAbout=Muted("",14);about.Margin=new Thickness(0,6,0,18);TextBlock.SetLineHeight(about,21);
  loginRows=new StackPanel();loginFoot=new StackPanel{Margin=new Thickness(0,16,0,0)};
  var column=Stack(brand,title,about,Card(loginRows,"Pane",20,16),loginFoot);column.VerticalAlignment=VerticalAlignment.Center;column.Width=double.NaN;column.MaxWidth=460;column.Margin=new Thickness(24);
  loginLayer.Children.Add(new ScrollViewer{Content=column,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
 }
 void PaintLogin()
 {
  if(!LoginOpen||loginRows is null||loginFoot is null)return;var from=(Keyboard.FocusedElement as DependencyObject) is {} held?AutomationProperties.GetName(held):"";bool inside=loginRows.IsKeyboardFocusWithin||loginFoot.IsKeyboardFocusWithin;loginRows.Children.Clear();loginFoot.Children.Clear();
  if(loginStage!="ai"){PaintOpusLogin();KeepLoginFocus();return;}
  loginTitle!.Text="Conectar provedor de IA";loginAbout!.Text="Escolha um provedor para entrar ou adicionar outra conta neste computador.";
  foreach(var provider in loginProviders)loginRows.Children.Add(LoginRow(provider));
  var note=Muted("O login é no site do provedor. O Alvis não vê a sua senha.",12.5);note.TextAlignment=TextAlignment.Center;loginFoot.Children.Add(note);
  bool ready=loginProviders.Any(p=>AccountState(p)=="in"),busy=loginProviders.Any(p=>LoginJob(p) is not null);
  if(ready)loginRows.Children.Add(LoginWide(Button("Continuar",CloseLogin,!busy)));else{if(loginRows.Children[^1] is StackPanel last)last.Margin=new Thickness(0);loginFoot.Children.Add(LoginQuiet("Agora não",CloseLogin));}
  KeepLoginFocus();
  // The same control keeps the keyboard after the rows are drawn again.
  void KeepLoginFocus(){if(inside)_=Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,()=>{if(LoginOpen&&loginRows is not null&&loginFoot is not null)(Descendants<Control>(loginRows).Concat(Descendants<Control>(loginFoot)).FirstOrDefault(c=>(c is TextBox||c is Button)&&c.IsEnabled&&AutomationProperties.GetName(c)==from)??Descendants<Control>(loginRows).FirstOrDefault(c=>c is TextBox||c is Button&&c.IsEnabled))?.Focus();});}
 }
 static Button LoginWide(Button button,double height=44){button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Center;button.MinHeight=height;button.Margin=new Thickness(0);Corner.SetRadius(button,new CornerRadius(10));return button;}
 Button LoginQuiet(string text,Func<Task> go){var button=Plain(Muted(text,13),text,go);button.HorizontalAlignment=HorizontalAlignment.Center;button.Padding=new Thickness(10,5,10,5);button.Margin=new Thickness(0,10,0,0);return button;}
 UIElement LoginRow(string provider)
 {
  string name=ProviderName(provider),state=AccountState(provider);var row=new StackPanel{Margin=new Thickness(0,0,0,12)};
  if(LoginJob(provider) is {} job)row.Children.Add(LoginSteps(provider,job));
  else if(state=="in"){
   var line=new DockPanel();var mark=Symbol(ProviderIcon(provider),20,Tone("Ink"));mark.Margin=new Thickness(2,0,13,0);DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
   var other=Plain(Muted("Outra conta",12.5),"Entrar em outra conta do "+name,()=>BeginLogin(provider));other.Padding=new Thickness(8,4,8,4);other.Margin=new Thickness(8,0,-6,0);DockPanel.SetDock(other,Dock.Right);line.Children.Add(other);
   var plan=PlanName(S(AccountDetail(provider,S(SelectedAccount(provider),"name")),"plan"));var on=Across(Symbol("check",13,Tone("Good")),Muted($" Conectado ao {name}"+(plan==""?"":" "+plan),12.5));
   line.Children.Add(Stack(OneLine(Label(AccountTitle(provider,SelectedAccount(provider)),14,true)),on));row.Children.Add(Card(line,"Surface",13,12));
  }else if(state=="missing"){
   var words=Muted($"Para entrar no {name}, instale o {accountPlaces[provider].Program} neste computador.",13);words.Margin=new Thickness(0,0,0,10);
   row.Children.Add(Card(Stack(words,ActionButton("Ver como instalar","arrow",()=>{OpenAccountPlace(accountPlaces[provider].Install);return Task.CompletedTask;})),"Surface",15,12));
  }else{
   var enter=Button("Continuar com "+name,()=>{var account=SelectedAccount(provider);return BeginLogin(provider,state=="out"&&True(account,"manageable")?S(account,"name"):"");});
   enter.Content=WithIcon(ProviderIcon(provider),"Continuar com "+name,Tone("Ink"),14);row.Children.Add(LoginWide(enter,46));
  }
  if(loginProblems.GetValueOrDefault(provider) is {Length:>0} problem){var text=Label(problem,13);text.Foreground=Tone("Warn");text.Margin=new Thickness(2,8,0,0);AutomationProperties.SetLiveSetting(text,AutomationLiveSetting.Polite);row.Children.Add(text);}
  return row;
 }
 Border LoginSteps(string provider,JsonNode job)
 {
  string name=ProviderName(provider),address=S(job,"url"),code=S(job,"userCode");var body=Stack(WithIcon(ProviderIcon(provider),"Entrar no "+name,Tone("Ink"),14));
  var text=Muted(address==""?"Preparando o login…":code!=""?"Copie o código e cole na página que vai abrir.":"Termine o login no navegador. Se ele não abriu, use o botão.",13.5);text.Margin=new Thickness(0,10,0,12);AutomationProperties.SetLiveSetting(text,AutomationLiveSetting.Polite);body.Children.Add(text);
  if(code!=""){var shown=ReadableText(code);shown.FontSize=22;shown.FontWeight=FontWeights.SemiBold;shown.IsTabStop=true;shown.Margin=new Thickness(-2,0,0,14);AutomationProperties.SetName(shown,"Código de login");body.Children.Add(shown);}
  var actions=new WrapPanel();
  if(address!=""){
   var open=Button(code!=""?"Copiar e abrir a página":"Abrir a página de login",()=>{if(code!=""&&!Smoke)Clipboard.SetText(code);OpenAccountPlace(address);return Task.CompletedTask;},true);open.Margin=new Thickness(0,0,8,0);actions.Children.Add(open);
  }
  var stop=Button("Cancelar",()=>StopLogin(provider));AutomationProperties.SetName(stop,"Cancelar o login do "+name);stop.Margin=new Thickness(0);actions.Children.Add(stop);body.Children.Add(actions);
  if(True(job,"needsCode")){
   var label=Label("Se a página mostrar um código, cole aqui",13);label.Margin=new Thickness(0,18,0,6);var line=new DockPanel();
   var field=new TextBox{Text=loginCodes.GetValueOrDefault(provider,""),MinHeight=38,Margin=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center};AutomationProperties.SetName(field,"Código do "+name);
   async Task Send(){loginProblems.Remove(provider);try{accountData=await ManageAccount(new{action="input",provider,loginId=S(job,"id"),code=field.Text});}catch(System.IO.IOException e){loginProblems[provider]=e.Message;}PaintLogin();}
   var confirm=Button("Confirmar",Send);confirm.Margin=new Thickness(8,0,0,0);confirm.Tag=(Action)(()=>confirm.IsEnabled=field.Text.Trim()!="");confirm.IsEnabled=field.Text.Trim()!="";DockPanel.SetDock(confirm,Dock.Right);line.Children.Add(confirm);line.Children.Add(field);
   field.TextChanged+=(_,_)=>{loginCodes[provider]=field.Text;confirm.IsEnabled=field.Text.Trim()!="";};field.KeyDown+=async(_,e)=>{if(e.Key!=Key.Enter||field.Text.Trim()=="")return;e.Handled=true;await Run(Send);};
   body.Children.Add(label);body.Children.Add(line);
  }
  return Card(body,"Surface",18,12);
 }
 async Task BeginLogin(string provider,string name="")
 {
  loginProblems.Remove(provider);loginCodes.Remove(provider);
  try{accountData=await ManageAccount(name==""?new{action="add",provider}:new{action="login",provider,name});}
  catch(System.IO.IOException e){loginProblems[provider]=e.Message;PaintLogin();return;}
  var id=S(Rows(accountData,"logins").FirstOrDefault(l=>S(l,"provider")==provider),"id");PaintLogin();FollowLogin(provider,id);
 }
 async Task StopLogin(string provider)
 {
  if(LoginJob(provider) is not {} job)return;accountData=await ManageAccount(new{action="cancel",provider,loginId=S(job,"id")});
 }
 // Waits for the person to come back from the browser, also with another page open.
 async void FollowLogin(string provider,string id)
 {
  string shown="";int lost=0;
  while(true){
   var job=Rows(accountData,"logins").FirstOrDefault(l=>S(l,"id")==id);string state=S(job,"state");
   if(state!="pending"){
    if(state=="error")loginProblems[provider]=AccountError(S(job,"error"));
    await LoadAccountDetails();if(state!="complete")return;
    _=RefreshAgentQuota(true);if(!IsActive&&!Smoke)Attention.Flash(this);status.Text=$"Login feito no {ProviderName(provider)}.";return;
   }
   var now=job!.ToJsonString();if(now!=shown){shown=now;PaintLogin();}
   await Task.Delay(Smoke?60:800);
   try{accountData=await api.Call("/api/accounts");lost=0;}
   catch(Exception e)when(e is System.IO.IOException or System.Net.Http.HttpRequestException or OperationCanceledException){if(++lost<20)continue;loginProblems[provider]="O serviço local parou de responder. Abra o Alvis de novo.";PaintLogin();return;}
  }
 }
}
