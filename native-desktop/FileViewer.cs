using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Alvis.Native;
// One file in front of the page, and everything that can be done with a file of the library.
public partial class MainWindow
{
 const int TextShown=120_000,SheetRows=200,SheetColumns=14;
 static readonly string[] readableTypes=["md","txt","csv","tsv","log","json","yaml","yml","toml","xml","html","htm","css","scss","js","jsx","ts","tsx","py","cs","sql","sh","ps1","bat","cmd","java","go","rs","c","h","cpp","hpp","rb","php","swift","kt","vue","svelte","ini","lua","dart","xaml","csproj","sln","lock","svg"];
 // Opening a script with its default program would run it. Those only open here or in their folder.
 static readonly string[] launchedTypes=["md","txt","csv","tsv","log","pdf","doc","docx","odt","rtf","ppt","pptx","odp","xls","xlsx","ods","epub","html","htm","png","jpg","jpeg","webp","gif","bmp","tif","tiff","mp3","wav","m4a","ogg","flac","mp4","webm","mov","mkv","avi"];
 Action? closeFile;Func<string,string,bool>? askedToDelete; // a test answers in place of the person
 static bool Readable(string path)=>readableTypes.Contains(FileType(path));
 static (string Text,bool Whole) ReadStart(string path,int limit)
 {
  try{using var reader=new StreamReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete),Encoding.UTF8,true);var room=new char[limit];int read=reader.ReadBlock(room,0,limit);return(new string(room,0,read).Replace("\0",""),reader.Peek()<0);}
  catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return("",true);}
 }

 void OpenFile(JsonNode file)
 {
  string id=S(file,"id"),path=id==""?S(file,"full"):S(file,"path"),name=S(file,"name");var kind=KindOfFile(file);var from=Keyboard.FocusedElement;
  void Close(){if(closeFile!=Close)return;closeFile=null;fileLayer!.Visibility=Visibility.Collapsed;fileLayer.Children.Clear();if(from is UIElement{IsVisible:true} element)element.Focus();else filesScroll?.Focus();}
  var title=OneLine(Label(name,15,true));title.ToolTip=path;AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level1);
  var about=OneLine(Muted(string.Join(" · ",new[]{kind.One,FileSize(S(file,"size")),DateLabel(Changed(file).ToString("o")),id==""?"":(S(file,"source")=="sent"?"enviado para ":"criado por ")+S(file,"agent_name")}.Where(t=>t!="")),12.5));about.Margin=new Thickness(0,2,0,0);
  var words=Stack(title,about);words.Margin=new Thickness(12,0,12,0);words.VerticalAlignment=VerticalAlignment.Center;
  var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};void Tool(string icon,string text,Func<Task> action)=>tools.Children.Add(IconButton(icon,text,action,32));
  int at=id==""?-1:filesListed.FindIndex(f=>S(f,"id")==id);Task Go(int step){if(at>=0&&at+step>=0&&at+step<filesListed.Count)OpenFile(filesListed[at+step]);return Task.CompletedTask;}
  if(at>=0&&filesListed.Count>1){Tool("chevron-left","Arquivo anterior",()=>Go(-1));Tool("chevron","Próximo arquivo",()=>Go(1));((Button)tools.Children[0]).IsEnabled=at>0;((Button)tools.Children[1]).IsEnabled=at<filesListed.Count-1;}
  if(S(file,"chat")!="")Tool("chat","Ver na conversa",()=>ShowInChat(file));
  if(launchedTypes.Contains(FileType(path)))Tool("arrow","Abrir no aplicativo padrão",()=>LaunchFile(path));
  Tool("folder","Mostrar na pasta",()=>RevealFile(path));
  if(id==""){Tool("copy","Copiar o caminho",()=>{Clipboard.SetText(path);return Task.CompletedTask;});Tool("arrow-down","Salvar uma cópia",()=>SaveCopies([path]));}
  else{Button more=null!;more=IconButton("more","Mais ações do arquivo",()=>{var menu=FileMenu(file,true);menu.PlacementTarget=more;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;return Task.CompletedTask;},34);tools.Children.Add(more);}
  Tool("close","Fechar o arquivo",()=>{Close();return Task.CompletedTask;});
  var top=new DockPanel{Margin=new Thickness(16,10,10,10)};var mark=FileMark(file,34);DockPanel.SetDock(mark,Dock.Left);DockPanel.SetDock(tools,Dock.Right);top.Children.Add(mark);top.Children.Add(tools);top.Children.Add(words);
  var body=new ContentControl{Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
  var inside=new DockPanel();var bar=new Border{Child=top,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1)};DockPanel.SetDock(bar,Dock.Top);inside.Children.Add(bar);inside.Children.Add(body);
  var card=new Border{Child=inside,MaxWidth=960,Margin=new Thickness(28),Background=Tone("Surface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16)};AutomationProperties.SetName(card,name);
  var shade=new Border{Background=new SolidColorBrush(Colors.Black){Opacity=.45}};shade.MouseLeftButtonDown+=(_,_)=>Close();
  fileLayer!.Children.Clear();fileLayer.Children.Add(shade);fileLayer.Children.Add(card);fileLayer.Visibility=Visibility.Visible;closeFile=Close;
  card.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}else if(e.Key is Key.Left or Key.Right&&e.OriginalSource is not TextBox&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;_=Go(e.Key==Key.Left?-1:1);}};
  _=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(closeFile==Close)(tools.Children[^1] as Button)?.Focus();});
  FillFile(body,file,path);
 }
 async void FillFile(ContentControl body,JsonNode file,string path)
 {
  var type=FileType(path);filesLoading++;
  try{
   if(pictureTypes.Contains(type)||type is "gif" or "bmp" or "tif" or "tiff"){
    if(await Task.Run(()=>Picture(path,2200)) is ImageSource picture){var image=new Image{Source=picture,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(20)};AutomationProperties.SetName(image,"Imagem "+S(file,"name"));body.Content=image;return;}
   }else if(Readable(path)&&File.Exists(path)){
    var (text,whole)=await Task.Run(()=>ReadStart(path,TextShown));FrameworkElement shown;
    if(type=="md")shown=MarkdownView.Render(WithoutHeader(text));
    else if(type is "csv" or "tsv"&&SheetTable(text) is string table)shown=MarkdownView.Render(table);
    else{var plain=ReadableText(text);plain.AcceptsReturn=true;plain.FontSize=13;if(type is not("txt" or "log"))plain.FontFamily=NativeTheme.Code;AutomationProperties.SetName(plain,"Texto de "+S(file,"name"));shown=plain;}
    var content=Stack(shown);if(!whole){var rest=Muted("Este é o começo do arquivo. Abra pela pasta para ver tudo.",12.5);rest.Margin=new Thickness(0,16,0,0);content.Children.Add(rest);}
    body.Content=new ScrollViewer{Content=new Border{Child=content,Padding=new Thickness(24,18,24,24),MaxWidth=type=="md"?760:double.PositiveInfinity}};return;
   }
   bool there=File.Exists(path),launched=launchedTypes.Contains(type);
   body.Content=EmptyPanel(KindOfFile(file).Icon,there?"Sem prévia para este formato":"O arquivo não está mais aqui",there?launched?"Abra no aplicativo que você usa para este tipo de arquivo.":"Você encontra o arquivo na pasta dele.":"Ele foi movido ou excluído fora do aplicativo.",
    !there?null:launched?ActionButton("Abrir no aplicativo padrão","arrow",()=>LaunchFile(path)):ActionButton("Mostrar na pasta","folder",()=>RevealFile(path)));
  }finally{filesLoading--;}
 }
 // A note may open with a block of properties that is not part of the reading.
 static string WithoutHeader(string text)
 {
  text=text.Replace("\r","");if(!text.StartsWith("---\n"))return text;int end=text.IndexOf("\n---",4,StringComparison.Ordinal);if(end<0)return text;int line=text.IndexOf('\n',end+1);return line<0?"":text[(line+1)..];
 }
 // The first lines of a sheet as a table. Quotes may hold the separator.
 static string? SheetTable(string text)
 {
  var lines=text.Replace("\r","").Split('\n').Where(l=>l.Trim()!="").Take(SheetRows+1).ToList();if(lines.Count==0)return null;char mark=new[]{'\t',';',','}.MaxBy(c=>lines[0].Count(x=>x==c));
  List<string> Cells(string line){var cells=new List<string>();var cell=new StringBuilder();bool quoted=false;for(int i=0;i<line.Length;i++){var c=line[i];if(c=='"'){if(quoted&&i+1<line.Length&&line[i+1]=='"'){cell.Append('"');i++;}else quoted=!quoted;}else if(c==mark&&!quoted){cells.Add(cell.ToString());cell.Clear();}else cell.Append(c);}cells.Add(cell.ToString());return cells;}
  var rows=lines.Select(Cells).ToList();int width=Math.Min(SheetColumns,rows.Max(r=>r.Count));if(width<2)return null;
  string Line(IEnumerable<string> cells)=>"| "+string.Join(" | ",cells.Concat(Enumerable.Repeat("",width)).Take(width).Select(c=>c.Trim().Replace("|","/").Replace("`","'").Replace("*","∗")))+" |";
  return string.Join("\n",rows.Skip(1).Select(Line).Prepend("| "+string.Join(" | ",Enumerable.Repeat("---",width))+" |").Prepend(Line(rows[0])));
 }

 // --- Actions ---
 ContextMenu FileMenu(JsonNode file,bool opened=false)
 {
  string id=S(file,"id"),path=S(file,"path");bool star=True(file,"favorite");var menu=new ContextMenu();void Add(string title,string icon,Func<Task> action)=>menu.Items.Add(Choice(title,icon,action,Run));
  if(!opened){Add("Abrir","file",()=>{OpenFile(file);return Task.CompletedTask;});if(S(file,"chat")!="")Add("Ver na conversa","chat",()=>ShowInChat(file));if(launchedTypes.Contains(FileType(path)))Add("Abrir no aplicativo padrão","arrow",()=>LaunchFile(path));Add("Mostrar na pasta","folder",()=>RevealFile(path));menu.Items.Add(new Separator());}
  Add(star?"Tirar dos favoritos":"Pôr nos favoritos","star",()=>StarFiles([id],!star));var move=new MenuItem{Header="Mover para pasta",Icon=Symbol("folder",15)};foreach(var item in FolderChoices([id]))move.Items.Add(item);menu.Items.Add(move);
  Add("Compartilhar…","team",()=>ShareSelection([path]));
  Add("Salvar uma cópia","arrow-down",()=>SaveFiles([id]));Add("Copiar o caminho","copy",()=>{Clipboard.SetText(path);return Task.CompletedTask;});menu.Items.Add(new Separator());
  Add("Tirar da Biblioteca","minus",()=>HideFiles([id]));Add("Excluir arquivo","trash",()=>DeleteFiles([id]));return menu;
 }
 IEnumerable<Control> FolderChoices(string[] ids)
 {
  foreach(var id in shelves.Keys.Where(k=>FitsShelf(ids,k)).OrderBy(k=>S(shelves[k],"agent")).ThenBy(ShelfTrail))yield return Choice(ShelfOwner(shelves[id])+" › "+ShelfTrail(id),"folder",()=>MoveFiles(ids,id),Run);
  if(ids.Any(i=>S(FileOf(i),"folder")!=""))yield return Choice("Tirar da pasta","minus",()=>MoveFiles(ids,""),Run);
  string owner=S(FileOf(ids[0]),"agent");if(ids.Any(i=>S(FileOf(i),"agent")!=owner)){yield return new MenuItem{Header="Uma pasta guarda arquivos de um só agente",IsEnabled=false};yield break;}
  if(shelves.Count>0)yield return new Separator();var (agent,parent)=ShelfHere(ids)??(owner,"");yield return Choice("Nova pasta…","folder-plus",()=>NewShelf(agent,parent,ids),Run);
 }
 void FilesChanged(JsonNode data){closeFile?.Invoke();filesPicked.Clear();TakeFiles(data);}
 async Task MoveFiles(string[] ids,string folder)
 {
  var before=ids.ToDictionary(i=>i,i=>S(FileOf(i),"folder"));FilesChanged(await FileWork("move",new(){["ids"]=Ids(ids),["folder"]=folder}));
  OfferUndo(folder==""?Counted(ids.Length,"arquivo")+" fora da pasta.":$"{Counted(ids.Length,"arquivo")} em “{PlaceName("folder:"+folder)}”.",async()=>{JsonNode? data=null;foreach(var group in before.GroupBy(b=>b.Value))data=await FileWork("move",new(){["ids"]=Ids(group.Select(g=>g.Key)),["folder"]=group.Key});if(data is not null&&route=="Biblioteca")TakeFiles(data);});
 }
 async Task StarFiles(string[] ids,bool on)=>FilesChanged(await FileWork("favorite",new(){["ids"]=Ids(ids),["on"]=on}));
 async Task HideFiles(string[] ids)
 {
  FilesChanged(await FileWork("hide",new(){["ids"]=Ids(ids),["on"]=true}));OfferUndo(Counted(ids.Length,"arquivo")+" fora da Biblioteca. Nada mudou no computador.",async()=>{var data=await FileWork("hide",new(){["ids"]=Ids(ids),["on"]=false});if(route=="Biblioteca")TakeFiles(data);});
 }
 async Task DeleteFiles(string[] ids)
 {
  var files=ids.Select(FileOf).OfType<JsonNode>().ToList();if(files.Count==0)return;var one=files.Count==1;
  var text=(one?$"“{S(files[0],"name")}” vai":$"{files.Count} arquivos vão")+" para a Lixeira do Windows. "+(files.Any(f=>S(f,"source")=="sent")?"As conversas continuam, mas sem o anexo.":"As conversas continuam como estão.");
  if(!(askedToDelete?.Invoke(one?"Excluir arquivo":"Excluir arquivos",text)??InApp.Show(this,text,one?"Excluir este arquivo?":"Excluir estes arquivos?",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes))return;
  var refused=new List<string>();foreach(var file in files)try{Recycle(S(file,"path"));}catch(Exception e)when(e is IOException or UnauthorizedAccessException or OperationCanceledException or ArgumentException or NotSupportedException){refused.Add(S(file,"name"));}
  FilesChanged(await Workspace("files"));if(refused.Count>0)throw new IOException((refused.Count==1?$"“{refused[0]}” não foi excluído.":$"{refused.Count} arquivos não foram excluídos.")+" Feche os programas que usam o arquivo ou exclua pela pasta dele.");
 }
 // Only where Windows keeps a bin. On a network or removable drive the file would be gone for good.
 void Recycle(string path)
 {
  if(askedToDelete is not null){File.Delete(path);return;} // a test, with files it made
  if(path.StartsWith(@"\\",StringComparison.Ordinal)||new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed)throw new IOException("Sem Lixeira nesta unidade.");
  Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin,Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
 }
 Task SaveFiles(string[] ids)=>SaveCopies([..ids.Select(i=>S(FileOf(i),"path")).Where(p=>p!="")]);
 async Task SaveCopies(string[] paths)
 {
  if(paths.Length==1){var save=new SaveFileDialog{FileName=Path.GetFileName(paths[0]),Filter="Todos os arquivos|*.*"};if(save.ShowDialog(this)!=true||string.Equals(Path.GetFullPath(save.FileName),Path.GetFullPath(paths[0]),StringComparison.OrdinalIgnoreCase))return;await Task.Run(()=>File.Copy(paths[0],save.FileName,true));status.Text="Cópia salva em "+save.FileName;return;}
  var picker=new OpenFolderDialog{Title="Salvar as cópias em"};if(picker.ShowDialog(this)!=true)return;await Task.Run(()=>CopyInto(paths,picker.FolderName));status.Text=$"{Counted(paths.Length,"arquivo")} em {picker.FolderName}";
 }
 static void CopyInto(string[] paths,string folder)
 {
  foreach(var path in paths){string name=Path.GetFileNameWithoutExtension(path),end=Path.GetExtension(path),target=Path.Combine(folder,name+end);for(int n=2;File.Exists(target);n++)target=Path.Combine(folder,$"{name} ({n}){end}");File.Copy(path,target);}
 }
 static Task RevealFile(string path)
 {
  if(!File.Exists(path))throw new IOException("O arquivo não está mais nesta pasta.");Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=false,Arguments=$"/select,\"{Path.GetFullPath(path)}\""})?.Dispose();return Task.CompletedTask;
 }
 static Task LaunchFile(string path)
 {
  if(!File.Exists(path)||!launchedTypes.Contains(FileType(path)))throw new IOException("Este arquivo não pode ser aberto por aqui.");Process.Start(new ProcessStartInfo(Path.GetFullPath(path)){UseShellExecute=true})?.Dispose();return Task.CompletedTask;
 }
 Task ShowInChat(JsonNode file)=>OpenFoundChat(new JsonObject{["workspace"]=S(file,"workspace"),["project"]=S(file,"project"),["agent"]=S(file,"agent"),["id"]=S(file,"chat"),["turn"]=S(file,"turn")});
}
