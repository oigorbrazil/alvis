using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 async Task Accounts()
 {
  var data=await api.Call("/api/accounts");var content=new StackPanel();var usage=new StackPanel();
  var refresh=ActionButton("Consultar consumo","refresh",async()=>{var reading=(await api.Call("/api/usage"))["value"];usage.Children.Clear();foreach(var providerName in new[]{"codex","claude"}){var rows=new StackPanel();if(reading?["providers"]?[providerName]?["windows"] is JsonObject windows){foreach(var entry in windows)rows.Children.Add(ItemDivider(Stack(Label(entry.Key,14,true),Muted(S(entry.Value,"usedPercent")+"% usado · reinicia "+DateLabel(S(entry.Value,"resetsAt"),true)))));}else rows.Children.Add(Muted("A leitura de consumo não está disponível para esta conta."));usage.Children.Add(Section(providerName=="codex"?"Codex":"Claude","Consumo informado pelo provedor.",rows));}});
  foreach(var providerName in new[]{"codex","claude"}) {
   var rows=new StackPanel();var accounts=Rows(data["accounts"]?["providers"],providerName).ToList();
   foreach(var account in accounts) {
    var key=S(account,"name");bool selected=True(account,"selected"),manageable=True(account,"manageable");
    var title=new DockPanel();if(selected){var badge=Pill("Selecionada",true);DockPanel.SetDock(badge,Dock.Right);title.Children.Add(badge);}title.Children.Add(Label(key=="default"?"Login da CLI":key,16,true));
    var description=Muted(S(account,"email")==""?key=="default"?"Usa o login atual do provedor neste computador.":"Conta cadastrada no Opus Agent.":S(account,"email"));description.Margin=new Thickness(0,6,0,12);
    var use=Button(selected?"Conta em uso":"Usar conta",async()=>{await api.Call("/api/accounts/manage",new{action="select",provider=providerName,name=key});await Accounts();},!selected);use.IsEnabled=!selected&&S(account,"available")!="false";
    var actions=Row(use,Button("Priorizar",async()=>{var order=accounts.Select(a=>S(a,"name")).Where(n=>n!=key).Prepend(key).ToArray();await api.Call("/api/accounts/manage",new{action="order",provider=providerName,names=order});await Accounts();}));
    if(manageable){actions.Children.Add(Button("Entrar novamente",async()=>{await api.Call("/api/accounts/manage",new{action="login",provider=providerName,name=key});await Accounts();}));actions.Children.Add(IconButton("trash","Remover conta",async()=>{if(MessageBox.Show(this,"Remover esta conta do Opus Agent?","Remover conta",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes){await api.Call("/api/accounts/manage",new{action="remove",provider=providerName,name=key,deleteData=false});await Accounts();}}));}
    rows.Children.Add(ItemDivider(Stack(title,description,actions)));
   }
   if(accounts.Count==0){var empty=Muted("Nenhuma conta encontrada. Adicione uma conta para começar.");empty.Margin=new Thickness(0,0,0,14);rows.Children.Add(empty);}
   rows.Children.Add(ActionButton("Adicionar conta","plus",()=>Form("Adicionar conta",[new("name","Nome da conta")],async values=>{await api.Call("/api/accounts/manage",new{action="add",provider=providerName,name=values["name"]});await Accounts();})));
   content.Children.Add(Section(providerName=="codex"?"Codex":"Claude","As próximas execuções usam a conta selecionada.",rows,providerName=="codex"?"terminal":"sparkles"));
  }
  foreach(var login in Rows(data,"logins")) {
   var body=Stack(Pill(StateName(S(login,"state"))),Muted(S(login,"error")));if(S(login,"url")!="")body.Children.Add(ActionButton("Abrir autenticação","arrow",()=>{OpenExternal(S(login,"url"));return Task.CompletedTask;},true));
   if(S(login,"userCode")!="")body.Children.Add(ReadableText(S(login,"userCode")));
   if(True(login,"needsCode"))body.Children.Add(Button("Informar código",()=>Form("Código de autenticação",[new("code","Código recebido")],async values=>{await api.Call("/api/accounts/manage",new{action="input",provider=S(login,"provider"),loginId=S(login,"id"),code=values["code"]});await Accounts();})));
   if(S(login,"state")=="pending")body.Children.Add(Button("Cancelar autenticação",async()=>{await api.Call("/api/accounts/manage",new{action="cancel",provider=S(login,"provider"),loginId=S(login,"id")});await Accounts();}));
   content.Children.Add(Section("Autenticação · "+S(login,"provider"),"Conclua a entrada e atualize as contas para conferir o resultado.",body));
  }
  content.Children.Add(usage);SettingsPage("Contas e modelos","Gerencie os logins e o consumo. O modelo padrão é escolhido nas configurações de cada agente.",content,Row(refresh,IconButton("refresh","Atualizar contas",Accounts)));
 }
 static void OpenExternal(string value){if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&!uri.IsLoopback)Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});}
}
