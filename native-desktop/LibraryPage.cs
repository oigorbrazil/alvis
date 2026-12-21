using System.Collections.Concurrent;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alvis.Native;
// Columns of equal width. Each file goes to the shortest one, or in rows of equal height when Even is set.
internal sealed class MosaicPanel:Panel
{
 internal const double Least=200,Gap=14;
 internal bool Even;readonly List<Rect> places=[];
 protected override Size MeasureOverride(Size room)
 {
  double width=double.IsInfinity(room.Width)?Least*3:room.Width;int columns=Math.Clamp((int)((width+Gap)/(Least+Gap)),1,5);double tile=Math.Max(0,(width-(columns-1)*Gap)/columns);
  var tops=new double[columns];places.Clear();int at=0;double row=0,high=0;
  foreach(UIElement child in InternalChildren){
   if(child.Visibility==Visibility.Collapsed){places.Add(default);continue;}
   child.Measure(new Size(tile,double.PositiveInfinity));int column=Even?at%columns:Array.IndexOf(tops,tops.Min());
   if(Even&&column==0&&at>0){row+=high+Gap;high=0;}
   double top=Even?row:tops[column];places.Add(new(column*(tile+Gap),top,tile,child.DesiredSize.Height));high=Math.Max(high,child.DesiredSize.Height);tops[column]=top+child.DesiredSize.Height+Gap;at++;
  }
  return new Size(width,places.Count==0?0:places.Max(p=>p.Bottom));
 }
 protected override Size ArrangeOverride(Size room){for(int i=0;i<InternalChildren.Count&&i<places.Count;i++)InternalChildren[i].Arrange(places[i]);return room;}
}
// Biblioteca: the files of every agent. LibraryFolders.cs has the tree and the cards of the folders; FileViewer.cs opens a file and has what can be done with it.
public partial class MainWindow
{
 const int FilesShort=60;const string FilesDragged="AlvisFiles";
 static readonly (string Kind,string Name,string One,string Icon)[] fileKinds=[("document","Documentos","Documento","file"),("image","Imagens","Imagem","image"),("sheet","Planilhas","Planilha","table"),("media","Áudio e vídeo","Áudio ou vídeo","play"),("code","Código","Código","terminal"),("other","Outros","Arquivo","file")];
 static readonly (string Id,string Name)[] fileSorts=[("new","Mais recentes"),("big","Maiores"),("name","Nome")];
 JsonNode filesNow=new JsonObject(),filesTree=new JsonObject();string filesPlace="all",filesKind="",filesQuery="",filesSort="new",filesView="mosaic",filesShown="",filesAnchor="";int filesLimit=FilesShort,filesLoading;bool filesChoosing;DateTime nextFiles;
 readonly HashSet<string> filesPicked=[];readonly ConcurrentDictionary<string,ImageSource?> filePictures=new();readonly ConcurrentDictionary<string,string> fileTexts=new();List<JsonNode> filesListed=[];
 readonly Dictionary<string,(FrameworkElement Tile,Action Paint)> fileTiles=[]; // picking repaints the marks, never the files
 StackPanel? filesSide;ContentControl? filesMain,filesPill;Button? filesSystem,filesEvery;Grid? fileLayer;ScrollViewer? filesScroll;TextBox? filesSearch;
 JsonNode filesData{get=>filesNow;set{filesNow=value;shelves=Rows(value,"folders").ToDictionary(f=>S(f,"id"));}}

 IEnumerable<JsonNode> AllFiles=>Rows(filesData,"files");
 JsonNode? FileOf(string id)=>AllFiles.FirstOrDefault(f=>S(f,"id")==id);
 Task<JsonNode> FileWork(string operation,JsonObject? extras=null){var call=extras??new();call["operation"]=operation;return Workspace("file",call);}
 static double Number(JsonNode? node,string key)=>double.TryParse(S(node,key),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)?value:0;
 static DateTimeOffset Changed(JsonNode file)=>DateTimeOffset.FromUnixTimeMilliseconds((long)(Number(file,"modified")*1000)).ToLocalTime();
 static string ChangedText(JsonNode file)=>S(file,"modified")==""?"":ShortTime(Changed(file).ToString("o"));
 static (string Kind,string Name,string One,string Icon) KindOfFile(JsonNode? file)=>fileKinds.FirstOrDefault(k=>k.Kind==S(file,"kind"),fileKinds[^1]);
 static JsonArray Ids(IEnumerable<string> ids)=>new([..ids.Select(id=>(JsonNode)id)]);

 bool Holds(string place,JsonNode file)=>place switch{
  "all"=>true,"recent"=>DateTimeOffset.Now-Changed(file)<TimeSpan.FromDays(7),"favorites"=>True(file,"favorite"),"loose"=>S(file,"folder")=="",
  _ when place.StartsWith("folder:")=>ShelfPath(S(file,"folder")).Contains(place[7..]),_ when place.StartsWith("agent:")=>S(file,"agent")==place[6..],_=>false};
 // The source code of a project would bury the rest, so it waits behind its type.
 static bool Apart(string place,JsonNode file)=>True(file,"code")&&place!="favorites"&&!place.StartsWith("folder:");
 Dictionary<string,int> FileCounts()
 {
  var counts=new Dictionary<string,int>();void Add(string place)=>counts[place]=counts.GetValueOrDefault(place)+1;
  foreach(var file in AllFiles){foreach(var place in new[]{"all","recent","loose","favorites","agent:"+S(file,"agent")})if(Holds(place,file)&&!Apart(place,file))Add(place);foreach(var shelf in ShelfPath(S(file,"folder")))Add("folder:"+shelf);}return counts;
 }
 string PlaceName(string place)=>place switch{"all"=>"Todos os arquivos","recent"=>"Recentes","favorites"=>"Favoritos","loose"=>"Fora de pastas","system"=>"Arquivos do sistema",
  _ when place.StartsWith("folder:")=>S(shelves.GetValueOrDefault(place[7..]),"name"),_ when place.StartsWith("agent:")=>S(Rows(filesData,"agents").FirstOrDefault(a=>S(a,"id")==place[6..]),"name"),_=>""};

