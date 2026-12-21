using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Alvis.Native;
// The folders of the library: the tree on the left, the cards on the page, and moving things by dragging.
// A folder always belongs to one agent and holds only its files.
public partial class MainWindow
{
 const string ShelfDragged="AlvisShelf";const int ShelvesDeep=4,AgentsShort=8,CardsShort=8;
 Dictionary<string,JsonNode> shelves=[];string shelfNaming="",shelfNamingAt="";bool filesEveryone;HashSet<string>? shelvesClosed;FrameworkElement? newShelfCard;
 readonly List<(FrameworkElement Place,Func<string[],string,bool> Takes)> fileSpots=[];
 HashSet<string> ShelvesClosed=>shelvesClosed??=[..S(behavior,"libraryClosed").Split(',',StringSplitOptions.RemoveEmptyEntries)];

 IEnumerable<string> ShelfPath(string id){while(shelves.TryGetValue(id,out var shelf)){yield return id;id=S(shelf,"parent");}}
 IEnumerable<JsonNode> ShelvesIn(string agent,string parent)=>shelves.Values.Where(s=>S(s,"parent")==parent&&(parent!=""||S(s,"agent")==agent));
 string ShelfTrail(string id)=>string.Join(" › ",ShelfPath(id).Reverse().Select(one=>S(shelves[one],"name")));
 string ShelfOwner(JsonNode shelf)=>S(Rows(filesData,"agents").FirstOrDefault(a=>S(a,"id")==S(shelf,"agent")),"name");
 int ShelfHeight(string id)=>1+ShelvesIn("",id).Select(s=>ShelfHeight(S(s,"id"))).DefaultIfEmpty(0).Max();
 bool FitsShelf(string[] ids,string shelf)=>ids.Length>0&&shelves.TryGetValue(shelf,out var to)&&ids.All(i=>S(FileOf(i),"agent")==S(to,"agent"))&&!ids.All(i=>S(FileOf(i),"folder")==shelf);
 bool CanNest(string shelf,string into)=>shelves.TryGetValue(shelf,out var one)&&S(one,"parent")!=into&&(into==""||S(shelves[into],"agent")==S(one,"agent")&&!ShelfPath(into).Contains(shelf)&&ShelfPath(into).Count()+ShelfHeight(shelf)<=ShelvesDeep);

 void OpenShelves(string key,bool open)
 {
  if(open?!ShelvesClosed.Remove(key):!ShelvesClosed.Add(key))return;
  if(!Smoke)try{SaveBehavior("libraryClosed",string.Join(",",ShelvesClosed));}catch(Exception e)when(e is System.IO.IOException or UnauthorizedAccessException){}
  PaintFiles();
 }
 static void Drop(ContextMenu menu,UIElement from){menu.PlacementTarget=from;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;}

