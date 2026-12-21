using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;
// Espaços: websites that Codex or Claude makes for the person. Here is the page that asks for one, the list and the rail. SpaceView.cs has the open space and SpaceAi.cs the choice of the AI.
public partial class MainWindow
{
 const string SpaceOpening="Quero criar um espaço sobre ";
 JsonNode spacesData=new JsonObject();JsonNode? space;string spaceOpen="",spaceGoal="";DateTime nextSpaces,nextSpaceData;
 readonly HashSet<string> spacesNew=[],spaceHalted=[];readonly Dictionary<string,string> spaceDrafts=[];
 StackPanel? spaceRail;string spaceRailShown="";Grid? spaceLayer;Action? closeSpaceCard;ContentControl? spaceHead;Border? spaceFoot;TextBox? spaceAsk;bool spaceStale;string spaceWent="";

 IEnumerable<JsonNode> Spaces=>Rows(spacesData,"spaces");
 static bool SpaceBusy(JsonNode? one)=>S(one,"state") is not ("" or "question");
 bool SpacesBusy=>Spaces.Any(SpaceBusy);
 // The data of an open site also arrives by itself, once a day.
 bool SpacesMoving=>spaceStale||SpacesBusy||route=="Espaço"&&(Spaces.Any(s=>True(s,"drawing"))||spaceOpen!=""&&space?["internet"] is {} web&&(True(web,"busy")||DateTime.UtcNow>nextSpaceData));
 static bool SpaceMade(JsonNode? one)=>True(one,"made");
 Task<JsonNode> Space(string operation,string id,JsonObject? extras=null){var call=extras??new();call["operation"]=operation;call["id"]=id;return Workspace("space",call);}
 async Task OpenSpace(string id){spaceGoal=id;try{await Navigate("Espaço");}finally{spaceGoal="";}}

 // --- The rail ---------------------------------------------------------------------------------

 void TakeSpaces(JsonNode data)
 {
  // One that was being made elsewhere keeps a mark until it is opened.
  var told=new List<Notice>();
  foreach(var was in Spaces.Where(SpaceBusy)){
   string id=S(was,"id");if(Rows(data,"spaces").FirstOrDefault(s=>S(s,"id")==id&&!SpaceBusy(s)) is not {} one||spaceHalted.Remove(id))continue;
   if(S(one,"state")=="question"){if(id!=spaceOpen)spacesNew.Add(id);told.Add(new($"space:{id}:question","questions",S(one,"name")+" precisa de uma resposta","Escolha o foco para o site começar.",false,"Espaço",new(){["type"]="space",["id"]=id}));continue;}
   bool bad=S(one,"problem")!="";if(id!=spaceOpen)spacesNew.Add(id);string name=S(one,"name");
   told.Add(new($"space:{id}:{S(one,"updated")}:{bad}",bad?"failures":"finished",bad?name+(True(was,"made")?" não mudou":" não ficou pronto"):name+(True(was,"made")?" mudou":" está pronto"),bad?S(one,"problem"):"Abra o espaço para ver o site.",bad,"Espaço",new(){["type"]="space",["id"]=id}));
  }
  spacesData=data;spacesNew.Remove(spaceOpen);spacesNew.IntersectWith(Spaces.Select(s=>S(s,"id")));PaintSpaceRail();if(told.Count>0)Tell(told);
 }
 void PaintSpaceRail()
 {
  if(spaceRail is null)return;var now=string.Join("|",railWide,route=="Espaço",spaceOpen,string.Join(",",spacesNew.Order()),string.Join(",",Spaces.Select(s=>string.Join("/",S(s,"id"),S(s,"name"),S(s,"icon"),S(s,"imaged"),S(s,"tone"),S(s,"state")))));
  if(now==spaceRailShown&&spaceRail.Children.Count==Spaces.Count())return;spaceRailShown=now;spaceRail.Children.Clear();
  foreach(var one in Spaces){
   string id=S(one,"id"),name=S(one,"name");bool open=route=="Espaço"&&spaceOpen==id,busy=SpaceBusy(one);
   var button=RailButton(name,()=>OpenSpace(id));button.Background=open?Tone("Selection"):Brushes.Transparent;
   var tile=SpaceTile(one,20);if(busy)Breathe(tile);var mark=new Grid{Width=20,Height=20};mark.Children.Add(tile);
   if(spacesNew.Contains(id))mark.Children.Add(new Border{Width=8,Height=8,CornerRadius=new CornerRadius(4),Background=Tone("Accent"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-3,-3,0)});
   FillRail(button,mark,name,open?Tone("Ink"):Tone("Muted"));button.ContextMenu=SpaceMenu(one);
   AutomationProperties.SetHelpText(button,open?"Área atual":busy?"Em andamento":spacesNew.Contains(id)?"Pronto para abrir":"Abrir "+name);spaceRail.Children.Add(button);
  }
 }
 // The drawing that the AI made for the space, or one of the icons of the app on a color.
 static Border SpaceTile(JsonNode one,double size)=>S(one,"image") is {Length:>0} path&&Picture(path,(int)(size*3)) is {} drawing?new(){Width=size,Height=size,Child=new Image{Source=drawing,Stretch=Stretch.Uniform},VerticalAlignment=VerticalAlignment.Center}:new(){Width=size,Height=size,CornerRadius=new CornerRadius(size*.28),Background=Brush(faceTones[Whole(one,"tone")%faceTones.Length]),Child=Symbol(S(one,"icon"),size*(size<24?.62:.5),Brush("#26221C")),VerticalAlignment=VerticalAlignment.Center};
 async Task LoadSpaces(){try{TakeSpaces(await Workspace("spaces"));}catch(Exception e)when(Expected(e)){}} // the rail fills in when the page opens

