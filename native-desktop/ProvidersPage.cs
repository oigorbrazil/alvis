using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
// Configurações → Provedores de IA: who new agents start with, who is connected and the version of each program.
// The login itself is in AccountsPage.cs.
public partial class MainWindow
{
 JsonNode? providerPrograms;string providerDetail="";bool followingUpdates;
 JsonNode? ProviderProgram(string key)=>providerPrograms?["programs"]?[key];
 // Nobody chose yet: a new agent goes on with the provider of the last one that worked.
 string NewAgentProvider()
 {
  if(S(catalog,"newProvider") is {Length:>0} chosen&&providerKeys.Contains(chosen))return chosen;
  var last=Rows(catalog,"bots").OrderByDescending(b=>Moment(S(b,"latest_updated"))??DateTimeOffset.MinValue).FirstOrDefault();return last is null?"claude":S(last,"provider");
 }
 async Task ProvidersPage(string option)
 {
  providerDetail=providerKeys.FirstOrDefault(key=>ProviderName(key)==option)??"";
  accountData=await api.Call("/api/accounts");PaintAccounts();_=LoadAccountDetails();_=ShowAccountQuota();_=LoadPrograms();
 }
 // The newest version comes from the internet, so the page never waits for it.
 async Task LoadPrograms(bool force=false)
 {
  try{providerPrograms=await Workspace("provider-programs",new{force});}catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){}
  PaintAccounts();_=FollowUpdates();
 }
 bool Updating(string key)=>True(ProviderProgram(key),"updating");
 async Task FollowUpdates()
 {
  if(followingUpdates)return;followingUpdates=true;
  try{
   while(providerKeys.Any(Updating)&&IsLoaded){
    var before=providerKeys.Where(Updating).ToList();await Task.Delay(Smoke?100:2000);
    try{providerPrograms=await Workspace("provider-programs");}catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){break;}
    foreach(var key in before.Where(key=>!Updating(key)))status.Text=S(ProviderProgram(key),"problem") is {Length:>0} problem?$"{accountPlaces[key].Program}: {problem}":$"{accountPlaces[key].Program} atualizado para a versão {S(ProviderProgram(key),"installed")}.";
    PaintAccounts();
   }
  }finally{followingUpdates=false;}
 }
 async Task UpdateProviders(IEnumerable<string> keys)
 {
  foreach(var key in keys.ToList())providerPrograms=await Workspace("update-provider",new{provider=key});
  PaintAccounts();_=FollowUpdates();
 }
 void PaintProviders()
 {
  var content=new StackPanel();
  if(accountProblem!=""){var problem=Label(accountProblem,13);problem.Foreground=Tone("Warn");problem.Margin=new Thickness(0,0,0,16);AutomationProperties.SetLiveSetting(problem,AutomationLiveSetting.Polite);content.Children.Add(problem);}
  var refresh=IconButton("refresh","Atualizar provedores",async()=>{
   if(providerKeys.Any(p=>S(SelectedAccount(p),"name") is not("" or "default")))try{await api.Call("/api/usage");}catch(IOException){}
   await LoadAccountDetails(true);await RefreshAgentQuota(true);await LoadPrograms(true);});
  refresh.ToolTip="Ler de novo";
  if(providerDetail!=""){
   var back=ActionButton("Todos os provedores","back",()=>ShowProvider(""));back.Margin=new Thickness(0,0,0,16);content.Children.Add(back);
   content.Children.Add(AccountSection(providerDetail));if(ProgramSection(providerDetail) is {} program)content.Children.Add(program);
   SettingsPage("Provedores de IA","Conta, cota e programa deste provedor.",content,refresh);return;
  }
  var first=SettingLine("Provedor padrão","Os novos agentes começam com ele.",SavedChoice("Provedor padrão",[..providerKeys.Select(key=>(key,ProviderName(key)))],NewAgentProvider(),async value=>{await Workspace("limits",new{new_provider=value});if(catalog is JsonObject known)known["newProvider"]=value;}));
  first.BorderThickness=new Thickness(0);first.Padding=new Thickness(10,6,10,6);var card=Card(first,"Pane",6,14);card.Margin=new Thickness(0,0,0,28);content.Children.Add(card);
  bool Away(string key)=>AccountState(key) is "out" or "missing";
  var offers=providerKeys.Where(key=>True(ProviderProgram(key),"offers")&&!Updating(key)).ToList();var add=ActionButton("Adicionar provedor","plus",()=>OpenLogin());add.Margin=new Thickness(0);var side=Across(add);
  if(offers.Count>1){var all=Button("Atualizar todos",()=>UpdateProviders(offers));all.Margin=new Thickness(0,0,8,0);side.Children.Insert(0,all);}
  content.Children.Add(StorageBlock("Conectados",side,ProviderRows(providerKeys.Where(key=>!Away(key)),"Nenhum provedor conectado.")));
  var others=providerKeys.Where(Away).Where(key=>key!="agy"||AccountState(key)!="missing").ToList();if(others.Count>0)content.Children.Add(StorageBlock("Outros provedores",null,ProviderRows(others,"")));
  SettingsPage("Provedores de IA","As contas que os seus agentes usam.",content,refresh);
 }
 Task ShowProvider(string key)
 {
  providerDetail=key;PaintProviders();return Task.CompletedTask;
 }
 StackPanel ProviderRows(IEnumerable<string> keys,string none)
 {
  var rows=new StackPanel();foreach(var key in keys)rows.Children.Add(Lined(rows,ProviderRow(key),new Thickness(0,3,0,3)));
  if(rows.Children.Count==0)rows.Children.Add(StorageNote(none));return rows;
 }
 Button ProviderRow(string key)
 {
  var account=SelectedAccount(key);var detail=AccountDetail(key,S(account,"name"));string name=ProviderName(key),state=S(detail,"state"),plan=state=="in"?PlanName(S(detail,"plan")):"";
  int more=AccountRows(key).Count(a=>S(AccountDetail(key,S(a,"name")),"state")=="in")-1;
  var about=state switch{
   "in"=>AccountTitle(key,account)+(more>0?$" e mais {Counted(more,"conta","contas")}":""),"out"=>"Desconectado","missing"=>"Não instalado","unknown"=>$"O {accountPlaces[key].Program} não respondeu",
   _=>accountProblem==""?"Verificando…":"Indisponível"};
  var line=new DockPanel{MinHeight=48};var mark=Symbol(ProviderIcon(key),22);mark.Margin=new Thickness(2,0,14,0);DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
  var arrow=Symbol("chevron",14);arrow.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(arrow,Dock.Right);line.Children.Add(arrow);
  string news=Updating(key)?"Atualizando…":True(ProviderProgram(key),"offers")?"Atualização disponível":"";
  if(news!=""){var badge=Pill(news);((TextBlock)badge.Child).Foreground=Tone(Updating(key)?"Muted":"Warn");badge.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(badge,Dock.Right);line.Children.Add(badge);}
  var words=Stack(OneLine(Label(plan==""?name:name+" · "+plan,14,true)),OneLine(Muted(about,12.5)));words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
  var row=Plain(line,name,()=>ShowProvider(key));row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Padding=new Thickness(10,4,10,4);
  AutomationProperties.SetHelpText(row,string.Join(" · ",new[]{about,plan,news}.Where(t=>t!="")));return row;
 }
 // The program that does the work: its version here, the newest one and who depends on it.
 Border? ProgramSection(string key)
 {
  var found=ProviderProgram(key);string here=S(found,"installed"),program=accountPlaces[key].Program;if(here=="")return null;
  bool offers=True(found,"offers");int users=Rows(catalog,"bots").Count(b=>S(b,"provider")==key);
  string version=offers?$"Versão {here} · {S(found,"newest")} disponível":S(found,"newest")==""?"Versão "+here:$"Versão {here} · é a mais recente";
  Button? go=offers||Updating(key)?Button(Updating(key)?"Atualizando…":"Atualizar",()=>UpdateProviders([key]),!Updating(key)):null;if(go is not null){go.IsEnabled=!Updating(key);AutomationProperties.SetName(go,"Atualizar o "+program);}
  var line=SettingLine(program,version,go??(FrameworkElement)new Border(),S(found,"problem"));line.BorderThickness=new Thickness(0);line.Padding=new Thickness(0);
  var uses=Muted(users==0?"Nenhum agente deste perfil usa.":$"Usado por {Counted(users,"agente","agentes")} deste perfil.",13);uses.Margin=new Thickness(0,8,0,0);return Section("Programa","O que roda neste computador para o "+ProviderName(key)+" trabalhar.",Stack(line,uses));
 }
}
