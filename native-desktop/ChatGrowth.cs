using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;

public partial class MainWindow
{
 bool growthOpen,growthSaved;
 int growthGroup,growthRevision;
 string growthKey="";
 JsonNode? growthData;

 FrameworkElement ChatPanelTabs()
 {
  var line=new DockPanel{Margin=new Thickness(12,6,8,6)};
  var close=IconButton("close","Fechar painel da conversa",ToggleChatPanel,28);
  DockPanel.SetDock(close,Dock.Right);line.Children.Add(close);
  Button Tab(string icon,string name,bool current,Func<Task> action)
  {
   var tab=Plain(WithIcon(icon,name,Tone(current?"Ink":"Muted"),13),"Aba "+name,action);
   tab.Background=current?Tone("Selection"):Brushes.Transparent;
   tab.Padding=new Thickness(10,6,10,6);tab.Margin=new Thickness(0,0,4,0);
   AutomationProperties.SetItemStatus(tab,current?"Selecionada":"");
   return tab;
  }
  var tabs=new WrapPanel();
  tabs.Children.Add(Tab("list","Conversa",!growthOpen,async()=>{
   if(!growthOpen)return;
   ShowChatPanel();await RefreshPanel();
  }));
  tabs.Children.Add(Tab("sparkles","Evoluir",growthOpen,OpenGrowth));
  line.Children.Add(tabs);
  return new Border{Child=line,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1)};
 }

 async Task OpenGrowth()
 {
  if(VoiceChat||messages is null||chatGrid is null)return;
  if(agentSettingsOpen){if(!LeaveAgentSettings())return;settingsDetail=null;}
  agentRosterOpen=false;
  ShowChatPanel(evolve:true);
  await RefreshGrowth();
 }

 async Task RefreshGrowth(string operation="list",string id="")
 {
  var host=panelBody;var epoch=generation;var owner=agent;var selected=chat;var revision=++growthRevision;
  bool Current()=>growthOpen&&host==panelBody&&epoch==generation&&owner==agent&&chat==selected&&revision==growthRevision;
  if(host is null)return;
  if(operation=="list"){
   host.Children.Clear();host.Children.Add(PanelNote("Buscando sugestões…"));
  }
  try{
   var page=await Workspace("growth",new{chat=selected,agent=owner,operation,id});
   if(!Current())return;
   growthData=page;PaintGrowth();
  }catch(Exception ex)when(ex is IOException or System.Net.Http.HttpRequestException or TaskCanceledException){
   if(!Current())return;
   host.Children.Clear();
   host.Children.Add(PanelNote(ex.Message));
   host.Children.Add(ActionButton("Tentar de novo","refresh",()=>RefreshGrowth()));
  }
 }

 void InsertSuggestion(string text)
 {
  if(prompt is null||messages is null||!growthOpen)return;
  var field=prompt;
  // Keep the draft, attachments, model and access mode. Only the normal Send action can run it.
  field.AppendText((string.IsNullOrWhiteSpace(field.Text)?"":"\n\n")+text);
  field.CaretIndex=field.Text.Length;
  if(chatGrid!.ActualWidth<760||!Prefers("chatPanel"))HideChatPanel();
  _=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{
   if(field!=prompt)return;
   field.Focus();field.ScrollToEnd();
  });
 }

 FrameworkElement GrowthRow(JsonNode item,bool saved)
 {
  var title=S(item,"title");var text=S(item,"prompt");
  var heading=Label(title,13.5,true);
  var preview=Muted(text,13);preview.LineHeight=18;preview.Margin=new Thickness(0,4,0,0);
  var use=Plain(Stack(heading,preview),"Usar "+title,()=>{InsertSuggestion(text);return Task.CompletedTask;});
  use.ToolTip="Adicionar ao rascunho";AutomationProperties.SetHelpText(use,text);
  use.Padding=new Thickness(9,9,4,10);use.HorizontalContentAlignment=HorizontalAlignment.Stretch;
  var star=IconButton("star",(saved?"Remover dos salvos ":"Salvar ")+title,
   ()=>RefreshGrowth(saved?"remove":"save",S(item,"id")),28);
  star.Content=Symbol("star",16,Tone(saved?"Accent":"Muted"));star.VerticalAlignment=VerticalAlignment.Top;
  star.Margin=new Thickness(0,4,2,0);
  var row=new DockPanel();
  DockPanel.SetDock(star,Dock.Right);row.Children.Add(star);row.Children.Add(use);
  return new Border{Child=row,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1)};
 }

 void PaintGrowth()
 {
  if(panelBody is null||growthData is null)return;
  var host=panelBody;
  var saved=Rows(growthData,"saved").ToList();
  var ids=saved.Select(i=>S(i,"id")).ToHashSet();
  var groups=Rows(growthData,"groups").ToList();
  host.Children.Clear();
  var header=new DockPanel{Margin=new Thickness(9,7,3,0)};
  var title=Label(growthSaved?"Salvas":S(growthData,"turn")==""?"Para começar":"Próximos passos",16,true);
  AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level2);
  var toggle=Plain(WithIcon(growthSaved?"back":"star",growthSaved?"Voltar":$"Salvas · {saved.Count}",Tone("Muted"),12),
   growthSaved?"Voltar às sugestões":"Sugestões salvas",()=>{growthSaved=!growthSaved;PaintGrowth();return Task.CompletedTask;});
  toggle.Padding=new Thickness(6,5,6,5);DockPanel.SetDock(toggle,Dock.Right);
  header.Children.Add(toggle);header.Children.Add(title);
  host.Children.Add(header);
  var hint=PanelNote(growthSaved?"Só deste agente. Clique para usar no rascunho.":"Clique em uma ideia para editar antes de enviar.");
  hint.Margin=new Thickness(9,3,6,8);host.Children.Add(hint);
  if(growthSaved&&saved.Count==0){
   host.Children.Add(EmptyPanel("star","Nenhuma sugestão salva","Use a estrela ao lado de uma ideia para guardá-la aqui."));
   return;
  }
  void Add(IEnumerable<JsonNode> items){
   foreach(var item in items)host.Children.Add(GrowthRow(item,ids.Contains(S(item,"id"))));
  }
  if(growthSaved){Add(saved);return;}
  Add(Rows(growthData,"suggestions"));
  if(groups.Count==0)return;
  var other=Label("Outros caminhos",14,true);other.Margin=new Thickness(9,22,0,10);
  host.Children.Add(other);
  growthGroup=Math.Min(growthGroup,groups.Count-1);
  var categories=new WrapPanel{Margin=new Thickness(5,0,0,4)};
  foreach(var group in groups){
   var index=groups.IndexOf(group);bool on=index==growthGroup;
   var option=Button(S(group,"name"),()=>{growthGroup=index;PaintGrowth();return Task.CompletedTask;});
   option.FontSize=12.5;option.Padding=new Thickness(10,5,10,5);option.Margin=new Thickness(0,0,4,3);
   option.BorderThickness=new Thickness(0);option.Foreground=Tone(on?"Ink":"Muted");
   option.Background=on?Tone("Selection"):Brushes.Transparent;
   AutomationProperties.SetItemStatus(option,on?"Selecionada":"");
   categories.Children.Add(option);
  }
  host.Children.Add(categories);
  Add(Rows(groups[growthGroup],"items"));
 }
}