 // The AI keeps working while the person is somewhere else, and the picture follows what was typed in the site.
 async Task RefreshSpaces()
 {
  if(!SpacesMoving||DateTime.UtcNow<nextSpaces)return;bool here=route=="Espaço"&&spaceOpen!="";string id=spaceOpen;nextSpaces=DateTime.UtcNow.AddSeconds(here||Smoke?0:4);nextSpaceData=DateTime.UtcNow.AddSeconds(30);spaceStale=false;
  var data=here?await Space("open",id):await Workspace("spaces");if(operations>0||id!=spaceOpen)return;
  if(here&&route=="Espaço")TakeSpace(data);else{var before=spacesData.ToJsonString();TakeSpaces(data);if(route=="Espaço"&&before!=data.ToJsonString())PaintSpaceHome();}
 }

 // --- The page ---------------------------------------------------------------------------------

 async Task SpacesPage()
 {
  string id=spaceOpen;closeSpaceCard=null;spaceHead=null;space=null;
  var data=await Workspace("spaces");if(route!="Espaço"||id!=spaceOpen)return;TakeSpaces(data);
  if(id!=""&&Spaces.Any(s=>S(s,"id")==id)){data=await Space("open",id);if(route!="Espaço"||id!=spaceOpen)return;BuildSpace(data);}
  else{spaceOpen="";PaintSpaceRail();UpdateNavigation();BuildSpaceHome();}
 }
 Grid SpaceHost(UIElement body)
 {
  spaceLayer=new(){Visibility=Visibility.Collapsed};KeyboardNavigation.SetTabNavigation(spaceLayer,KeyboardNavigationMode.Cycle);
  var host=new Grid{Background=Tone("Surface")};host.Children.Add(body);host.Children.Add(spaceLayer);return host;
 }
 // The request, with the AI that will answer it. Enter sends it.
 (Border Card,TextBox Field) SpaceComposer(string hint,string name,string key,string text,Func<string,JsonObject,Task> ask)
 {
  var field=new TextBox{Text=text,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=key==""?62:34,MaxHeight=170,MaxLength=4000,FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};AutomationProperties.SetName(field,name);
  async Task Go(){var said=field.Text.Trim();if(said=="")return;await ask(said,SpaceAi(key));}
  var input=PromptField(field,hint);var go=SendButton("Enviar o pedido",Go);go.ToolTip="Enviar · "+(SendsWithCtrl?"Ctrl+Enter":"Enter");
  field.PreviewKeyDown+=async(_,e)=>{if(!SendsMessage(e))return;e.Handled=true;if(!e.IsRepeat)await Run(Go);};
  var choice=SpaceAiPicker(key).View;choice.Margin=new Thickness(0,0,8,0);var side=Across(choice,go);side.HorizontalAlignment=HorizontalAlignment.Right;
  return (ComposerCard(Stack(input,side)),field);
 }

