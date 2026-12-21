using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// One space: the conversation that makes it and, when it is ready, the site filling the page, with the conversation at its side when asked for.
public partial class MainWindow
{
 enum SpaceShows{Talk,Site,Both}
 SpaceShows spaceShows;SpaceSite? spaceSite;Grid? spaceFrame;DockPanel? spaceTalk;StackPanel? spaceTurns;ScrollViewer? spaceTurnsScroll;string spaceFailed="",spaceHeadSeen="",spaceTurnsSeen="";
 readonly HashSet<string> spaceSeen=[]; // the answers that the person already had on the screen
 string spaceFolder=Path.Combine(AppFolder.Home,"spaces-view");
 string SpaceState=>S(space,"state");
 string SpaceLast=>S(Rows(space,"turns").LastOrDefault(),"id");

 void BuildSpace(JsonNode data)
 {
  string id=spaceOpen;spaceFailed=spaceHeadSeen=spaceTurnsSeen="";DropSite();
  spaceHead=new(){Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch};spaceFrame=new Grid{ClipToBounds=true};
  spaceTurns=new StackPanel{MaxWidth=720,Margin=new Thickness(24,20,24,12)};spaceTurnsScroll=new ScrollViewer{Content=spaceTurns,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
  spaceFoot=new Border{MaxWidth=760,Margin=new Thickness(16,6,16,12)};
  spaceTalk=new DockPanel{Background=Tone("Surface")};DockPanel.SetDock(spaceFoot,Dock.Bottom);spaceTalk.Children.Add(spaceFoot);spaceTalk.Children.Add(spaceTurnsScroll);
  var split=new Grid();split.ColumnDefinitions.Add(new());split.ColumnDefinitions.Add(new());split.Children.Add(spaceFrame);var side=new Border{BorderBrush=Tone("Edge"),Child=spaceTalk};Grid.SetColumn(side,1);split.Children.Add(side);
  split.SizeChanged+=(_,_)=>ArrangeSpace();
  var layout=new DockPanel();DockPanel.SetDock(spaceHead,Dock.Top);layout.Children.Add(spaceHead);layout.Children.Add(split);
  space=data["space"];spaceAsk=null;spaceAskHint="";
  spaceShows=SpaceMade(space)?SpaceShows.Site:SpaceShows.Talk;space=null;
  var host=SpaceHost(layout);spaceLayer!.IsVisibleChanged+=(_,_)=>CoverSite();Show(host);SetTitle(OneLine(Muted("Espaço",13.5)));TakeSpace(data);
 }
 // The field says what it is for at this moment, and keeps what was being written.
 string spaceAskHint="";
 void PaintSpaceAsk()
 {
  string id=spaceOpen,hint=SpaceState=="question"?"Ou responda com as suas palavras":SpaceMade(space)?"Peça uma mudança no site":"Descreva o espaço com outras palavras";if(spaceAsk is not null&&hint==spaceAskHint)return;spaceAskHint=hint;
  bool focused=spaceAsk?.IsKeyboardFocusWithin==true;var (card,ask)=SpaceComposer(hint,"Pedido para este espaço",id,spaceDrafts.GetValueOrDefault(id,""),AskSpace);
  spaceAsk=ask;ask.TextChanged+=(_,_)=>spaceDrafts[id]=ask.Text;spaceFoot!.Child=card;if(focused)_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>ask.Focus());
 }
 void TakeSpace(JsonNode data)
 {
  if(data["space"] is null)return;bool wasWorking=SpaceState is "making" or "working";var before=space?.ToJsonString();space=data["space"];TakeSpaces(data);if(spaceHead is null||before==space!.ToJsonString())return;
  PaintSpaceHead();PaintSpaceTurns();ArrangeSpace();
  if(wasWorking&&SpaceState==""&&spaceTurns!=null&&S(Rows(space,"turns").LastOrDefault(),"kind") is "done" or "ready")
   Celebrate(spaceTurns,AssistantPet);
 }
 async Task AskSpace(string text,JsonObject ai)
 {
  string id=spaceOpen;var data=await Space("ask",id,new(){["request"]=Guid.NewGuid().ToString("N"),["text"]=text,["ai"]=ai});spaceAis.Remove(id);
  if(spaceOpen==id){TakeSpace(data);if(spaceAsk is not null)spaceAsk.Text="";}spaceDrafts.Remove(id);
 }
 async Task ChangeSpace(string operation,JsonObject? extras=null){string id=spaceOpen;var data=await Space(operation,id,extras);if(spaceOpen==id)TakeSpace(data);}
 Task AnswerSpace(string text)=>ChangeSpace("answer",new(){["request"]=Guid.NewGuid().ToString("N"),["text"]=text,["ai"]=SpaceAi(spaceOpen)});
 Task RetrySpace()=>ChangeSpace("again",new(){["request"]=Guid.NewGuid().ToString("N"),["ai"]=SpaceAi(spaceOpen)});
 Task StopSpace(){spaceHalted.Add(spaceOpen);return ChangeSpace("stop");}

