using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Alvis.Native;
// Configurações → Conta: who the person is, what was done here in the last year, the account and its devices.
// The activity is counted on this computer, so it shows also without an account.
public partial class MainWindow
{
 JsonNode? activity;bool activityFailed;
 async Task LoadActivity()
 {
  try{activity=await Workspace("year");activityFailed=false;}catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){activityFailed=true;}
 }
 static long Amount(JsonNode? value)=>long.TryParse(value?.ToString(),out var n)?n:0;
 static string Compact(long n)=>n<1000?n.ToString(brazil):n<999_500?(n/1000d).ToString(n<10_000?"0.#":"0",brazil)+" mil":n<999_500_000?(n/1e6).ToString("0.#",brazil)+" mi":(n/1e9).ToString("0.#",brazil)+" bi";
 static DateTime? DayOf(string value)=>DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var day)?day:null;
 static string ShortDay(DateTime day)=>day.ToString("d 'de' MMM",brazil).TrimEnd('.')+(day.Year==DateTime.Now.Year?"":day.ToString(" 'de' yyyy",brazil));
 static string Counted(long n,string one,string many)=>n==1?"1 "+one:n.ToString("N0",brazil)+" "+many;

 StackPanel AccountPage()
 {
  var content=new StackPanel();content.Children.Add(ProfileHead());
  if(activityFailed)content.Children.Add(Muted("Não foi possível ler a atividade. Use Atualizar conta para tentar de novo.",13));
  if(activity is not null){
   content.Children.Add(ActivityTiles(activity));content.Children.Add(ActivityYear(activity));
   FrameworkElement left=ActivityInsights(activity),right=ActivityAgents(activity);var pair=new UniformGrid{Columns=2,Margin=new Thickness(0,24,-32,0)};left.Margin=right.Margin=new Thickness(0,0,32,0);pair.Children.Add(left);pair.Children.Add(right);
   pair.SizeChanged+=(_,e)=>{if(!e.WidthChanged)return;pair.Columns=e.NewSize.Width<540?1:2;right.Margin=new Thickness(0,pair.Columns==1?24:0,32,0);};content.Children.Add(pair);
   if(Rows(activity,"models").Any())content.Children.Add(ActivityModels(activity));
  }
  if(OpusIn){var facts=AccountFacts();facts.Margin=new Thickness(0,28,0,0);content.Children.Add(facts);content.Children.Add(DevicesSection());}
  return content;
 }
 Border ProfileHead()
 {
  string ended=S(opusData,"ended"),name=S(opusData?["user"],"name"),email=S(opusData?["user"],"email");bool ready=True(opusData,"configured"),known=OpusKnown();
  var line=new DockPanel();var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(actions,Dock.Right);line.Children.Add(actions);
  void Act(Button button){button.Margin=new Thickness(8,0,0,0);actions.Children.Add(button);}
  if(Amount(activity?["requests"])>0)Act(ActionButton("Compartilhar","share",ShareActivity));
  if(OpusIn)Act(Button("Editar perfil",RenameOpus));
  // Who was here before enters; who was not creates. The likely one is the filled one.
  else if(opusData is not null){Act(Button("Entrar",()=>OpenOpusLogin(false),known));Act(Button("Criar conta",()=>OpenOpusLogin(true),!known));}
  var face=OpusIn?OpusFace(56):new Border{Width=56,Height=56,CornerRadius=new CornerRadius(28),Background=Tone("Selection"),Child=Symbol("user",26)};face.Margin=new Thickness(0,0,16,0);DockPanel.SetDock(face,Dock.Left);line.Children.Add(face);
  string about=opusData is null?"Lendo a conta…":OpusIn?name==""?"Conta do Alvis":email:ended!=""?$"A sessão de {ended} neste computador foi encerrada.":ready?"Você ainda não entrou no Alvis. Tudo fica neste computador.":"As contas ainda não foram abertas nesta versão.";
  var title=OneLine(Label(OpusIn?OpusName():"Seu perfil",18,true));if(OpusIn)title.ToolTip=title.Text;var below=Muted(about,13);below.Margin=new Thickness(0,3,0,0);var words=Stack(title,below);words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
  return new(){Child=line,Tag="Conta do Alvis",Margin=new Thickness(0,0,0,20)};
 }
 static List<(string Value,string Name,string Detail)> ActivityNumbers(JsonNode data)
 {
  var peak=data["peak"];var now=data["streak"];var longest=data["longest"];
  string Run(){if(DayOf(S(longest,"from")) is not {} from||DayOf(S(longest,"to")) is not {} to)return "Ainda sem dias";return from==to?ShortDay(from):(from.Month==to.Month&&from.Year==to.Year?from.Day.ToString():ShortDay(from))+" a "+ShortDay(to);}
  return[(Compact(Amount(data["tokens"])),"Tokens","No último ano"),
   (Compact(Amount(peak?["tokens"])),"Dia de pico",DayOf(S(peak,"day")) is {} top?ShortDay(top):"Ainda sem dias"),
   (Compact(Amount(data["requests"])),"Mensagens","No último ano"),
   (Counted(Amount(now?["days"]),"dia","dias"),"Sequência atual",DayOf(S(now,"from")) is {} since?"Desde "+ShortDay(since):"Nenhuma agora"),
   (Counted(Amount(longest?["days"]),"dia","dias"),"Maior sequência",Run())];
 }
 static UniformGrid ActivityTiles(JsonNode data)
 {
  var grid=new UniformGrid{Columns=5,Margin=new Thickness(0,0,-8,0)};
  foreach(var (value,name,detail) in ActivityNumbers(data)){
   var below=OneLine(Muted(detail,12));below.ToolTip=detail;below.Margin=new Thickness(0,2,0,0);var title=OneLine(Label(name,12.5,true));title.Margin=new Thickness(0,6,0,0);
   var tile=new Border{Child=Stack(OneLine(Label(value,20,true)),title,below),Background=Tone("InputSurface"),CornerRadius=new CornerRadius(10),Padding=new Thickness(14,12,10,12),Margin=new Thickness(0,0,8,8)};
   AutomationProperties.SetName(tile,$"{name}: {value}. {detail}");grid.Children.Add(tile);
  }
  grid.SizeChanged+=(_,e)=>{if(e.WidthChanged)grid.Columns=e.NewSize.Width<620?3:5;};return grid;
 }
 static Dictionary<DateTime,ActivityMap.Day> ActivityDays(JsonNode data)=>Rows(data,"days").Where(d=>DayOf(S(d,"day")) is not null).ToDictionary(d=>DayOf(S(d,"day"))!.Value,d=>new ActivityMap.Day(Amount(d["tokens"]),(int)Amount(d["requests"])));
 static DateTime ActivityToday(JsonNode data)=>DayOf(S(data,"today"))??DateTime.Today;
 static StackPanel MapLegend()
 {
  var legend=Across(Muted("Menos",11.5));for(int level=0;level<=ActivityMap.Levels;level++)legend.Children.Add(new Border{Width=11,Height=11,CornerRadius=new CornerRadius(3),Background=ActivityMap.Tone(level),Margin=new Thickness(level==0?7:3,0,0,0),VerticalAlignment=VerticalAlignment.Center});
  var more=Muted("Mais",11.5);more.Margin=new Thickness(7,0,0,0);legend.Children.Add(more);legend.HorizontalAlignment=HorizontalAlignment.Right;return legend;
 }
 static StackPanel ActivityYear(JsonNode data)
 {
  var days=ActivityDays(data);string rest=Counted(days.Count(d=>d.Value.Requests>0),"dia ativo","dias ativos")+" no último ano";
  var head=new DockPanel{Margin=new Thickness(0,20,0,12)};var told=Muted(rest,12.5);AutomationProperties.SetLiveSetting(told,AutomationLiveSetting.Polite);DockPanel.SetDock(told,Dock.Right);head.Children.Add(told);head.Children.Add(Label("Atividade neste computador",15,true));
  var map=new ActivityMap(days,ActivityToday(data),365){HorizontalAlignment=HorizontalAlignment.Left};AutomationProperties.SetName(map,$"Atividade do último ano: {rest}. Use as setas para percorrer os dias.");
  map.Pointed=(day,found)=>told.Text=day is not {} one?rest:one.ToString("ddd",brazil).TrimEnd('.')+", "+ShortDay(one)+" · "+(found.Requests==0?"sem mensagens":$"{Counted(found.Requests,"mensagem","mensagens")} · {Compact(found.Tokens)} tokens");
  var legend=MapLegend();legend.Margin=new Thickness(0,8,0,0);return Stack(head,map,legend);
 }
 static StackPanel ActivityInsights(JsonNode data)
 {
  var body=Stack(Label("Resumo",15,true));long total=Math.Max(1,Amount(data["tokens"])),asked=Amount(data["requests"]);
  void Fact(string name,string value,string help="")
  {
   var line=new DockPanel{MinHeight=36,Background=Brushes.Transparent};if(help!="")line.ToolTip=new TextBlock{Text=help,TextWrapping=TextWrapping.Wrap,MaxWidth=300};
   var text=OneLine(Label(value,13.5));text.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(text,Dock.Right);line.Children.Add(text);line.Children.Add(OneLine(Muted(name,13)));body.Children.Add(line);
  }
  var first=Rows(data,"providers").FirstOrDefault();Fact("Provedor mais usado",first is null?"Nenhum ainda":$"{ProviderName(S(first,"provider"))} · {Math.Round(100d*Amount(first["tokens"])/total)}%");
  string[] week=["segunda-feira","terça-feira","quarta-feira","quinta-feira","sexta-feira","sábado","domingo"];Fact("Dia mais movimentado",int.TryParse(S(data,"busiest"),out var day)&&day is >=0 and <7?week[day]:"Nenhum ainda");
  Fact("Média por mensagem",asked==0?"Nenhuma ainda":Compact(Amount(data["tokens"])/asked)+" tokens");
  // A yardstick of the price tables: with a subscription nobody pays it.
  bool whole=True(data,"costComplete");Fact("Custo estimado",double.TryParse(S(data,"cost"),NumberStyles.Float,CultureInfo.InvariantCulture,out var cost)?(whole?"":"mais de ")+"US$ "+cost.ToString("N2",brazil):"Sem preço conhecido",
   "Quanto custaria pela tabela de preços da API. Quem usa a assinatura não paga este valor."+(whole?"":" Alguns modelos não têm preço publicado e ficaram de fora."));return body;
 }
 StackPanel ActivityAgents(JsonNode data)
 {
  var body=Stack(Label("Agentes mais ativos",15,true));var agents=Rows(data,"agents").ToList();if(agents.Count==0){var none=Muted("Ninguém trabalhou ainda.",13);none.Margin=new Thickness(0,10,0,0);body.Children.Add(none);}
  foreach(var one in agents){
   string name=S(one,"name"),much=Compact(Amount(one["tokens"]))+" tokens";var line=new DockPanel{MinHeight=36};var face=Avatar(one,24);face.Margin=new Thickness(0,0,10,0);DockPanel.SetDock(face,Dock.Left);line.Children.Add(face);
   var said=Muted(much,13);said.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(said,Dock.Right);line.Children.Add(said);line.Children.Add(OneLine(Label(name,13.5)));
   var row=Plain(line,"Abrir "+name,()=>OpenMeasuredAgent(one));row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Margin=new Thickness(-8,0,-8,0);row.Padding=new Thickness(8,0,8,0);AutomationProperties.SetHelpText(row,much);body.Children.Add(row);
  }
  return body;
 }
 StackPanel ActivityModels(JsonNode data)
 {
  var head=Label("Uso por modelo",15,true);head.Margin=new Thickness(0,28,0,6);var body=Stack(head);var models=Rows(data,"models").ToList();double total=Math.Max(1,Amount(data["tokens"])),most=Math.Max(1,models.Max(m=>Amount(m["tokens"])));
  foreach(var one in models){
   string provider=S(one,"provider"),name=S(one,"model")==""?ProviderName(provider)+" padrão":ModelName(provider,S(one,"model"));long part=Amount(one["tokens"]);string percent=PartOf(part,total);
   var line=new Grid{MinHeight=36,Background=Brushes.Transparent,ToolTip=$"{name}: {Compact(part)} tokens"};foreach(var width in new[]{new GridLength(28),new GridLength(170),new GridLength(1,GridUnitType.Star),new GridLength(104)})line.ColumnDefinitions.Add(new(){Width=width});
   var mark=Symbol(ProviderIcon(provider),16);mark.HorizontalAlignment=HorizontalAlignment.Left;var said=Muted(percent,13);said.HorizontalAlignment=HorizontalAlignment.Right;
   InColumns(line,mark,OneLine(Label(name,13.5)),MiniBar(part/most,Series(provider),8),said);AutomationProperties.SetName(line,$"{name}, {percent}");body.Children.Add(line);
  }
  return body;
 }
 static string PartOf(double part,double total){var share=total<=0?0:part/total*100;return share<=0?"0%":share<1?"menos de 1%":Math.Round(share)+"%";}
 static void InColumns(Grid line,params UIElement[] pieces){for(int i=0;i<pieces.Length;i++){Grid.SetColumn(pieces[i],i);line.Children.Add(pieces[i]);}}
 // A part of the whole width, with the rest of it behind.
 static Grid MiniBar(double part,Brush ink,double tall)
 {
  part=double.IsFinite(part)?Math.Clamp(part,0,1):0;var fill=new Grid();fill.ColumnDefinitions.Add(new(){Width=new GridLength(part,GridUnitType.Star),MinWidth=part>0?tall:0});fill.ColumnDefinitions.Add(new(){Width=new GridLength(1-part,GridUnitType.Star)});
  if(part>0)fill.Children.Add(new Border{Background=ink,CornerRadius=new CornerRadius(tall/2)});return new Grid{Height=tall,VerticalAlignment=VerticalAlignment.Center,Children={new Border{Background=Tone("Selection"),CornerRadius=new CornerRadius(tall/2)},fill}};
 }
 async Task OpenMeasuredAgent(JsonNode one)
 {
  if(!True(one,"voice")){await OpenFoundAgent(one);return;}
  settingsDetail=null;await Navigate("Voz");
 }
 Border AccountFacts()
 {
  var user=opusData?["user"];var body=new StackPanel();
  AccountFact(body,"E-mail",S(user,"email"));AccountFact(body,"Conta criada em",S(user,"since") is {Length:>0} since?DateLabel(since):"");AccountFact(body,"Login feito em",S(user,"entered") is {Length:>0} entered?DateLabel(entered,true):"");AccountFact(body,"ID da conta",S(user,"id"),true);
  return Section("Conta","Conversas, agentes e notas ficam neste computador.",body);
 }
}