 async Task FilesPage()
 {
  var data=await Workspace("files");if(route!="Biblioteca")return;
  filesPicked.Clear();filesQuery=filesShown=filesKind=shelfNaming="";filesChoosing=false;filesLimit=FilesShort;closeFile=null;if(S(behavior,"libraryView") is "mosaic" or "grid" or "list")filesView=S(behavior,"libraryView");
  var (search,input)=SearchBox("Buscar na Biblioteca");filesSearch=input;input.TextChanged+=(_,_)=>{filesQuery=input.Text.Trim();filesLimit=FilesShort;if(filesPlace=="system"&&filesQuery!="")filesPlace="all";PaintFiles();};
  filesSide=new(){Margin=new Thickness(0,10,0,8)};filesSystem=Plain(new TextBlock(),"Arquivos do sistema",()=>BrowseFiles());
  var foot=new Border{Child=filesSystem,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,8,0,10)};
  var side=new DockPanel();DockPanel.SetDock(search,Dock.Top);DockPanel.SetDock(foot,Dock.Bottom);side.Children.Add(search);side.Children.Add(foot);side.Children.Add(new ScrollViewer{Content=filesSide,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  filesMain=new(){Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch};filesPill=new(){Focusable=false,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,16)};
  var area=new Grid{Background=Brushes.Transparent};var sheet=new Canvas{IsHitTestVisible=false};area.Children.Add(new Border{Padding=new Thickness(24,18,24,84),Child=filesMain});area.Children.Add(sheet);
  filesScroll=new ScrollViewer{Content=area};filesScroll.SizeChanged+=(_,_)=>area.MinHeight=filesScroll.ActualHeight;PickByDragging(area,sheet);var body=new Grid();body.Children.Add(filesScroll);body.Children.Add(filesPill);
  body.PreviewKeyDown+=(_,e)=>{
   if(e.OriginalSource is TextBox)return;
   if(e.Key==Key.Escape&&(filesPicked.Count>0||filesChoosing)){e.Handled=true;StopChoosing();}
   else if(e.Key==Key.A&&Keyboard.Modifiers==ModifierKeys.Control&&filesPlace!="system"){e.Handled=true;PickFiles([..filesListed.Select(f=>S(f,"id"))]);}
  };
  fileLayer=new(){Visibility=Visibility.Collapsed};KeyboardNavigation.SetTabNavigation(fileLayer,KeyboardNavigationMode.Cycle);
  var split=SplitPage(side,body,256);var host=new Grid{Tag=split.Tag};host.Children.Add(split);host.Children.Add(fileLayer);
  filesData=data;LearnCrew(Rows(data,"agents"));if(filesPlace=="system")filesTree=await FileWork("browse");if(route!="Biblioteca")return;PaintFiles();Show(host);
 }
 // The agents keep working while the page is open.
 async Task RefreshFiles()
 {
  if(DateTime.UtcNow<nextFiles||closeFile is not null||shelfNaming!=""||Mouse.LeftButton==MouseButtonState.Pressed)return;nextFiles=DateTime.UtcNow.AddSeconds(True(filesData,"reading")?0:6);
  var data=await Workspace("files");if(route=="Biblioteca"&&filesMain is not null&&operations==0&&closeFile is null&&shelfNaming=="")TakeFiles(data);
 }
 void TakeFiles(JsonNode data){filesData=data;LearnCrew(Rows(data,"agents"));filesPicked.RemoveWhere(id=>FileOf(id) is null);PaintFiles();}
 Task OpenPlace(string place){filesPlace=place;filesKind=shelfNaming="";filesLimit=FilesShort;filesChoosing=false;filesPicked.Clear();if(place.StartsWith("folder:"))foreach(var up in ShelfPath(place[7..]).Skip(1))ShelvesClosed.Remove("folder:"+up);PaintFiles();filesScroll?.ScrollToTop();return Task.CompletedTask;}