 // --- What is on the page ------------------------------------------------------------------------

 void ShowSpace(SpaceShows shows)
 {
  spaceShows=shows;ArrangeSpace();spaceHeadSeen="";PaintSpaceHead();
  if(shows!=SpaceShows.Site)_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{spaceTurnsScroll?.ScrollToEnd();if(spaceFoot?.IsVisible==true)spaceAsk?.Focus();});
 }
 void ArrangeSpace()
 {
  if(spaceTalk?.Parent is not Border side||side.Parent is not Grid split||split.ActualWidth<1)return;
  bool made=SpaceMade(space),both=spaceShows==SpaceShows.Both&&split.ActualWidth>=860,site=made&&(spaceShows==SpaceShows.Site||both);
  split.ColumnDefinitions[0].Width=site?new GridLength(1,GridUnitType.Star):new GridLength(0);split.ColumnDefinitions[1].Width=site?both?new GridLength(392):new GridLength(0):new GridLength(1,GridUnitType.Star);
  side.BorderThickness=new Thickness(both?1:0,0,0,0);side.Visibility=site&&!both?Visibility.Collapsed:Visibility.Visible;spaceFrame!.Visibility=site?Visibility.Visible:Visibility.Collapsed;
  spaceTurns!.Margin=both?new Thickness(20,18,20,8):new Thickness(24,20,24,12);spaceFoot!.Margin=both?new Thickness(12,4,12,12):new Thickness(16,6,16,12);
  if(side.IsVisible||side.Visibility==Visibility.Visible)spaceSeen.Add(spaceOpen+SpaceLast);
  if(site)PaintSite();
 }
 void DropSite(){spaceSite?.Dispose();spaceSite=null;spaceFrame?.Children.Clear();}
 void PaintSite()
 {
  if(spaceFrame is null||spaceSite is not null&&spaceFailed=="")return;
  if(!Uri.TryCreate(S(space,"address"),UriKind.Absolute,out var home)||!SpaceSite.Available()){spaceFrame.Children.Clear();spaceFrame.Children.Add(SitePicture(spaceFailed));return;}
  if(spaceFailed!=""){DropSite();spaceFrame.Children.Add(SitePicture(spaceFailed));return;}
  var back=(Tone("Surface") as SolidColorBrush)?.Color??Colors.White;
  var site=new SpaceSite(home,S(space,"name"),Smoke?Path.Combine(Path.GetTempPath(),"alvis-view-"+Environment.ProcessId):spaceFolder,back,NativeTheme.Dark,LeaveSite,why=>{spaceFailed=why;PaintSite();});
  spaceSite=site;spaceFrame.Children.Clear();spaceFrame.Children.Add(site);CoverSite();
  // Another page took its place: the engine is not kept running for a site that nobody sees.
  site.Unloaded+=(_,_)=>Dispatcher.BeginInvoke(DispatcherPriority.Background,()=>{if(site.IsLoaded)return;site.Dispose();if(spaceSite==site)spaceSite=null;});
 }
 void LeaveSite(Uri uri){spaceWent=uri.AbsoluteUri;if(!Smoke)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true})?.Dispose();}
 void CoverSite(){if(spaceSite is not null)_=spaceSite.Hide(SheetOpen||farewell!=null||SearchOpen||NoticesOpen||toasts.Children.Count>0||spaceLayer?.Visibility==Visibility.Visible);}
 // Without the engine of Edge, or when it stopped: the last picture of the site, which opens in the browser.
 Grid SitePicture(string why)
 {
  var image=S(space,"picture") is {Length:>0} path?Picture(path,1280):null;
  var frame=new Border{CornerRadius=new CornerRadius(14),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),Background=image is null?Tone("Pane"):new ImageBrush(image){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Top}};
  if(image is null){var tile=SpaceTile(space!,56);tile.HorizontalAlignment=HorizontalAlignment.Center;frame.Child=tile;}
  var open=Plain(frame,"Ver o site no navegador",()=>VisitSpace(space!));open.Padding=new Thickness(0);open.Margin=new Thickness(0);open.HorizontalAlignment=HorizontalAlignment.Center;open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.VerticalContentAlignment=VerticalAlignment.Stretch;Corner.SetRadius(open,new CornerRadius(14));
  var words=Muted(why==""?"Este computador não tem o componente do Edge que mostra o site aqui. Ele abre no navegador.":why+" Tente de novo ou abra no navegador.",13.5);words.TextAlignment=TextAlignment.Center;words.Margin=new Thickness(0,14,0,10);
  var line=Across(ActionButton("Abrir no navegador","arrow",()=>VisitSpace(space!),true));if(why!="")line.Children.Add(Button("Tentar de novo",()=>{spaceFailed="";PaintSite();return Task.CompletedTask;}));line.HorizontalAlignment=HorizontalAlignment.Center;
  var whole=Stack(open,words,line);whole.VerticalAlignment=VerticalAlignment.Center;var room=new Grid{Margin=new Thickness(24,14,24,14)};room.Children.Add(whole);
  room.SizeChanged+=(_,_)=>{double wide=Math.Min(room.ActualWidth,(room.ActualHeight-100)*1.6);if(wide>0){frame.Width=wide;frame.Height=wide/1.6;}};return room;
 }

 void PaintSpaceHead()
 {
  if(spaceHead is null)return;bool made=SpaceMade(space),talk=spaceShows==SpaceShows.Talk;var web=space?["internet"];string state=SpaceState,fault=S(space,"fault");
  bool news=spaceShows==SpaceShows.Site&&state==""&&!spaceSeen.Contains(spaceOpen+SpaceLast);
  string now=string.Join("|",made,spaceShows,S(space,"name"),S(space,"icon"),S(space,"imaged"),S(space,"tone"),state,S(space,"stage"),S(space,"stepKind"),fault,web?.ToJsonString(),news);if(now==spaceHeadSeen)return;spaceHeadSeen=now;
  if(!made){spaceHead.Content=null;return;}
  var tile=SpaceTile(space!,24);tile.Margin=new Thickness(0,0,10,0);var title=OneLine(Label(S(space,"name"),14.5,true));title.VerticalAlignment=VerticalAlignment.Center;title.ToolTip=S(space,"about")==""?null:S(space,"about");AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);
  var side=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(16,0,0,0)};
  if(state!=""){var mark=SpacePet(state,28);mark.Margin=new Thickness(0,0,7,0);var stage=OneLine(Muted(S(space,"stage"),13));stage.VerticalAlignment=VerticalAlignment.Center;stage.Margin=new Thickness(0,0,12,0);AutomationProperties.SetLiveSetting(stage,AutomationLiveSetting.Polite);side.Children.Add(mark);side.Children.Add(stage);}
  else if(web is not null){
   bool busy=True(web,"busy"),some=Rows(web,"sources").Any(s=>S(s,"problem")!="");var when=OneLine(Muted(busy?"Atualizando os dados":SpaceUpdated(S(web,"updated")),13));when.VerticalAlignment=VerticalAlignment.Center;when.Margin=new Thickness(0,0,4,0);when.ToolTip=some?"Parte dos dados não veio. Veja em Fontes dos dados, nas ações do espaço.":null;AutomationProperties.SetLiveSetting(when,AutomationLiveSetting.Polite);side.Children.Add(when);
   var again=IconButton("refresh","Atualizar os dados",()=>ChangeSpace("refresh"),32);again.Margin=new Thickness(0,0,8,0);again.IsEnabled=!busy;if(busy)Breathe(again);side.Children.Add(again);
  }
  Button Small(string name,string icon,Func<Task> action,bool primary=false){var button=ActionButton(name,icon,action,primary);button.Margin=new Thickness(0,0,4,0);button.Padding=new Thickness(12,5,12,5);return button;}
  if(talk)side.Children.Add(Small("Ver o site","fit",()=>{ShowSpace(SpaceShows.Site);return Task.CompletedTask;},true));
  else{
   bool open=spaceShows==SpaceShows.Both;var ask=Small(open?"Fechar o pedido":"Pedir mudança",open?"close":"pencil",()=>{ShowSpace(open?SpaceShows.Site:SpaceShows.Both);return Task.CompletedTask;});
   if(news||fault!=""&&!open){AutomationProperties.SetHelpText(ask,fault!=""?"O site mostrou um erro":"Há uma resposta nova");var host=new Grid();host.Children.Add(ask);host.Children.Add(new Border{Width=8,Height=8,CornerRadius=new CornerRadius(4),Background=Tone(fault!=""?"Warn":"Accent"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-1,3,0),IsHitTestVisible=false});side.Children.Add(host);}else side.Children.Add(ask);
  }
  Button more=null!;more=IconButton("more","Ações do espaço",()=>{DropMenu(SpaceMenu(space!),more);return Task.CompletedTask;},32);side.Children.Add(more);
  side.Children.Add(IconButton("close","Fechar o espaço",()=>OpenSpace(""),32));
  var line=new DockPanel{LastChildFill=true};DockPanel.SetDock(tile,Dock.Left);DockPanel.SetDock(side,Dock.Right);line.Children.Add(tile);line.Children.Add(side);line.Children.Add(title);
  // In a narrow window the name of the space and the way to ask for a change matter more than the hour.
  line.SizeChanged+=(_,_)=>{foreach(var text in side.Children.OfType<TextBlock>())text.Visibility=line.ActualWidth<620?Visibility.Collapsed:Visibility.Visible;};
  spaceHead.Content=new Border{Child=line,Padding=new Thickness(16,7,10,7),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1)};
 }
 static string SpaceUpdated(string moment)
 {
  if(!DateTimeOffset.TryParse(moment,CultureInfo.InvariantCulture,DateTimeStyles.None,out var when))return "Ainda sem dados";var local=when.LocalDateTime;
  return local.Date==DateTime.Today?$"Atualizado às {local:HH:mm}":"Atualizado em "+local.ToString("d 'de' MMM",CultureInfo.GetCultureInfo("pt-BR"))+$", {local:HH:mm}";
 }

 // --- The conversation ---------------------------------------------------------------------------

 void PaintSpaceTurns()
 {
  if(spaceTurns is null)return;PaintSpaceAsk();string state=SpaceState,fault=S(space,"fault");bool made=SpaceMade(space),busy=state is "asking" or "making" or "working";
  spaceFoot!.Visibility=busy&&!made?Visibility.Collapsed:Visibility.Visible;
  string now=string.Join("|",state,S(space,"stage"),S(space,"step"),S(space,"stepKind"),SpaceLast,fault,S(space,"pictured"),S(space,"imaged"),S(space,"name"),S(space,"icon"),S(space,"tone"),made,True(space,"undo"));if(now==spaceTurnsSeen)return;
  bool low=spaceTurnsScroll!.VerticalOffset>=spaceTurnsScroll.ScrollableHeight-40;spaceTurnsSeen=now;spaceTurns.Children.Clear();var turns=Rows(space,"turns").ToList();
  for(int i=0;i<turns.Count;i++)spaceTurns.Children.Add(SpaceTurn(turns[i],i==turns.Count-1||turns.Skip(i+1).All(t=>S(t,"kind")=="note")));
  if(busy)spaceTurns.Children.Add(SpaceWorking());
  else if(fault!="")spaceTurns.Children.Add(SpaceLine("O site mostrou um erro ao abrir: "+fault,"Warn",SpaceButton("Pedir para corrigir",()=>AskSpace("O site mostra este erro ao abrir: "+fault+". Corrija sem mudar o resto.",SpaceAi(spaceOpen)))));
  if(low||busy||state=="question")_=Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>spaceTurnsScroll?.ScrollToEnd());
 }
 Button SpaceButton(string name,Func<Task> action,bool primary=false){var button=Button(name,action,primary);button.Margin=new Thickness(0,0,6,6);button.Padding=new Thickness(13,6,13,6);return button;}
 FrameworkElement SpaceLine(string text,string tone="",params Button[] actions)
 {
  var words=ReadableText(text);words.FontSize=14;TextBlock.SetLineHeight(words,21);if(tone=="Muted")words.Foreground=Tone("Muted");var body=Stack(Emoji.Selectable(words));
  if(actions.Length>0){var row=new WrapPanel{Margin=new Thickness(0,10,0,0)};foreach(var action in actions)row.Children.Add(action);body.Children.Add(row);}
  if(tone!="Warn"){body.Margin=new Thickness(0,0,0,14);return body;}
  var mark=Symbol("alert",16,Tone("Warn"));mark.Margin=new Thickness(0,3,10,0);mark.VerticalAlignment=VerticalAlignment.Top;var line=new DockPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);line.Children.Add(body);return line;
 }
 // `last` is what still waits for the person: a question, a change to take back, or a request to send again.
 FrameworkElement SpaceTurn(JsonNode turn,bool last)
 {
  string kind=S(turn,"kind"),text=S(turn,"text"),follow=S(turn["extra"],"follow");bool idle=SpaceState=="";
  switch(kind){
   case "asked":case "answered":
    var said=AskBubble(text,mainAgent,"Seu pedido");said.MaxWidth=560;said.Margin=new Thickness(40,0,0,14);return said;
   case "question":return SpaceQuestion(turn,last&&SpaceState=="question");
   case "ready":
    var heading=Label($"Seu espaço {S(space,"name")} está pronto!",16,true);heading.Margin=new Thickness(0,0,0,6);AutomationProperties.SetLiveSetting(heading,AutomationLiveSetting.Polite);
    var ready=Stack(heading,SpaceLine(text));if(SpaceDaily() is {Length:>0} daily)ready.Children.Add(SpaceLine(daily));ready.Children.Add(SpaceCardOf(space!));if(follow!="")ready.Children.Add(SpaceLine(follow));return ready;
   case "done":
    var done=SpaceLine(text,"",last&&idle&&True(space,"undo")?[SpaceButton("Desfazer",()=>ChangeSpace("undo"))]:[]);AutomationProperties.SetLiveSetting(done,AutomationLiveSetting.Polite);return follow==""?done:Stack(done,SpaceLine(follow));
   case "problem":return SpaceLine(text,"Warn",last&&idle?[SpaceButton("Tentar de novo",RetrySpace,true)]:[]);
   case "stopped":return SpaceLine(text,"Muted",last&&idle&&!SpaceMade(space)?[SpaceButton("Começar de novo",RetrySpace)]:[]);
   case "note":case "undone":return SpaceLine(text,"Muted");
   default:return SpaceLine(text);
  }
 }
 string SpaceDaily()=>S(space?["internet"],"every") switch{"hora"=>"Os dados vêm da internet e se atualizam sozinhos a cada hora, com o Alvis aberto, e pelo botão na página.","dia"=>"Os dados vêm da internet e se atualizam sozinhos uma vez por dia, com o Alvis aberto, e pelo botão na página.",_=>""};
 // One question, with answers to press. Writing another answer in the field works the same way.
 FrameworkElement SpaceQuestion(JsonNode turn,bool open)
 {
  var body=SpaceLine(S(turn,"text"));if(!open)return body;
  var list=new StackPanel{Margin=new Thickness(0,-6,0,18)};AutomationProperties.SetName(list,S(turn,"text"));KeyboardNavigation.SetDirectionalNavigation(list,KeyboardNavigationMode.Contained);
  foreach(var option in Rows(turn["extra"],"options").Select(o=>o.ToString())){
   var words=Label(option,14.5);words.TextWrapping=TextWrapping.Wrap;var pick=Plain(words,option,()=>AnswerSpace(option));pick.BorderBrush=Tone("Edge");pick.BorderThickness=new Thickness(1);pick.Padding=new Thickness(14,9,14,9);pick.Margin=new Thickness(0,0,0,8);pick.HorizontalContentAlignment=HorizontalAlignment.Left;Corner.SetRadius(pick,new CornerRadius(12));list.Children.Add(pick);
  }
  var free=SpaceButton("Decida por mim",()=>AnswerSpace(""));free.HorizontalAlignment=HorizontalAlignment.Left;free.Margin=new Thickness(0,2,0,0);list.Children.Add(free);return Stack(body,list);
 }
 // The site, small, with its name. It opens the site.
 Grid SpaceCardOf(JsonNode one)
 {
  var image=S(one,"picture") is {Length:>0} path?Picture(path,900):null;var top=new Border{Height=270,CornerRadius=new CornerRadius(13,13,0,0),Background=image is null?Tone("Pane"):new ImageBrush(image){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Top}};
  if(image is null){var word=Muted("Preparando a imagem do site",13);word.HorizontalAlignment=HorizontalAlignment.Center;word.VerticalAlignment=VerticalAlignment.Center;top.Child=word;}
  var tile=SpaceTile(one,34);var words=Stack(OneLine(Label(S(one,"name"),14.5,true)),OneLine(Muted("Espaço",12.5)));words.Margin=new Thickness(12,0,12,0);words.VerticalAlignment=VerticalAlignment.Center;var arrow=Symbol("chevron",16,Tone("Muted"));arrow.VerticalAlignment=VerticalAlignment.Center;
  var foot=new DockPanel{Margin=new Thickness(14,11,16,11)};DockPanel.SetDock(tile,Dock.Left);DockPanel.SetDock(arrow,Dock.Right);foot.Children.Add(tile);foot.Children.Add(arrow);foot.Children.Add(words);
  var line=new Border{BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Child=foot};var open=Plain(Stack(top,line),"Abrir o espaço "+S(one,"name"),()=>{ShowSpace(SpaceShows.Site);return Task.CompletedTask;});
  open.Padding=new Thickness(0);open.Margin=new Thickness(0,0,0,14);open.HorizontalAlignment=HorizontalAlignment.Stretch;open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.BorderBrush=Tone("Edge");open.BorderThickness=new Thickness(1);Corner.SetRadius(open,new CornerRadius(14));
  // As wide as the conversation allows, up to the size in which the picture still looks sharp.
  var room=new Grid();room.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star),MaxWidth=440});room.ColumnDefinitions.Add(new(){Width=new GridLength(.001,GridUnitType.Star)});room.Children.Add(open);open.SizeChanged+=(_,_)=>top.Height=Math.Round(open.ActualWidth/1.62);return room;
 }
 Border SpacePet(string state,int size)
 {
  var pose=state switch{"asking"=>PetMood.Thinking,"question"=>PetMood.Waiting,_=>StepMood(S(space,"stepKind"))};
  return ActivityPet(AssistantPet,size,()=>pose);
 }
 FrameworkElement SpaceWorking()
 {
  var mark=SpacePet(SpaceState,54);mark.Margin=new Thickness(0,-5,10,0);mark.VerticalAlignment=VerticalAlignment.Top;
  var stage=Label(S(space,"stage"),14,true);AutomationProperties.SetLiveSetting(stage,AutomationLiveSetting.Polite);var words=Stack(stage);words.VerticalAlignment=VerticalAlignment.Center;
  string step=S(space,"step");if(step!=""){var doing=OneLine(Muted(step,12.5));doing.Margin=new Thickness(0,2,0,0);words.Children.Add(doing);}
  if(SpaceState=="making"){var wait=Muted($"{SpaceAiName(space!)} está criando o site. Costuma levar alguns minutos e você pode sair daqui.",13);wait.Margin=new Thickness(0,4,0,0);words.Children.Add(wait);}
  var stop=SpaceButton("Parar",StopSpace);stop.VerticalAlignment=VerticalAlignment.Top;stop.Margin=new Thickness(12,-3,0,0);var line=new DockPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(mark,Dock.Left);DockPanel.SetDock(stop,Dock.Right);line.Children.Add(mark);line.Children.Add(stop);line.Children.Add(words);return line;
 }
}
