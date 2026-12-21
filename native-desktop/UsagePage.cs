using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// Configurações → Uso e limites, the part that says what was used: cost, tokens, days, models and agents.
// Everything is counted on this computer; the cost is what the price table of the API would ask, never a bill.
public partial class MainWindow
{
 static readonly (string Value,string Label)[] usagePeriods=[("7","7 dias"),("30","30 dias"),("90","90 dias"),("365","1 ano")],usageMeasures=[("cost","Custo"),("tokens","Tokens")],usageSplits=[("models","Modelo"),("agents","Agente"),("daily","Dia")];
 const int UsageRows=8,WeeklyFrom=100;
 string usageView="use",usageAgent="",usageMeasure="cost",usagePeriod="30",usageSplit="models";bool usageWhole,usageNotes;JsonNode? usageData;StackPanel? usageBody;

 // The page has two parts. An option found by the search, a ring of the side or a notice opens the limits.
 void UsageOpens(string option)=>usageView=option is "" or "Detalhamento"?"use":"limits";
 async Task UsageAndLimits()
 {
  var body=new StackPanel();bool use=usageView=="use";quotaPanel=null;UIElement content;
  if(use){content=usageBody=new StackPanel();await LoadUsage();}else{usageBody=null;content=await LimitOptions();}
  var top=new DockPanel{Margin=new Thickness(0,0,0,use?22:12)};
  var views=Segments("Uso ou limites",[("use","Uso"),("limits","Limites")],usageView,async value=>{usageView=value;await UsageAndLimits();});DockPanel.SetDock(views,Dock.Left);top.Children.Add(views);
  if(use)top.Children.Add(UsageFilters());else top.Children.Add(new Border());
  body.Children.Add(top);body.Children.Add(content);ShowSettingsContent("","",body,null);if(use)PaintUsage();
 }
 async Task LoadUsage()
 {
  try{usageData=await Workspace("usage",new{days=int.Parse(usagePeriod,CultureInfo.InvariantCulture),agent=usageAgent});}
  catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){usageData=null;}
 }
 // What is on the screen stays until the new numbers arrive.
 async Task ReloadUsage(){await LoadUsage();usageWhole=false;PaintUsage();}

 Border Segments(string name,(string Value,string Label)[] choices,string selected,Func<string,Task> pick)
 {
  var row=new StackPanel{Orientation=Orientation.Horizontal};
  foreach(var (value,label) in choices){
   bool here=value==selected;var button=ViewTab(label,label,()=>here?Task.CompletedTask:pick(value));PaintTab(button,here);button.Padding=new Thickness(11,4,11,4);button.Margin=new Thickness(0);Corner.SetRadius(button,new CornerRadius(7));
   AutomationProperties.SetHelpText(button,here?"Selecionado":name);row.Children.Add(button);
  }
  return new Border{Child=row,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(2),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
 }
 WrapPanel UsageFilters()
 {
  var row=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(PcLoad());
  void Filter(string name,(string Value,string Label)[] choices,string selected,Action<string> changed){var box=Choice(name,choices,selected,changed);CompactChoice(box);box.MaxWidth=170;box.FontSize=13;box.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(box);}
  var agents=Rows(usageData,"choices").Select(a=>(S(a,"id"),S(a,"name"))).ToList();
  Filter("Agente do uso",[("","Todos os agentes"),..agents],usageAgent,value=>{usageAgent=value;_=Run(ReloadUsage);});
  Filter("Medida do uso",usageMeasures,usageMeasure,value=>{usageMeasure=value;PaintUsage();});
  Filter("Período do uso",usagePeriods,usagePeriod,value=>{usagePeriod=value;_=Run(ReloadUsage);});
  var again=IconButton("refresh","Atualizar uso",ReloadUsage,28);again.VerticalAlignment=VerticalAlignment.Center;again.Margin=new Thickness(4,0,0,0);row.Children.Add(again);return row;
 }

 bool ByCost=>usageMeasure=="cost";
 static double? Cost(JsonNode? node)=>double.TryParse(S(node,"cost"),NumberStyles.Float,CultureInfo.InvariantCulture,out var value)?value:null;
 static string Money(double value)=>value>0&&value<.01?"menos de US$ 0,01":"US$ "+value.ToString("N2",brazil);
 static string UsagePart(double part,double whole){double n=whole<=0?0:part/whole*100;return n>0&&n<.1?"menos de 0,1%":n.ToString("0.#",brazil)+"%";}
 static string FromCache(JsonNode? node)=>double.TryParse(S(node,"cacheShare"),NumberStyles.Float,CultureInfo.InvariantCulture,out var value)?UsagePart(value,1):"–";
 // Some tokens may belong to a model that is not in the price table.
 static string CostText(JsonNode? node)=>Cost(node) is {} cost?Money(cost)+(True(node,"costComplete")?"":"+"):Amount(node?["tokens"])>0?"sem preço":"–";
 string ModelTitle(JsonNode one)=>S(one,"model")==""?ProviderName(S(one,"provider"))+" padrão":ModelName(S(one,"provider"),S(one,"model"));
 static Border UsageDot(string provider)=>new(){Width=8,Height=8,CornerRadius=new CornerRadius(4),Background=Series(provider),VerticalAlignment=VerticalAlignment.Center};

 void PaintUsage()
 {
  if(usageBody is not {} body)return;body.Children.Clear();
  if(usageData is not {} data){body.Children.Add(EmptyPanel("gauge","Não foi possível ler o uso","O serviço local não respondeu.",ActionButton("Tentar de novo","refresh",ReloadUsage)));return;}
  if(Amount(data["total"]?["requests"])==0){body.Children.Add(EmptyPanel("gauge","Nada usado neste período",usageAgent==""?"O uso aparece aqui depois do primeiro pedido.":"Este agente não recebeu pedidos nestes dias."));return;}
  FrameworkElement summary=UsageSummary(data),chart=UsageDaily(data);var head=new Grid();head.ColumnDefinitions.Add(new());head.ColumnDefinitions.Add(new());head.RowDefinitions.Add(new(){Height=GridLength.Auto});head.RowDefinitions.Add(new(){Height=GridLength.Auto});head.Children.Add(summary);head.Children.Add(chart);
  void Arrange(bool narrow)
  {
   head.ColumnDefinitions[0].Width=narrow?new GridLength(1,GridUnitType.Star):new GridLength(236);head.ColumnDefinitions[1].Width=narrow?new GridLength(0):new GridLength(1,GridUnitType.Star);
   Grid.SetColumn(chart,narrow?0:1);Grid.SetRow(chart,narrow?1:0);chart.Margin=new Thickness(narrow?0:28,narrow?20:0,0,0);
  }
  Arrange(false);head.SizeChanged+=(_,e)=>{if(e.WidthChanged)Arrange(e.NewSize.Width<560);};
  body.Children.Add(head);body.Children.Add(UsageTotals(data));body.Children.Add(UsageBreakdown(data));body.Children.Add(UsageFoot(data));
 }
 StackPanel UsageSummary(JsonNode data)
 {
  var total=data["total"];double known=Cost(total)??0;long tokens=Amount(total?["tokens"]);
  var hero=new TextBlock{FontSize=44,FontWeight=FontWeights.SemiBold,Foreground=Tone("Ink"),TextTrimming=TextTrimming.CharacterEllipsis};
  if(!ByCost)hero.Text=Compact(tokens);
  else if(Cost(total) is null)hero.Inlines.Add(new Run("Sem preço"){FontSize=28});
  else{hero.Inlines.Add(new Run("US$ "){FontSize=20,Foreground=Tone("Muted")});hero.Inlines.Add(new Run(known.ToString("N2",brazil)));}
  AutomationProperties.SetName(hero,ByCost?"Custo estimado: "+CostText(total):"Tokens: "+tokens.ToString("N0",brazil));
  var body=Stack(hero);void Say(string text,double above=3){var line=Muted(text,13);line.Margin=new Thickness(0,above,0,0);body.Children.Add(line);}
  Say(Counted(Amount(data["chats"]),"conversa","conversas")+(ByCost?" · estimativa da API":" · tokens do período"),6);Say(FromCache(total)+" da entrada veio do cache");
  var lost=Rows(data,"missing").ToList();
  if(lost.Count>0){long many=lost.Sum(m=>Amount(m["requests"]));Say($"{Counted(many,"pedido","pedidos")} do {string.Join(" e do ",lost.Select(m=>ProviderName(S(m,"provider"))))} {(many==1?"terminou":"terminaram")} sem informar tokens e {(many==1?"ficou":"ficaram")} fora dos totais.",12);}
  var unpriced=Rows(data,"models").Where(m=>Cost(m) is null).Select(ModelTitle).ToList();if(ByCost&&unpriced.Count>0)Say($"Sem preço na tabela: {string.Join(", ",unpriced)}.",lost.Count>0?6:12);
  var list=new StackPanel{Margin=new Thickness(0,18,0,0)};
  foreach(var one in Rows(data,"providers")){
   string provider=S(one,"provider");long used=Amount(one["tokens"]);var line=new DockPanel();var value=Label(ByCost?CostText(one):Compact(used),13.5,true);value.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
   var mark=Symbol(ProviderIcon(provider),15);mark.Margin=new Thickness(9,0,8,0);line.Children.Add(Across(UsageDot(provider),mark,Label(ProviderName(provider),13.5,true)));
   var below=Muted(ByCost?(Cost(one) is {} cost?UsagePart(cost,known)+" do custo · ":"")+Compact(used)+" tokens":UsagePart(used,tokens)+" dos tokens · "+CostText(one),12.5);below.Margin=new Thickness(17,4,0,0);
   list.Children.Add(new Border{Child=Stack(line,below),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,11,0,11)});
  }
  body.Children.Add(list);return body;
 }

 // A day a bar; a long period goes by weeks, so each bar still has a body.
 static List<(DateTime From,DateTime To,List<JsonNode> Parts)> UsageSpans(JsonNode data)
 {
  var days=Rows(data,"daily").Where(d=>DayOf(S(d,"day")) is not null).ToDictionary(d=>DayOf(S(d,"day"))!.Value,d=>Rows(d,"providers").ToList());var spans=new List<(DateTime,DateTime,List<JsonNode>)>();
  if(DayOf(S(data,"from")) is not {} first||DayOf(S(data,"today")) is not {} last)return spans;
  // A period that starts long before the first request would be mostly empty.
  if((last-first).Days>=30&&DayOf(S(data,"since")) is {} since&&since>first)first=since>last.AddDays(-29)?last.AddDays(-29):since;
  int length=(last-first).Days+1>WeeklyFrom?7:1;
  for(var end=last;end>=first;end=end.AddDays(-length)){
   var from=end.AddDays(1-length);if(from<first)from=first;var parts=new List<JsonNode>();
   for(var day=from;day<=end;day=day.AddDays(1))if(days.TryGetValue(day,out var found))parts.AddRange(found);
   spans.Insert(0,(from,end,parts));
  }
  return spans;
 }
 StackPanel UsageDaily(JsonNode data)
 {
  var spans=UsageSpans(data);string[] names=["claude","codex","agy"];double Of(JsonNode one)=>ByCost?Cost(one)??0:Amount(one["tokens"]);bool weekly=spans.Count>0&&spans[^1].To>spans[^1].From;
  var bars=spans.Select(s=>new UsageChart.Bar(s.From,s.To,names.Select(n=>new UsageChart.Part(n,s.Parts.Where(p=>S(p,"provider")==n).Sum(Of),Series(n))).ToList())).ToList();
  double step=UsageChart.Step(bars.Select(b=>b.Total).DefaultIfEmpty(0).Max());int places=step>=1?0:Math.Clamp((int)Math.Ceiling(-Math.Log10(step)-1e-9),2,5);
  var chart=new UsageChart(bars,value=>ByCost?"US$ "+value.ToString("N"+places,brazil):Compact((long)value)){Height=236};
  string title=(ByCost?"Custo":"Tokens")+(weekly?" por semana":" por dia");AutomationProperties.SetName(chart,$"{title}. Use as setas para percorrer o gráfico.");AutomationProperties.SetLiveSetting(chart,AutomationLiveSetting.Polite);
  var tip=new Border{Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(11,8,12,9),Visibility=Visibility.Collapsed};
  var over=new Canvas{IsHitTestVisible=false};over.Children.Add(tip);
  chart.Pointed=(bar,middle)=>{
   if(bar is null){tip.Visibility=Visibility.Collapsed;return;}
   var parts=spans.First(s=>s.From==bar.From).Parts;string when=bar.From==bar.To?WeekDay(bar.From):ShortDay(bar.From)+" a "+ShortDay(bar.To);var inside=Stack(Muted(when,12));var said=new List<string>{when};
   foreach(var name in names){
    var mine=parts.Where(p=>S(p,"provider")==name).ToList();if(mine.Count==0)continue;long used=mine.Sum(p=>Amount(p["tokens"]));
    string much=!ByCost?Compact(used):mine.Any(p=>Cost(p) is not null)?Money(mine.Sum(p=>Cost(p)??0)):used>0?"sem preço":"sem dados";said.Add(ProviderName(name)+" "+much);
    var value=Label(much,13,true);value.Margin=new Thickness(8,0,7,0);var line=Across(new Border{Width=12,Height=3,CornerRadius=new CornerRadius(1.5),Background=Series(name),VerticalAlignment=VerticalAlignment.Center},value,Muted(ProviderName(name),12.5));line.Margin=new Thickness(0,5,0,0);inside.Children.Add(line);
   }
   long asked=parts.Sum(p=>Amount(p["requests"]));var count=Muted(asked==0?"Sem mensagens":Counted(asked,"mensagem","mensagens"),12);count.Margin=new Thickness(0,5,0,0);inside.Children.Add(count);
   AutomationProperties.SetItemStatus(chart,string.Join(", ",said));tip.Child=inside;tip.Visibility=Visibility.Visible;tip.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
   // Beside the bar, on the side that has room, so it never covers what it explains.
   double wide=tip.DesiredSize.Width,left=middle+14+wide<=chart.ActualWidth?middle+14:middle-14-wide;Canvas.SetLeft(tip,Math.Max(0,left));Canvas.SetTop(tip,8);
  };
  var table=Plain(Muted("Ver dados diários",12.5),"Ver dados diários",()=>{usageSplit="daily";usageWhole=false;PaintUsage();Dispatcher.BeginInvoke(()=>SettingOnPage("Detalhamento")?.BringIntoView(),DispatcherPriority.Loaded);return Task.CompletedTask;});
  table.Padding=new Thickness(8,3,8,3);table.Margin=new Thickness(0,0,-8,0);table.HorizontalAlignment=HorizontalAlignment.Right;
  var head=new DockPanel{Margin=new Thickness(0,6,0,10)};DockPanel.SetDock(table,Dock.Right);head.Children.Add(table);head.Children.Add(Label(title,14,true));
  return Stack(head,new Grid{Children={chart,over}});
 }
 static string WeekDay(DateTime day)=>day.ToString("ddd",brazil).TrimEnd('.')+", "+ShortDay(day);

 static StackPanel UsageTotals(JsonNode data)
 {
  var total=data["total"];long Of(string key)=>Amount(total?[key]);var grid=new UniformGrid{Columns=4};
  // Columns of one width, as many as fit.
  grid.SizeChanged+=(_,e)=>{if(e.WidthChanged)grid.Columns=e.NewSize.Width<520?2:4;};
  foreach(var (name,value,detail) in new[]{
   ("Tokens",Of("tokens"),"Entrada nova, gravação no cache e saída. Não conta a leitura do cache."),("Entrada nova",Of("inputTokens"),"Texto enviado que não estava no cache."),
   ("Gravados no cache",Of("cacheWriteTokens"),"Contexto guardado para os próximos pedidos."),("Saída",Of("outputTokens"),"O que o modelo escreveu."),
   ("Lidos do cache",Of("cacheReadTokens"),"Contexto que já estava guardado. Custa bem menos que a entrada nova."),("Total processado",Of("tokens")+Of("cacheReadTokens"),"Os tokens do período com a leitura do cache."),
   ("Mensagens suas",Of("requests"),"Pedidos enviados no período."),("Respostas medidas",Amount(data["measured"]),"Pedidos que terminaram e informaram os tokens.")}){
   var number=OneLine(Label(value<10_000?value.ToString("N0",brazil):Compact(value),17,true));number.Margin=new Thickness(0,3,0,0);var cell=Stack(OneLine(Muted(name,12.5)),number);cell.Margin=new Thickness(0,0,12,18);cell.Background=Brushes.Transparent;
   cell.ToolTip=new TextBlock{Text=$"{value.ToString("N0",brazil)}. {detail}",TextWrapping=TextWrapping.Wrap,MaxWidth=280};AutomationProperties.SetName(cell,$"{name}: {value.ToString("N0",brazil)}");grid.Children.Add(cell);
  }
  var head=Label("Totais",15,true);head.Margin=new Thickness(0,26,0,14);AutomationProperties.SetHeadingLevel(head,AutomationHeadingLevel.Level2);return Stack(head,grid);
 }

 // The rows of the chosen view: what is shown at the left, its name and its numbers.
 List<(UIElement Face,string Title,JsonNode Node)> UsageLines(JsonNode data)
 {
  var rows=new List<(UIElement,string,JsonNode)>();
  if(usageSplit=="daily"){
   foreach(var day in Rows(data,"daily").Reverse()){
    if(DayOf(S(day,"day")) is not {} date)continue;var parts=Rows(day,"providers").ToList();long Of(string key)=>parts.Sum(p=>Amount(p[key]));
    var costs=parts.Select(Cost).OfType<double>().ToList();long read=Of("cacheReadTokens"),entered=read+Of("inputTokens")+Of("cacheWriteTokens");
    var sum=new JsonObject{["tokens"]=Of("tokens"),["cost"]=costs.Count==0?null:costs.Sum(),["costComplete"]=parts.All(p=>True(p,"costComplete")),["cacheShare"]=entered==0?null:(double)read/entered};
    rows.Add((OneLine(Label(WeekDay(date),13.5)),WeekDay(date),sum));
   }
   return rows;
  }
  foreach(var one in Rows(data,usageSplit)){
   bool agents=usageSplit=="agents",gone=agents&&S(one,"id")=="";string title=gone?"Agentes apagados":agents?S(one,"name"):ModelTitle(one);
   FrameworkElement face=gone?Symbol("trash",16,Tone("Muted")):agents?Avatar(one,20):Symbol(ProviderIcon(S(one,"provider")),16);
   var words=OneLine(Label(title,13.5));words.Margin=new Thickness(10,0,0,0);var line=new DockPanel();var holder=new Border{Width=20,Child=face};DockPanel.SetDock(holder,Dock.Left);line.Children.Add(holder);line.Children.Add(words);rows.Add((line,title,one));
  }
  return rows;
 }
 Border UsageBreakdown(JsonNode data)
 {
  var total=data["total"];double whole=ByCost?Cost(total)??0:Amount(total?["tokens"]);var rows=UsageLines(data);
  Grid Line(params UIElement[] cells)
  {
   var grid=new Grid{MinHeight=38};foreach(var width in new[]{new GridLength(1,GridUnitType.Star),new GridLength(112),new GridLength(84),new GridLength(86),new GridLength(86)})grid.ColumnDefinitions.Add(new(){Width=width});InColumns(grid,cells);return grid;
  }
  TextBlock Cell(string text,bool quiet=false){var cell=quiet?Muted(text,13):Label(text,13);cell.HorizontalAlignment=HorizontalAlignment.Right;cell.TextWrapping=TextWrapping.NoWrap;Typography.SetNumeralAlignment(cell,FontNumeralAlignment.Tabular);return cell;}
  var table=new StackPanel();table.Children.Add(Line(Muted(usageSplits.First(s=>s.Value==usageSplit).Label,12.5),Cell("Custo",true),Cell("Parte",true),Cell("Tokens",true),Cell("Do cache",true)));
  foreach(var (face,title,node) in usageWhole?rows:rows.Take(UsageRows)){
   long used=Amount(node["tokens"]);string price=CostText(node),part=!ByCost?UsagePart(used,whole):Cost(node) is {} cost?UsagePart(cost,whole):"–";static string Tight(string text)=>text.Replace("menos de ","< ");
   var line=Line(face,Cell(Tight(price),Cost(node) is null),Cell(Tight(part)),Cell(Compact(used)),Cell(FromCache(node)));line.Background=Brushes.Transparent;
   if(Cost(node) is not null&&!True(node,"costComplete"))line.ToolTip="Parte destes tokens é de um modelo sem preço na tabela.";
   AutomationProperties.SetName(line,$"{title}: {price}, {part}, {Compact(used)} tokens");table.Children.Add(new Border{Child=line,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0)});
  }
  if(rows.Count>UsageRows&&!usageWhole){
   var more=Plain(Muted($"Mostrar todos ({rows.Count})",13),"Mostrar todos",()=>{usageWhole=true;PaintUsage();return Task.CompletedTask;});more.HorizontalAlignment=HorizontalAlignment.Left;more.Padding=new Thickness(8,5,8,5);more.Margin=new Thickness(-8,4,0,0);table.Children.Add(more);
  }
  var head=new DockPanel{Margin=new Thickness(0,12,0,8)};var split=Segments("Detalhar por",usageSplits,usageSplit,value=>{usageSplit=value;usageWhole=false;PaintUsage();return Task.CompletedTask;});DockPanel.SetDock(split,Dock.Right);head.Children.Add(split);
  var name=Label("Detalhamento",15,true);AutomationProperties.SetHeadingLevel(name,AutomationHeadingLevel.Level2);head.Children.Add(name);return new Border{Child=Stack(head,table),Tag="Detalhamento"};
 }
 StackPanel UsageFoot(JsonNode data)
 {
  string at=DateTimeOffset.TryParse(S(data,"at"),CultureInfo.InvariantCulture,DateTimeStyles.None,out var moment)?moment.ToLocalTime().ToString("HH:mm",brazil):"",priced=S(data,"pricesAsOf");
  var when=Muted((DayOf(S(data,"since")) is {} since?"Contagem desde "+ShortDay(since)+" · ":"")+"Atualizado às "+at,12.5);
  var about=Muted("O custo é quanto estes tokens custariam pela tabela de preços da API"+(priced==""?"":$", conferida em {DateLabel(priced)}")+". Quem usa a assinatura do Claude ou do ChatGPT não paga este valor. Quando o próprio provedor informa o custo, vale o dele. Entram os pedidos feitos pelo Alvis neste computador; o que foi usado direto no CLI ou no site do provedor fica de fora. O sinal + indica que parte dos tokens é de um modelo sem preço na tabela.",12.5);
  about.MaxWidth=640;about.HorizontalAlignment=HorizontalAlignment.Left;about.Margin=new Thickness(0,6,0,0);about.Visibility=usageNotes?Visibility.Visible:Visibility.Collapsed;
  var turn=new RotateTransform(usageNotes?90:0);var arrow=Symbol("chevron",12,Tone("Muted"));arrow.RenderTransformOrigin=new Point(.5,.5);arrow.RenderTransform=turn;var words=Muted("Sobre estas estimativas",12.5);words.Margin=new Thickness(6,0,0,0);
  var open=Plain(Across(arrow,words),"Sobre estas estimativas",()=>{
   usageNotes=!usageNotes;turn.Angle=usageNotes?90:0;about.Visibility=usageNotes?Visibility.Visible:Visibility.Collapsed;if(usageNotes)Dispatcher.BeginInvoke(()=>about.BringIntoView(),DispatcherPriority.Loaded);return Task.CompletedTask;
  });
  open.HorizontalAlignment=HorizontalAlignment.Left;open.Padding=new Thickness(6,4,8,4);open.Margin=new Thickness(-6,6,0,0);var foot=Stack(when,open,about);foot.Margin=new Thickness(0,22,0,0);return foot;
 }
}
