using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// Ctrl+K: agents, conversations, projects, notes and settings in one list, from every profile.
public partial class MainWindow
{
 record Finding(string Group,string Title,string Detail,string Snippet,UIElement Mark,Func<Task> Open);
 readonly Grid stage=new(),searchLayer=new(){Visibility=Visibility.Collapsed};
 readonly Dictionary<string,UIElement> turnCards=new();
 readonly List<(Button Row,Finding Item)> findings=[];
 readonly DispatcherTimer searchPause=new(){Interval=TimeSpan.FromMilliseconds(180)};
 TextBox? searchInput;
 StackPanel? searchRows;
 TextBlock? searchNote;
 IInputElement? searchReturn;
 int searchRound,searchPick;
 Point searchPointer;
 bool SearchOpen=>searchLayer.Visibility==Visibility.Visible;
 static readonly CompareInfo reading=CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
 const CompareOptions Loose=CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace;

 void BuildSearch()
 {
  searchPause.Stop();searchPause.Tick-=SearchPaused;searchPause.Tick+=SearchPaused;
  searchLayer.Children.Clear();KeyboardNavigation.SetTabNavigation(searchLayer,KeyboardNavigationMode.Cycle);KeyboardNavigation.SetDirectionalNavigation(searchLayer,KeyboardNavigationMode.None);
  var shade=new Border{Background=new SolidColorBrush(Colors.Black){Opacity=.45}};shade.MouseLeftButtonDown+=(_,_)=>CloseSearch();searchLayer.Children.Add(shade);
  var (field,input)=SearchBox("Buscar em tudo");field.Height=38;input.FontSize=14;input.MaxLength=160;((TextBlock)input.Tag).FontSize=14;searchInput=input;
  searchRows=new StackPanel();searchNote=Muted("",12);searchNote.Margin=new Thickness(8,8,8,2);AutomationProperties.SetLiveSetting(searchNote,AutomationLiveSetting.Polite);
  var keys=Muted("↑ ↓ para escolher · Enter para abrir · Esc para fechar",12);keys.Margin=new Thickness(8,8,8,0);
  var layout=new DockPanel();DockPanel.SetDock(field,Dock.Top);DockPanel.SetDock(keys,Dock.Bottom);DockPanel.SetDock(searchNote,Dock.Bottom);layout.Children.Add(field);layout.Children.Add(keys);layout.Children.Add(searchNote);
  layout.Children.Add(new ScrollViewer{Content=searchRows,Margin=new Thickness(0,8,0,0),Focusable=false});
  var card=new Border{Child=layout,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=new Thickness(12),MaxWidth=640,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(24,48,24,24)};
  searchLayer.Children.Add(card);searchLayer.SizeChanged+=(_,_)=>card.MaxHeight=Math.Max(200,Math.Min(560,searchLayer.ActualHeight-72));
  input.TextChanged+=(_,_)=>{searchRound++;searchPause.Stop();searchPause.Start();};
  searchLayer.PreviewKeyDown-=SearchKeys;searchLayer.PreviewKeyDown+=SearchKeys;
 }
 async void SearchPaused(object? _,EventArgs e){searchPause.Stop();await FindEverywhere();}
 async void SearchKeys(object _,KeyEventArgs e)
 {
  if(e.Key==Key.Escape){e.Handled=true;CloseSearch();}
  else if(e.Key is Key.Down or Key.Up){e.Handled=true;PickFinding(searchPick+(e.Key==Key.Down?1:-1));}
  else if(e.Key==Key.Enter&&searchInput!.IsKeyboardFocused){e.Handled=true;if(!e.IsRepeat)await OpenPicked();}
 }
 async Task OpenPicked()
 {
  // Enter right after typing answers the words on screen, not the previous list.
  if(searchPause.IsEnabled){searchPause.Stop();await FindEverywhere();}
  if(SearchOpen&&searchPick<findings.Count)await OpenFinding(findings[searchPick].Item);
 }
 void ToggleSearch(){if(SearchOpen)CloseSearch();else OpenSearch();}
 void OpenSearch()
 {
  if(searchInput is null||operations>0||LoginOpen)return;CloseNotices();
  searchReturn=Keyboard.FocusedElement;searchLayer.Visibility=Visibility.Visible;searchInput.Clear();searchPause.Stop();
  findings.Clear();searchRows!.Children.Clear();searchNote!.Text="";searchInput.Focus();searchPointer=Mouse.GetPosition(searchLayer);_ = FindEverywhere();
 }
 void CloseSearch(){if(!SearchOpen)return;searchRound++;searchPause.Stop();searchLayer.Visibility=Visibility.Collapsed;searchReturn?.Focus();searchReturn=null;}
 static bool Matches(string text,string query)=>query.Split(' ',StringSplitOptions.RemoveEmptyEntries).All(word=>reading.IndexOf(text,word,Loose)>=0);
 async Task FindEverywhere()
 {
  var round=++searchRound;var query=searchInput!.Text.Trim();var found=new List<Finding>();var note="";
  // The notes live in another service: without a Second Brain the rest still answers.
  async Task<JsonNode?> Notes(){if(query=="")return null;try{return await Library(new{kind="notes",action="list",query,group="",page=0});}catch(Exception){note="As notas não responderam à busca.";return null;}}
  try{
   var notes=Notes();var data=await Workspace("search",new{query});var library=await notes;
   if(round!=searchRound||!SearchOpen)return;
   string Away(JsonNode row)=>S(row,"workspace")==workspace?"":"Perfil "+S(row,"workspace_name");
   static string Joined(params string[] parts)=>string.Join(" · ",parts.Where(p=>p!=""));
   foreach(var a in Rows(data,"agents"))found.Add(new("Agentes",S(a,"name"),Joined(OptionLabel(S(a,"provider")),True(a,"personal")?"":S(a,"project_name"),Away(a)),"",Avatar(a,28),()=>OpenFoundAgent(a)));
   foreach(var c in Rows(data,"chats"))found.Add(new(query==""?"Histórico recente":"Histórico",S(c,"title"),Joined(S(c,"agent_name"),ShortTime(S(c,"updated")),True(c,"archived")?"Arquivada":"",Away(c)),S(c,"snippet"),Avatar(new JsonObject{["id"]=S(c,"agent")},28),()=>OpenFoundChat(c)));
   foreach(var p in Rows(data,"projects"))found.Add(new("Projetos",S(p,"name"),Joined(S(p,"path"),Away(p)),"",Mark("folder"),()=>OpenFoundProject(p)));
   if(query!="")foreach(var one in Spaces.Where(s=>Matches(S(s,"name")+" "+S(s,"about"),query)))found.Add(new("Espaços",S(one,"name"),S(one,"about"),"",SpaceTile(one,28),()=>OpenSpace(S(one,"id"))));
   foreach(var n in Rows(library,"entries").Take(6))found.Add(new("Notas",S(n,"title"),Joined(S(n,"group"),ShortTime(S(n,"updated"))),"",Mark("book"),()=>OpenFoundNote(S(n,"id"),query)));
   if(query!="")foreach(var hit in FindSettings(query,6))found.Add(new("Configurações",hit.Name,hit.Option is {} option?hit.Section.Name+" · "+option.Detail:hit.Section.Description,"",Mark(hit.Section.Icon),()=>{settingsQuery="";return OpenSetting(hit);}));
   if(query!=""&&Matches("Seu Alvis "+VoiceKeywords,query))found.Add(new("Configurações","Seu Alvis","Nome, jeito de falar e voz do seu agente principal.","",Mark("mark"),()=>Navigate("Voz")));
   int total=int.TryParse(S(data,"total"),out var counted)?counted:0,shown=Rows(data,"chats").Count();
   if(query!=""&&total>shown)note=$"Mostrando {shown} de {total} conversas. Escreva mais para refinar."+(note==""?"":" "+note);
   if(found.Count==0)note=query==""?"Nenhuma conversa ainda. Busque agentes, notas, projetos ou configurações.":$"Nada encontrado para “{query}”."+(note==""?"":" "+note);
  }catch(Exception e){if(round!=searchRound||!SearchOpen)return;found.Clear();note=e.Message;}
  ShowFindings(found,query,note);
 }
 static UIElement Mark(string icon)=>new Border{Width=28,Height=28,CornerRadius=new CornerRadius(8),Background=Tone("Selection"),Child=Symbol(icon,18)};
 void ShowFindings(List<Finding> found,string query,string note)
 {
  findings.Clear();searchRows!.Children.Clear();var group="";
  foreach(var item in found){
   if(item.Group!=group){group=item.Group;var heading=Muted(group,12);heading.FontWeight=FontWeights.SemiBold;heading.Margin=new Thickness(10,searchRows.Children.Count==0?4:12,10,4);searchRows.Children.Add(heading);}
   var title=OneLine(Marked(item.Title,query,14,true));var detail=OneLine(Muted(item.Detail,12));var text=Stack(title,detail);text.VerticalAlignment=VerticalAlignment.Center;text.Margin=new Thickness(8,0,0,0);
   if(item.Snippet!=""){var snippet=Marked(item.Snippet,query,12.5);snippet.Margin=new Thickness(0,3,0,0);snippet.MaxHeight=36;snippet.TextTrimming=TextTrimming.CharacterEllipsis;text.Children.Insert(1,snippet);}
   var line=new DockPanel();var mark=(FrameworkElement)item.Mark;mark.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);line.Children.Add(text);
   var row=new Button{Content=line,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Margin=new Thickness(0,0,0,1),Padding=new Thickness(10,7,10,7),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
   Corner.SetRadius(row,new CornerRadius(10));AutomationProperties.SetName(row,item.Group+": "+item.Title+". "+item.Detail);
   // A list that scrolls under a still mouse also reports movement; only a real one changes the choice.
   int place=findings.Count;row.Click+=async(_,_)=>await OpenFinding(item);row.MouseMove+=(_,e)=>{var at=e.GetPosition(searchLayer);if(at==searchPointer)return;searchPointer=at;if(searchPick!=place)PickFinding(place,false);};row.GotKeyboardFocus+=(_,_)=>PickFinding(place);
   findings.Add((row,item));searchRows.Children.Add(row);
  }
  searchNote!.Text=note;searchNote.Visibility=note==""?Visibility.Collapsed:Visibility.Visible;PickFinding(0);
 }
 void PickFinding(int place,bool reveal=true)
 {
  if(findings.Count==0){searchPick=0;AutomationProperties.SetHelpText(searchInput!,"");return;}
  searchPick=Math.Clamp(place,0,findings.Count-1);
  for(int i=0;i<findings.Count;i++)findings[i].Row.Background=i==searchPick?Tone("Selection"):Brushes.Transparent;
  // The first row brings its heading along.
  if(reveal)(searchPick==0?(FrameworkElement)searchRows!.Children[0]:findings[searchPick].Row).BringIntoView();
  AutomationProperties.SetHelpText(searchInput!,"Selecionado: "+AutomationProperties.GetName(findings[searchPick].Row));
 }
 // The same comparison of the search, so "orcamento" also lights up "Orçamento".
 static TextBlock Marked(string value,string query,double size,bool strong=false)
 {
  var text=strong?Label("",size,true):Muted("",size);var words=query.Split(' ',StringSplitOptions.RemoveEmptyEntries);int at=0;
  while(at<value.Length){
   int next=-1,length=0;foreach(var word in words){int place=reading.IndexOf(value.AsSpan(at),word,Loose,out var size2);if(place>=0&&size2>0&&(next<0||place<next)){next=place;length=size2;}}
   if(next<0)break;
   if(next>0)text.Inlines.Add(new Run(value.Substring(at,next)));
   text.Inlines.Add(new Run(value.Substring(at+next,length)){FontWeight=FontWeights.SemiBold,Foreground=Tone("Accent")});at+=next+length;
  }
  if(at<value.Length)text.Inlines.Add(new Run(value[at..]));return text;
 }
 async Task OpenFinding(Finding item){searchReturn=null;CloseSearch();await Run(item.Open);}

