using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // A service of the test on this computer: sign in, permissions, a change confirmed in the chat and the way out.
 async Task ExerciseConnectors()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Select(b=>b.Text).Concat(Descendants<TextBox>(view).Select(b=>b.Text)));
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+lastActionError);await Settle();}
  Button? Named(string name)=>Descendants<Button>(page).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  async Task Press(string name){await Until(()=>operations==0&&Named(name) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name)!);await Until(()=>operations==0,"A ação não terminou: "+name);}
  async Task Refused(string name){Named(name)!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));await Until(()=>operations==0,"A recusa não chegou: "+name);}
  void Write(string name,string text)=>Descendants<TextBox>(settingsDetail!).First(b=>AutomationProperties.GetName(b)==name).Text=text;
  ComboBox Pick(string name)=>Descendants<ComboBox>(settingsDetail!).First(b=>AutomationProperties.GetName(b)==name);
  async Task Choose(string name,int place){Pick(name).SelectedIndex=place;await Settle();await Until(()=>operations==0,"A permissão não foi guardada.");}
  string Value(string name)=>(Pick(name).SelectedItem as ComboBoxItem)?.Content?.ToString()??"";
  string address=Environment.GetEnvironmentVariable("OPUS_CONNECTOR_TEST")??throw new IOException("Falta o serviço do teste.");

  await OpenAppSettings("connectors");await Settle();var home=Seen(settingsDetail);
  foreach(var service in Rows(connectors,"services"))
   Check(ConnectorTile(service,36).Child is Border { Background:System.Windows.Media.ImageBrush },"Falta o ícone de "+S(service,"id"));
  foreach(var part in new[]{"Conectores","Em destaque","Notion","Canva","Anúncios da Meta","Produtividade","Gmail","Google Agenda","Ver tudo","Desenvolvimento"})Check(home.Contains(part),"Falta em Conectores: "+part);
  Check(Named("Conectar Gmail") is not null&&Named("Conectar Google Drive") is not null&&Named("Conectar Linear") is null,"As linhas não oferecem Conectar.");await Screenshot("--connectors-screenshot");
  await Press("Ver tudo em Produtividade");Check(Seen(settingsDetail).Contains("Todoist")&&!Seen(settingsDetail).Contains("Em destaque")&&Named("Reconectar Linear") is not null,"Ver tudo não mostrou a categoria.");await Screenshot("--connectors-all-screenshot");await Press("Voltar para Todos os conectores");
  Write("Buscar conector","anuncios");await Settle();Check(Seen(settingsDetail).Contains("Anúncios da Meta")&&!Seen(settingsDetail).Contains("Todoist"),"A busca não encontrou sem acento.");
  Write("Buscar conector","reun");await Settle();Check(Seen(settingsDetail).Contains("Calendly"),"A busca não olha a descrição.");await Screenshot("--connectors-search-screenshot");
  Write("Buscar conector","zzz");await Settle();Check(Seen(settingsDetail).Contains("Nenhum conector encontrado"),"A busca vazia não explica.");Write("Buscar conector","");await Settle();

  // What each kind of service asks for. Nothing is sent to them here.
  await Press("Abrir Notion");foreach(var part in new[]{"Como funciona","Sua senha não passa","mudanças esperam a sua confirmação"})Check(Seen(settingsDetail).Contains(part),"Falta na página do Notion: "+part);Check(Named("Conectar") is not null,"O Notion não pode ser conectado.");await Screenshot("--connector-new-screenshot");await Press("Voltar para Conectores");
  await Press("Conectar Gmail");Check(Seen(settingsDetail).Contains("O Google pede um cliente criado por você"),"O Gmail não mostra os passos.");await Press("Abrir Google Cloud");Check(connectorWent.StartsWith("https://console.cloud.google.com/"),"O Google Cloud não abriria.");await Screenshot("--connector-google-screenshot");
  await Refused("Conectar");Check(lastActionError?.Contains("Client ID")==true&&ConnectorLogin("gmail") is null,"O Gmail aceitou sem o cliente.");await Press("Voltar para Conectores");
  await Press("Ver conectores conectados");await Press("Abrir Linear");Check(Seen(settingsDetail).Contains("A conexão expirou")&&Named("Reconectar") is not null&&Named("Atualizar ações") is null,"A conexão expirada não explica.");await Screenshot("--connector-expired-screenshot");await Press("Voltar para Conectores");

  // A service by its address: the browser opens, the person signs in and the page updates by itself.
  await Press("Adicionar por endereço");Write("Nome","Planilha da equipe");Write("Endereço","http://exemplo.com/mcp");await Refused("Conectar");Check(lastActionError?.Contains("https://")==true&&connectorOpen==CustomConnector,"Um endereço sem proteção passou.");
  Write("Endereço",address);await Screenshot("--connector-address-screenshot");await Press("Conectar");string id="planilha-da-equipe";
  await Until(()=>S(ConnectorLogin(id),"state")=="waiting"&&connectorWent.Contains("/authorize?")&&Seen(settingsDetail).Contains("Conclua o login no navegador"),"O login não começou: "+ConnectorLogin(id)?.ToJsonString());await Screenshot("--connector-waiting-screenshot");
  await Press("Cancelar");Check(connectorOpen==""&&ConnectorMine(id) is null&&ConnectorLogin(id) is null,"Cancelar não encerrou o login.");
  await Press("Adicionar por endereço");Write("Nome","Planilha da equipe");Write("Endereço",address);connectorWent="";await Press("Conectar");await Until(()=>connectorWent!=""&&S(ConnectorLogin(id),"state")=="waiting","O segundo login não começou.");
  using(var browser=new HttpClient())Check((await browser.GetStringAsync(connectorWent)).Contains("Login concluído"),"A volta do navegador não foi aceita.");
  await Until(()=>ConnectorMine(id) is not null&&connectorLogins.Count==0&&Seen(settingsDetail).Contains("Permissões"),"O conector não ficou conectado: "+ConnectorLogin(id)?.ToJsonString());

  Check(Value("Permissão para consultar")=="Permitir"&&Value("Permissão para alterar")=="Perguntar antes"&&Value("Permissão de Buscar páginas")=="Permitir"&&Value("Permissão de Delete page")=="Perguntar antes","As permissões não começam seguras.");await Screenshot("--connector-screenshot");
  await Choose("Permissão de Delete page",2);await Choose("Permissão para consultar",1);Check(Value("Permissão de Buscar páginas")=="Perguntar antes"&&Value("Permissão de Delete page")=="Não permitir","A regra geral não vale para as ações.");await Choose("Permissão para consultar",0);
  var others=Descendants<CheckBox>(settingsDetail!).ToList();Check(others.Count>1&&others.All(b=>b.IsChecked==true),"Todos os agentes devem começar podendo usar.");others[^1].IsChecked=false;await Until(()=>operations==0,"Os agentes não foram guardados.");Check(Rows(ConnectorMine(id),"agents").Count()==others.Count-1,"A escolha de agentes não ficou.");
  others[^1].IsChecked=true;await Until(()=>operations==0,"Os agentes não foram guardados.");Check(!Rows(ConnectorMine(id),"agents").Any(),"Marcar todos não voltou a valer para todos.");
  await Press("Voltar para Conectores");await Press("Ver conectores conectados");Check(Seen(settingsDetail).Contains("Planilha da equipe")&&Seen(settingsDetail).Contains("Conectado · 2")&&!Seen(settingsDetail).Contains("Todoist"),"A aba Conectado está errada.");
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=760;await Press("Ver conectores disponíveis");await Screenshot("--connector-narrow-screenshot");Width=wide;MinWidth=least;await Settle();

  // The agent asks for a change: the confirmation is in the chat, with what would be sent.
  var bot=Rows(await Workspace("projects"),"bots").First(b=>!True(b,"voice")&&S(b,"id")!=mainAgent);await OpenAgent(bot);await NewAgentChat();prompt!.Text="Anote o plano :connector:";await Send();
  for(int i=0;i<300&&Named("Permitir") is null;i++){await RefreshChat();await Task.Delay(30);}await Settle();var card=Seen(page);
  Check(card.Contains("Posso usar Planilha da equipe para “Create page”?")&&card.Contains("Plano de maio")&&Named("Permitir sempre") is not null&&Named("Recusar") is not null,"A confirmação não aparece no chat.");await Screenshot("--connector-approval-screenshot");
  await InvokeNativeButton(Named("Permitir")!);await Until(()=>operations==0,"A confirmação não foi enviada.");await WaitForFakeTurn();
  Check(S(Rows(await Workspace("chat",new{chat}),"turns").Last(),"result")=="feito: create-page","A ação não chegou ao serviço.");
  await OpenAppSettings("connectors");await Press("Ver conectores conectados");await Press("Abrir Planilha da equipe");await Press("Atualizar ações");await Press("Desconectar");Check(connectorOpen==""&&ConnectorMine(id) is null,"Desconectar não funcionou.");
  await Navigate("Biblioteca");
 }
}