 StackPanel? spaceMine;
 void BuildSpaceHome()
 {
  var title=Label("O que você quer organizar?",24,true);AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);
  var about=Muted("Descreva com as suas palavras. A IA que você escolher cria um site só seu, que abre aqui ou no navegador e guarda os seus dados neste computador. Quando o assunto pede, ele também mostra dados públicos da internet, atualizados todo dia.",14.5);about.Margin=new Thickness(0,6,0,18);about.LineHeight=21;
  string id=Guid.NewGuid().ToString("N"),request=Guid.NewGuid().ToString("N");
  var (card,field)=SpaceComposer("Quero criar um espaço sobre…","Descreva o espaço","",spaceDrafts.GetValueOrDefault("",SpaceOpening),async(text,ai)=>{await Space("create",id,new(){["request"]=request,["text"]=text,["ai"]=ai});spaceDrafts.Remove("");spaceAis.Remove("");await OpenSpace(id);});
  field.TextChanged+=(_,_)=>spaceDrafts[""]=field.Text;field.CaretIndex=field.Text.Length;
  var cost=Muted("Costuma levar alguns minutos e usa a cota da IA escolhida. Conte também o que já sabe, como nomes e datas.",12.5);cost.Margin=new Thickness(14,8,0,0);
  spaceMine=new();
  var ready=Label("Comece por uma sugestão",15,true);AutomationProperties.SetHeadingLevel(ready,AutomationHeadingLevel.Level2);var free=Muted("Ela escreve o pedido para você. Ajuste o que quiser antes de enviar.",13);free.Margin=new Thickness(0,4,0,12);
  var models=new UniformGrid{Columns=3,Margin=new Thickness(-5,0,-5,0)};
  foreach(var model in Rows(spacesData,"models")){
   string text=SpaceOpening+S(model,"text");var name=Label(S(model,"name"),14,true);name.Margin=new Thickness(0,12,0,3);var words=Muted(S(model,"about"),12.5);words.LineHeight=18;words.MinHeight=36;var tile=SpaceTile(model,34);tile.HorizontalAlignment=HorizontalAlignment.Left;var face=Stack(tile,name,words);face.VerticalAlignment=VerticalAlignment.Top;
   var open=Plain(face,"Usar a sugestão "+S(model,"name"),()=>{field.Text=text;_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{field.BringIntoView();field.Focus();field.CaretIndex=text.Length;});return Task.CompletedTask;});
   open.BorderBrush=Tone("Edge");open.BorderThickness=new Thickness(1);open.Padding=new Thickness(14);open.Margin=new Thickness(5);open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.VerticalContentAlignment=VerticalAlignment.Top;open.VerticalAlignment=VerticalAlignment.Stretch;Corner.SetRadius(open,new CornerRadius(14));models.Children.Add(open);
  }
  var pack=Stack(ready,free,models);pack.Margin=new Thickness(0,28,0,0);
  var column=Stack(title,about,card,cost,spaceMine,pack);column.MaxWidth=760;column.SizeChanged+=(_,_)=>models.Columns=column.ActualWidth<560?2:3;
  var scroll=new ScrollViewer{Content=new Border{Padding=new Thickness(24,36,24,32),Child=column}};PaintSpaceHome();Show(SpaceHost(scroll));
  // The page was disabled during the click, so the focus moves after it.
  _=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(route=="Espaço"&&spaceOpen==""&&field.IsVisible){field.Focus();field.CaretIndex=field.Text.Length;}});
 }
 void PaintSpaceHome()
 {
  if(spaceMine is null||spaceOpen!="")return;spaceMine.Children.Clear();if(!Spaces.Any())return;
  var heading=Label("Seus espaços",15,true);heading.Margin=new Thickness(0,26,0,8);AutomationProperties.SetHeadingLevel(heading,AutomationHeadingLevel.Level2);spaceMine.Children.Add(heading);
  foreach(var one in Spaces){
   string id=S(one,"id"),name=S(one,"name"),state=S(one,"state");
   var about=OneLine(Muted(state=="asking"?"Pensando no seu espaço":state=="question"?"Esperando a sua resposta":state=="making"?"Sendo criado agora":state=="working"?"Recebendo uma mudança":S(one,"problem")!=""?S(one,"problem"):S(one,"about"),13));about.Margin=new Thickness(0,2,0,0);var words=Stack(OneLine(Label(name,14.5,true)),about);words.Margin=new Thickness(14,0,48,0);words.VerticalAlignment=VerticalAlignment.Center;
   FrameworkElement tile=SpaceThumb(one);if(SpaceBusy(one))Breathe(tile);
   var line=new DockPanel();DockPanel.SetDock(tile,Dock.Left);line.Children.Add(tile);line.Children.Add(words);
   var open=Plain(line,"Abrir o espaço "+name,()=>OpenSpace(id));open.Padding=new Thickness(12,9,12,9);open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.ContextMenu=SpaceMenu(one);Corner.SetRadius(open,new CornerRadius(12));
   Button more=null!;more=IconButton("more","Ações do espaço "+name,()=>{DropMenu(SpaceMenu(one),more);return Task.CompletedTask;},30);more.HorizontalAlignment=HorizontalAlignment.Right;more.Margin=new Thickness(0,0,8,0);
   var row=new Grid{Margin=new Thickness(-12,0,-12,2)};row.Children.Add(open);row.Children.Add(more);spaceMine.Children.Add(row);
  }
 }
 // Under the button, with both right edges together.
 static void DropEnd(ContextMenu menu,UIElement from){menu.CustomPopupPlacementCallback=(size,target,_)=>[new(new Point(target.Width-size.Width,target.Height+6),PopupPrimaryAxis.Horizontal)];DropMenu(menu,from,PlacementMode.Custom);}
 static void DropMenu(ContextMenu menu,UIElement from,PlacementMode place=PlacementMode.Bottom){droppedMenu=menu;menu.PlacementTarget=from;menu.Placement=place;menu.IsOpen=true;}
 // The site itself, small. Before there is a picture, the icon of the space.
 static FrameworkElement SpaceThumb(JsonNode one)
 {
  var image=S(one,"picture") is {Length:>0} path?Picture(path,240):null;if(image is null){var tile=SpaceTile(one,44);return new Border{Width=72,Child=tile};}
  return new Border{Width=72,Height=45,CornerRadius=new CornerRadius(7),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Top},VerticalAlignment=VerticalAlignment.Center};
 }
 Task VisitSpace(JsonNode one)
 {
  var address=S(one,"address");if(!Uri.TryCreate(address,UriKind.Absolute,out var uri)||uri.Scheme!="http"||!uri.Host.EndsWith(".localhost",StringComparison.Ordinal))throw new IOException("O endereço deste espaço não está disponível. Feche e abra o Alvis.");
  spaceWent=address;if(!Smoke)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true})?.Dispose();return Task.CompletedTask;
 }
 static void OpenSpaceFolder(string folder)
 {
  if(!Directory.Exists(folder))throw new IOException("A pasta deste site não foi encontrada.");
  var start=new System.Diagnostics.ProcessStartInfo("explorer.exe"){UseShellExecute=false};start.ArgumentList.Add(Path.GetFullPath(folder));System.Diagnostics.Process.Start(start)?.Dispose();
 }
 ContextMenu SpaceMenu(JsonNode one)
 {
  var menu=new ContextMenu();string folder=S(space,"id")==S(one,"id")?S(space,"folder"):"";
  if(SpaceMade(one)){menu.Items.Add(Choice("Abrir no navegador","arrow",()=>VisitSpace(one),Run));menu.Items.Add(Choice("Copiar o endereço","copy",()=>{Clipboard.SetText(S(one,"address"));status.Text="Endereço copiado.";return Task.CompletedTask;},Run));}
  if(spaceSite is not null&&S(space,"id")==S(one,"id"))menu.Items.Add(Choice("Recarregar o site","refresh",()=>{spaceSite?.Reload();return Task.CompletedTask;},Run));
  if(S(space,"id")==S(one,"id")&&space?["internet"] is {} web)menu.Items.Add(SpaceSources(web));
  if(folder!="")menu.Items.Add(Choice("Abrir a pasta do site","folder",()=>{OpenSpaceFolder(folder);return Task.CompletedTask;},Run));
  if(menu.Items.Count>0)menu.Items.Add(new Separator());
  if(SpaceMade(one))menu.Items.Add(Choice("Nome, ícone e cor","pencil",()=>NameSpace(one),Run));
  menu.Items.Add(Choice("Excluir espaço","trash",()=>RemoveSpace(one),Run));return menu;
 }
 // Which sites the data comes from, and what did not arrive the last time.
 static MenuItem SpaceSources(JsonNode web)
 {
  var all=new MenuItem{Header="Fontes dos dados",Icon=Symbol("library",15)};AutomationProperties.SetName(all,"Fontes dos dados");
  foreach(var place in Rows(web,"sources").GroupBy(s=>S(s,"site"))){
   int many=place.Count();var bad=place.Where(s=>S(s,"problem")!="").Select(s=>S(s,"name")).ToList();string text=place.Key+(many>1?$" · {many} dados":"")+(bad.Count>0?" · sem resposta: "+string.Join(", ",bad):"");
   var item=new MenuItem{Header=text,IsEnabled=false};AutomationProperties.SetName(item,text);all.Items.Add(item);
  }
  return all;
 }
 async Task RemoveSpace(JsonNode one)
 {
  string id=S(one,"id");bool open=route=="Espaço"&&spaceOpen==id;var data=await Space("remove",id);ForgetPlaces(p=>p.Route=="Espaço"&&p.Section==id);spaceDrafts.Remove(id);spaceAis.Remove(id);
  if(open)await OpenSpace("");else{TakeSpaces(data);if(route=="Espaço")PaintSpaceHome();}
  OfferUndo($"O espaço {S(one,"name")} foi excluído.",async()=>{await Space("restore",id);await OpenSpace(id);});
 }

 // --- Cards over the page ------------------------------------------------------------------------

 // Everything that asks for something opens in front of the space. `Close` gives the focus back.
 void SpaceCard(string title,UIElement body,string submit,Func<Task> save,UIElement? aside=null,FrameworkElement? first=null,double width=540)
 {
  var from=Keyboard.FocusedElement;var problem=Label("",13);problem.Foreground=Tone("Danger");problem.Margin=new Thickness(0,4,0,0);problem.Visibility=Visibility.Collapsed;AutomationProperties.SetLiveSetting(problem,AutomationLiveSetting.Assertive);
  void Close(){if(closeSpaceCard!=Close)return;closeSpaceCard=null;spaceLayer!.Visibility=Visibility.Collapsed;spaceLayer.Children.Clear();if(from is UIElement{IsVisible:true} back)back.Focus();}
  async Task Save(){problem.Visibility=Visibility.Collapsed;try{await save();Close();}catch(Exception e)when(Expected(e)){problem.Text=e.Message;problem.Visibility=Visibility.Visible;problem.BringIntoView();}}
  var name=Label(title,18,true);name.Margin=new Thickness(0,0,40,18);AutomationProperties.SetHeadingLevel(name,AutomationHeadingLevel.Level2);
  var go=Button(submit,Save,true);var no=Button("Cancelar",()=>{Close();return Task.CompletedTask;});
  foreach(var one in new[]{no,go}){one.Height=DialogButtonHeight;one.MinWidth=88;one.Padding=new Thickness(16,0,16,0);one.HorizontalContentAlignment=HorizontalAlignment.Center;}
  var buttons=DialogActions(no,go);var foot=new DockPanel{Margin=new Thickness(20,12,20,14)};DockPanel.SetDock(buttons,Dock.Right);foot.Children.Add(buttons);if(aside is not null)foot.Children.Add(aside);else foot.Children.Add(new Border());
  var inside=new DockPanel();var line=new Border{BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Child=foot};DockPanel.SetDock(line,Dock.Bottom);inside.Children.Add(line);inside.Children.Add(new ScrollViewer{Content=new Border{Padding=new Thickness(20,18,20,12),Child=Stack(name,body,problem)},VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var close=IconButton("close","Fechar",()=>{Close();return Task.CompletedTask;},32);close.HorizontalAlignment=HorizontalAlignment.Right;close.VerticalAlignment=VerticalAlignment.Top;close.Margin=new Thickness(0,14,14,0);var whole=new Grid();whole.Children.Add(inside);whole.Children.Add(close);
  var card=new Border{Child=whole,Width=width,Margin=new Thickness(20),Background=Tone("Surface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};AutomationProperties.SetName(card,title);
  spaceLayer!.Children.Clear();spaceLayer.Children.Add(new Border{Background=new SolidColorBrush(Colors.Black){Opacity=.45}});spaceLayer.Children.Add(card);spaceLayer.Visibility=Visibility.Visible;closeSpaceCard=Close;
  card.PreviewKeyDown+=async(_,e)=>{
   if(e.Key==Key.Escape&&!Descendants<ComboBox>(card).Any(b=>b.IsDropDownOpen)){e.Handled=true;Close();}
   else if(e.Key==Key.Enter&&(e.OriginalSource is TextBox{AcceptsReturn:false}||Keyboard.Modifiers==ModifierKeys.Control)){e.Handled=true;if(!e.IsRepeat)await Run(Save);}
  };
  // The page was disabled during the click, so the focus moves after it.
  _=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(closeSpaceCard!=Close)return;(first??close).Focus();if(first is TextBox text)text.CaretIndex=text.Text.Length;});
 }
 static StackPanel SpaceField(string name,UIElement control)
 {
  var label=Label(name,13,true);label.Margin=new Thickness(0,0,0,6);AutomationProperties.SetName(control,name);var field=Stack(label,control);field.Margin=new Thickness(0,0,0,16);return field;
 }
 static TextBox SpaceInput(string text,bool tall=false,int limit=300)=>new(){Text=text,MaxLength=limit,Margin=new Thickness(0),AcceptsReturn=tall,TextWrapping=tall?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=tall?84:38,MaxHeight=tall?190:double.PositiveInfinity,VerticalScrollBarVisibility=tall?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden};

 async Task NameSpace(JsonNode one)
 {
  if(route!="Espaço")await OpenSpace(S(one,"id"));string id=S(one,"id"),icon=S(one,"icon"),art=S(one,"drawing_of");int tone=Whole(one,"tone");bool drawn=S(one,"image")!="";
  var name=SpaceInput(S(one,"name"),false,60);var about=SpaceInput(S(one,"about"),false,240);var tiles=new WrapPanel{Margin=new Thickness(-2,0,0,0)};var tones=new WrapPanel{Margin=new Thickness(-2,0,0,0)};
  void Paint()
  {
   tiles.Children.Clear();tones.Children.Clear();
   if(art!=""&&Picture(art,96) is {} drawing){var own=IconButton("image","Desenho do espaço",()=>{drawn=true;Paint();return Task.CompletedTask;},36);own.Margin=new Thickness(2);own.Background=drawn?Tone("Selection"):Brushes.Transparent;own.Content=new Image{Source=drawing,Width=24,Height=24};AutomationProperties.SetItemStatus(own,drawn?"Escolhido":"");tiles.Children.Add(own);}
   foreach(var each in (spacesData["icons"] as JsonArray??[]).Select(i=>i!.ToString())){var pick=IconButton(each,"Ícone "+each,()=>{icon=each;drawn=false;Paint();return Task.CompletedTask;},36);bool mine=each==icon&&!drawn;pick.ToolTip=null;pick.Margin=new Thickness(2);pick.Background=mine?Tone("Selection"):Brushes.Transparent;pick.Content=Symbol(each,18,Tone(mine?"Ink":"Muted"));AutomationProperties.SetItemStatus(pick,mine?"Escolhido":"");tiles.Children.Add(pick);}
   for(int i=0;i<faceTones.Length;i++){int place=i;var face=new Border{Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=Brush(faceTones[i]),Child=place==tone?Symbol("check",14,Brush("#26221C")):null};var pick=Plain(face,$"Cor {i+1}",()=>{tone=place;Paint();return Task.CompletedTask;});pick.HorizontalAlignment=HorizontalAlignment.Left;pick.Padding=new Thickness(5);pick.Margin=new Thickness(2);Corner.SetRadius(pick,new CornerRadius(17));tones.Children.Add(pick);}
  }
  Paint();
  SpaceCard("Nome, ícone e cor",Stack(SpaceField("Nome",name),SpaceField("Descrição",about),SpaceField("Ícone",tiles),SpaceField("Cor",tones)),"Salvar",async()=>{
   var data=await Space("rename",id,new(){["name"]=name.Text,["about"]=about.Text,["icon"]=icon,["tone"]=tone,["drawn"]=drawn});if(spaceOpen==id)TakeSpace(data);else{TakeSpaces(data);PaintSpaceHome();}
  },first:name);
 }
}