 // Leaves the current page the way the history does: drafts stay, unsaved edits ask first.
 async Task<bool> LeaveFor(string place)
 {
  if(!LeaveAgentSettings()||route=="Second Brain"&&!LeaveNote())return false;
  RememberComposer();noteEditing=false;settingsDetail=null;agentRosterOpen=false;
  if(workspace!=place||Rows(catalog,"bots").Count()==0){workspace=place;catalog=await Workspace("projects");}
  return true;
 }
 async Task OpenConversation(string home,string owner,string identity)
 {
  var previous=project;project=home;try{projectData=await Workspace("project");}catch{project=previous;throw;}
  rosterProjects=false;await ShowConversation(owner,identity);
 }
 async Task ShowConversation(string owner,string identity)
 {
  if(identity==""&&Rows(catalog,"bots").FirstOrDefault(b=>S(b,"id")==owner) is JsonNode direct){
   route="Agentes";UpdateNavigation();await OpenAgent(direct);return;
  }
  route="Agentes";agent=owner;chat=identity;activeRequest="";if(chat=="")newChatRequest=Guid.NewGuid().ToString();UpdateNavigation();await ChatScreen();
 }
 async Task OpenFoundAgent(JsonNode found)
 {
  if(!await LeaveFor(S(found,"workspace")))return;catalog=await Workspace("projects");
  var bot=Rows(catalog,"bots").FirstOrDefault(b=>S(b,"id")==S(found,"id"))??throw new IOException("Este agente não está mais disponível.");
  route="Agentes";UpdateNavigation();await OpenAgent(bot);
 }
 async Task OpenFoundChat(JsonNode found)
 {
  if(!await LeaveFor(S(found,"workspace")))return;
  await OpenConversation(S(found,"project"),S(found,"agent"),S(found,"id"));
  if(S(found,"turn") is {Length:>0} turn)await RevealTurn(turn);
 }
 async Task OpenFoundProject(JsonNode found)
 {
  if(!await LeaveFor(S(found,"workspace")))return;
  await Navigate("Agentes");rosterProjects=true;updateRoster?.Invoke();
  if(Rows(catalog,"projects").FirstOrDefault(p=>S(p,"id")==S(found,"id")) is JsonNode item)await ProjectSettings(item);
 }
 async Task OpenFoundNote(string identity,string query)
 {
  if(route=="Second Brain"&&!LeaveNote())return;noteEditing=false;
  await Navigate("Second Brain");if(route!="Second Brain")return;await Notes(query);await OpenNote(identity);
 }
 // Older pages load until the request appears; it stops at the top of the conversation.
 async Task RevealTurn(string turn)
 {
  var epoch=generation;
  while(!turnCards.ContainsKey(turn)&&earlierMessages&&epoch==generation){var first=firstTurn;await LoadEarlier();if(firstTurn==first)break;}
  if(epoch!=generation||!turnCards.TryGetValue(turn,out var card)||messages is null)return;
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  if(epoch!=generation||!turnCards.TryGetValue(turn,out card)||!messages.IsAncestorOf(card))return;
  historyScroll!.ScrollToVerticalOffset(Math.Max(0,card.TranslatePoint(new Point(),messages).Y-4));
 }
}
