using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // What each login says about itself, a code from the browser, an account that waits for the phone, and nobody signed in. No provider is contacted.
 async Task ExerciseAccounts()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Select(b=>b.Text).Concat(Descendants<TextBox>(view).Select(b=>b.Text)));
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+lastActionError+" "+accountProblem+" "+Seen(settingsDetail)+" | "+Seen(loginRows));await Settle();}
  Button? Named(string name,DependencyObject? view)=>view is null?null:Descendants<Button>(view).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  async Task Press(string name,bool login=false){DependencyObject? View()=>login?loginLayer:settingsDetail;await Until(()=>operations==0&&Named(name,View()) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name,View())!);await Until(()=>operations==0,"A ação não terminou: "+name);}

  var extra=System.Text.Json.Nodes.JsonNode.Parse("""{"name":"extra","quota":{"usedPercent":35}}""")!;
  Check(AccountQuota("codex",extra).Contains("65%"),"A cota deve mostrar o percentual restante.");
  extra["quota"]!["stale"]=true;
  Check(AccountQuota("codex",extra)=="Sem leitura atual","A cota antiga apareceu como atual.");
  await OpenAppSettings("accounts");await Settle();
  Check(!Seen(settingsDetail).Contains("Login do Claude")&&Named("Adicionar provedor",settingsDetail) is null,"A conta do Alvis misturou os provedores.");
  await OpenAppSettings("providers");await Until(()=>Seen(settingsDetail).Contains("claude@example.com")&&Seen(settingsDetail).Contains("trabalho@example.com"),"A lista não mostrou os logins ativos.");
  foreach(var part in new[]{"Provedores de IA","Max 5x","Plus","Conectados","Provedor padrão","Antigravity · Google · cota semanal"})Check(Seen(settingsDetail).Contains(part),"Falta na lista: "+part);
  Check(!Seen(settingsDetail).Contains("org-de-teste"),"A lista deve omitir os detalhes da organização.");await Screenshot("--account-screenshot");
  await Press("Adicionar provedor");Check(LoginOpen,"O seletor dos provedores não abriu.");await Press("Continuar",true);
  await Press("Codex");
  foreach(var part in new[]{"trabalho@example.com","Pessoa de Teste","Plus","Assinatura paga até",DateLabel("2027-01-08T12:00:00+00:00"),"Login feito em"})Check(Seen(settingsDetail).Contains(part),"Falta no Codex: "+part);
  Check(!Seen(settingsDetail).Contains("Outras contas"),"O login vazio do Codex não precisa aparecer.");await Screenshot("--account-codex-screenshot");
  // Antigravity: the login of its own CLI, its plan and its models, without other accounts.
  await Press("Todos os provedores");await Press("Antigravity");
  foreach(var part in new[]{"Login do Antigravity neste computador","Google · cota semanal","Gemini Helium, Gemini Hydrogen","Cota restante","Semanal: 96%"})Check(Seen(settingsDetail).Contains(part),"Falta no Antigravity: "+part);
  Check(Named("Entrar em outra conta do Antigravity",settingsDetail) is null,"O Antigravity não adiciona outras contas pelo Alvis.");await Screenshot("--account-antigravity-screenshot");
  await Press("Todos os provedores");await Press("Claude");
  foreach(var part in new[]{"Login do Claude Code neste computador","claude@example.com","Max 5x","ID da organização","org-de-teste","Cota restante","Aparelhos e verificação em duas etapas"})Check(Seen(settingsDetail).Contains(part),"Falta no Claude: "+part);
  Check(!Seen(settingsDetail).Contains("token")&&!Seen(settingsDetail).Contains("trabalho@example.com"),"Detalhes indevidos na conta.");
  await Press("Aparelhos e verificação em duas etapas");Check(accountWent=="https://claude.ai/settings/account","A página de aparelhos não abriria: "+accountWent);

  // Claude: the page of the provider gives a code. A wrong one explains itself and the person tries again.
  await Press("Entrar em outra conta do Claude");Check(LoginOpen,"A tela de login não abriu.");await Until(()=>Named("Abrir a página de login",loginLayer) is not null,"O endereço do login não chegou.");
  TextBox Code()=>Descendants<TextBox>(loginLayer).Single(b=>AutomationProperties.GetName(b)=="Código do Claude");
  await Press("Abrir a página de login",true);Check(accountWent.StartsWith("https://claude.ai/oauth/authorize"),"O login não abriria no navegador: "+accountWent);Check(Named("Confirmar",loginLayer) is null,"Confirmar deve esperar o código.");
  Code().Text="codigo-errado";await Settle();await Screenshot("--login-code-screenshot");await Press("Confirmar",true);await Until(()=>Seen(loginRows).Contains("O login não foi concluído"),"O código errado não foi explicado.");
  await Press("Entrar em outra conta do Claude",true);await Until(()=>Descendants<TextBox>(loginLayer).Any(),"O novo login não começou.");Check(!Seen(loginRows).Contains("não foi concluído")&&Code().Text=="","O novo login guardou o erro anterior.");
  Code().Text="codigo-certo";await Settle();await Press("Confirmar",true);await Until(()=>LoginJob("claude") is null&&Seen(loginRows).Contains("nova-claude@example.com"),"A conta nova do Claude não entrou.");
  // Codex: the code goes from here to the page.
  await Press("Entrar em outra conta do Codex",true);await Until(()=>Seen(loginRows).Contains("ABCD-12345"),"O código do Codex não apareceu.");await Screenshot("--login-screenshot");
  await Press("Copiar e abrir a página",true);Check(accountWent=="https://auth.openai.com/codex/device","A página do Codex não abriria: "+accountWent);
  await Press("Cancelar o login do Codex",true);await Until(()=>LoginJob("codex") is null&&Named("Entrar em outra conta do Codex",loginLayer) is not null,"O login do Codex não foi cancelado.");
  OpenSearch();Check(!SearchOpen,"A busca não deve abrir sobre o login.");
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=700;await Until(()=>Math.Abs(ActualWidth-700)<2,"A janela não ficou estreita.");await Task.Delay(120);await Screenshot("--login-narrow-screenshot");Width=wide;MinWidth=least;await Until(()=>Math.Abs(ActualWidth-wide)<2,"A janela não voltou ao tamanho.");
  await Press("Continuar",true);Check(!LoginOpen,"A tela de login não fechou.");await Until(()=>S(SelectedAccount("claude"),"name")=="conta-1"&&Seen(settingsDetail).Contains("nova-claude@example.com"),"A conta nova não ficou em uso.");
  Check(Seen(settingsDetail).Contains("Outras contas"),"A conta anterior sumiu.");await Screenshot("--account-others-screenshot");await Press("Usar claude@example.com");await Until(()=>S(SelectedAccount("claude"),"name")=="default","A conta anterior não voltou ao uso.");

  // Nobody signed in: the app offers the screen once, and leaves it in Provedores de IA after that.
  await api.Call("/api/native-test/login",new{nobody=true});accountDetails=null;await LoadAccountDetails(true);await Settle();Check(Named("Continuar com Claude",settingsDetail) is not null,"Conta não convida a entrar.");
  await OfferLogin();await Until(()=>LoginOpen&&Named("Continuar com Claude",loginLayer) is not null&&Named("Continuar com Codex",loginLayer) is not null&&Named("Continuar",loginLayer) is null,"O aplicativo não ofereceu o login: "+Seen(loginRows));await Task.Delay(200);await Screenshot("--login-first-screenshot");
  await Press("Agora não",true);Check(!LoginOpen&&Prefers("login-skip"),"A recusa não foi guardada.");await OfferLogin();Check(!LoginOpen,"O login foi oferecido outra vez.");behavior.Remove("login-skip");
  await api.Call("/api/native-test/login",new{nobody=false});await LoadAccountDetails(true);await CloseAppSettings();
 }
}