 // --- The tree ---
 void PaintFileSide(Dictionary<string,int> counts)
 {
  var side=filesSide!;side.Children.Clear();
  UIElement Icon(string name,string place)=>Symbol(name,18,Tone(filesPlace==place?"Ink":"Muted"));
  static Button Of(Grid row)=>(Button)row.Children[0];
  void Light(Button row,string place,bool on)=>row.Background=on?Tone("Bubble"):filesPlace==place?Tone("Selection"):Brushes.Transparent;
  // A line of the tree. The count gives way to the actions with the mouse or the keyboard, and so does the mark to the arrow.
  Grid Place(string id,FrameworkElement mark,string name,int depth,bool? open,params Button[] tools)
  {
   bool on=filesPlace==id;int count=counts.GetValueOrDefault(id);var words=OneLine(Label(name,14));words.Margin=new Thickness(8,0,0,0);words.VerticalAlignment=VerticalAlignment.Center;
   var line=new DockPanel();mark.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);line.Children.Add(words);
   var button=Plain(line,name,()=>OpenPlace(id));button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.MinHeight=32;button.Background=on?Tone("Selection"):Brushes.Transparent;Corner.SetRadius(button,new CornerRadius(9));
   AutomationProperties.SetItemStatus(button,on?"Aberto":"");AutomationProperties.SetHelpText(button,count==0?"":Counted(count,"arquivo"));
   var number=Muted(count==0?"":count.ToString(),12);number.Margin=new Thickness(0,0,10,0);number.HorizontalAlignment=HorizontalAlignment.Right;number.VerticalAlignment=VerticalAlignment.Center;number.IsHitTestVisible=false;
   var hands=Across(tools);hands.HorizontalAlignment=HorizontalAlignment.Right;hands.Margin=new Thickness(0,0,4,0);
   var row=new Grid{Margin=new Thickness(0,0,0,1)};row.Children.Add(button);row.Children.Add(number);row.Children.Add(hands);Button? fold=null;
   if(open is bool unfolded){
    fold=IconButton("chevron",(unfolded?"Recolher as pastas de ":"Mostrar as pastas de ")+name,()=>{OpenShelves(id,!unfolded);return Task.CompletedTask;},20);fold.MinHeight=0;fold.Content=new Border{Child=Symbol("chevron",10,Tone("Ink")),RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(unfolded?90:0)};
    fold.Background=Tone("Popup");fold.HorizontalAlignment=HorizontalAlignment.Left;fold.Margin=new Thickness(7+depth*16,0,0,0);Corner.SetRadius(fold,new CornerRadius(5));row.Children.Add(fold);
    button.KeyDown+=(_,e)=>{if(e.Key is Key.Right or Key.Left&&unfolded!=(e.Key==Key.Right)){e.Handled=true;OpenShelves(id,!unfolded);}};
   }
   void Reveal(){bool near=row.IsMouseOver||row.IsKeyboardFocusWithin;hands.Opacity=near?1:0;hands.IsHitTestVisible=near;if(fold is not null)fold.Opacity=near?1:0;number.Opacity=near&&tools.Length>0?0:1;button.Padding=new Thickness(8+depth*16,6,near&&tools.Length>0?6+tools.Length*25:count>0?34:8,6);}
   row.MouseEnter+=(_,_)=>Reveal();row.MouseLeave+=(_,_)=>Reveal();row.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();return row;
  }
  bool Section(string key,string name,Button action)
  {
   bool open=!ShelvesClosed.Contains(key);var words=Muted(name,12.5);words.VerticalAlignment=VerticalAlignment.Center;var arrow=new Border{Child=Symbol("chevron",9,Tone("Muted")),Margin=new Thickness(5,1,0,0),VerticalAlignment=VerticalAlignment.Center,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(open?90:0)};
   var title=Plain(Across(words,arrow),(open?"Recolher ":"Mostrar ")+name,()=>{OpenShelves(key,!open);return Task.CompletedTask;});title.HorizontalContentAlignment=HorizontalAlignment.Left;title.Padding=new Thickness(8,4,8,4);Corner.SetRadius(title,new CornerRadius(8));
   var line=new DockPanel{Margin=new Thickness(0,14,4,3)};DockPanel.SetDock(action,Dock.Right);line.Children.Add(action);line.Children.Add(title);side.Children.Add(line);
   void Reveal()=>arrow.Opacity=!open||line.IsMouseOver||line.IsKeyboardFocusWithin?1:0;line.MouseEnter+=(_,_)=>Reveal();line.MouseLeave+=(_,_)=>Reveal();line.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();return open;
  }
  void Branch(string agent,string parent,int depth)
  {
   foreach(var shelf in ShelvesIn(agent,parent).ToList()){
    string id=S(shelf,"id"),name=S(shelf,"name"),place="folder:"+id;
    if(shelfNaming==id&&shelfNamingAt=="side"){
     var mark=Symbol("folder",18,Tone("Ink"));var box=ShelfName(shelf);var line=new DockPanel();DockPanel.SetDock(mark,Dock.Left);box.Margin=new Thickness(8,0,0,0);line.Children.Add(mark);line.Children.Add(box);
     side.Children.Add(new Border{Child=line,Background=Tone("Selection"),CornerRadius=new CornerRadius(9),MinHeight=32,Padding=new Thickness(8+depth*16,0,8,0),Margin=new Thickness(0,0,0,1)});
    }else{
     Button more=null!;more=IconButton("more","Ações da pasta "+name,()=>{Drop(ShelfMenu(shelf,"side"),more);return Task.CompletedTask;},24);
     Button[] tools=ShelfPath(id).Count()<ShelvesDeep?[IconButton("folder-plus","Nova pasta em "+name,()=>NewShelf(agent,id),24),more]:[more];
     var row=Place(place,(FrameworkElement)Icon("folder",place),name,depth,ShelvesIn(agent,id).Any()?!ShelvesClosed.Contains(place):null,tools);DressShelf(Of(row),shelf,"side",on=>Light(Of(row),place,on));side.Children.Add(row);
    }
    if(!ShelvesClosed.Contains(place))Branch(agent,id,depth+1);
   }
  }

