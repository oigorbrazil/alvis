using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// Configurações → Conectores: the services that the agents can use, like Notion or Google Agenda. One sign-in serves Codex and Claude.
public partial class MainWindow
{
 static readonly (string Value,string Label)[] connectorRules=[("allow","Permitir"),("ask","Perguntar antes"),("block","Não permitir")];
 const string CustomConnector="+";const int ConnectorRows=4,ConnectorActions=8;
 JsonNode connectors=new JsonObject();
 string connectorOpen="",connectorQuery="",connectorWent="",connectorName="",connectorPlace="";int connectorGroup=-1;bool connectorsMine,connectorsAll,connectorOtherClient;
 readonly HashSet<string> connectorLogins=[];

 JsonNode? ConnectorMine(string id)=>Rows(connectors,"connected").FirstOrDefault(c=>S(c,"id")==id);
 JsonNode? ConnectorService(string id)=>Rows(connectors,"services").FirstOrDefault(c=>S(c,"id")==id);
 JsonNode? ConnectorLogin(string id)=>Rows(connectors,"logins").FirstOrDefault(c=>S(c,"id")==id);
 bool ConnectorsShown=>route=="Configurações"&&settingsSection=="connectors"&&settingsDetail is not null;

 async Task ConnectorsPage(){connectorOpen="";connectorQuery="";connectorGroup=-1;connectorsMine=false;connectors=await Workspace("connectors");DrawConnectors();}
 Task OpenConnector(string id){connectorOpen=id;connectorsAll=false;connectorOtherClient=false;DrawConnectors(true);return Task.CompletedTask;}
 void DrawConnectors(bool top=false)
 {
  if(!ConnectorsShown)return;double at=top?0:(settingsDetail!.Content as ScrollViewer)?.VerticalOffset??0;
  var body=connectorOpen==""?ConnectorList():connectorOpen==CustomConnector?ConnectorByAddress():ConnectorDetail(connectorOpen);
  var view=new ScrollViewer{Content=new Border{MaxWidth=844,Padding=new Thickness(24,24,24,32),Child=body}};settingsDetail!.Content=view;
  if(at>0)Dispatcher.BeginInvoke(()=>view.ScrollToVerticalOffset(at),DispatcherPriority.Loaded);
 }

