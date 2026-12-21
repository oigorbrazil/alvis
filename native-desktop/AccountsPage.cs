using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
// The logins of Configurações → Provedores de IA, each one as its provider describes it. The password and the tokens stay with the provider's own program.
public partial class MainWindow
{
 // accountData is the list and the logins in progress; accountDetails, what each login says about itself.
 JsonNode? accountData,accountDetails;string accountWent="",accountProblem="";
 static readonly Dictionary<string,(string Program,string Install,string Security)> accountPlaces=new(){
  ["claude"]=("Claude Code","https://claude.com/claude-code","https://claude.ai/settings/account"),
  ["codex"]=("Codex","https://developers.openai.com/codex","https://chatgpt.com/#settings/Security"),
  ["agy"]=("Antigravity","https://antigravity.google","https://myaccount.google.com/security")};
 // Antigravity keeps one login of its own, made in its CLI: the Alvis reads it and adds no other accounts.
 static bool OwnLogin(string provider)=>provider=="agy";
 IEnumerable<JsonNode> AccountRows(string provider)=>Rows(accountData?["accounts"]?["providers"],provider);
 JsonNode? SelectedAccount(string provider)=>AccountRows(provider).FirstOrDefault(a=>True(a,"selected"))??AccountRows(provider).FirstOrDefault();
 JsonNode? AccountDetail(string provider,string name)=>accountDetails?[provider]?[name];
 string AccountState(string provider)=>S(AccountDetail(provider,S(SelectedAccount(provider),"name")),"state");
 string AccountTitle(string provider,JsonNode? account)
 {
  var detail=AccountDetail(provider,S(account,"name"));return S(detail,"email") is {Length:>0} email?email:S(account,"email") is {Length:>0} kept?kept:S(account,"name")=="default"?"Login do "+accountPlaces[provider].Program:S(account,"name");
 }
 static string PlanName(string plan)=>plan.ToLowerInvariant() switch{
  ""=>"","free"=>"Gratuito","edu"=>"Educação",var max when max.Contains("max_20x")=>"Max 20x",var max when max.Contains("max_5x")=>"Max 5x",
  var other=>string.Join(" ",other.Split('_',StringSplitOptions.RemoveEmptyEntries).Select(word=>char.ToUpperInvariant(word[0])+word[1..]))};
 static string AccountError(string code)=>code switch{
  "login-failed"=>"O login não foi concluído. Tente de novo.","login-timeout"=>"O login passou de 10 minutos. Tente de novo.","login-busy"=>"Já existe um login deste provedor em andamento.",
  "invalid-code"=>"O provedor não aceitou esse código. Copie de novo na página.","login-not-pending"=>"Este login já terminou.","account-not-ready"=>"Esta conta precisa entrar de novo antes de ser usada.",
  "linked-account" or "system-account"=>"Esta conta é administrada pelo programa do provedor.","busy"=>"Outra mudança de conta está em andamento. Tente de novo.",
  "account-update-failed" or "account-changed" or "invalid-request" or "invalid-action"=>"Não foi possível atualizar a conta. Tente de novo.",_=>code};
 async Task<JsonNode> ManageAccount(object request)
 {
  try{return await api.Call("/api/accounts/manage",request);}catch(IOException e){throw new IOException(AccountError(e.Message));}
 }
 void OpenAccountPlace(string address)
 {
  if(!Uri.TryCreate(address,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.IsLoopback)throw new IOException("O provedor enviou um endereço inválido.");
  accountWent=address;if(!Smoke)Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true})?.Dispose();
 }

 async Task Accounts()
 {
  await Task.WhenAll(LoadOpus(),LoadActivity());PaintAccounts();_=RefreshOpus();
 }
 async Task ShowAccountQuota(){await RefreshAgentQuota();PaintAccounts();}
 // Each provider's program takes a second or two to answer, so the page opens first.
 async Task LoadAccountDetails(bool force=false)
 {
  try{var read=await ManageAccount(new{action="details",force});accountData=read;accountDetails=read["details"];accountProblem="";}
  catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException){accountProblem="Não foi possível ler os dados das contas. Use Atualizar para tentar de novo.";}
  PaintAccounts();PaintLogin();
 }
 void PaintAccounts()
 {
  if(route!="Configurações"||agentSettingsOpen||settingsDetail is null)return;
  double place=(settingsDetail.Content as ScrollViewer)?.VerticalOffset??0;
  if(settingsSection=="accounts"){
   SettingsPage("Conta","Seu perfil, sua atividade e seus aparelhos.",AccountPage(),IconButton("refresh","Atualizar conta",async()=>{await LoadActivity();await RefreshOpus();}));
  }else if(settingsSection=="providers"&&accountData is not null)PaintProviders();
  else return;
  if(place>0&&settingsDetail.Content is ScrollViewer view)view.ScrollToVerticalOffset(place);
 }
 Border AccountSection(string provider)
 {
  string name=ProviderName(provider),program=accountPlaces[provider].Program;var account=SelectedAccount(provider);string key=S(account,"name");var detail=AccountDetail(provider,key);string state=S(detail,"state");
  var body=new StackPanel();
  if(state is "out" or "missing"){
   var why=Label(state=="missing"?$"O {program} não está instalado neste computador.":key=="default"?$"Você ainda não entrou no {name} neste computador.":"O login desta conta terminou.",14);why.Margin=new Thickness(0,0,0,12);body.Children.Add(why);
   if(state=="missing")body.Children.Add(ActionButton("Ver como instalar","arrow",()=>{OpenAccountPlace(accountPlaces[provider].Install);return Task.CompletedTask;}));
   else if(OwnLogin(provider)){var how=Muted("Para entrar, rode agy login em um terminal e depois use Atualizar.",13);body.Children.Add(how);}
   else{var enter=Button("Continuar com "+name,()=>OpenLogin(provider,True(account,"manageable")?key:""),true);body.Children.Add(enter);}
  }else{
   var head=new DockPanel{Margin=new Thickness(0,0,0,12)};
   if(True(account,"manageable")){var more=AccountMore(provider,account!);DockPanel.SetDock(more,Dock.Right);head.Children.Add(more);}
   var title=OneLine(Label(AccountTitle(provider,account),16,true));title.ToolTip=title.Text;head.Children.Add(Stack(title,Muted(key=="default"?$"Login do {program} neste computador":"Conta adicionada no Alvis",12.5)));body.Children.Add(head);
   if(detail is null)body.Children.Add(Muted(accountProblem==""?"Lendo os dados da conta…":"Dados da conta indisponíveis.",13));
   else if(state=="unknown")body.Children.Add(Muted($"O {program} não respondeu. Use Atualizar para tentar de novo.",13));
   else{
    AccountFact(body,"Nome",S(detail,"name"));AccountFact(body,"Plano",PlanName(S(detail,"plan")));AccountFact(body,"Modelos",S(detail,"models"));AccountFact(body,"Organização",S(detail,"organization"));
    AccountFact(body,"Login feito em",S(detail,"since") is {Length:>0} since?DateLabel(since,true):"");AccountFact(body,"Login válido até",S(detail,"until") is {Length:>0} until?DateLabel(until,true):"");
    AccountFact(body,"Assinatura paga até",S(detail,"paidUntil") is {Length:>0} paid?DateLabel(paid):"");AccountFact(body,provider=="claude"?"ID da organização":"ID da conta",S(detail,"id"),true);
   }
   var links=new StackPanel{Margin=new Thickness(0,12,0,0)};
   links.Children.Add(LinkRow("gauge","Cota restante",AccountQuota(provider,account),()=>OpenAppSettings("limits","Cota restante")));
   links.Children.Add(LinkRow("shield","Aparelhos e verificação em duas etapas",$"Abre o site do {provider switch{"claude"=>"Claude","agy"=>"Google",_=>"ChatGPT"}}, onde você vê e encerra cada sessão.",()=>{OpenAccountPlace(accountPlaces[provider].Security);return Task.CompletedTask;}));
   if(provider=="claude")links.Children.Add(LinkRow("file","Plano e cobrança","Abre o site do Claude.",()=>{OpenAccountPlace("https://claude.ai/settings/billing");return Task.CompletedTask;}));
   body.Children.Add(links);
  }
  var others=AccountRows(provider).Where(a=>S(a,"name")!=key&&(S(a,"name")!="default"||S(AccountDetail(provider,"default"),"state") is not("out" or "missing"))).ToList();
  if(others.Count>0){
   var heading=Label("Outras contas",13.5,true);heading.Margin=new Thickness(0,18,0,2);body.Children.Add(heading);
   foreach(var other in others)body.Children.Add(OtherAccount(provider,other));
  }
  if(state is not("out" or "missing")&&!OwnLogin(provider)){var add=ActionButton("Entrar em outra conta","plus",()=>OpenLogin(provider));AutomationProperties.SetName(add,"Entrar em outra conta do "+name);add.Margin=new Thickness(0,14,0,0);body.Children.Add(add);}
  return Section(name,state=="in"?"As próximas execuções usam esta conta.":"Login neste computador.",body,ProviderIcon(provider));
 }
 void AccountFact(StackPanel body,string name,string value,bool copies=false)
 {
  if(value=="")return;var line=new DockPanel{MinHeight=32};var label=Muted(name,13);label.Width=170;DockPanel.SetDock(label,Dock.Left);line.Children.Add(label);
  if(copies){var copy=IconButton("copy","Copiar "+name,()=>{if(!Smoke)Clipboard.SetText(value);status.Text=name+" copiado.";return Task.CompletedTask;},28);DockPanel.SetDock(copy,Dock.Right);line.Children.Add(copy);}
  var text=OneLine(Label(value,13.5));text.ToolTip=value;line.Children.Add(text);body.Children.Add(line);
 }
 string AccountQuota(string provider,JsonNode? account)
 {
  if(S(account,"name")!="default"){
   var read=account?["quota"];var renews=S(read,"resetsAt");
   if(True(read,"stale")||!double.TryParse(S(read,"usedPercent"),System.Globalization.CultureInfo.InvariantCulture,out var used)||!double.IsFinite(used)||used<0||used>100||
      (renews!=""&&(!DateTimeOffset.TryParse(renews,out var resetAt)||resetAt<=DateTimeOffset.UtcNow)))return "Sem leitura atual";
   return Percent(100-used)+(renews!=""?" · renova em "+DateLabel(renews,true):"");
  }
  var windows=Rows(agentQuota?["providers"]?[provider],"windows").Where(w=>w["remainingPercent"] is not null).Select(w=>$"{S(w,"label")}: {Percent(w["remainingPercent"])}").ToList();
  return windows.Count>0?string.Join(" · ",windows):"Sem leitura agora.";
 }
 DockPanel OtherAccount(string provider,JsonNode account)
 {
  string key=S(account,"name"),title=AccountTitle(provider,account);var detail=AccountDetail(provider,key);bool gone=S(detail,"state")=="out";
  var line=new DockPanel{Margin=new Thickness(0,10,0,0)};var side=Across();DockPanel.SetDock(side,Dock.Right);line.Children.Add(side);
  if(gone&&True(account,"manageable"))side.Children.Add(Act("Entrar",()=>OpenLogin(provider,key)));
  else if(!gone)side.Children.Add(Act("Usar",async()=>{accountData=await ManageAccount(new{action="select",provider,name=key});Told("Conta em uso: "+title+".");PaintAccounts();}));
  if(True(account,"manageable"))side.Children.Add(AccountMore(provider,account));
  string about=string.Join(" · ",new[]{gone?"Sem login":PlanName(S(detail,"plan")),key=="default"?"Login do "+accountPlaces[provider].Program:""}.Where(p=>p!=""));
  var words=Stack(OneLine(Label(title,13.5)));if(about!="")words.Children.Add(Muted(about,12));words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);return line;
  Button Act(string text,Func<Task> go){var button=Button(text,go);button.Padding=new Thickness(13,5,13,5);button.Margin=new Thickness(8,0,4,0);AutomationProperties.SetName(button,text+" "+title);return button;}
 }
 Button AccountMore(string provider,JsonNode account)
 {
  string key=S(account,"name"),title=AccountTitle(provider,account);var more=IconButton("more","Ações de "+title,()=>Task.CompletedTask,30);
  more.Click+=(_,_)=>{
   var menu=new ContextMenu{PlacementTarget=more};menu.Items.Add(Choice("Entrar novamente","refresh",()=>OpenLogin(provider,key),Run));
   menu.Items.Add(Choice("Remover do Alvis","trash",async()=>{if(InApp.Show(this,$"Remover {title} do Alvis? A conta no site do provedor não muda.","Remover conta",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;accountData=await ManageAccount(new{action="remove",provider,name=key,deleteData=false});PaintAccounts();},Run));menu.IsOpen=true;
  };return more;
 }
 static void OpenExternal(string value){if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&!uri.IsLoopback)Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});}
}