  foreach(var (id,icon) in new[]{("all","library"),("recent","clock"),("loose","archive"),("favorites","star")}){
   var row=Place(id,(FrameworkElement)Icon(icon,id),PlaceName(id),0,null);side.Children.Add(row);
   if(id=="loose")Spot(Of(row),(files,shelf)=>shelf==""&&files.Any(f=>S(FileOf(f),"folder")!=""),(files,_)=>MoveFiles(files,""),on=>Light(Of(row),id,on));
  }
  var owners=Rows(filesData,"agents").OrderByDescending(a=>counts.ContainsKey("agent:"+S(a,"id"))||ShelvesIn(S(a,"id"),"").Any()).ToList(); // the ones with something to show come first
  if(owners.Count>0){
   Button add=null!;add=IconButton("folder-plus","Nova pasta para um agente",()=>{Drop(OwnerMenu(),add);return Task.CompletedTask;},24);
   if(Section("agents","Agentes",add)){
    string naming=S(shelves.GetValueOrDefault(shelfNaming),"agent"),here=filesPlace.StartsWith("agent:")?filesPlace[6..]:filesPlace.StartsWith("folder:")?S(shelves[filesPlace[7..]],"agent"):"";
    foreach(var agent in owners.Where((a,i)=>filesEveryone||i<AgentsShort||S(a,"id")==here||S(a,"id")==naming)){
     string id=S(agent,"id"),name=S(agent,"name"),place="agent:"+id;bool holds=ShelvesIn(id,"").Any(),open=!ShelvesClosed.Contains(place);
     var row=Place(place,Avatar(agent,20),name,0,holds?open:null,IconButton("folder-plus","Nova pasta para "+name,()=>NewShelf(id,""),24));Of(row).ToolTip=name+" · "+S(agent,"profile");side.Children.Add(row);
     Spot(Of(row),(files,shelf)=>shelf!=""?S(shelves.GetValueOrDefault(shelf),"agent")==id&&CanNest(shelf,""):files.Any(f=>S(FileOf(f),"folder")!="")&&files.All(f=>S(FileOf(f),"agent")==id),(files,shelf)=>shelf!=""?NestShelf(shelf,""):MoveFiles(files,""),on=>Light(Of(row),place,on));
     if(holds&&open)Branch(id,"",1);
    }
    if(owners.Count>AgentsShort){var all=Plain(Muted(filesEveryone?"Mostrar menos":$"Ver todos os {owners.Count} agentes",13),filesEveryone?"Mostrar menos agentes":"Ver todos os agentes",()=>{filesEveryone=!filesEveryone;PaintFiles();return Task.CompletedTask;});all.HorizontalContentAlignment=HorizontalAlignment.Left;all.Padding=new Thickness(36,6,8,6);Corner.SetRadius(all,new CornerRadius(9));side.Children.Add(all);}
   }
  }
  bool system=filesPlace=="system";var foot=OneLine(Label("Arquivos do sistema",14));foot.Margin=new Thickness(8,0,0,0);filesSystem!.Content=Across(Icon("folder","system"),foot);filesSystem.Background=system?Tone("Selection"):Brushes.Transparent;filesSystem.Padding=new Thickness(8,6,8,6);filesSystem.HorizontalContentAlignment=HorizontalAlignment.Left;Corner.SetRadius(filesSystem,new CornerRadius(9));AutomationProperties.SetItemStatus(filesSystem,system?"Aberto":"");
 }

 // --- The cards ---
 // Three sheets coming out of a folder, in the colour of whoever owns it.
 UIElement ShelfCard(JsonNode shelf,List<JsonNode> peek,int count)
 {
  string id=S(shelf,"id"),name=S(shelf,"name"),owner=S(shelf,"agent");int inside=ShelvesIn(owner,id).Count();bool naming=shelfNaming==id&&shelfNamingAt=="card";
  var back=new System.Windows.Shapes.Path{Fill=AgentSelection(owner)};var sheets=new Grid{Height=86,Margin=new Thickness(0,24,0,0),VerticalAlignment=VerticalAlignment.Top};var lifts=new List<(TranslateTransform Move,double Far)>();
  for(int i=Math.Min(3,peek.Count)-1;i>=0;i--){
   double tilt=i switch{1=>-7,2=>7,_=>0},aside=i switch{1=>-.36,2=>.36,_=>0};var move=new TranslateTransform();var look=new Grid();var mark=FileMark(peek[i],26);mark.HorizontalAlignment=i switch{1=>HorizontalAlignment.Left,2=>HorizontalAlignment.Right,_=>HorizontalAlignment.Center};mark.VerticalAlignment=VerticalAlignment.Top;mark.Margin=new Thickness(9,10,9,0);look.Children.Add(mark);
   var sheet=new Border{Child=look,Background=Tone(NativeTheme.Dark?"Bubble":"Surface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new TransformGroup{Children={new RotateTransform(tilt),move}}};
   FillSheet(look,peek[i]);sheets.Children.Add(sheet);lifts.Add((move,i==0?-7:-4));
   sheets.SizeChanged+=(_,_)=>{sheet.Width=sheets.ActualWidth*.5;sheet.Height=Math.Min(84,sheet.Width*.75);move.X=sheet.Width*aside;};look.SizeChanged+=(_,_)=>look.Clip=new RectangleGeometry(new Rect(look.RenderSize),7,7);
  }
  var detail=Muted(string.Join(" · ",new[]{count>0?Counted(count,"arquivo"):"",inside>0?Counted(inside,"pasta"):""}.Where(t=>t!="").DefaultIfEmpty("Vazia")),12);
  FrameworkElement label=naming?ShelfName(shelf):OneLine(Label(name,13.5,true));var words=Stack(label,OneLine(detail));words.VerticalAlignment=VerticalAlignment.Center;words.Margin=new Thickness(12,0,naming?12:40,0);
  var front=new Border{Child=words,Height=56,VerticalAlignment=VerticalAlignment.Bottom,CornerRadius=new CornerRadius(12),Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1)};
  var art=new Grid{Height=150};art.Children.Add(back);art.Children.Add(sheets);art.Children.Add(front);
  art.SizeChanged+=(_,_)=>{double w=art.ActualWidth,h=art.ActualHeight,tab=w*.4;back.Data=Geometry.Parse(FormattableString.Invariant($"M0,12 A12,12 0 0 1 12,0 H{tab-12} C{tab-4},0 {tab-4},14 {tab+8},14 H{w-12} A12,12 0 0 1 {w},26 V{h-12} A12,12 0 0 1 {w-12},{h} H12 A12,12 0 0 1 0,{h-12} Z"));};
  var card=new Grid();if(naming){card.Children.Add(art);return card;}
  void Lift(bool up){foreach(var (move,far) in lifts)if(SystemParameters.ClientAreaAnimation&&!Smoke)move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(up?far:0,TimeSpan.FromMilliseconds(160)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});else move.Y=up?far:0;}
  var open=Plain(art,"Abrir a pasta "+name,()=>OpenPlace("folder:"+id));open.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(open,new CornerRadius(12));AutomationProperties.SetHelpText(open,detail.Text);open.ToolTip=ShelfOwner(shelf)+" › "+ShelfTrail(id);card.Children.Add(open);
  Button more=null!;more=IconButton("more","Ações da pasta "+name,()=>{Drop(ShelfMenu(shelf,"card"),more);return Task.CompletedTask;},28);more.HorizontalAlignment=HorizontalAlignment.Right;more.VerticalAlignment=VerticalAlignment.Bottom;more.Margin=new Thickness(0,0,8,14);card.Children.Add(more);
  FrameworkElement? face=null;if(filesPlace is "all" or "favorites"&&Rows(filesData,"agents").FirstOrDefault(a=>S(a,"id")==owner) is JsonNode bot){face=Avatar(bot,22);face.HorizontalAlignment=HorizontalAlignment.Right;face.VerticalAlignment=VerticalAlignment.Bottom;face.Margin=new Thickness(0,0,11,17);face.IsHitTestVisible=false;card.Children.Add(face);}
  void Reveal(){bool near=card.IsMouseOver||card.IsKeyboardFocusWithin;more.Opacity=near?1:0;if(face is not null)face.Opacity=near?0:1;}
  card.MouseEnter+=(_,_)=>{Reveal();Lift(true);};card.MouseLeave+=(_,_)=>{Reveal();Lift(false);};card.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();Reveal();
  DressShelf(open,shelf,"card",on=>{front.Background=Tone(on?"Bubble":"Popup");front.BorderBrush=Tone(on?"Accent":"Edge");Lift(on);});return card;
 }
 async void FillSheet(Grid place,JsonNode file){if(await FilePicture(file) is ImageSource picture){place.Children.Clear();place.Children.Add(new Image{Source=picture,Stretch=Stretch.UniformToFill,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});}}
 // What a folder answers to, in the tree and on the page.
 void DressShelf(Button open,JsonNode shelf,string at,Action<bool> light)
 {
  string id=S(shelf,"id");open.MouseRightButtonUp+=(_,e)=>{e.Handled=true;var menu=ShelfMenu(shelf,at);menu.PlacementTarget=open;menu.IsOpen=true;};
  open.KeyDown+=async(_,e)=>{if(e.Key==Key.F2){e.Handled=true;NameShelf(id,at);}else if(e.Key==Key.Delete){e.Handled=true;await Run(()=>RemoveFolder(shelf));}};
  Draggable(open,()=>new DataObject(ShelfDragged,id));Spot(open,(files,moved)=>moved!=""?CanNest(moved,id):FitsShelf(files,id),(files,moved)=>moved!=""?NestShelf(moved,id):MoveFiles(files,id),light);
 }
 // Only there while files are being dragged: letting go makes a folder with them.
 FrameworkElement NewShelfCard()
 {
  var words=Muted("Nova pasta com estes arquivos",13);words.TextAlignment=TextAlignment.Center;words.Margin=new Thickness(10,10,10,0);var sign=Symbol("folder-plus",24,Tone("Muted"));sign.HorizontalAlignment=HorizontalAlignment.Center;var inside=Stack(sign,words);inside.VerticalAlignment=VerticalAlignment.Center;
  var line=new System.Windows.Shapes.Rectangle{Stroke=Tone("Muted"),StrokeThickness=1.5,StrokeDashArray=[4,3],RadiusX=12,RadiusY=12,Fill=Brushes.Transparent};var card=new Grid{Height=150,Visibility=Visibility.Collapsed};card.Children.Add(line);card.Children.Add(inside);AutomationProperties.SetName(card,"Nova pasta com estes arquivos");
  Spot(card,(files,shelf)=>shelf==""&&files.Length>0&&ShelfHere(files) is not null,(files,_)=>{var (agent,parent)=ShelfHere(files)!.Value;return NewShelf(agent,parent,files);},on=>{line.Fill=on?Tone("Bubble"):Brushes.Transparent;line.Stroke=Tone(on?"Accent":"Muted");});return card;
 }
 // Where a folder made on this page goes. Outside the place of an agent the files say whose it is, and files of two agents have no folder in common.
 (string Agent,string Parent)? ShelfHere(string[]? files=null)
 {
  if(filesPlace=="system")return null;string parent=filesPlace.StartsWith("folder:")?filesPlace[7..]:"",agent=filesPlace.StartsWith("agent:")?filesPlace[6..]:S(shelves.GetValueOrDefault(parent),"agent");if(agent==""&&files is {Length:>0})agent=S(FileOf(files[0]),"agent");
  return agent==""||parent!=""&&ShelfPath(parent).Count()>=ShelvesDeep||files is not null&&files.Any(f=>S(FileOf(f),"agent")!=agent)?null:(agent,parent);
 }

 // --- Dragging ---
 void Draggable(Button source,Func<DataObject> data)
 {
  Point? from=null;source.PreviewMouseLeftButtonDown+=(_,e)=>from=e.GetPosition(source);source.PreviewMouseLeftButtonUp+=(_,_)=>from=null;
  source.PreviewMouseMove+=(_,e)=>{
   if(from is not Point start||e.LeftButton!=MouseButtonState.Pressed)return;var moved=e.GetPosition(source)-start;if(Math.Abs(moved.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(moved.Y)<SystemParameters.MinimumVerticalDragDistance)return;
   from=null;var carried=data();source.ReleaseMouseCapture();var (files,shelf)=Carried(carried);ShowSpots(files,shelf);try{DragDrop.DoDragDrop(source,carried,shelf!=""?DragDropEffects.Move:DragDropEffects.Copy|DragDropEffects.Move);}finally{ShowSpots([],"");}
  };
 }
 static (string[] Files,string Shelf) Carried(IDataObject data)=>(data.GetDataPresent(FilesDragged)&&data.GetData(FilesDragged) is string ids?ids.Split(','):[],data.GetDataPresent(ShelfDragged)&&data.GetData(ShelfDragged) is string id?id:"");
 // While something is being dragged, the places that cannot take it step back.
 void ShowSpots(string[] files,string shelf)
 {
  bool any=files.Length>0||shelf!="";foreach(var (place,takes) in fileSpots)place.Opacity=!any||takes(files,shelf)?1:.4;
  if(newShelfCard?.Parent is not Panel cards)return;bool room=files.Length>0&&ShelfHere(files) is not null;newShelfCard.Visibility=room?Visibility.Visible:Visibility.Collapsed;cards.Visibility=room||cards.Children.Count>1?Visibility.Visible:Visibility.Collapsed;
 }
 void Spot(FrameworkElement place,Func<string[],string,bool> takes,Func<string[],string,Task> drop,Action<bool> light,bool fades=true)
 {
  if(fades)fileSpots.Add((place,takes));place.AllowDrop=true;
  void Over(object sender,DragEventArgs e){var (files,shelf)=Carried(e.Data);bool good=(files.Length>0||shelf!="")&&takes(files,shelf);e.Effects=good?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;light(good);}
  place.DragEnter+=Over;place.DragOver+=Over;place.DragLeave+=(_,_)=>light(false);
  place.Drop+=async(_,e)=>{e.Handled=true;light(false);var (files,shelf)=Carried(e.Data);if((files.Length>0||shelf!="")&&takes(files,shelf))await Run(()=>drop(files,shelf));};
 }

 // --- What can be done with a folder ---
 ContextMenu ShelfMenu(JsonNode shelf,string at)
 {
  string id=S(shelf,"id"),agent=S(shelf,"agent");bool star=True(shelf,"favorite");var menu=new ContextMenu();void Add(string title,string icon,Func<Task> action)=>menu.Items.Add(Choice(title,icon,action,Run));
  if(ShelfPath(id).Count()<ShelvesDeep)Add("Nova pasta aqui dentro","folder-plus",()=>NewShelf(agent,id));
  Add("Renomear","pencil",()=>{NameShelf(id,at);return Task.CompletedTask;});Add(star?"Tirar dos favoritos":"Pôr nos favoritos","star",()=>StarFiles([id],!star));
  var move=new MenuItem{Header="Mover para",Icon=Symbol("folder",15)};if(CanNest(id,""))move.Items.Add(Choice("Fora de outras pastas","minus",()=>NestShelf(id,""),Run));
  foreach(var to in shelves.Keys.Where(k=>CanNest(id,k)).OrderBy(ShelfTrail))move.Items.Add(Choice(ShelfTrail(to),"folder",()=>NestShelf(id,to),Run));if(move.Items.Count>0)menu.Items.Add(move);
  menu.Items.Add(new Separator());Add("Excluir pasta","trash",()=>RemoveFolder(shelf));return menu;
 }
 ContextMenu OwnerMenu()
 {
  var menu=new ContextMenu();foreach(var agent in Rows(filesData,"agents")){var item=Choice("Para "+S(agent,"name"),"folder",()=>NewShelf(S(agent,"id"),""),Run);item.Icon=Avatar(agent,18);menu.Items.Add(item);}return menu;
 }
 void NameShelf(string id,string at){shelfNaming=id;shelfNamingAt=at;PaintFiles();}
 // The name is written on the folder itself. Enter or leaving keeps it, Escape gives up.
 TextBox ShelfName(JsonNode shelf)
 {
  string id=S(shelf,"id"),name=S(shelf,"name");bool done=false;var box=new TextBox{Text=name,MaxLength=60,FontSize=13.5,Padding=new Thickness(5,2,5,2),MinHeight=0,Height=26,VerticalAlignment=VerticalAlignment.Center};AutomationProperties.SetName(box,"Nome da pasta");
  async Task End(bool keep)
  {
   if(done)return;done=true;if(shelfNaming==id)shelfNaming="";var text=box.Text.Trim();if(!keep||text==""||text==name){PaintFiles();return;}
   await Run(async()=>{try{TakeFiles(await FileWork("rename",new(){["id"]=id,["name"]=text}));}finally{PaintFiles();}});
  }
  box.Loaded+=(_,_)=>{box.BringIntoView();box.Focus();box.SelectAll();};box.LostKeyboardFocus+=async(_,_)=>await End(true);
  box.PreviewKeyDown+=async(_,e)=>{if(e.Key is Key.Enter or Key.Escape){e.Handled=true;await End(e.Key==Key.Enter);}};return box;
 }
 async Task NewShelf(string agent,string parent,string[]? files=null)
 {
  var taken=ShelvesIn(agent,parent).Select(s=>S(s,"name")).ToHashSet(StringComparer.CurrentCultureIgnoreCase);string id=Guid.NewGuid().ToString("N"),name="Nova pasta";for(int n=2;taken.Contains(name);n++)name="Nova pasta "+n;
  var data=await FileWork("folder",new(){["id"]=id,["name"]=name,["agent"]=agent,["parent"]=parent});if(files is not null)data=await FileWork("move",new(){["ids"]=Ids(files),["folder"]=id});
  // It shows where it was made, already waiting for its name.
  if(files is null){if(filesSearch is not null)filesSearch.Text="";filesPlace=parent!=""?"folder:"+parent:"agent:"+agent;filesKind="";filesScroll?.ScrollToTop();}
  foreach(var key in ShelfPath(parent).Select(p=>"folder:"+p).Append("agent:"+agent).Append("agents"))ShelvesClosed.Remove(key);
  filesPicked.Clear();shelfNaming=files is not null&&sidebarHidden?"":id;shelfNamingAt=files is null?"card":"side";TakeFiles(data);
 }
 async Task NestShelf(string id,string parent)
 {
  string before=S(shelves.GetValueOrDefault(id),"parent"),name=S(shelves.GetValueOrDefault(id),"name");TakeFiles(await FileWork("nest",new(){["id"]=id,["parent"]=parent}));
  OfferUndo(parent==""?$"Pasta “{name}” fora de outras pastas.":$"Pasta “{name}” em “{S(shelves.GetValueOrDefault(parent),"name")}”.",async()=>{var data=await FileWork("nest",new(){["id"]=id,["parent"]=before});if(route=="Biblioteca")TakeFiles(data);});
 }
 async Task RemoveFolder(JsonNode shelf)
 {
  string id=S(shelf,"id"),agent=S(shelf,"agent"),up=S(shelf,"parent"),place=up!=""?S(shelves.GetValueOrDefault(up),"name"):ShelfOwner(shelf);
  if(filesPlace=="folder:"+id)filesPlace=up!=""?"folder:"+up:"agent:"+agent;TakeFiles(await FileWork("remove-folder",new(){["id"]=id}));
  OfferUndo($"Pasta “{S(shelf,"name")}” excluída. Os arquivos dela ficam em “{place}”.",async()=>{var data=await FileWork("restore-folder",new(){["id"]=id});if(route=="Biblioteca")TakeFiles(data);});
 }
}