 // --- The list ---
 StackPanel ConnectorList()
 {
  var add=ActionButton("Adicionar por endereço","plus",()=>OpenConnector(CustomConnector));
  var results=new StackPanel();var (box,input)=SearchBox("Buscar conector");input.Text=connectorQuery;
  int mine=Rows(connectors,"connected").Count();Button open=null!,own=null!;
  open=ViewTab("Disponível","Ver conectores disponíveis",()=>Turn(false));own=ViewTab(mine==0?"Conectado":$"Conectado · {mine}","Ver conectores conectados",()=>Turn(true));own.Margin=new Thickness(0);
  var tabs=new Border{Child=Across(open,own),Background=Tone("Pane"),CornerRadius=new CornerRadius(9),Padding=new Thickness(3),Margin=new Thickness(12,0,0,0)};
  var bar=new DockPanel{Margin=new Thickness(0,0,0,18)};DockPanel.SetDock(tabs,Dock.Right);bar.Children.Add(tabs);bar.Children.Add(box);
  Task Turn(bool to){connectorsMine=to;connectorGroup=-1;Fill();return Task.CompletedTask;}
  void Fill(){PaintTab(open,!connectorsMine);PaintTab(own,connectorsMine);AutomationProperties.SetItemStatus(open,connectorsMine?"":"Selecionado");AutomationProperties.SetItemStatus(own,connectorsMine?"Selecionado":"");results.Children.Clear();FillConnectors(results,Fill);}
  input.TextChanged+=(_,_)=>{connectorQuery=input.Text;Fill();};Fill();
  return Stack(PageHeading("Conectores","Serviços que seus agentes consultam e usam quando você pedir.",add),bar,results);
 }
 void FillConnectors(StackPanel results,Action fill)
 {
  string query=connectorQuery.Trim();var groups=connectors["groups"]?.AsArray().Select(g=>g!.ToString()).ToArray()??[];
  bool Fits(JsonNode one)=>Matches(S(one,"name")+" "+S(one,"about")+(int.TryParse(S(one,"group"),out var group)?" "+groups[group]:""),query);
  if(connectorsMine){
   var waiting=Rows(connectors,"logins").Where(l=>ConnectorMine(S(l,"id")) is null).Select(l=>ConnectorService(S(l,"id"))??l);
   var mine=waiting.Concat(Rows(connectors,"connected")).Where(Fits).ToList();
   if(mine.Count>0)results.Children.Add(ConnectorGroup(mine));
   else results.Children.Add(query!=""?NoConnector("Nenhum conector conectado com esse nome","Veja em Disponível se ele pode ser conectado."):NoConnector("Nenhum conector conectado","Escolha um em Disponível. Os agentes passam a usar o serviço no próximo pedido."));return;
  }
  var all=Rows(connectors,"services").ToList();
  if(query!=""){
   var found=all.Where(Fits).OrderBy(s=>Matches(S(s,"name"),query)?0:1).ToList();
   results.Children.Add(found.Count>0?ConnectorGroup(found):NoConnector("Nenhum conector encontrado","Se o serviço tiver um endereço MCP, use Adicionar por endereço."));return;
  }
  if(connectorGroup>=0){
   var back=ConnectorBack("Todos os conectores",()=>{connectorGroup=-1;fill();return Task.CompletedTask;});var name=Label(groups[connectorGroup],15,true);name.Margin=new Thickness(0,0,0,12);
   results.Children.Add(back);results.Children.Add(name);results.Children.Add(ConnectorGroup(all.Where(s=>S(s,"group")==connectorGroup.ToString())));return;
  }
  var best=new UniformGrid{Columns=3,Margin=new Thickness(-6,0,-6,22)};best.SizeChanged+=(_,e)=>{bool wide=e.NewSize.Width>=560;best.Columns=wide?3:1;foreach(Button card in best.Children)if(((StackPanel)card.Content).Children[^1] is TextBlock about)about.MinHeight=wide?33:0;};
  foreach(var id in connectors["featured"]?.AsArray().Select(f=>f!.ToString())??[])if(ConnectorService(id) is {} one)best.Children.Add(ConnectorCard(one));
  var heading=Label("Em destaque",15,true);heading.Margin=new Thickness(0,0,0,12);results.Children.Add(heading);results.Children.Add(best);
  for(int g=0;g<groups.Length;g++){
   int group=g;var some=all.Where(s=>S(s,"group")==group.ToString()).ToList();if(some.Count==0)continue;
   var line=new DockPanel{Margin=new Thickness(0,0,0,12)};
   if(some.Count>ConnectorRows){
    var words=Muted($"Ver tudo · {some.Count}",12.5);words.Margin=new Thickness(0,0,5,0);var more=Plain(Across(words,Symbol("chevron",12)),"Ver tudo em "+groups[g],()=>{connectorGroup=group;fill();(settingsDetail?.Content as ScrollViewer)?.ScrollToTop();return Task.CompletedTask;});
    more.Padding=new Thickness(8,4,6,4);more.Margin=new Thickness(0,0,-6,0);more.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(more,Dock.Right);line.Children.Add(more);
   }
   line.Children.Add(Label(groups[g],15,true));results.Children.Add(line);var rows=ConnectorGroup(some.Take(ConnectorRows));rows.Margin=new Thickness(0,0,0,28);results.Children.Add(rows);
  }
 }
 static StackPanel NoConnector(string title,string text){var words=Muted(text,13);words.Margin=new Thickness(0,6,0,0);var none=Stack(Label(title,15,true),words);none.Margin=new Thickness(0,16,0,16);return none;}
 Button ConnectorBack(string name,Func<Task> go)
 {
  var back=Plain(WithIcon("back",name,Tone("Muted"),12.5),"Voltar para "+name,go);back.HorizontalAlignment=HorizontalAlignment.Left;back.Padding=new Thickness(6,4,10,4);back.Margin=new Thickness(-6,0,0,16);return back;
 }
 static readonly Dictionary<string,System.Windows.Media.Imaging.BitmapImage> connectorIcons=new();
 static System.Windows.Media.Imaging.BitmapImage? ConnectorImage(string id)
 {
  if(connectorIcons.TryGetValue(id,out var cached))return cached;
  using var stream=typeof(MainWindow).Assembly.GetManifestResourceStream("ConnectorIcons."+id);
  if(stream is null)return null;
  var bitmap=new System.Windows.Media.Imaging.BitmapImage();
  bitmap.BeginInit();bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
  bitmap.StreamSource=stream;bitmap.DecodePixelWidth=104;bitmap.EndInit();bitmap.Freeze();
  return connectorIcons[id]=bitmap;
 }
 static Border ConnectorTile(JsonNode? one,double size)
 {
  var id=S(one,"id");
  if(ConnectorImage(id) is { } bitmap){
    var full=id is "ahrefs" or "calcom" or "canva" or "cloudflare" or "dropbox" or "gamma" or "granola" or "intercom" or "linear" or "meta-ads" or "miro" or "neon" or "netlify" or "posthog" or "railway" or "semrush" or "sentry" or "stripe" or "supabase" or "todoist" or "webflow" or "zapier";
    var face=new Border{Background=new ImageBrush(bitmap){Stretch=Stretch.Uniform},CornerRadius=new CornerRadius(full?size*.26:0)};
    RenderOptions.SetBitmapScalingMode(face,BitmapScalingMode.HighQuality);
    return new Border{Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,CornerRadius=new CornerRadius(size*.26),
     Background=Brushes.White,Padding=new Thickness(full?0:size*.14),Child=face};
  }
  string letters=S(one,"letters") is {Length:>0} known?known:S(one,"name") is {Length:>0} name?name[..1].ToUpperInvariant():"?";
  var mark=Label(letters,size*(letters.Length>1?.34:.44),true);mark.Foreground=Brushes.White;mark.TextWrapping=TextWrapping.NoWrap;mark.HorizontalAlignment=HorizontalAlignment.Center;mark.VerticalAlignment=VerticalAlignment.Center;
  return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.26),Background=Brush(S(one,"color") is {Length:>0} color?color:"#5F5D58"),Child=mark,VerticalAlignment=VerticalAlignment.Center};
 }
 Button ConnectorCard(JsonNode one)
 {
  var about=Muted(S(one,"about"),12.5);about.Margin=new Thickness(0,3,0,0);about.MinHeight=33;about.MaxHeight=36;about.TextTrimming=TextTrimming.CharacterEllipsis;var tile=ConnectorTile(one,38);tile.HorizontalAlignment=HorizontalAlignment.Left;tile.Margin=new Thickness(0,0,0,12);
  var head=new Grid();head.Children.Add(tile);if(ConnectorMine(S(one,"id")) is not null){var on=Symbol("check",15,Tone("Good"));on.HorizontalAlignment=HorizontalAlignment.Right;on.VerticalAlignment=VerticalAlignment.Top;head.Children.Add(on);}
  var card=Plain(Stack(head,OneLine(Label(S(one,"name"),14,true)),about),"Abrir "+S(one,"name"),()=>OpenConnector(S(one,"id")));
  card.Padding=new Thickness(16);card.Margin=new Thickness(6,0,6,12);card.Background=Tone("Pane");card.BorderBrush=Tone("Edge");card.BorderThickness=new Thickness(1);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.VerticalContentAlignment=VerticalAlignment.Top;
  Corner.SetRadius(card,new CornerRadius(14));AutomationProperties.SetHelpText(card,S(one,"about"));return card;
 }
 Border ConnectorGroup(IEnumerable<JsonNode> some)
 {
  var rows=new StackPanel();foreach(var one in some){var row=ConnectorRow(one);rows.Children.Add(new Border{Child=row,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,rows.Children.Count==0?0:1,0,0),Padding=new Thickness(0,4,0,4)});}
  return Card(rows,"Pane",6,14);
 }
 Grid ConnectorRow(JsonNode one)
 {
  string id=S(one,"id"),name=S(one,"name");var mine=ConnectorMine(id);var login=ConnectorLogin(id);
  var line=new DockPanel();var tile=ConnectorTile(one,36);DockPanel.SetDock(tile,Dock.Left);line.Children.Add(tile);
  var words=Stack(OneLine(Label(name,14,true)),OneLine(Muted(S(one,"about") is {Length:>0} about?about:"Conector personalizado",12.5)));words.Margin=new Thickness(13,0,12,0);words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
  var face=Plain(line,"Abrir "+name,()=>OpenConnector(id));face.Padding=new Thickness(10,8,0,8);face.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  UIElement side;
  if(login is not null)side=Note(S(login,"state")=="failed"?"Não conectou":"Aguardando o login…","Muted");
  else if(mine is null)side=Act("Conectar",()=>S(one,"kind")=="login"?ConnectService(id):OpenConnector(id));
  else if(S(mine,"state")=="expired")side=Act("Reconectar",()=>OpenConnector(id));
  else side=Note("Conectado","Good");
  var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});row.Children.Add(face);Grid.SetColumn(side,1);row.Children.Add(side);return row;
  TextBlock Note(string text,string ink){var note=Muted(text,12.5);note.Foreground=Tone(ink);note.TextWrapping=TextWrapping.NoWrap;note.Margin=new Thickness(8,0,14,0);note.VerticalAlignment=VerticalAlignment.Center;return note;}
  Button Act(string text,Func<Task> go){var button=Button(text,go);button.Margin=new Thickness(8,0,10,0);button.Padding=new Thickness(13,6,13,6);button.VerticalAlignment=VerticalAlignment.Center;AutomationProperties.SetName(button,text+" "+name);return button;}
 }

 // --- Signing in ---
 static bool ConnectorLink(string value,out Uri? uri)=>Uri.TryCreate(value,UriKind.Absolute,out uri)&&(uri.Scheme=="https"||uri.Scheme=="http"&&uri.IsLoopback);
 Task OpenConnectorLink(string address)
 {
  if(!ConnectorLink(address,out var uri))throw new IOException("O serviço enviou um endereço de login inválido.");
  connectorWent=address;if(!Smoke)Process.Start(new ProcessStartInfo(uri!.AbsoluteUri){UseShellExecute=true})?.Dispose();return Task.CompletedTask;
 }
 Task ConnectService(string id,string key="",string client="",string secret="")=>Connect(new JsonObject{["service"]=id,["key"]=key,["client_id"]=client,["client_secret"]=secret});
 async Task Connect(JsonObject body)
 {
  var before=Rows(connectors,"logins").Where(l=>S(l,"state")!="failed").Select(l=>S(l,"id")).ToHashSet();string id=S(body,"service") is {Length:>0} service?service:S(body,"id");
  body["operation"]="connect";connectors=await Workspace("connector",body);
  if(id=="")id=S(Rows(connectors,"logins").FirstOrDefault(l=>!before.Contains(S(l,"id"))&&S(l,"service")==""&&S(l,"name")==S(body,"name")),"id");
  // So quick that it is already there.
  if(id=="")id=S(Rows(connectors,"connected").FirstOrDefault(c=>S(c,"service")==""&&S(c,"name")==S(body,"name")),"id");
  connectorOpen=id;DrawConnectors(true);FollowConnector(id);
 }
 // Opens the browser when the address is ready and waits for the person to come back, also with another page open.
 async void FollowConnector(string id)
 {
  if(id==""||!connectorLogins.Add(id))return;string went="",shown="";int lost=0;
  try{
   while(ConnectorLogin(id) is {} login){
    string state=S(login,"state"),address=S(login,"address");
    if(address!=""&&address!=went){went=address;await Run(()=>OpenConnectorLink(address));}
    if(state!=shown){shown=state;if(connectorOpen==id||connectorOpen=="")DrawConnectors();}
    if(state=="failed")break;
    await Task.Delay(Smoke?60:800);
    try{connectors=await Workspace("connectors");lost=0;}catch(Exception e)when(e is IOException or HttpRequestException){if(++lost>20)break;}
   }
  }finally{connectorLogins.Remove(id);}
  if(ConnectorLogin(id) is null&&ConnectorMine(id) is {} done&&S(done,"state")=="connected"){if(!IsActive&&!Smoke)Attention.Flash(this);status.Text="Conexão feita: "+S(done,"name")+".";}
  if(connectorOpen==id||connectorOpen=="")DrawConnectors();
 }
 async Task ChangeConnector(string id,string operation,JsonObject? more=null)
 {
  var body=more??[];body["id"]=id;body["operation"]=operation;connectors=await Workspace("connector",body);
 }

 // --- One connector ---
 StackPanel ConnectorDetail(string id)
 {
  var mine=ConnectorMine(id);var login=ConnectorLogin(id);var one=mine??ConnectorService(id)??login;
  if(one is null){connectorOpen="";return ConnectorList();}
  string name=S(one,"name");bool expired=S(mine,"state")=="expired";
  var body=new StackPanel();body.Children.Add(ConnectorBack("Conectores",()=>{connectorOpen="";DrawConnectors(true);return Task.CompletedTask;}));
  var head=new DockPanel{Margin=new Thickness(0,0,0,18)};var tile=ConnectorTile(one,52);DockPanel.SetDock(tile,Dock.Left);head.Children.Add(tile);
  var title=Label(name,22,true);var words=Stack(title,Muted(S(one,"about") is {Length:>0} about?about:"Conector personalizado"));words.Margin=new Thickness(16,0,16,0);words.VerticalAlignment=VerticalAlignment.Center;
  if(mine is not null&&login is null){var state=Pill(expired?"Desconectado":"Conectado",!expired);state.Margin=new Thickness(0);DockPanel.SetDock(state,Dock.Right);head.Children.Add(state);}
  head.Children.Add(words);body.Children.Add(head);
  if(login is not null)body.Children.Add(ConnectorWaiting(id,name,login));
  else if(mine is null)body.Children.Add(ConnectorEntry(one,false));
  else if(expired){
   var why=Muted($"O serviço não aceita mais o login guardado. Os agentes não usam o serviço até você reconectar. Suas permissões continuam as mesmas.");why.Margin=new Thickness(0,4,0,12);
   var lost=Card(Stack(Label("A conexão expirou",15,true),why,ConnectorEntry(mine,true)),"Pane",18,14);lost.Margin=new Thickness(0,0,0,18);body.Children.Add(lost);
  }
  if(mine is null&&login is null)body.Children.Add(ConnectorPromise(one));
  if(mine is not null&&!expired)body.Children.Add(ConnectorAsks(one));
  if(mine is not null){ConnectorPermissions(body,mine);if(Rows(connectors,"agents").Count()>1)body.Children.Add(ConnectorAgents(mine));body.Children.Add(ConnectorEnd(mine,expired));}
  return body;
 }
 Border ConnectorWaiting(string id,string name,JsonNode login)
 {
  string state=S(login,"state"),address=S(login,"address");bool custom=S(login,"service")=="",failed=state=="failed";
  async Task Drop(){await ChangeConnector(id,"cancel");}
  var text=Muted(failed?S(login,"error"):state=="waiting"?$"Entre na sua conta na página que abriu. Ao terminar, esta tela se atualiza sozinha.":"Falando com o serviço. Leva só alguns segundos.");text.Margin=new Thickness(0,4,0,12);
  if(failed)AutomationProperties.SetLiveSetting(text,AutomationLiveSetting.Assertive);
  var buttons=new WrapPanel();
  if(failed){
   buttons.Children.Add(Button("Tentar de novo",async()=>{await Drop();connectorOpen=custom&&ConnectorMine(id) is null?CustomConnector:id;DrawConnectors(true);},true));
   buttons.Children.Add(Button("Fechar",async()=>{await Drop();if(custom&&ConnectorMine(id) is null)connectorOpen="";DrawConnectors(true);}));
  }else{
   if(state=="waiting")buttons.Children.Add(Button("Abrir a página de novo",()=>OpenConnectorLink(address)));
   buttons.Children.Add(Button("Cancelar",async()=>{await Drop();if(custom&&ConnectorMine(id) is null)connectorOpen="";DrawConnectors(true);}));
  }
  var card=Card(Stack(Label(failed?"Não foi possível conectar":state=="waiting"?"Conclua o login no navegador":"Conectando…",15,true),text,buttons),"Pane",18,14);card.Margin=new Thickness(0,0,0,18);return card;
 }
 // What is needed before the sign-in: nothing, a key or the person's own Google client.
 StackPanel ConnectorEntry(JsonNode one,bool again)
 {
  string id=S(one,"id"),service=again?S(one,"service"):id,name=S(one,"name"),kind=S(one,"kind"),go=again?"Reconectar":"Conectar";var entry=new StackPanel{Margin=new Thickness(0,0,0,again?0:24)};
  JsonObject Custom()=>new(){["id"]=id,["name"]=name,["url"]=S(one,"url")};
  if(kind=="google"&&(!True(connectors,"google")||connectorOtherClient)){
   entry.Children.Add(Label("O Google pede um cliente criado por você",15,true));
   var why=Muted("É gratuito, feito uma vez só e serve para Gmail, Agenda e Drive.");why.Margin=new Thickness(0,4,0,12);entry.Children.Add(why);
   entry.Children.Add(ConnectorStep(1,"Abra o Google Cloud, entre na sua conta e escolha ou crie um projeto.",ActionButton("Abrir Google Cloud","arrow",()=>OpenConnectorLink(S(connectors,"googleSetup")))));
   entry.Children.Add(ConnectorStep(2,"Deixe o tipo como aplicativo para computador (Desktop app), aceite a política do Google e clique em Continuar."));
   entry.Children.Add(ConnectorStep(3,"Copie o Client ID e o Client Secret para cá."));
   var (first,client)=ConnectorField("Client ID","Termina em .apps.googleusercontent.com");var (second,secret)=ConnectorField("Client Secret","",true);entry.Children.Add(first);entry.Children.Add(second);
   entry.Children.Add(ActionButton(go,"link",()=>ConnectService(service,"",client(),secret()),true));return entry;
  }
  if(kind=="key"){
   if(S(one,"keyPage") is {Length:>0} page)entry.Children.Add(ConnectorStep(1,"Crie uma chave no site do serviço, com acesso só ao que os agentes vão usar.",ActionButton("Criar chave","arrow",()=>OpenConnectorLink(page))));
   var (field,key)=ConnectorField("Chave de acesso","Ela fica protegida pelo Windows, só para o seu usuário neste computador.",true);entry.Children.Add(field);
   entry.Children.Add(ActionButton(go,"link",()=>{if(service!="")return ConnectService(service,key());var body=Custom();body["key"]=key();return Connect(body);},true));return entry;
  }
  entry.Children.Add(ActionButton(go,"link",()=>service!=""?ConnectService(service):Connect(Custom()),true));
  if(kind=="google"){var other=Plain(Muted("Usar outro cliente do Google",12.5),"Usar outro cliente do Google",()=>{connectorOtherClient=true;DrawConnectors();return Task.CompletedTask;});other.HorizontalAlignment=HorizontalAlignment.Left;other.Padding=new Thickness(6,4,6,4);other.Margin=new Thickness(-6,8,0,0);entry.Children.Add(other);}
  return entry;
 }
 static DockPanel ConnectorStep(int number,string text,UIElement? action=null)
 {
  var count=Label(number.ToString(),12,true);count.HorizontalAlignment=HorizontalAlignment.Center;count.VerticalAlignment=VerticalAlignment.Center;var mark=new Border{Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=Tone("Selection"),Child=count,Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Top};
  var words=Label(text,13.5);words.Margin=new Thickness(0,2,0,0);var content=Stack(words);if(action is not null){action.SetValue(MarginProperty,new Thickness(0,10,0,0));content.Children.Add(action);}
  var line=new DockPanel{Margin=new Thickness(0,0,0,16)};DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);line.Children.Add(content);return line;
 }
 static (UIElement View,Func<string> Read) ConnectorField(string title,string hint="",bool secret=false,string value="")
 {
  Control input;Func<string> read;
  if(secret){var box=new PasswordBox{MaxLength=4000};input=box;read=()=>box.Password.Trim();}else{var box=new TextBox{Text=value,MaxLength=2000};input=box;read=()=>box.Text.Trim();}
  input.MaxWidth=460;input.HorizontalAlignment=HorizontalAlignment.Left;input.Width=460;input.Margin=new Thickness(0,6,0,4);AutomationProperties.SetName(input,title);
  var field=Stack(Label(title,13.5,true),input);if(hint!="")field.Children.Add(Muted(hint,12.5));field.Margin=new Thickness(0,0,0,16);return(field,read);
 }
 Border ConnectorPromise(JsonNode one)
 {
  string name=S(one,"name");var list=new StackPanel();
  foreach(var (icon,text) in new[]{("shield",S(one,"kind")=="key"?"A chave fica protegida pelo Windows e nunca é mostrada aos agentes.":"Você entra pelo site do serviço. Sua senha não passa pelo Alvis."),("bot","Uma conexão serve para todos os agentes, no Codex e no Claude."),
   ("check",True(one,"money")?"Consultas são livres. Como envolve dinheiro, toda mudança espera a sua confirmação no chat.":"Consultas são livres e mudanças esperam a sua confirmação no chat. Você ajusta isso depois de conectar.")}){
   var mark=Symbol(icon,18);mark.Margin=new Thickness(0,1,12,0);mark.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(mark,Dock.Left);var line=new DockPanel{Margin=new Thickness(0,0,0,12)};line.Children.Add(mark);line.Children.Add(Label(text,13.5));list.Children.Add(line);
  }
  var asks=Rows(one,"asks").Select(a=>a.ToString()).ToList();
  if(asks.Count>0){var title=Label("Você vai poder pedir",13.5,true);title.Margin=new Thickness(0,10,0,6);list.Children.Add(title);foreach(var ask in asks){var line=Muted("“"+ask+"”",13);line.Margin=new Thickness(0,0,0,4);list.Children.Add(line);}}
  return Section("Como funciona","O que muda ao conectar.",list);
 }
 UIElement ConnectorAsks(JsonNode one)
 {
  var asks=Rows(one,"asks").Select(a=>a.ToString()).ToList();if(asks.Count==0)return new StackPanel();var list=new StackPanel();
  foreach(var ask in asks)list.Children.Add(LinkRow("chat",ask,"",async()=>{opusDraft=ask;await Navigate("Início");}));
  return Section("Experimente pedir","Abre o Dashboard com o pedido escrito. Você confere antes de enviar.",list);
 }
 void ConnectorPermissions(StackPanel body,JsonNode mine)
 {
  string id=S(mine,"id"),name=S(mine,"name");bool money=True(mine,"money");
  (string,string)[] Rules(bool reads)=>money&&!reads?connectorRules[1..]:connectorRules;
  UIElement Line(string title,string detail,string label,bool reads,string value,Func<string,Task> save)
  {
   var line=new Grid();line.ColumnDefinitions.Add(new ColumnDefinition());line.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var words=Stack(Label(title,14,true));if(detail!=""){var about=OneLine(Muted(detail,12.5));about.ToolTip=detail;words.Children.Add(about);}words.Margin=new Thickness(0,0,16,0);words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
   var choice=SavedChoice(label,Rules(reads),value,save,180);choice.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(choice,1);line.Children.Add(choice);var row=ItemDivider(line);row.Padding=new Thickness(0,8,0,8);return row;
  }
  async Task Save(JsonObject more){await ChangeConnector(id,"permission",more);DrawConnectors();}
  var rules=Stack(Line("Consultar","Buscar e ler o que está no serviço.","Permissão para consultar",true,S(mine,"reading"),value=>Save(new(){["group"]="reading",["value"]=value})),
   Line("Alterar","Criar, editar, enviar e excluir.","Permissão para alterar",false,money&&S(mine,"changing")=="allow"?"ask":S(mine,"changing"),value=>Save(new(){["group"]="changing",["value"]=value})));
  body.Children.Add(Section("Permissões",money?"Este serviço envolve dinheiro: cada mudança espera a sua confirmação no chat.":"Em Perguntar antes, o pedido espera no chat até você decidir.",rules));
  var tools=Rows(mine,"tools").OrderBy(t=>True(t,"reads")?0:1).ToList();if(tools.Count==0)return;
  var list=new StackPanel();
  foreach(var tool in connectorsAll?tools:tools.Take(ConnectorActions)){
   bool reads=True(tool,"reads");string general=S(mine,reads?"reading":"changing"),key=S(tool,"name");
   list.Children.Add(Line(S(tool,"title"),(reads?"Consulta":"Altera")+(S(tool,"about") is {Length:>0} about?" · "+about.ReplaceLineEndings(" "):""),"Permissão de "+S(tool,"title"),reads,S(tool,"rule"),value=>Save(new(){["tool"]=key,["value"]=value==general?"":value})));
  }
  if(tools.Count>ConnectorActions&&!connectorsAll){var all=Button($"Mostrar as {tools.Count} ações",()=>{connectorsAll=true;DrawConnectors();return Task.CompletedTask;});all.Margin=new Thickness(0,14,0,0);list.Children.Add(all);}
  body.Children.Add(Section("Ações","O que o serviço oferece para a sua conta. A escolha de uma ação vale mais que a regra geral.",list));
 }
 Border ConnectorAgents(JsonNode mine)
 {
  var agents=Rows(connectors,"agents").ToList();var ids=agents.Select(a=>S(a,"id")).ToList();var chosen=Rows(mine,"agents").Select(a=>a.ToString()).Where(ids.Contains).ToHashSet();if(chosen.Count==0)chosen=[..ids];
  bool several=agents.Where(a=>!True(a,"main")).Select(a=>S(a,"workspace_name")).Distinct().Count()>1,undoing=false;var list=new StackPanel();
  foreach(var bot in agents){
   string key=S(bot,"id");var box=new CheckBox{IsChecked=chosen.Contains(key),VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,0,12)};var detail=Muted(True(bot,"main")?"agente principal":several?"perfil "+S(bot,"workspace_name"):ProviderName(S(bot,"provider")),12.5);detail.Margin=new Thickness(8,0,0,0);
   var face=Avatar(bot,24);face.Margin=new Thickness(4,0,9,0);box.Content=Across(face,Label(S(bot,"name"),13.5),detail);AutomationProperties.SetName(box,S(bot,"name")+" pode usar");
   async void Keep(object _,RoutedEventArgs __)
   {
    if(undoing)return;bool on=box.IsChecked==true;
    await Run(async()=>{
     var next=chosen.ToHashSet();if(on)next.Add(key);else next.Remove(key);
     try{if(next.Count==0)throw new IOException("Deixe ao menos um agente. Para ninguém usar, desconecte.");await ChangeConnector(S(mine,"id"),"agents",new(){["agents"]=new JsonArray([..(next.Count==ids.Count?[]:next).Select(a=>(JsonNode)a)])});chosen=next;}
     catch{undoing=true;box.IsChecked=!on;undoing=false;throw;}
    });
   }
   box.Checked+=Keep;box.Unchecked+=Keep;list.Children.Add(box);
  }
  return Section("Agentes que podem usar","Com todos marcados, os agentes que você criar depois também podem.",list);
 }
 Border ConnectorEnd(JsonNode mine,bool expired)
 {
  string id=S(mine,"id"),name=S(mine,"name");
  var refresh=ActionButton("Atualizar ações","refresh",async()=>{await ChangeConnector(id,"refresh");DrawConnectors();});
  var leave=ActionButton("Desconectar","close",async()=>{
   if(!Smoke&&InApp.Show(this,$"Desconectar {name}?\n\nOs agentes deixam de usar o serviço agora, e o acesso guardado neste computador é apagado. O que já está nas conversas continua nelas. Você pode reconectar quando quiser.","Desconectar",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   await ChangeConnector(id,"disconnect");connectorOpen="";DrawConnectors(true);status.Text="Conexão encerrada: "+name+".";
  });
  return Section("Conexão",S(mine,"url"),expired?leave:Across(refresh,leave));
 }
 StackPanel ConnectorByAddress()
 {
  var (first,name)=ConnectorField("Nome","Como ele aparece para você e para os agentes.",false,connectorName);var (second,url)=ConnectorField("Endereço","O endereço MCP do serviço, como https://mcp.exemplo.com/mcp.",false,connectorPlace);
  var (third,key)=ConnectorField("Chave de acesso","Só se o serviço usar uma chave. Sem ela, o login abre no navegador.",true);
  var (fourth,client)=ConnectorField("Client ID","Só se o serviço pedir um cliente OAuth criado por você. O endereço de retorno é http://127.0.0.1:47850/conexao.");var (fifth,secret)=ConnectorField("Client Secret","",true);
  var more=new Expander{Header="Cliente OAuth próprio",Content=Stack(fourth,fifth),Margin=new Thickness(0,0,0,18)};((FrameworkElement)more.Content).Margin=new Thickness(0,14,0,0);
  var warn=Muted("Este serviço não foi conferido pelo Alvis. Ele recebe o que os agentes enviarem, e as respostas dele entram na conversa. Conecte só o que você conhece.");warn.MaxWidth=560;warn.HorizontalAlignment=HorizontalAlignment.Left;warn.Margin=new Thickness(0,0,0,18);
  var go=ActionButton("Conectar","link",()=>{connectorName=name();connectorPlace=url();return Connect(new(){["name"]=connectorName,["url"]=connectorPlace,["key"]=key(),["client_id"]=client(),["client_secret"]=secret()});},true);
  return Stack(ConnectorBack("Conectores",()=>{connectorOpen="";DrawConnectors(true);return Task.CompletedTask;}),PageHeading("Adicionar por endereço","Para um serviço que não está na lista e tem um servidor MCP."),first,second,third,more,warn,go);
 }
}
