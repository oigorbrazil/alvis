using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Alvis.Native;
// The bell in the title bar keeps what was told, even in silence. The cards near the clock only call for attention.
public partial class MainWindow
{
 // "To" is where the notice leads, in plain data, so it still opens the right place after the app is closed.
 sealed record Notice(string Id,string Kind,string Title,string Text,bool Warning=false,string Detail="",JsonObject? To=null)
 {
  public DateTimeOffset When{get;init;}=DateTimeOffset.Now;
  public bool Read{get;set;}
 }
 const int NoticeLimit=100,NoticeDays=14,CardLimit=3;
 readonly List<Notice> notices=[],heldCards=[];
 readonly Grid noticeLayer=new(){Visibility=Visibility.Collapsed};
 DateTimeOffset noticesSince=DateTimeOffset.Now,noticesSaved=DateTimeOffset.MinValue;
 List<Notice> lastCards=[];
 NoticeWindow? cardStack;
 Button? barBell;
 (int Unread,bool Silent)? bellLook;
 IInputElement? noticeReturn;
 bool? atWindowInTest;
 string NoticesFile=>Path.Combine(Path.GetDirectoryName(notificationFile)!,"notices.json");
 bool AtWindow=>atWindowInTest??(IsActive||OwnedWindows.Cast<Window>().Any(w=>w.IsActive));
 bool NoticesOpen=>noticeLayer.Visibility==Visibility.Visible;
 int UnreadNotices=>notices.Count(n=>!n.Read);
 static string Flat(string text)=>string.Join(" ",text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));

 void LoadNotices()
 {
  notices.Clear();
  try{
   var saved=JsonNode.Parse(File.ReadAllText(NoticesFile));notices.AddRange(saved?["items"]?.Deserialize<List<Notice>>()??[]);
   if(DateTimeOffset.TryParse(S(saved,"looked"),CultureInfo.InvariantCulture,out var looked)&&looked<DateTimeOffset.Now)noticesSince=looked;
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException){notices.Clear();}
  TrimNotices();
 }
 void TrimNotices(){notices.RemoveAll(n=>n.When<DateTimeOffset.Now.AddDays(-NoticeDays));if(notices.Count>NoticeLimit)notices.RemoveRange(NoticeLimit,notices.Count-NoticeLimit);}
 void SaveNotices()
 {
  // The window tests never write over the notices of the person running them.
  if(Smoke&&notificationFile==ownNotificationFile)return;
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(NoticesFile)!);var draft=NoticesFile+".new";
   File.WriteAllText(draft,new JsonObject{["looked"]=DateTimeOffset.Now.ToString("O",CultureInfo.InvariantCulture),["items"]=JsonSerializer.SerializeToNode(notices)}.ToJsonString());File.Move(draft,NoticesFile,true);noticesSaved=DateTimeOffset.Now;
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
 // What ends after this moment, with the app closed, is told the next time it opens.
 void NoticesLooked(){if(DateTimeOffset.Now-noticesSaved>TimeSpan.FromMinutes(5))SaveNotices();}
 void NoticesChanged(){TrimNotices();SaveNotices();PaintBell();RosterNewsChanged();if(NoticesOpen)FillNotices();}

 bool OnScreen(Notice notice)=>AtWindow&&S(notice.To,"type") switch{"chat"=>route=="Agentes"&&messages is not null&&chat==S(notice.To,"id"),"workflow"=>route=="Automações"&&flowOpen==S(notice.To,"id"),"space"=>route=="Espaço"&&spaceOpen==S(notice.To,"id"),_=>false};
 // Late: it happened with the app closed, so it goes to the bell without calling anybody.
 void Tell(List<Notice> found,bool late=false)
 {
  var fresh=new List<Notice>();bool added=false;
  foreach(var notice in found.Where(n=>Notifies(n.Kind)).OrderBy(n=>n.When)){
   if(notices.Any(n=>n.Id==notice.Id))continue;
   // One line for each conversation: the latest.
   if(S(notice.To,"type")=="chat")foreach(var old in notices.Where(n=>S(n.To,"type")=="chat"&&S(n.To,"id")==S(notice.To,"id")).ToList()){notices.Remove(old);fresh.Remove(old);cardStack?.Drop(old.Id);}
   notice.Read=OnScreen(notice);notices.Insert(0,notice);added=true;if(!notice.Read)fresh.Add(notice);
  }
  if(!added)return;NoticesChanged();
  // With the window in use, only what stops the work calls the person.
  var cards=late?[]:fresh.Where(n=>!Silent(n.Kind)&&(!AtWindow||n.Kind=="questions")).ToList();if(cards.Count==0)return;
  switch(Smoke?"":Attention.Now()){case "busy":return;case "away":heldCards.AddRange(cards);return;default:ShowCards(cards);return;}
 }
 // The screen was locked: the cards wait for the person to come back.
 void ShowHeld(){if(heldCards.Count==0||Attention.Now()=="away")return;var waiting=heldCards.Where(n=>notices.Contains(n)&&!n.Read&&!Silent(n.Kind)).ToList();heldCards.Clear();ShowCards(waiting);}
 void ReadNotices(Func<Notice,bool> which)
 {
  var now=notices.Where(n=>!n.Read&&which(n)).ToList();if(now.Count==0)return;
  foreach(var notice in now){notice.Read=true;cardStack?.Drop(notice.Id);}NoticesChanged();
 }
 // A question answered somewhere else is no longer waiting.
 void SettleQuestions(JsonNode activity)
 {
  var asking=Rows(activity,"activities").Where(a=>S(a,"state")=="needs_input").Select(a=>S(a,"id")+":needs_input").Concat(Rows(activity,"workflows").Where(w=>S(w,"state")=="approval").Select(w=>S(w,"id")+":approval")).ToHashSet();
  ReadNotices(n=>n.Kind=="questions"&&(S(n.To,"type") is "chat" or "workflow")&&!asking.Contains(n.Id));
 }
 void ForgetTrashed(JsonNode activity)
 {
  if(activity["trash"] is not JsonArray trash||notices.Count==0)return;var gone=trash.Select(id=>id?.ToString()??"").ToHashSet();
  var lost=notices.Where(n=>S(n.To,"type")=="chat"&&(gone.Contains(S(n.To,"id"))||gone.Contains(S(n.To,"agent"))||gone.Contains(S(n.To,"workspace")))).ToList();if(lost.Count==0)return;
  foreach(var notice in lost){notices.Remove(notice);cardStack?.Drop(notice.Id);}NoticesChanged();
 }
 async Task OpenNotice(Notice notice)
 {
  CloseNotices();cardStack?.Drop(notice.Id);ReadNotices(n=>n.Id==notice.Id);if(!Smoke)Reveal();
  if(notice.To is not JsonObject to)return;
  await Run(()=>S(to,"type") switch{"chat"=>OpenFoundChat(to),"workflow"=>OpenFlowPage(S(to,"id")),"space"=>OpenSpace(S(to,"id")),"limits"=>OpenAppSettings("limits","Cota restante"),_=>Task.CompletedTask});
 }
 static string NoticeAction(Notice notice)=>S(notice.To,"type") switch{"chat"=>notice.Kind=="questions"?"Responder":"Abrir conversa","workflow"=>notice.Kind=="questions"?"Ver aprovação":"Abrir workflow","space"=>"Abrir espaço","limits"=>"Ver uso e limites",_=>""};
 FrameworkElement NoticeMark(Notice notice,int size)
 {
  string owner=S(notice.To,"agent");
  var mood=notice.Kind=="questions"?PetMood.Waiting:notice.Kind=="finished"?PetMood.Done:PetMood.Idle;
  if(owner!="")return CustomFace(owner,size,mood);
  if(notice.Kind is "questions" or "finished" or "automations")
   return new Border{Width=size,Height=size,Child=NewPet(AssistantLook,()=>mood,true)};
  if(S(notice.To,"type")=="chat")return Avatar(new JsonObject{["id"]=S(notice.To,"agent")},size);
  var icon=S(notice.To,"type") switch{"workflow"=>"flow","automations"=>"clock","space"=>"sparkles","limits"=>"gauge",_=>"bell"};
  return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.3),Background=Tone("Selection"),Child=Symbol(icon,size*.5,notice.Warning?Tone("Warn"):Tone("Ink"))};
 }

 void ShowCards(List<Notice> found)
 {
  if(found.Count==0)return;
  if(found.Count>CardLimit)found=[new("sum",found.Any(n=>n.Kind=="questions")?"questions":"",$"{found.Count} avisos novos",string.Join(" · ",found.Take(2).Select(n=>n.Title))+$" · e mais {found.Count-2}")];
  lastCards=found;if(Smoke)return; // never on the screen of who runs the tests
  cardStack??=new NoticeWindow();
  foreach(var notice in found)cardStack.Add(notice.Id,NoticeCard(notice),notice.Kind=="questions"||notice.Warning?20:8,notice.Title+". "+(NoticePreview?Flat(notice.Text):""));
  if(NoticeSound)Attention.Sound();if(IsVisible&&!AtWindow&&found.Any(n=>n.Kind=="questions"))Attention.Flash(this);
 }
 FrameworkElement NoticeCard(Notice notice)
 {
  bool sum=notice.Id=="sum",shows=NoticePreview||notice.To is null||notice.Kind=="quota";
  async void Open(){if(sum){cardStack?.Drop("sum");Reveal();OpenNotices();}else await OpenNotice(notice);}
  var title=Label(notice.Title,14,true);title.Margin=new Thickness(0,0,26,0);title.MaxHeight=40;title.TextTrimming=TextTrimming.CharacterEllipsis;var words=Stack(title);words.VerticalAlignment=VerticalAlignment.Center;
  // Without the preview, the words of the agent and the name of the conversation stay inside the app.
  if(notice.Detail!=""&&shows){var detail=OneLine(Muted(notice.Detail,12.5));detail.Margin=new Thickness(0,2,0,0);words.Children.Add(detail);}
  if(notice.Text!=""&&shows){var text=Label(Flat(notice.Text),13);text.LineHeight=18.5;text.MaxHeight=56;text.TextTrimming=TextTrimming.CharacterEllipsis;text.Margin=new Thickness(0,6,0,0);words.Children.Add(text);}
  var action=sum?"Ver avisos":NoticeAction(notice);
  if(action!=""){
   bool main=notice.Kind=="questions";var name=Label(action,13,true);var go=new Button{Content=name,Margin=new Thickness(0,11,0,0),HorizontalAlignment=HorizontalAlignment.Left};AutomationProperties.SetName(go,action+": "+notice.Title);
   if(main){go.Background=Tone("Primary");go.BorderThickness=new Thickness(0);name.Foreground=Tone("PrimaryText");}go.Click+=(_,_)=>Open();words.Children.Add(go);
  }
  var mark=NoticeMark(notice,38);mark.VerticalAlignment=VerticalAlignment.Top;mark.Margin=new Thickness(0,1,13,0);
  var close=BarButton("Dispensar aviso",Symbol("close",12),()=>cardStack?.Drop(notice.Id),26,26);close.HorizontalAlignment=HorizontalAlignment.Right;close.VerticalAlignment=VerticalAlignment.Top;close.Margin=new Thickness(0,-5,-5,0);
  var line=new DockPanel();DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);line.Children.Add(words);var body=new Grid();body.Children.Add(line);body.Children.Add(close);
  var card=new Border{Child=body,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=new Thickness(14,12,14,12)};TextBlock.SetForeground(card,Tone("Ink"));AutomationProperties.SetName(card,"Aviso: "+notice.Title);
  if(action!=""){card.Cursor=Cursors.Hand;card.MouseLeftButtonUp+=(_,e)=>{if(!e.Handled)Open();};}
  return card;
 }

 Button Bell()
 {
  barBell=BarButton("Avisos",new Grid(),ToggleNotices,36,32);barBell.Margin=new Thickness(0,0,6,0);bellLook=null;PaintBell();return barBell;
 }
 void PaintBell()
 {
  if(barBell is null)return;var look=(UnreadNotices,Silenced);if(bellLook==look)return;bellLook=look;var (unread,silent)=look;
  var face=new Grid{Width=30,Height=28};face.Children.Add(Symbol(silent?"bell-off":"bell",17));
  if(unread>0)face.Children.Add(new Border{Child=new TextBlock{Text=unread>9?"9+":unread.ToString(),FontSize=10,FontWeight=FontWeights.SemiBold,Foreground=Tone("PrimaryText"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},Background=Tone("Primary"),Height=16,MinWidth=16,Padding=new Thickness(4,0,4,0),CornerRadius=new CornerRadius(8),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top});
  var count=unread==0?"nenhum novo":unread==1?"1 novo":unread+" novos";if(silent)count+=", em silêncio";
  barBell.Content=face;barBell.ToolTip=$"Avisos: {count} (Ctrl+Shift+A)";AutomationProperties.SetHelpText(barBell,count);
  TaskbarItemInfo??=new TaskbarItemInfo();TaskbarItemInfo.Overlay=unread==0?null:UnreadMark(unread);TaskbarItemInfo.Description=unread==0?"":Counted(unread,"aviso");
  if(notificationIcon is not null)notificationIcon.Text=TrayText;
 }
 string TrayText=>"Alvis"+(UnreadNotices is var unread and >0?$" · {Counted(unread,"aviso")}":"")+(Silenced?" · em silêncio":"");
 static ImageSource UnreadMark(int unread)
 {
  var text=new FormattedText(unread>9?"9+":unread.ToString(),CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),unread>9?9:11,Tone("PrimaryText"),1);
  var drawing=new DrawingGroup();using(var pen=drawing.Open()){pen.DrawEllipse(Tone("Primary"),null,new Point(8,8),8,8);pen.DrawText(text,new Point(8-text.Width/2,8-text.Height/2));}
  return new DrawingImage(drawing);
 }
 void BuildNotices()
 {
  noticeLayer.Children.Clear();noticeLayer.Visibility=Visibility.Collapsed;KeyboardNavigation.SetTabNavigation(noticeLayer,KeyboardNavigationMode.Cycle);
  noticeLayer.PreviewKeyDown-=NoticeKeys;noticeLayer.PreviewKeyDown+=NoticeKeys;
 }
 void NoticeKeys(object _,KeyEventArgs e)
 {
  if(e.Key==Key.Escape){e.Handled=true;CloseNotices();}
  else if((e.Key is Key.Down or Key.Up)&&Keyboard.FocusedElement is UIElement here){e.Handled=true;here.MoveFocus(new TraversalRequest(e.Key==Key.Down?FocusNavigationDirection.Next:FocusNavigationDirection.Previous));}
 }
 void ToggleNotices(){if(NoticesOpen)CloseNotices();else OpenNotices();}
 void FocusNotice(string id)=>Dispatcher.BeginInvoke(()=>{
  var all=Descendants<Button>(noticeLayer).ToList();(all.FirstOrDefault(b=>b.Tag is Notice n&&(id==""||n.Id==id))??all.FirstOrDefault(b=>b.IsEnabled))?.Focus();},DispatcherPriority.Loaded);
 void OpenNotices()
 {
  if(SearchOpen)CloseSearch();noticeReturn=Keyboard.FocusedElement;noticeLayer.Visibility=Visibility.Visible;FillNotices();FocusNotice("");
 }
 void CloseNotices(){if(!NoticesOpen)return;noticeLayer.Visibility=Visibility.Collapsed;noticeLayer.Children.Clear();noticeReturn?.Focus();noticeReturn=null;}
 void FillNotices()
 {
  var kept=(Keyboard.FocusedElement as Button)?.Tag as Notice;var offset=Descendants<ScrollViewer>(noticeLayer).FirstOrDefault()?.VerticalOffset??0;noticeLayer.Children.Clear();
  var shade=new Border{Background=Brushes.Transparent};shade.MouseLeftButtonDown+=(_,_)=>CloseNotices();noticeLayer.Children.Add(shade);
  var heading=Label("Avisos",15,true);var top=new DockPanel{Margin=new Thickness(10,0,2,8)};
  Button more=null!,hush=null!;more=BarButton("Mais opções dos avisos",Symbol("more",18),()=>NoticeMenu(more));hush=BarButton("Silenciar avisos",Symbol("bell-off",18),()=>SilenceMenu(hush));
  var all=BarButton("Marcar todos como lidos",Symbol("check",18),()=>ReadNotices(_=>true));all.IsEnabled=UnreadNotices>0;if(!all.IsEnabled)all.Opacity=.5;
  var tools=Across(all,hush,more);DockPanel.SetDock(tools,Dock.Right);top.Children.Add(tools);top.Children.Add(heading);
  var layout=new DockPanel();DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
  if(Silenced){
   var (_,from,to)=QuietHours();bool passing=SilencedUntil is not null;var words=Muted(SilencedUntil is DateTime until?"Em silêncio até "+Clock(until)+".":$"Em silêncio todos os dias, das {from:00}:00 às {to:00}:00.",12.5);
   var back=new Button{Content=Label(passing?"Voltar a avisar":"Mudar",12.5,true),Margin=new Thickness(10,0,0,0),Padding=new Thickness(10,5,10,5)};AutomationProperties.SetName(back,passing?"Voltar a avisar":"Mudar o horário de silêncio");
   back.Click+=async(_,_)=>{if(passing)await Silence(null);else{CloseNotices();await Run(()=>OpenAppSettings("notifications"));}};
   var line=new DockPanel();DockPanel.SetDock(back,Dock.Right);line.Children.Add(back);line.Children.Add(words);var band=new Border{Child=line,Background=Tone("Selection"),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,8,8,8),Margin=new Thickness(4,0,4,8)};DockPanel.SetDock(band,Dock.Top);layout.Children.Add(band);
  }
  if(notices.Count==0){
   var title=Label("Nenhum aviso",14,true);title.HorizontalAlignment=HorizontalAlignment.Center;var why=Muted("Perguntas, conclusões e falhas dos seus agentes ficam guardadas aqui por 14 dias.",13);why.TextAlignment=TextAlignment.Center;why.Margin=new Thickness(0,5,0,0);
   var mark=Symbol("bell",24);mark.HorizontalAlignment=HorizontalAlignment.Center;mark.Margin=new Thickness(0,0,0,12);var empty=Stack(mark,title,why);empty.Margin=new Thickness(28,26,28,32);layout.Children.Add(empty);
  }else{
   var rows=new StackPanel();var day="";
   foreach(var notice in notices){
    var date=notice.When.LocalDateTime.Date;var name=date==DateTime.Today?"Hoje":date==DateTime.Today.AddDays(-1)?"Ontem":date.ToString("d 'de' MMMM",CultureInfo.GetCultureInfo("pt-BR"));
    if(name!=day){day=name;var label=Muted(name,12);label.FontWeight=FontWeights.SemiBold;label.Margin=new Thickness(10,rows.Children.Count==0?2:12,10,4);rows.Children.Add(label);}
    rows.Children.Add(NoticeRow(notice));
   }
   var view=new ScrollViewer{Content=rows};layout.Children.Add(view);view.Loaded+=(_,_)=>view.ScrollToVerticalOffset(offset);
  }
  var card=new Border{Child=layout,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=new Thickness(8,10,8,8),Width=400,MaxHeight=Math.Max(260,Math.Min(620,stage.ActualHeight-24)),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(12,6,12,12),
   Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=26,ShadowDepth=6,Direction=270,Opacity=.22,Color=Colors.Black}};
  AutomationProperties.SetName(card,"Avisos");noticeLayer.Children.Add(card);if(kept is not null)FocusNotice(kept.Id);
 }
 Button NoticeRow(Notice notice)
 {
  var moment=Muted($"{notice.When.LocalDateTime:HH:mm}",12);moment.Margin=new Thickness(10,0,0,0);
  var head=new DockPanel();DockPanel.SetDock(moment,Dock.Right);head.Children.Add(moment);
  if(!notice.Read){var dot=new System.Windows.Shapes.Ellipse{Width=7,Height=7,Fill=Tone("Primary"),Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(dot,Dock.Right);head.Children.Add(dot);}
  head.Children.Add(OneLine(Label(notice.Title,13.5,!notice.Read)));var words=Stack(head);
  if(notice.Detail!=""){var detail=OneLine(Muted(notice.Detail,12));detail.Margin=new Thickness(0,1,0,0);words.Children.Add(detail);}
  var flat=Flat(notice.Text);if(flat!=""){var text=Label(flat,12.5);text.LineHeight=17;text.MaxHeight=34;text.TextTrimming=TextTrimming.CharacterEllipsis;text.Margin=new Thickness(0,4,0,0);if(notice.Read)text.Foreground=Tone("Muted");words.Children.Add(text);}
  var mark=NoticeMark(notice,30);mark.VerticalAlignment=VerticalAlignment.Top;mark.Margin=new Thickness(0,1,11,0);var line=new DockPanel();DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);line.Children.Add(words);
  var row=new Button{Content=line,Tag=notice,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Margin=new Thickness(0,0,0,1),Padding=new Thickness(10,9,10,9),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
  Corner.SetRadius(row,new CornerRadius(10));AutomationProperties.SetName(row,(notice.Read?"":"Novo: ")+notice.Title+(notice.Detail==""?"":". "+notice.Detail));AutomationProperties.SetHelpText(row,flat);row.Click+=async(_,_)=>await OpenNotice(notice);return row;
 }
 // The settings page may be open under the list: it shows the same choice.
 async Task Silence(DateTime? end)
 {
  SilenceUntil(end);if(NoticesOpen)FillNotices();
  if(route=="Configurações"&&settingsSection=="notifications"){CloseNotices();await Run(()=>OpenAppSettings("notifications"));}
 }
 static MenuItem NoticeItem(string title,Action action){var item=new MenuItem{Header=title};AutomationProperties.SetName(item,title);item.Click+=(_,_)=>action();return item;}
 void SilenceMenu(Button from)
 {
  var menu=new ContextMenu{PlacementTarget=from,Placement=PlacementMode.Bottom};
  foreach(var (value,label) in new[]{("1","Silenciar por 1 hora"),("4","Silenciar por 4 horas"),("tomorrow","Silenciar até amanhã às 8h")})menu.Items.Add(NoticeItem(label,async()=>await Silence(SilenceEnd(value))));
  if(SilencedUntil is not null){menu.Items.Add(new Separator());menu.Items.Add(NoticeItem("Voltar a avisar",async()=>await Silence(null)));}
  menu.IsOpen=true;
 }
 void NoticeMenu(Button from)
 {
  var menu=new ContextMenu{PlacementTarget=from,Placement=PlacementMode.Bottom};
  var clear=NoticeItem("Limpar avisos",ClearNotices);clear.IsEnabled=notices.Count>0;menu.Items.Add(clear);
  menu.Items.Add(NoticeItem("Configurar notificações",async()=>{CloseNotices();await Run(()=>OpenAppSettings("notifications"));}));menu.IsOpen=true;
 }
 void ClearNotices()
 {
  CloseNotices();var before=notices.ToList();notices.Clear();NoticesChanged();
  OfferUndo("Avisos limpos.",()=>{var known=notices.Select(n=>n.Id).ToHashSet();notices.AddRange(before.Where(n=>!known.Contains(n.Id)));NoticesChanged();return Task.CompletedTask;});
 }
}
