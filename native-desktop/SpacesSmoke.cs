using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // A site asked for in writing with the AI that was chosen, opened inside the app, changed, undone and deleted.
 async Task ExerciseSpaces()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Select(b=>string.Concat(b.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text))+" "+(b.Inlines.Count==0?b.Text:"")));
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+lastActionError);}
  Button? Named(string name,DependencyObject? place=null)=>Descendants<Button>(place??page).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  async Task Press(string name,DependencyObject? place=null){await Until(()=>operations==0&&Named(name,place) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name,place)!);await Until(()=>operations==0,"A ação não terminou: "+name);await Settle();}
  TextBox Field(string name)=>Descendants<TextBox>(spaceLayer!).First(b=>AutomationProperties.GetName(b)==name);
  static MenuItem Entry(ItemsControl menu,string name)=>menu.Items.OfType<MenuItem>().First(i=>AutomationProperties.GetName(i)==name||i.Header?.ToString()==name);
  async Task Pick(ItemsControl menu,string name){Entry(menu,name).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Settle();await Until(()=>operations==0,"O menu não terminou: "+name);await Settle();}
  void Escape(UIElement place)=>place.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});
  Button Model()=>Named("Modelo do espaço")!;string Choice()=>AutomationProperties.GetHelpText(Model());
  async Task Finish(string id){for(int i=0;i<700&&S(Spaces.FirstOrDefault(s=>S(s,"id")==id),"state")!="";i++){await RefreshSpaces();await Task.Delay(40);}await Settle();Check(S(Spaces.First(s=>S(s,"id")==id),"state")=="","A IA não terminou.");}

  foreach(var old in Directory.EnumerateDirectories(Path.GetTempPath(),"alvis-view-*"))try{Directory.Delete(old,true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){} // another test may be using it
  // The page starts with the request written and nothing is sent by opening it.
  await InvokeNavigation("Espaço");await Until(()=>operations==0&&spaceMine is not null,"A página de espaços não abriu.");await Settle();
  var home=Seen(page);foreach(var part in new[]{"O que você quer organizar?","cria um site só seu","Comece por uma sugestão","Gastos do mês","Calendário de conteúdo"})Check(home.Contains(part),"Falta em Criar um espaço: "+part+" -> "+home);
  var ask=Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Descreva o espaço");Check(ask.Text==SpaceOpening&&!Spaces.Any(),"O pedido não começa escrito.");
  await Press("Usar a sugestão Gastos do mês");Check(ask.Text.StartsWith(SpaceOpening+"meus gastos")&&!Spaces.Any(),"A sugestão não escreveu o pedido.");
  // One button has the provider, its models and the effort.
  await PickAi(Model,"Claude","Sonnet 5.5","Muito alto");
  var first=SpaceAi("");Check(S(first,"provider")=="claude"&&S(first,"model")=="claude-sonnet-5-5"&&S(first,"effort")=="xhigh","A escolha da IA não ficou: "+first.ToJsonString());
  await PickAi(Model,"Codex","Padrão do Codex");Check(S(SpaceAi(""),"provider")=="codex"&&S(SpaceAi(""),"model")==""&&S(SpaceAi(""),"effort")=="xhigh","Trocar de IA não funcionou.");
  await PickAi(Model,"Claude","Opus 5.5","Alto");
  spaceDrafts.Remove("");await InvokeNavigation("Biblioteca");await Until(()=>route=="Biblioteca"&&operations==0,"A Biblioteca não abriu.");await InvokeNavigation("Espaço");await Until(()=>operations==0&&route=="Espaço","A página de espaços não voltou.");await Settle();
  Check(Choice()=="Claude, Opus 5.5, esforço alto","O botão não mostra a escolha: "+Choice());await Screenshot("--spaces-first-screenshot");
  await PickAi(Model,shot:"--space-ai-screenshot");

async Task Write(string words){Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Descreva o espaço").Text=SpaceOpening+words;await Press("Enviar o pedido");}
  async Task Reach(string state){for(int i=0;i<600&&SpaceState!=state;i++){await RefreshSpaces();await Task.Delay(25);}await Settle();Check(SpaceState==state,$"O espaço não chegou a {state}: {space?.ToJsonString()}");}
  async Task<string> Inside(string script){var said=spaceSite is null?"":await spaceSite.Run(script);return said.Trim('"');}
  async Task Site(string script,string wanted){for(int i=0;i<400;i++){if(spaceSite?.Ready==true&&(await Inside(script)).Contains(wanted))return;await Task.Delay(40);}throw new IOException($"O site dentro do aplicativo não mostra {wanted}: {spaceFailed} {await Inside("document.body?.innerText.slice(0,300)")}");}
  // The engine draws outside WPF, so the picture that stands in for it is what a screenshot can see.
  async Task Shot(string flag){if(spaceSite is not null)await spaceSite.Hide(true);await Screenshot(flag);if(spaceSite is not null)await spaceSite.Hide(false);}
  const string Title="document.querySelector('h1')?.textContent";

  // A request that is already clear goes straight to the site, and the conversation shows each step.
  await Write("os clientes da loja: Café Aurora, Ateliê Sol e Livraria Maré.");
  // A quick answer can already be making the site when the check runs.
  Check(spaceOpen!=""&&SpaceState is "asking" or "making"&&S(space,"model")=="claude-opus-5-5"&&S(space,"effort")=="high"&&(SpaceState=="making"||Seen(spaceTurns).Contains("Pensando no seu espaço")),"O pedido não começou: "+space?.ToJsonString());await Reach("making");
  for(int i=0;i<100&&S(space,"step")=="";i++){await RefreshSpaces();await Task.Delay(25);}await Settle();foreach(var part in new[]{"Opus 5.5 está criando o site","Dando vida à sua ideia","Aviso aqui quando estiver pronto"})Check(Seen(spaceTurns).Contains(part)||Descendants<TextBox>(spaceTurns!).Any(t=>t.Text.Contains(part)),"Falta no andamento: "+part+" -> "+Seen(spaceTurns));
  Check(Descendants<PetView>(spaceTurns!).Any(p=>p.AtLaptop&&p.Look==AssistantLook),"Falta o pet na criação do espaço.");
  await Screenshot("--space-making-screenshot");
  // It gets ready while the person is elsewhere, and both the rail and the bell say so.
  string shop=spaceOpen;await InvokeNavigation("Biblioteca");await Until(()=>route=="Biblioteca"&&operations==0,"A Biblioteca não abriu.");await Finish(shop);
  Check(spacesNew.Contains(shop)&&Named("Clientes da loja",spaceRail) is not null,"A barra não mostra o espaço pronto.");Check(notices.Any(n=>n.Title=="Clientes da loja está pronto"&&S(n.To,"id")==shop),"O aviso de pronto não chegou.");
  // Opening it shows the site itself, filling the page.
  await Press("Clientes da loja",spaceRail);await Until(()=>route=="Espaço"&&spaceOpen==shop&&SpaceMade(space),"O espaço não abriu pela barra.");Check(!spacesNew.Contains(shop)&&spaceShows==SpaceShows.Site,"O site não abriu na página.");
  string address=S(space,"address");await Site(Title,"Clientes da loja");Check(spaceFrame!.ActualWidth>page.ActualWidth-2&&Seen(spaceHead).Contains("Clientes da loja")&&Named("Atualizar os dados",spaceHead) is null,"O site não ocupa a página.");
  foreach(var (leave,to) in new[]{("location.href='https://example.com/a'","https://example.com/a"),("window.open('https://example.com/b')&&0","https://example.com/b")}){await Inside(leave);await Until(()=>spaceWent==to,"O link de fora não iria para o navegador: "+leave);await Site("location.href",address);}
  for(int i=0;i<600&&True(Spaces.First(s=>S(s,"id")==shop),"drawing");i++){await RefreshSpaces();await Task.Delay(40);}await Settle();Check(S(space,"fault")=="","O site de exemplo mostrou um erro: "+S(space,"fault"));await Shot("--space-site-screenshot");
  await Pick(SpaceMenu(space!),"Abrir no navegador");Check(spaceWent==address&&address.Contains("clientes-da-loja.localhost"),"O site não abriria no navegador.");
  // Something of the app in front never fights with the site.
  OpenSearch();await Until(()=>spaceSite!.Children.OfType<System.Windows.Controls.Image>().Any(c=>c.IsVisible),"O site cobre a busca.");CloseSearch();await Until(()=>!spaceSite!.Children.OfType<System.Windows.Controls.Image>().Any(c=>c.IsVisible),"O site não voltou depois da busca.");

  // A change is asked for beside the site, which stays in use. One step takes it back.
  await Press("Pedir mudança",spaceHead);Check(spaceShows==SpaceShows.Both&&spaceFoot!.IsVisible&&spaceFrame.ActualWidth>300&&Descendants<TextBox>(spaceTurns!).Any(t=>t.Text.Contains("Um quadro com as etapas"))&&Seen(spaceTurns).Contains("está pronto!"),"O pedido não abriu ao lado do site: "+Seen(page));
  Check(Choice()=="Claude, Opus 5.5, esforço alto","O espaço não lembra a IA: "+Choice());await PickAi(Model,model:"Haiku 5.5");spaceAsk!.Text="Inclua as entregas no título";await Press("Enviar o pedido",spaceFoot);
  Check(SpaceState=="working"&&S(space,"model")=="claude-haiku-5-5"&&spaceAsk.Text==""&&Descendants<TextBox>(spaceTurns!).Any(t=>t.Text=="Inclua as entregas no título")&&Named("Parar",spaceTurns) is not null,"O pedido não aparece em andamento: "+Seen(spaceTurns));await Shot("--space-working-screenshot");
  await Finish(shop);Check(Descendants<TextBox>(spaceTurns!).Any(t=>t.Text.Contains("Agora o título")),"A resposta não aparece: "+S(space,"problem"));await Site(Title,"Clientes e entregas");await Shot("--space-changed-screenshot");
  await Press("Desfazer",spaceTurns);await Site(Title,"Clientes da loja");Check(!True(space,"undo")&&Named("Desfazer",spaceTurns) is null,"A mudança não foi desfeita.");
  // Stopping keeps what there was. An answer without a page says so and lets the person try again.
  spaceAsk.Text="Pare no meio\nanswer with:{\"wait\":20}";await Press("Enviar o pedido",spaceFoot);await Press("Parar",spaceTurns);Check(SpaceState==""&&S(space,"problem")==""&&SpaceMade(space),"Parar mudou o espaço.");
  await Press("Fechar o pedido",spaceHead);Check(spaceShows==SpaceShows.Site&&!spaceFoot!.IsVisible,"O pedido não fechou.");
  await Press("Fechar o espaço",spaceHead);await Until(()=>operations==0&&spaceOpen==""&&spaceSite is null,"A página de espaços não voltou.");await Settle();await Write("plantas\nanswer with:{\"a.txt\":\"x\"}");string plants=spaceOpen;await Reach("");
  Check(Descendants<TextBox>(spaceTurns!).Any(t=>t.Text.Contains("sem criar a página"))&&Named("Tentar de novo",spaceTurns) is not null&&Named("Enviar o pedido",spaceFoot) is not null,"A falha não aparece: "+Seen(spaceTurns));await Screenshot("--space-failed-screenshot");

  // An open request gets one question. The site of this one shows data that the service brings from the internet.
  await OpenSpace("");await Until(()=>operations==0&&spaceOpen=="","A página de espaços não voltou.");await Settle();await Write("economia do brasil");string economy=spaceOpen;await Reach("question");
  Check(S(space,"name")=="Economia do Brasil"&&Named("Notícias e análises",spaceTurns) is not null&&Named("Decida por mim",spaceTurns) is not null&&Seen(spaceFoot).Contains("Ou responda")&&spaceFoot!.IsVisible,"A pergunta não aparece: "+Seen(spaceTurns));await Screenshot("--space-question-screenshot");
  await Press("Painel de indicadores",spaceTurns);Check(SpaceState=="making"&&Named("Notícias e análises",spaceTurns) is null&&Descendants<TextBox>(spaceTurns!).Any(t=>t.Text.Contains("Estou criando seu espaço Economia do Brasil")),"A resposta não começou o site: "+Seen(spaceTurns));
  await Reach("");for(int i=0;i<900&&(S(space,"picture")==""||S(space,"image")==""||True(space,"drawing"));i++){await RefreshSpaces();await Task.Delay(40);}await Settle();
  Check(S(space,"fault")==""&&S(space,"image")!="","O site com dados da internet não ficou pronto: "+space?.ToJsonString());Check(spaceShows==SpaceShows.Talk&&Seen(spaceTurns).Contains("Seu espaço Economia do Brasil está pronto!")&&Descendants<TextBox>(spaceTurns!).Any(t=>t.Text.StartsWith("Quer que eu destaque"))&&Descendants<TextBox>(spaceTurns!).Any(t=>t.Text.Contains("uma vez por dia")),"O aviso de pronto está incompleto: "+Seen(spaceTurns));
  spaceTurnsScroll!.ScrollToEnd();await Screenshot("--space-ready-screenshot");
  await Press("Abrir o espaço Economia do Brasil",spaceTurns);await Site("document.querySelector('#painel')?.innerText","13,75%");await Site("document.querySelector('#quando')?.textContent","Atualizado em");Check(Seen(spaceHead).Contains("Atualizado às"),"A página não diz quando os dados chegaram: "+Seen(spaceHead));await Shot("--space-live-screenshot");
  await Press("Atualizar os dados",spaceHead);var origins=Entry(SpaceMenu(space!),"Fontes dos dados");Check(origins.Items.OfType<MenuItem>().Single().Header.ToString()=="api.bcb.gov.br · 4 dados","As fontes não aparecem no menu.");
  await Press("Pedir mudança",spaceHead);await Shot("--space-beside-screenshot");await Press("Fechar o pedido",spaceHead);

  await Press("Clientes da loja",spaceRail);await Until(()=>spaceOpen==shop&&operations==0,"O espaço não abriu.");await Site(Title,"Clientes da loja");
  await Pick(SpaceMenu(space!),"Nome, ícone e cor");Field("Nome").Text="Clientela";await Press("Ícone star",spaceLayer);await Press("Cor 5",spaceLayer);await Until(()=>spaceSite!.Children.OfType<System.Windows.Controls.Image>().Any(c=>c.IsVisible),"O site cobre o cartão.");await Screenshot("--space-name-screenshot");await Press("Salvar",spaceLayer);
  Check(S(space,"name")=="Clientela"&&S(space,"icon")=="star"&&Whole(space,"tone")==4&&S(space,"address")==address&&Named("Clientela",spaceRail) is not null,"O nome do espaço não mudou.");
  await Pick(SpaceMenu(space!),"Nome, ícone e cor");Escape(Field("Nome"));await Settle();Check(closeSpaceCard is null&&spaceLayer!.Visibility!=Visibility.Visible,"Esc não fechou o cartão.");
  // With little room the conversation takes the place of the site instead of squeezing it.
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=700;await Settle();Check(spaceHead!.ActualWidth<=page.ActualWidth&&Named("Pedir mudança",spaceHead) is not null,"O espaço não cabe na janela estreita.");await Task.Delay(300);await Shot("--space-narrow-screenshot");
  await Press("Pedir mudança",spaceHead);Check(spaceFoot!.IsVisible&&spaceFrame!.Visibility!=Visibility.Visible,"A conversa não ocupa a janela estreita.");await Screenshot("--space-narrow-talk-screenshot");await Press("Fechar o pedido",spaceHead);Width=wide;MinWidth=least;await Until(()=>Math.Abs(ActualWidth-wide)<2,"A janela não voltou ao tamanho.");
  // Back and forward keep each space. Deleting leaves no way back to it, except by undoing.
  await Travel(-1);await Until(()=>spaceOpen==economy&&operations==0,"Voltar não abriu o espaço anterior.");await Travel(1);await Until(()=>spaceOpen==shop&&operations==0&&SpaceMade(space),"Avançar não abriu o espaço.");
  async Task<string> Outside(){var uri=new Uri(address);using var web=new HttpClient();using var call=new HttpRequestMessage(HttpMethod.Get,$"http://127.0.0.1:{uri.Port}/");call.Headers.Host=uri.Authority;using var answer=await web.SendAsync(call);return await answer.Content.ReadAsStringAsync();}
  await Pick(SpaceMenu(space!),"Excluir espaço");await Until(()=>spaceOpen==""&&operations==0&&!Spaces.Any(s=>S(s,"id")==shop),"O espaço não foi excluído.");Check(Named("Clientela",spaceRail) is null&&!(await Outside()).Contains("<h1>"),"O espaço excluído continua aberto.");
  await Space("restore",shop);await OpenSpace("");await Until(()=>operations==0&&Spaces.Count()==3,"O espaço não voltou.");await Settle();Check(Seen(page).Contains("Seus espaços")&&Seen(page).Contains("Clientela")&&Spaces.Any(s=>S(s,"id")==plants),"A lista de espaços está incompleta: "+Seen(page));await Screenshot("--spaces-screenshot");
  Check(Descendants<Button>(spaceRail!).Any(b=>b.ToolTip?.ToString()=="Clientela"&&ToolTipService.GetPlacement(b)==System.Windows.Controls.Primitives.PlacementMode.Right),"O nome do espaço não aparece ao lado do ícone.");await Screenshot("--spaces-rail-screenshot");
  await Navigate("Biblioteca");
 }
}
