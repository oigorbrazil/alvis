using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
// Configurações → Armazenamento: how much room Alvis takes, what fills it and what can go away.
public partial class MainWindow
{
 const int StorageAgents=6;
 JsonNode? storage;bool storageMeasuring,storageAll;string storageProblem="";Func<string,bool>? storageConfirm;
 static readonly (string Id,string Name,string Detail,string Tone)[] storageParts=[
  ("agents","Agentes e conversas","Conversas, anexos, memórias e o que os agentes fizeram.","Part1"),
  ("voice","Vozes e modelos","A voz natural e o reconhecimento da fala.","Part2"),
  ("program","Programa","O próprio Alvis.","Part3"),
  ("old","Cópias antigas","O que dá para limpar.","Part4"),
  ("data","Outros dados","Preferências, registros e histórico de versões anteriores.","Muted")];
 static readonly Dictionary<string,(string Name,string Detail)> storageClean=new(){
  ["releases"]=("Versões antigas do aplicativo","Cópias deixadas por atualizações anteriores. A mais recente fica."),
  ["skills"]=("Cópias antigas da skill","Feitas antes de cada atualização da skill coding. Nada as usa."),
  ["former"]=("Pastas com o nome antigo","De quando o aplicativo se chamava Coding Opus e Opus Agent. Tudo já está nas pastas do Alvis.")};
 async Task StoragePage(){PaintStorage();if(storage is null)await MeasureStorage();}
 async Task MeasureStorage()
 {
  if(storageMeasuring)return;storageMeasuring=true;storageProblem="";PaintStorage();
  try{storage=await api.Call("/api/agent-workspace",new{action="storage"},seconds:600);}
  catch(Exception e)when(e is IOException or HttpRequestException or OperationCanceledException){storageProblem="Não foi possível medir. "+Reason(e);}
  finally{storageMeasuring=false;PaintStorage();}
 }
 static long PartSize(JsonNode data,string id)=>Amount(Rows(data,"parts").FirstOrDefault(p=>S(p,"id")==id)?["size"]);
 static string SizeOf(long size)=>size<=0?"0 KB":FileSize(size.ToString(CultureInfo.InvariantCulture));
 void PaintStorage()
 {
  if(route!="Configurações"||agentSettingsOpen||settingsSection!="storage"||settingsDetail is null)return;
  double place=(settingsDetail.Content as ScrollViewer)?.VerticalOffset??0;var content=new StackPanel();
  var again=ActionButton("Medir de novo","refresh",MeasureStorage);if(storageMeasuring)again.Content=WithIcon("refresh","Medindo…",Tone("Ink"));again.IsEnabled=!storageMeasuring;
  if(storageProblem!=""){var problem=Label(storageProblem,13);problem.Foreground=Tone("Warn");problem.Margin=new Thickness(0,0,0,16);AutomationProperties.SetLiveSetting(problem,AutomationLiveSetting.Polite);content.Children.Add(problem);}
  if(storage is null){if(storageMeasuring)content.Children.Add(Muted("Somando o tamanho das pastas…",13));}
  else{
   content.Children.Add(StorageTotal(storage));
   // What can be cleared comes first while it is most of the room.
   var clean=StorageCleanUp(storage);bool first=PartSize(storage,"old")*2>Amount(storage["total"]);
   if(first)content.Children.Add(clean);content.Children.Add(StorageAgentList(storage));if(Rows(storage,"chats").Any())content.Children.Add(StorageChats(storage));if(!first)content.Children.Add(clean);
  }
  SettingsPage("Armazenamento","Quanto o Alvis ocupa neste computador.",content,again);
  if(place>0&&settingsDetail.Content is ScrollViewer view)view.ScrollToVerticalOffset(place);
 }
 static string Measured(string when)
 {
  if(!DateTimeOffset.TryParse(when,out var at))return "";var ago=DateTimeOffset.Now-at;
  return ago.TotalMinutes<1?"Medido agora":ago.TotalHours<1?$"Medido há {(int)ago.TotalMinutes} min":ago.TotalDays<1?$"Medido há {(int)ago.TotalHours} h":"Medido em "+DateLabel(when);
 }
 StackPanel StorageTotal(JsonNode data)
 {
  long total=Amount(data["total"]);var sum=Label(SizeOf(total),30,true);sum.Margin=new Thickness(0,2,0,2);
  var body=Stack(Muted("Alvis em "+S(data,"host"),13),sum,Muted($"{Measured(S(data,"measured"))} · {SizeOf(Amount(data["free"]))} livres neste disco",13));
  var parts=storageParts.Where(p=>PartSize(data,p.Id)>0).ToList();var bar=new Grid{Height=14,Margin=new Thickness(0,18,0,14)};var legend=new WrapPanel();var pieces=new List<Border>();
  void Light(int chosen){for(int i=0;i<pieces.Count;i++)pieces[i].Opacity=chosen<0||chosen==i?1:.25;}
  foreach(var (id,title,detail,tone) in parts){
   int at=pieces.Count;bool starts=at==0,ends=at==parts.Count-1;long size=PartSize(data,id);bar.ColumnDefinitions.Add(new(){Width=new GridLength(size,GridUnitType.Star),MinWidth=6});
   var piece=new Border{Background=Tone(tone),CornerRadius=new CornerRadius(starts?5:1.5,ends?5:1.5,ends?5:1.5,starts?5:1.5),Margin=new Thickness(starts?0:1,0,ends?0:1,0)};Grid.SetColumn(piece,at);bar.Children.Add(piece);pieces.Add(piece);
   string words=$"{SizeOf(size)} · {PartOf(size,total)}";var below=Muted(words,12.5);below.Margin=new Thickness(18,1,0,0);
   var name=Across(new Border{Width=10,Height=10,CornerRadius=new CornerRadius(3),Background=Tone(tone),Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center},Label(title,13));
   var entry=new Border{Child=Stack(name,below),Background=System.Windows.Media.Brushes.Transparent,Padding=new Thickness(0,4,24,6),ToolTip=detail};AutomationProperties.SetName(entry,$"{title}: {words}");legend.Children.Add(entry);
   foreach(var part in new[]{entry,piece}){part.MouseEnter+=(_,_)=>Light(at);part.MouseLeave+=(_,_)=>Light(-1);}
  }
  AutomationProperties.SetName(bar,"Divisão do espaço");body.Children.Add(bar);body.Children.Add(legend);body.Margin=new Thickness(0,0,0,24);return body;
 }
 StackPanel StorageAgentList(JsonNode data)
 {
  var agents=Rows(data,"agents").ToList();double most=Math.Max(1,agents.Select(a=>Amount(a["size"])).DefaultIfEmpty(0).Max());var rows=new StackPanel();
  foreach(var one in agents.Take(storageAll?agents.Count:StorageAgents)){
   var line=new Grid{MinHeight=48};foreach(var width in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),new GridLength(150),new GridLength(84)})line.ColumnDefinitions.Add(new(){Width=width});
   var face=Avatar(one,30);face.Margin=new Thickness(0,0,12,0);string name=S(one,"name"),much=SizeOf(Amount(one["size"]));
   var words=Stack(OneLine(Label(name,14,true)),OneLine(Muted($"{Counted(Amount(one["files"]),"arquivo","arquivos")} · {Counted(Amount(one["chats"]),"conversa","conversas")}",12.5)));words.VerticalAlignment=VerticalAlignment.Center;
   var bar=MiniBar(Amount(one["size"])/most,Tone("Part1"),6);bar.Margin=new Thickness(12,0,0,0);var size=Label(much,13);size.HorizontalAlignment=HorizontalAlignment.Right;
   InColumns(line,face,words,bar,size);AddStorageRow(rows,line,"Abrir "+name,much,()=>OpenMeasuredAgent(one));
  }
  if(agents.Count==0)rows.Children.Add(StorageNote("Nenhum agente ainda."));
  var body=StorageBlock("Agentes",null,rows);
  if(agents.Count>StorageAgents){
   var all=Button(storageAll?"Mostrar menos":$"Mostrar os {agents.Count}",()=>{storageAll=!storageAll;PaintStorage();return Task.CompletedTask;});all.Margin=new Thickness(0,8,0,0);all.HorizontalAlignment=HorizontalAlignment.Left;body.Children.Add(all);
  }
  return body;
 }
 StackPanel StorageChats(JsonNode data)
 {
  var rows=new StackPanel();
  foreach(var one in Rows(data,"chats")){
   string title=S(one,"title"),much=SizeOf(Amount(one["size"]));var line=new DockPanel{MinHeight=48};var size=Label(much,13);size.Margin=new Thickness(16,0,0,0);DockPanel.SetDock(size,Dock.Right);line.Children.Add(size);
   var words=Stack(OneLine(Label(title,14,true)),OneLine(Muted($"{S(one,"agent_name")} · {Counted(Amount(one["files"]),"arquivo","arquivos")} · {Counted(Amount(one["messages"]),"mensagem","mensagens")}",12.5)));words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
   AddStorageRow(rows,line,"Abrir a conversa "+title,much,()=>OpenFoundChat(one));
  }
  return StorageBlock("Maiores conversas",null,rows);
 }
 void AddStorageRow(StackPanel rows,UIElement line,string name,string help,Func<Task> open)
 {
  var row=Plain(line,name,open);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Padding=new Thickness(10,4,10,4);AutomationProperties.SetHelpText(row,help);rows.Children.Add(Lined(rows,row,new Thickness(0,3,0,3)));
 }
 static Border Lined(StackPanel rows,UIElement line,Thickness room)=>new(){Child=line,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,rows.Children.Count==0?0:1,0,0),Padding=room};
 static TextBlock StorageNote(string text){var note=Muted(text,13);note.Margin=new Thickness(10);return note;}
 static StackPanel StorageBlock(string title,UIElement? side,UIElement rows)
 {
  var head=new DockPanel{Margin=new Thickness(0,0,0,10),MinHeight=24};if(side is not null){DockPanel.SetDock(side,Dock.Right);head.Children.Add(side);}
  var name=Label(title,15,true);AutomationProperties.SetHeadingLevel(name,AutomationHeadingLevel.Level2);head.Children.Add(name);
  var body=Stack(head,new Border{Child=Card(rows,"Pane",6,14),Tag=title});body.Margin=new Thickness(0,0,0,28);return body;
 }
 StackPanel StorageCleanUp(JsonNode data)
 {
  var found=Rows(data,"clean").Where(c=>storageClean.ContainsKey(S(c,"id"))).ToList();var rows=new StackPanel();if(found.Count==0)rows.Children.Add(StorageNote("Não há nada para limpar."));
  foreach(var one in found){
   string id=S(one,"id"),much=SizeOf(Amount(one["size"]));var (name,detail)=storageClean[id];var line=new DockPanel{MinHeight=48};
   var clear=Button("Limpar",()=>ClearStorage(id,much));clear.Margin=new Thickness(16,0,0,0);clear.VerticalAlignment=VerticalAlignment.Center;clear.IsEnabled=!storageMeasuring;AutomationProperties.SetName(clear,"Limpar: "+name);DockPanel.SetDock(clear,Dock.Right);line.Children.Add(clear);
   var size=Label(much,13);size.Margin=new Thickness(16,0,0,0);DockPanel.SetDock(size,Dock.Right);line.Children.Add(size);var about=Muted(detail,12.5);about.Margin=new Thickness(0,2,0,0);var words=Stack(Label(name,14,true),about);words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
   rows.Children.Add(Lined(rows,line,new Thickness(10,8,10,8)));
  }
  var sum=found.Sum(c=>Amount(c["size"]));return StorageBlock("Limpar",sum==0?null:Muted("Dá para liberar "+SizeOf(sum),13),rows);
 }
 async Task ClearStorage(string id,string much)
 {
  string question=$"{storageClean[id].Name}: apagar {much}?\n\nNão dá para desfazer. Seus agentes, conversas e notas continuam.";
  if(!(storageConfirm?.Invoke(question)??InApp.Show(this,question,"Limpar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes))return;
  storageMeasuring=true;PaintStorage();
  try{storage=await api.Call("/api/agent-workspace",new{action="clear-storage",part=id},seconds:1800);status.Text=$"{much} liberados.";}
  finally{storageMeasuring=false;PaintStorage();}
 }
}