 void PaintFiles()
 {
  if(filesMain is null||filesSide is null)return;if(filesPlace!="system"&&PlaceName(filesPlace)=="")filesPlace="all";if(!shelves.ContainsKey(shelfNaming))shelfNaming="";
  var now=string.Join("|",filesPlace,filesKind,filesQuery,filesSort,filesView,filesLimit,filesChoosing,filesEveryone,shelfNaming,shelfNamingAt,string.Join(",",ShelvesClosed.Order()),filesData.ToJsonString(),filesPlace=="system"?filesTree.ToJsonString():"");if(now==filesShown){PaintPicks();return;}filesShown=now;
  fileSpots.Clear();fileTiles.Clear();filesEvery=null;newShelfCard=null;var counts=FileCounts();PaintFileSide(counts);if(filesPlace=="system"){filesListed=[];filesMain.Content=SystemFiles();PaintPicks();return;}
  var words=filesQuery.Split(' ',StringSplitOptions.RemoveEmptyEntries);var found=AllFiles.Where(f=>Holds(filesPlace,f)&&words.All(w=>Found(SourceText(f)+" "+S(f,"name")+" "+S(f,"chat_title")+" "+S(f,"project_name"),w))).ToList();
  var here=found.Where(f=>filesKind==""?!Apart(filesPlace,f):S(f,"kind")==filesKind).ToList();
  here=filesSort switch{"big"=>[..here.OrderByDescending(f=>Number(f,"size"))],"name"=>[..here.OrderBy(f=>S(f,"name"),StringComparer.CurrentCultureIgnoreCase)],_=>here};
  if(words.Length>0)here=[..here.OrderByDescending(f=>words.All(w=>Found(S(f,"name"),w)))]; // the name counts more than the conversation
  filesListed=here;var cards=ShelvesHere(words);var content=Stack(FilesHead(here.Count,cards.Count));
  var kinds=fileKinds.Select(k=>(k.Kind,k.Name,Count:found.Count(f=>S(f,"kind")==k.Kind))).Where(k=>k.Count>0||k.Kind==filesKind).ToList();if(kinds.Count>1||filesKind!="")content.Children.Add(KindFilter(found.Count(f=>!Apart(filesPlace,f)),kinds));
  var peek=new Dictionary<string,List<JsonNode>>();foreach(var file in AllFiles)foreach(var shelf in ShelfPath(S(file,"folder"))){if(!peek.TryGetValue(shelf,out var top))peek[shelf]=top=[];if(top.Count<3)top.Add(file);}
  var folders=new MosaicPanel{Even=true,Margin=new Thickness(0,0,0,20),Visibility=cards.Count>0?Visibility.Visible:Visibility.Collapsed};foreach(var shelf in cards)folders.Children.Add(ShelfCard(shelf,peek.GetValueOrDefault(S(shelf,"id"),[]),counts.GetValueOrDefault("folder:"+S(shelf,"id"))));
  newShelfCard=NewShelfCard();folders.Children.Add(newShelfCard);content.Children.Add(folders);
  if(here.Count==0){if(cards.Count==0)content.Children.Add(NoFiles());}
  else{
   var shown=here.Take(filesLimit).ToList();
   if(filesView=="list"){
    content.Children.Add(FileColumns());string day="";
    foreach(var file in shown){
     var its=filesSort=="new"&&words.Length==0?DayOf(Changed(file),DateTimeOffset.Now):"";
     if(its!=day){var title=Label(its,12.5,true);title.Margin=new Thickness(6,day==""?8:20,0,6);AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level2);content.Children.Add(title);day=its;}
     content.Children.Add(FileRow(file));
    }
   }else{var tiles=new MosaicPanel{Even=filesView=="grid"};foreach(var file in shown)tiles.Children.Add(FileTile(file,filesView=="grid"));content.Children.Add(tiles);}
   if(here.Count>shown.Count){var more=ActionButton($"Mostrar mais {Math.Min(FilesShort,here.Count-shown.Count)}","chevron-down",()=>{filesLimit+=FilesShort;PaintFiles();return Task.CompletedTask;});more.Margin=new Thickness(0,18,0,0);content.Children.Add(more);}
  }
  int apart=filesKind==""?found.Count(f=>Apart(filesPlace,f)):0;
  if(apart>0&&words.Length==0){var code=Plain(Muted($"{Counted(apart,"arquivo")} de código dos projetos em Código",12.5),"Ver os arquivos de código",()=>{filesKind="code";PaintFiles();return Task.CompletedTask;});code.HorizontalAlignment=HorizontalAlignment.Left;code.Margin=new Thickness(-8,18,0,0);code.Padding=new Thickness(8,5,8,5);content.Children.Add(code);}
  filesMain.Content=content;PaintPicks();
 }
 // The folders of this place. With everything in view, the ones with the newest files come first.
 List<JsonNode> ShelvesHere(string[] words)
 {
  if(filesKind!="")return [];IEnumerable<JsonNode> list=filesPlace.StartsWith("folder:")?ShelvesIn("",filesPlace[7..]):filesPlace.StartsWith("agent:")?ShelvesIn(filesPlace[6..],""):filesPlace=="favorites"?shelves.Values.Where(s=>True(s,"favorite")):filesPlace=="all"?shelves.Values:[];
  if(words.Length>0)return [..list.Where(s=>words.All(w=>Found(S(s,"name"),w)))];if(filesPlace!="all")return [..list];
  var newest=new Dictionary<string,int>();int at=0;foreach(var file in AllFiles){at++;foreach(var shelf in ShelfPath(S(file,"folder")))newest.TryAdd(shelf,at);}
  var tops=list.Where(s=>S(s,"parent")=="").OrderBy(s=>newest.GetValueOrDefault(S(s,"id"),int.MaxValue)).ToList();return [..tops.Where((s,i)=>i<CardsShort||S(s,"id")==shelfNaming)];
 }
 internal static string DayOf(DateTimeOffset moment,DateTimeOffset now)
 {
  int days=(now.Date-moment.Date).Days;if(days<=0)return "Hoje";if(days==1)return "Ontem";if(days<7)return "Últimos 7 dias";
  var name=moment.ToString(moment.Year==now.Year?"MMMM":"MMMM 'de' yyyy",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));return char.ToUpper(name[0])+name[1..];
 }
 string SourceText(JsonNode file){var shelf=S(file,"folder");return S(file,"agent_name")+(shelf!=""&&filesPlace!="folder:"+shelf?" › "+S(shelves.GetValueOrDefault(shelf),"name"):"");}
 static bool Found(string text,string word)=>System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(text,word,System.Globalization.CompareOptions.IgnoreCase|System.Globalization.CompareOptions.IgnoreNonSpace)>=0;
 static string Counted(int count,string one)=>count==1?"1 "+one:$"{count} {one}s";
 FrameworkElement NoFiles()
 {
  var (title,text)=filesQuery!=""?("Nada encontrado",$"Nenhum arquivo em {PlaceName(filesPlace)} combina com “{filesQuery}”."):filesPlace=="favorites"?("Nenhum favorito","Use a estrela no menu de um arquivo ou de uma pasta para encontrá-los aqui."):filesPlace.StartsWith("folder:")?("Pasta vazia","Arraste arquivos para cá ou use Mover para pasta no menu de cada um."):
   ("Nenhum arquivo aqui","O que você anexa às conversas e o que os agentes criam aparece nesta página.");
  var empty=EmptyPanel(filesQuery!=""?"search":"library",title,text);empty.Margin=new Thickness(0,40,0,0);return empty;
 }
 // Where the page is, from the owner to the folder. Every step before the last one leads back to it.
 FrameworkElement FilesPath(FrameworkElement? mark,List<(string Name,Func<Task>? Go)> steps)
 {
  var line=new WrapPanel();if(mark is not null){mark.Margin=new Thickness(0,0,9,0);mark.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(mark);}
  foreach(var (name,go) in steps){
   var words=OneLine(Label(name,20,go is null));words.MaxWidth=420;words.VerticalAlignment=VerticalAlignment.Center;if(go is null){AutomationProperties.SetHeadingLevel(words,AutomationHeadingLevel.Level1);words.ToolTip=name;line.Children.Add(words);continue;}
   words.Foreground=Tone("Muted");var step=Plain(words,"Ir para "+name,go);step.HorizontalAlignment=HorizontalAlignment.Left;step.Padding=new Thickness(6,2,6,2);step.Margin=new Thickness(line.Children.Count==0?-6:0,0,0,0);Corner.SetRadius(step,new CornerRadius(8));line.Children.Add(step);var next=Symbol("chevron",10,Tone("Muted"));next.Margin=new Thickness(3,0,8,0);line.Children.Add(next);
  }
  return line;
 }
 FrameworkElement FilesHead(int count,int cards)
 {
  string shelf=filesPlace.StartsWith("folder:")?filesPlace[7..]:"",agent=filesPlace.StartsWith("agent:")?filesPlace[6..]:S(shelves.GetValueOrDefault(shelf),"agent");var bot=Rows(filesData,"agents").FirstOrDefault(a=>S(a,"id")==agent);
  var steps=new List<(string,Func<Task>?)>();if(shelf!=""){steps.Add((S(bot,"name"),()=>OpenPlace("agent:"+agent)));foreach(var up in ShelfPath(shelf).Skip(1).Reverse())steps.Add((S(shelves[up],"name"),()=>OpenPlace("folder:"+up)));}steps.Add((PlaceName(filesPlace),null));
  var title=FilesPath(bot is null?null:Avatar(bot,24),steps);
  var about=Muted(string.Join(" · ",new[]{count==0&&filesQuery==""?"":Counted(count,"arquivo"),cards==0?"":Counted(cards,"pasta"),True(filesData,"reading")?"ainda lendo as conversas antigas":""}.Where(x=>x!="")),13);about.Margin=new Thickness(0,3,0,0);AutomationProperties.SetLiveSetting(about,AutomationLiveSetting.Polite);
  var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};
  Button Tool(string text,string name,Func<Task> action){var button=Plain(Label(text,13),name,action);button.HorizontalAlignment=HorizontalAlignment.Left;button.Padding=new Thickness(11,6,11,6);button.BorderThickness=new Thickness(1);button.BorderBrush=Tone("Edge");Corner.SetRadius(button,new CornerRadius(9));tools.Children.Add(button);return button;}
  if(filesChoosing){
   filesEvery=Tool("Selecionar tudo","Selecionar tudo",()=>{bool all=filesListed.All(f=>filesPicked.Contains(S(f,"id")));PickFiles(all?[]:[..filesListed.Select(f=>S(f,"id"))]);return Task.CompletedTask;});filesEvery.Margin=new Thickness(0,0,8,0);
   Tool("Concluir","Sair da seleção",()=>{StopChoosing();return Task.CompletedTask;});
  }else{
   var spot=ShelfHere();if(spot is not null||agent==""&&Rows(filesData,"agents").Any()){Button add=null!;add=IconButton("folder-plus","Nova pasta",()=>{if(spot is var (owner,parent))return NewShelf(owner,parent);Drop(OwnerMenu(),add);return Task.CompletedTask;},32);tools.Children.Add(add);}
   Button sort=null!;sort=IconButton("sort","Ordenar: "+fileSorts.First(s=>s.Id==filesSort).Name,()=>{
    var menu=new ContextMenu();foreach(var (id,name) in fileSorts){var item=new MenuItem{Header=name,IsCheckable=true,IsChecked=id==filesSort};AutomationProperties.SetName(item,name);item.Click+=(_,_)=>{filesSort=id;PaintFiles();};menu.Items.Add(item);}Drop(menu,sort);return Task.CompletedTask;},32);tools.Children.Add(sort);
   tools.Children.Add(new Border{Width=1,Height=18,Background=Tone("Edge"),Margin=new Thickness(7,0,7,0),VerticalAlignment=VerticalAlignment.Center});
   foreach(var (id,name,icon) in new[]{("mosaic","Mosaico","mosaic"),("grid","Grade","tidy"),("list","Lista","list")}){
    var view=IconButton(icon,name,()=>{filesView=id;if(!Smoke)try{SaveBehavior("libraryView",id);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}PaintFiles();return Task.CompletedTask;},32);
    bool on=id==filesView;view.Background=on?Tone("Selection"):Brushes.Transparent;view.Content=Symbol(icon,18,Tone(on?"Ink":"Muted"));AutomationProperties.SetItemStatus(view,on?"Selecionado":"");Corner.SetRadius(view,new CornerRadius(8));tools.Children.Add(view);
   }
   if(filesListed.Count>0)Tool("Selecionar","Escolher vários arquivos",()=>{filesChoosing=true;PaintFiles();return Task.CompletedTask;}).Margin=new Thickness(9,0,0,0);
  }
  foreach(var tool in tools.Children.OfType<Button>())tool.VerticalAlignment=VerticalAlignment.Center;
  var head=new DockPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(tools,Dock.Right);head.Children.Add(tools);head.Children.Add(Stack(title,about));
  head.SizeChanged+=(_,_)=>{bool narrow=head.ActualWidth<560;DockPanel.SetDock(tools,narrow?Dock.Bottom:Dock.Right);tools.HorizontalAlignment=narrow?HorizontalAlignment.Left:HorizontalAlignment.Right;tools.Margin=narrow?new Thickness(filesChoosing?0:-7,10,0,0):new Thickness(12,0,0,0);};return head;
 }
 FrameworkElement KindFilter(int all,List<(string Kind,string Name,int Count)> kinds)
 {
  var line=new WrapPanel{Margin=new Thickness(0,0,0,12)};AutomationProperties.SetName(line,"Tipo de arquivo");
  foreach(var (kind,name,count) in kinds.Prepend(("","Todos",all))){
   bool on=filesKind==kind;var words=Label(name,13);var number=Muted(count.ToString(),12);number.Margin=new Thickness(7,0,0,0);number.VerticalAlignment=VerticalAlignment.Center;if(!on)words.Foreground=Tone("Muted");
   var chip=Plain(Across(words,number),name,()=>{filesKind=on?"":kind;filesLimit=FilesShort;filesPicked.Clear();PaintFiles();return Task.CompletedTask;});chip.HorizontalAlignment=HorizontalAlignment.Left;chip.Padding=new Thickness(12,5,12,5);chip.Margin=new Thickness(0,0,6,6);chip.BorderThickness=new Thickness(1);chip.BorderBrush=on?Brushes.Transparent:Tone("Edge");chip.Background=on?Tone("Selection"):Brushes.Transparent;Corner.SetRadius(chip,new CornerRadius(15));
   AutomationProperties.SetItemStatus(chip,on?"Selecionado":"");AutomationProperties.SetHelpText(chip,Counted(count,"arquivo"));line.Children.Add(chip);
  }
  return line;
 }

 // --- The files ---
 static FrameworkElement FileMark(JsonNode file,int size)
 {
  var kind=KindOfFile(file);int tone=kind.Kind switch{"image"=>5,"sheet"=>2,"media"=>6,"code"=>4,"document"=>1,_=>7};
  return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.26),Background=Brush(faceTones[tone%faceTones.Length]),Child=Symbol(kind.Icon,size*.52,Brush("#26221C")),VerticalAlignment=VerticalAlignment.Center};
 }
 UIElement FileTile(JsonNode file,bool even)
 {
  // In the mosaic a picture stands alone and its name comes with the mouse. In the grid the name is always below.
  string name=S(file,"name");bool bare=!even&&S(file,"kind")=="image"&&pictureTypes.Contains(FileType(S(file,"path")));
  var preview=new Grid{ClipToBounds=true,Background=Tone("Pane"),MinHeight=96};if(even)preview.SizeChanged+=(_,_)=>preview.Height=Math.Round(preview.ActualWidth*.72);FillPreview(preview,file,even);
  var title=OneLine(Label(name,13,true));title.ToolTip=S(file,"path");var about=OneLine(Muted($"{SourceText(file)} · {ChangedText(file)}",12));about.Margin=new Thickness(0,2,0,0);var head=new DockPanel();if(True(file,"favorite")){var star=Symbol("star",13,bare?Brush("#DDB056"):Tone("Warn"));star.Margin=new Thickness(0,0,6,0);DockPanel.SetDock(star,Dock.Left);head.Children.Add(star);}head.Children.Add(title);var words=Stack(head,about);
  var more=FileMore(file);more.HorizontalAlignment=HorizontalAlignment.Right;more.VerticalAlignment=VerticalAlignment.Bottom;var edge=new Border{BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Margin=new Thickness(1)};FrameworkElement face=edge;UIElement[] near=[more];
  if(bare){
   title.Foreground=Brushes.White;about.Foreground=Brush("#DADADA");words.Margin=new Thickness(12,26,42,10);var strip=new Border{Child=words,VerticalAlignment=VerticalAlignment.Bottom,Background=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Color.FromArgb(205,0,0,0),90)};near=[more,strip];
   var layers=new Grid();layers.Children.Add(preview);layers.Children.Add(strip);edge.Child=layers;more.Content=Symbol("more",17,Brushes.White);more.Margin=new Thickness(0,0,8,9);
  }else if(even){edge.Child=preview;words.Margin=new Thickness(5,8,36,2);face=Stack(edge,words);more.Margin=new Thickness(0,0,2,4);}
  else{words.Margin=new Thickness(12,9,40,10);edge.Background=Tone("Surface");edge.Child=Stack(preview,words);more.Margin=new Thickness(0,0,8,12);}
  edge.SizeChanged+=(_,_)=>edge.Clip=new RectangleGeometry(new Rect(edge.RenderSize),12,12);
  var open=Plain(face,"Abrir "+name,()=>ClickFile(file));open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.VerticalContentAlignment=VerticalAlignment.Stretch;Corner.SetRadius(open,new CornerRadius(12));
  var tile=new Grid{VerticalAlignment=VerticalAlignment.Top};tile.Children.Add(open);tile.Children.Add(more);
  Dress(tile,open,file,on=>{edge.BorderBrush=Tone(on?"Accent":"Edge");edge.BorderThickness=new Thickness(on?2:1);edge.Margin=new Thickness(on?0:1);},near);return tile;
 }
 Button FileMore(JsonNode file)
 {
  Button more=null!;more=IconButton("more","Ações de "+S(file,"name"),()=>{var menu=FileMenu(file);menu.PlacementTarget=more;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;return Task.CompletedTask;},28);more.ToolTip="Ações do arquivo";return more;
 }
 // What a tile and a line have in common: the mark of the selection, the menu, the drag and what shows only with the mouse or the keyboard.
 void Dress(Grid place,Button open,JsonNode file,Action<bool> paint,params UIElement[] near)
 {
  string id=S(file,"id"),name=S(file,"name");bool list=filesView=="list";open.MouseRightButtonUp+=(_,e)=>{e.Handled=true;var menu=FileMenu(file);menu.PlacementTarget=open;menu.IsOpen=true;};AutomationProperties.SetHelpText(open,$"{KindOfFile(file).One}, {S(file,"agent_name")}, {FileSize(S(file,"size"))}");
  var pick=IconButton("check","Selecionar "+name,()=>{TogglePick(id);return Task.CompletedTask;},24);pick.BorderThickness=new Thickness(1.5);pick.Width=pick.Height=20;pick.MinHeight=0;Corner.SetRadius(pick,new CornerRadius(10));
  pick.HorizontalAlignment=list?HorizontalAlignment.Left:HorizontalAlignment.Right;pick.VerticalAlignment=list?VerticalAlignment.Center:VerticalAlignment.Top;pick.Margin=list?new Thickness(11,0,0,0):new Thickness(0,10,10,0);place.Children.Add(pick);
  void Reveal(){bool close=place.IsMouseOver||place.IsKeyboardFocusWithin;pick.Opacity=filesPicked.Count>0||filesChoosing||close?1:0;foreach(var part in near)part.Opacity=close?1:0;}
  void Paint(){bool on=filesPicked.Contains(id);pick.Content=on?Symbol("check",13,Tone("PrimaryText")):null;pick.Background=Tone(on?"Primary":"Popup");pick.BorderBrush=Tone(on?"Primary":"Muted");AutomationProperties.SetName(pick,(on?"Tirar da seleção: ":"Selecionar ")+name);pick.ToolTip=on?"Tirar da seleção":"Selecionar";AutomationProperties.SetItemStatus(open,on?"Selecionado":"");paint(on);Reveal();}
  place.MouseEnter+=(_,_)=>Reveal();place.MouseLeave+=(_,_)=>Reveal();place.IsKeyboardFocusWithinChanged+=(_,_)=>Reveal();fileTiles[id]=(place,Paint);Draggable(open,()=>DraggedFiles(id));
 }
 // To a folder of the library it moves; to any other window it is a plain copy of the files.
 DataObject DraggedFiles(string id)
 {
  string[] ids=filesPicked.Contains(id)?[..filesPicked]:[id];var data=new DataObject();data.SetData(FilesDragged,string.Join(",",ids));
  data.SetData(DataFormats.FileDrop,ids.Select(i=>S(FileOf(i),"path")).Where(File.Exists).ToArray());data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));return data;
 }
 static readonly (string Name,double Width)[] fileColumns=[("Tipo",112),("Agente",140),("Modificado",104),("Tamanho",76)];
 static Grid FileGrid(UIElement name,string[] cells,bool head=false,bool agent=true)
 {
  var grid=new Grid();grid.ColumnDefinitions.Add(new());foreach(var column in fileColumns)grid.ColumnDefinitions.Add(new(){Width=new GridLength(column.Width)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(34)});grid.Children.Add(name);
  for(int i=0;i<cells.Length;i++){var cell=OneLine(head?Label(cells[i],12.5,true):Muted(cells[i],12.5));cell.VerticalAlignment=VerticalAlignment.Center;cell.Margin=new Thickness(0,0,10,0);Grid.SetColumn(cell,i+1);grid.Children.Add(cell);}
  // A narrow page keeps the name and the date, and the size while it fits.
  grid.SizeChanged+=(_,_)=>{double room=grid.ActualWidth;for(int i=1;i<=fileColumns.Length;i++)grid.ColumnDefinitions[i].Width=new GridLength(i==2&&!agent||i<3&&room<640||i==4&&room<440?0:fileColumns[i-1].Width*(i==3&&room<440?.82:1));};return grid;
 }
 static Border FileColumns(bool agent=true)=>new(){Child=FileGrid(OneLine(Label("Nome",12.5,true)),[..fileColumns.Select(c=>c.Name)],true,agent),Padding=new Thickness(6,0,0,8)};
 static Border Ruled(UIElement child)=>new(){Child=child,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0)};
 static DockPanel FileName(FrameworkElement mark,string name,UIElement? end=null){var words=OneLine(Label(name,14));words.Margin=new Thickness(8,0,8,0);words.VerticalAlignment=VerticalAlignment.Center;var line=new DockPanel();DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);if(end is not null){DockPanel.SetDock(end,Dock.Right);line.Children.Add(end);}line.Children.Add(words);return line;}
 UIElement FileRow(JsonNode file)
 {
  string name=S(file,"name");FrameworkElement? star=null;if(True(file,"favorite")){star=Symbol("star",13,Tone("Warn"));star.Margin=new Thickness(0,0,14,0);}
  var open=Plain(FileGrid(FileName(FileMark(file,30),name,star),[KindOfFile(file).One,SourceText(file),ChangedText(file),FileSize(S(file,"size"))]),"Abrir "+name,()=>ClickFile(file));open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.Padding=new Thickness(6,6,0,6);open.ToolTip=S(file,"path");Corner.SetRadius(open,new CornerRadius(8));
  var more=FileMore(file);more.HorizontalAlignment=HorizontalAlignment.Right;more.Margin=new Thickness(0,0,4,0);var row=new Grid();row.Children.Add(open);row.Children.Add(more);Dress(row,open,file,on=>open.Background=on?Tone("Selection"):Brushes.Transparent,more);return Ruled(row);
 }

 // A picture, the first lines of a text or the mark of the type. Reading happens away from the window.
 async void FillPreview(Grid place,JsonNode file,bool even)
 {
  string path=S(file,"path");var mark=FileMark(file,40);mark.HorizontalAlignment=HorizontalAlignment.Center;place.Children.Add(mark);
  if(S(file,"kind")=="image"&&pictureTypes.Contains(FileType(path))){
   if(await FilePicture(file) is not ImageSource picture)return;place.Children.Clear();place.Children.Add(new Image{Source=picture,Stretch=even?Stretch.UniformToFill:Stretch.Uniform,MaxHeight=even?double.PositiveInfinity:420,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});return;
  }
  if(!Readable(path))return;
  string key=path+S(file,"modified");if(!fileTexts.TryGetValue(key,out var text)){filesLoading++;try{text=await Task.Run(()=>ReadStart(path,500).Text);}finally{filesLoading--;}if(fileTexts.Count>400)fileTexts.Clear();fileTexts[key]=text;}
  if(FileType(path)=="md")text=string.Join("\n",WithoutHeader(text).Split('\n').Where(l=>l.Trim().Trim('|','-',':',' ')!="").Select(l=>l.TrimStart('#','>',' ').Replace("**","").Replace("`","").Replace("|"," ").Trim()));
  if(text.Trim()=="")return;var lines=Muted(string.Join("\n",text.Replace("\r","").Split('\n').Where(l=>l.Trim()!="").Take(even?7:9)),11.5);lines.TextWrapping=TextWrapping.NoWrap;lines.TextTrimming=TextTrimming.CharacterEllipsis;lines.LineHeight=16;lines.Margin=new Thickness(13,12,13,10);lines.VerticalAlignment=VerticalAlignment.Top;
  if(S(file,"kind") is "code" or "sheet")lines.FontFamily=NativeTheme.Code;place.Children.Clear();place.Children.Add(lines);
 }
 async Task<ImageSource?> FilePicture(JsonNode file)
 {
  string path=S(file,"path"),key=path+S(file,"modified");if(S(file,"kind")!="image"||!pictureTypes.Contains(FileType(path)))return null;if(filePictures.TryGetValue(key,out var picture))return picture;
  filesLoading++;try{picture=await Task.Run(()=>Picture(path,420));}finally{filesLoading--;}if(filePictures.Count>400)filePictures.Clear();return filePictures[key]=picture;
 }
 static BitmapImage? Picture(string path,int width)
 {
  try{
   var image=new BitmapImage();using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
   int natural=BitmapDecoder.Create(file,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None).Frames[0].PixelWidth;file.Position=0;
   image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;if(natural>width)image.DecodePixelWidth=width;image.StreamSource=file;image.EndInit();image.Freeze();return image;
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException){return null;}
 }

 // --- Several at once ---
 void PaintPicks()
 {
  foreach(var (_,paint) in fileTiles.Values)paint();PaintFilePill();
  if(filesEvery?.Content is TextBlock words){words.Text=filesListed.Count>0&&filesListed.All(f=>filesPicked.Contains(S(f,"id")))?"Desmarcar tudo":"Selecionar tudo";AutomationProperties.SetName(filesEvery,words.Text);}
 }
 void StopChoosing(){filesChoosing=false;filesPicked.Clear();PaintFiles();}
 // Dragging from an empty spot picks what the rectangle touches. Ctrl adds to what was already picked.
 void PickByDragging(Grid area,Canvas sheet)
 {
  Point? from=null;Border? box=null;string[] before=[];
  area.MouseLeftButtonDown+=(_,e)=>{if(filesListed.Count==0)return;filesScroll!.Focus();from=e.GetPosition(area);before=Keyboard.Modifiers.HasFlag(ModifierKeys.Control)?[..filesPicked]:[];area.CaptureMouse();};
  area.MouseMove+=(_,e)=>{
   if(from is not Point start)return;var to=e.GetPosition(area);if(box is null){if((to-start).Length<5)return;sheet.Children.Add(box=new Border{BorderBrush=Tone("Accent"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Background=new SolidColorBrush(Tone("Accent").Color){Opacity=.14}});}
   var marked=new Rect(start,to);PickInside(area,marked,before);Canvas.SetLeft(box,marked.X);Canvas.SetTop(box,marked.Y);box.Width=marked.Width;box.Height=marked.Height;
   double y=e.GetPosition(filesScroll).Y;if(y<20)filesScroll!.ScrollToVerticalOffset(filesScroll.VerticalOffset-16);else if(y>filesScroll!.ActualHeight-20)filesScroll.ScrollToVerticalOffset(filesScroll.VerticalOffset+16);
  };
  area.MouseLeftButtonUp+=(_,_)=>{if(from is null)return;if(box is null&&filesPicked.Count>0&&before.Length==0)PickFiles();area.ReleaseMouseCapture();};
  area.LostMouseCapture+=(_,_)=>{from=null;box=null;sheet.Children.Clear();};
 }
 void PickInside(Visual area,Rect marked,string[] before)
 {
  filesPicked.Clear();filesPicked.UnionWith(before);foreach(var (id,one) in fileTiles)if(one.Tile.TransformToAncestor(area).TransformBounds(new Rect(one.Tile.RenderSize)).IntersectsWith(marked))filesPicked.Add(id);PaintPicks();
 }
 void PickFiles(params string[] ids){filesPicked.Clear();filesPicked.UnionWith(ids);PaintPicks();}
 void TogglePick(string id){if(!filesPicked.Remove(id))filesPicked.Add(id);filesAnchor=id;PaintPicks();}
 Task ClickFile(JsonNode file)
 {
  var id=S(file,"id");
  if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)&&filesListed.FindIndex(f=>S(f,"id")==filesAnchor) is >=0 and var from){int to=filesListed.FindIndex(f=>S(f,"id")==id);foreach(var one in filesListed.Skip(Math.Min(from,to)).Take(Math.Abs(to-from)+1))filesPicked.Add(S(one,"id"));PaintPicks();}
  else if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)||filesPicked.Count>0||filesChoosing)TogglePick(id);else OpenFile(file);
  return Task.CompletedTask;
 }
 void PaintFilePill()
 {
  if(filesPicked.Count==0){filesPill!.Content=null;return;}
  var ids=filesPicked.ToArray();var count=Label(Counted(ids.Length,"selecionado"),13,true);count.Margin=new Thickness(10,0,10,0);count.VerticalAlignment=VerticalAlignment.Center;AutomationProperties.SetLiveSetting(count,AutomationLiveSetting.Polite);
  Button move=null!;move=IconButton("folder","Mover os selecionados para uma pasta",()=>{var menu=new ContextMenu{PlacementTarget=move,Placement=PlacementMode.Top};foreach(var item in FolderChoices(ids))menu.Items.Add(item);menu.IsOpen=true;return Task.CompletedTask;},34);
  bool starred=ids.All(i=>True(FileOf(i),"favorite"));
  var line=Across(count,move,IconButton("star",starred?"Tirar dos favoritos":"Pôr nos favoritos",()=>StarFiles(ids,!starred),34),IconButton("arrow-down","Salvar uma cópia dos selecionados",()=>SaveFiles(ids),34),IconButton("trash","Excluir os selecionados",()=>DeleteFiles(ids),34),IconButton("close","Limpar a seleção",()=>{StopChoosing();return Task.CompletedTask;},34));
  filesPill!.Content=new Border{Child=line,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(22),Padding=new Thickness(8,4,6,4)};
 }

 // --- The folders of the agents, for reading ---
 async Task BrowseFiles(string root="",string path="")
 {
  var data=await FileWork("browse",new(){["root"]=root,["path"]=path});if(route!="Biblioteca")return;filesTree=data;await OpenPlace("system");
 }
 UIElement SystemFiles()
 {
  string root=S(filesTree,"root"),path=S(filesTree,"path");var parts=path.Split('/',StringSplitOptions.RemoveEmptyEntries);var trail=(filesTree["trail"] as JsonArray)?.Select(t=>t!.ToString()).ToArray()??[];
  var steps=new List<(string,Func<Task>?)>();steps.Add(("Arquivos do sistema",root==""?null:()=>BrowseFiles()));if(root!="")steps.Add((S(filesTree,"name"),parts.Length==0?null:()=>BrowseFiles(root)));
  for(int i=0;i<parts.Length;i++){var to=string.Join("/",parts.Take(i+1));steps.Add((trail[i],i==parts.Length-1?null:()=>BrowseFiles(root,to)));}
  var head=Stack(FilesPath(null,steps));head.Margin=new Thickness(0,0,0,16);if(root==""){var about=Muted("As pastas em que seus agentes trabalham, o Cérebro e o contexto que cada um guarda. Aqui é só para ver.",13);about.Margin=new Thickness(0,4,0,0);head.Children.Add(about);}
  var content=Stack(head,FileColumns(false));var entries=Rows(filesTree,"entries").ToList();
  foreach(var entry in entries){
   bool folder=True(entry,"folder");string name=S(entry,"name");var mark=folder?new Border{Width=30,Height=30,CornerRadius=new CornerRadius(8),Background=Tone("Selection"),Child=Symbol("folder",16,Tone("Ink"))}:FileMark(entry,30);
   var open=Plain(FileGrid(FileName(mark,name),[folder?"Pasta":KindOfFile(entry).One,"",ChangedText(entry),folder?"":FileSize(S(entry,"size"))],agent:false),(folder?"Abrir a pasta ":"Abrir ")+name,()=>{if(folder)return BrowseFiles(S(entry,"root"),S(entry,"path"));OpenFile(entry);return Task.CompletedTask;});
   open.HorizontalContentAlignment=HorizontalAlignment.Stretch;open.Padding=new Thickness(6,6,0,6);Corner.SetRadius(open,new CornerRadius(8));content.Children.Add(Ruled(open));
  }
  if(entries.Count==0){var empty=Muted("Esta pasta está vazia ou só tem itens ocultos.",13.5);empty.Margin=new Thickness(6,14,0,0);content.Children.Add(empty);}
  if(True(filesTree,"truncated")){var rest=Muted($"Mostrando os primeiros {entries.Count} itens.",12.5);rest.Margin=new Thickness(6,14,0,0);content.Children.Add(rest);}
  return content;
 }
}
