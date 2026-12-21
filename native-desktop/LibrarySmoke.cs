using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Files made by an agent and sent by the person: found, read, organised, picked, taken out and deleted.
 async Task ExerciseLibrary(JsonNode writer)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Select(b=>string.Concat(b.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text))+" "+(b.Inlines.Count==0?b.Text:"")));
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" "+lastActionError);}
  string Text()=>Seen(fileLayer)+string.Join(" ",Descendants<RichTextBox>(fileLayer!).Select(b=>new System.Windows.Documents.TextRange(b.Document.ContentStart,b.Document.ContentEnd).Text));
  Button? Named(string name)=>Descendants<Button>(page).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  async Task Press(string name){await Until(()=>operations==0&&Named(name) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name)!);await Until(()=>operations==0&&filesLoading==0,"A ação não terminou: "+name);await Settle();}
  async Task Reload(){await InvokeNavigation("Biblioteca");await Until(()=>route=="Biblioteca"&&filesMain is not null&&operations==0&&filesLoading==0,"A Biblioteca não abriu.");await Settle();}
  JsonNode? Titled(string name)=>AllFiles.FirstOrDefault(f=>S(f,"name")==name);
  string IdOf(string name)=>S(Titled(name),"id");
  async Task Menu(ContextMenu menu,string title){var item=menu.Items.OfType<MenuItem>().SelectMany(i=>i.Items.OfType<MenuItem>().Prepend(i)).Single(i=>i.Header as string==title);item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(30);await Until(()=>operations==0&&filesLoading==0,"O menu não terminou: "+title);await Settle();}

  await Reload();Check(Seen(filesSide).Contains("Todos os arquivos")&&!Seen(filesSide).Contains("para todos")&&Seen(filesSide).Contains("Escritor"),"A Biblioteca não mostra os lugares: "+Seen(filesSide));await Press("Favoritos");Check(Seen(filesMain).Contains("Nenhum favorito"),"A página vazia não se explica.");await Screenshot("--library-empty-screenshot");await Press("Todos os arquivos");
  // The agent makes files, and the person sends a picture to the same conversation.
  var request=Guid.NewGuid().ToString();var started=await Workspace("start-task",new{workspace=S(writer,"workspace"),agent=S(writer,"id"),prompt=":make-files: Escreva o guia do frete e a lista de preços",mode="read-only",chat=Guid.NewGuid().ToString(),request,files=Array.Empty<string>()});
  for(int i=0;i<300&&S(Titled("guia-do-frete.md"),"chat")=="";i++){filesData=await Workspace("files");await Task.Delay(50);}Check(S(Titled("guia-do-frete.md"),"chat")!="","Os arquivos do agente não chegaram: "+started.ToJsonString());
  string folder=Path.GetDirectoryName(S(Titled("guia-do-frete.md"),"path"))!,talk=S(Titled("guia-do-frete.md"),"chat");
  void Paint(string path,int width,int height,Color from,Color to)
  {
   var view=new DrawingVisual();using(var ink=view.RenderOpen()){ink.DrawRectangle(new LinearGradientBrush(from,to,45),null,new Rect(0,0,width,height));ink.DrawEllipse(new SolidColorBrush(Colors.White){Opacity=.35},null,new Point(width*.68,height*.36),height*.2,height*.2);}
   var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(view);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
  }
  var sent=Path.Combine(folder,"vitrine.png");Paint(sent,900,1150,Color.FromRgb(227,154,124),Color.FromRgb(183,163,220));
  await Workspace("attach",new{project=S(Titled("guia-do-frete.md"),"project"),chat=talk,path=sent});File.Delete(sent);Directory.CreateDirectory(Path.Combine(folder,"fotos"));Paint(Path.Combine(folder,"fotos","balcao.png"),1200,700,Color.FromRgb(125,185,178),Color.FromRgb(143,174,221));File.WriteAllBytes(Path.Combine(folder,"catalogo.pdf"),new byte[420_000]);

  // Everything is there, with what each file is and whose.
  await Reload();foreach(var name in new[]{"guia-do-frete.md","frete.py","precos.csv","vitrine.png","balcao.png","catalogo.pdf"})Check(Named("Abrir "+name) is not null,"Falta na Biblioteca: "+name);
  Check(S(Titled("vitrine.png"),"source")=="sent"&&Seen(filesMain).Contains("Regras de entrega")&&Descendants<Image>(filesMain!).Count()==2,"As prévias não apareceram: "+Seen(filesMain));await Screenshot("--library-screenshot");
  await Press("Grade");await Screenshot("--library-grid-screenshot");await Press("Lista");Check(Seen(filesMain).Contains("Tamanho")&&Seen(filesMain).Contains("Planilha"),"A lista não tem colunas.");await Screenshot("--library-list-screenshot");
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=700;await Settle();Check(Named("Abrir balcao.png")!.ActualWidth>300&&Descendants<TextBlock>(filesMain!).First(t=>t.Text=="balcao.png").ActualWidth>66,"A linha não cabe na janela estreita.");await Screenshot("--library-narrow-screenshot");Width=wide;MinWidth=least;await Until(()=>Math.Abs(ActualWidth-wide)<2,"A janela não voltou ao tamanho.");Check(Seen(filesMain).Contains("Hoje"),"A lista não separa os dias.");await Press("Mosaico");
  var noon=new DateTimeOffset(2026,12,20,12,0,0,TimeSpan.Zero);Check(DayOf(noon.AddHours(-13),noon)=="Ontem"&&DayOf(noon.AddDays(-4),noon)=="Últimos 7 dias"&&DayOf(noon.AddDays(-30),noon)=="Novembro"&&DayOf(noon.AddDays(-400),noon)=="Novembro de 2025","Os dias da lista saíram errados.");
  // By type, by words and back.
  await Press("Imagens");Check(filesListed.Count==2&&filesListed.All(f=>S(f,"kind")=="image"),"O tipo não filtrou.");await Press("Todos os arquivos");
  var search=Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Buscar na Biblioteca");search.Text="PRECOS";await Settle();Check(S(filesListed.FirstOrDefault(),"name")=="precos.csv","A busca não achou o arquivo.");search.Text="zzz";await Settle();Check(Seen(filesMain).Contains("Nada encontrado"),"A busca vazia não se explica.");search.Text="";await Settle();

  // Read in place, one after the other, and closed with Escape.
  async Task Wait()=>await Until(()=>filesLoading==0,"O arquivo não abriu.");
  await Press("Abrir guia-do-frete.md");Check(closeFile is not null&&Text().Contains("Regras de entrega")&&Text().Contains("criado por"),"O documento não abriu: "+Text());await Screenshot("--library-file-screenshot");
  OpenFile(Titled("precos.csv")!);await Wait();await Settle();Check(Text().Contains("Caderno")&&!Text().Contains("Caderno,"),"A planilha não virou tabela: "+Text());
  OpenFile(Titled("vitrine.png")!);await Wait();await Settle();Check(Descendants<Image>(fileLayer!).Count()==1&&Seen(fileLayer).Contains("enviado para"),"A imagem não abriu.");await Screenshot("--library-image-screenshot");
  OpenFile(Titled("catalogo.pdf")!);await Wait();await Settle();Check(Seen(fileLayer).Contains("Sem prévia"),"O formato sem prévia não se explica.");
  OpenFile(Titled("frete.py")!);await Wait();await Settle();Check(Descendants<TextBox>(fileLayer!).Any(b=>b.Text.Contains("def frete"))&&Named("Abrir no aplicativo padrão") is null,"O código não abriu só para leitura.");
  Descendants<Button>(fileLayer!).Last().RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});Check(closeFile is null&&fileLayer!.Visibility!=Visibility.Visible,"Esc não fechou o arquivo.");

  // Several at once: the button, everything, the rectangle and Escape. Nothing is drawn again because of a mark.
  await Press("Escolher vários arquivos");Check(filesChoosing&&filesPicked.Count==0&&Named("Sair da seleção") is not null,"O modo de seleção não abriu.");
  await Press("Selecionar tudo");Check(filesPicked.Count==filesListed.Count&&Named("Desmarcar tudo") is not null,"Selecionar tudo não marcou a página.");await Screenshot("--library-choosing-screenshot");await Press("Desmarcar tudo");
  await Press("Abrir vitrine.png");Check(closeFile is null&&filesPicked.SetEquals([IdOf("vitrine.png")]),"Na seleção, o clique abriu o arquivo.");await Press("Sair da seleção");Check(!filesChoosing&&filesPicked.Count==0,"A seleção não fechou.");
  var ground=(Grid)filesScroll!.Content;var (tile,_)=fileTiles[IdOf("vitrine.png")];var spot=tile.TransformToAncestor(ground).Transform(new Point(tile.ActualWidth/2,tile.ActualHeight/2));PickInside(ground,new Rect(spot,new Size(4,4)),[]);
  Check(filesPicked.SetEquals([IdOf("vitrine.png")])&&ReferenceEquals(tile,fileTiles[IdOf("vitrine.png")].Tile),"O retângulo não marcou só o que tocou.");StopChoosing();await Settle();

  // A folder of the library takes files from anywhere, and undo puts them back.
  string shelf=Guid.NewGuid().ToString("N");TakeFiles(await FileWork("folder",new(){["id"]=shelf,["name"]="Loja",["agent"]=S(writer,"id")}));await Settle();await Press("Selecionar guia-do-frete.md");await Press("Selecionar vitrine.png");Check(filesPicked.Count==2&&Seen(filesPill).Contains("2 selecionados"),"A seleção não apareceu.");await Screenshot("--library-picked-screenshot");
  var dragged=DraggedFiles(IdOf("vitrine.png"));Check(((string[])dragged.GetData(DataFormats.FileDrop)).Length==2&&((string)dragged.GetData(FilesDragged)).Split(',').Length==2,"O arraste não leva os dois arquivos.");
  await MoveFiles([..filesPicked],shelf);await Press("Loja");Check(filesListed.Count==2&&filesPicked.Count==0,"Os arquivos não foram para a pasta.");await Press("Fora de pastas");Check(filesListed.All(f=>S(f,"name")!="vitrine.png"),"O arquivo da pasta continua fora dela.");
  await RemoveFolder(Rows(filesData,"folders").Single());Check(S(Titled("vitrine.png"),"folder")==""&&!Rows(filesData,"folders").Any(),"A pasta não foi excluída.");TakeFiles(await FileWork("restore-folder",new(){["id"]=shelf}));Check(S(Titled("vitrine.png"),"folder")==shelf,"A pasta não voltou com os arquivos.");

  // Folders of one agent, named where they are made, one inside the other.
  void Type(string text,Key key){var box=Descendants<TextBox>(filesMain!).Concat(Descendants<TextBox>(filesSide!)).Single(b=>AutomationProperties.GetName(b)=="Nome da pasta");box.Text=text;box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,key){RoutedEvent=Keyboard.PreviewKeyDownEvent});}
  string mine=S(writer,"id");string Shelf(string name)=>S(Rows(filesData,"folders").FirstOrDefault(f=>S(f,"name")==name),"id");
  await Press("Nova pasta para Escritor");Check(filesPlace=="agent:"+mine&&shelfNaming!="","A pasta não abriu para receber o nome.");Type("Entregas",Key.Enter);await Until(()=>operations==0&&Shelf("Entregas")!="","A pasta não recebeu o nome.");await Settle();
  await Press("Abrir a pasta Entregas");Check(Named("Ir para Escritor") is not null&&Seen(filesMain).Contains("Pasta vazia"),"O caminho da pasta não apareceu: "+Seen(filesMain));await Press("Nova pasta");Type("outra",Key.Escape);await Settle();
  string outer=Shelf("Entregas"),inner=Shelf("Nova pasta");Check(inner!=""&&S(shelves[inner],"parent")==outer&&!CanNest(outer,inner)&&CanNest(inner,""),"A pasta de dentro não ficou no lugar.");
  Check(FitsShelf([IdOf("precos.csv")],inner)&&!FitsShelf([IdOf("precos.csv")],"nada"),"O arquivo do agente devia caber na pasta dele.");await MoveFiles([IdOf("precos.csv"),IdOf("balcao.png"),IdOf("guia-do-frete.md")],inner);
  Check(filesListed.Count==3&&FileCounts()["folder:"+outer]==3,"A pasta de fora não conta o que está dentro.");await Press("Todos os arquivos");Check(Named("Abrir a pasta Entregas") is not null&&Named("Abrir a pasta Loja") is not null&&Named("Nova pasta") is not null,"Os cartões das pastas não apareceram.");
  ShowSpots([IdOf("vitrine.png")],"");await Settle();Check(ShelfHere([IdOf("vitrine.png")])==(mine,"")&&newShelfCard!.IsVisible,"Ao arrastar, o lugar de uma pasta nova não apareceu.");await Screenshot("--library-dragging-screenshot");ShowSpots([],"");await Settle();Check(!newShelfCard.IsVisible,"O lugar da pasta nova ficou na página.");await Screenshot("--library-folders-screenshot");
  await StarFiles([outer],true);await Press("Favoritos");Check(Named("Abrir a pasta Entregas") is not null,"A pasta favorita não apareceu.");await StarFiles([outer],false);
  await NestShelf(inner,"");Check(S(shelves[inner],"parent")=="","A pasta não saiu de dentro da outra.");await RemoveFolder(shelves[inner]);Check(S(Titled("precos.csv"),"folder")=="","O arquivo sumiu com a pasta.");
  await OpenPlace("agent:"+mine);await NewShelf(mine,"",[IdOf("precos.csv")]);Check(shelfNamingAt=="side"&&S(Titled("precos.csv"),"folder")==shelfNaming,"A pasta feita com os arquivos não os guardou.");Type("Tabelas",Key.Enter);await Until(()=>operations==0&&Shelf("Tabelas")!="","O nome na lateral não foi guardado.");await Settle();await Screenshot("--library-agent-screenshot");
  foreach(var made in new[]{"Tabelas","Entregas"})await RemoveFolder(shelves[Shelf(made)]);HideUndo();await Settle();
  await Press("Todos os arquivos");await Menu(FileMenu(Titled("balcao.png")!),"Pôr nos favoritos");await Press("Favoritos");Check(filesListed.Count==1&&True(filesListed[0],"favorite"),"O favorito não apareceu.");
  await Menu(FileMenu(Titled("balcao.png")!),"Tirar da Biblioteca");Check(Titled("balcao.png") is null&&File.Exists(Path.Combine(folder,"fotos","balcao.png")),"Tirar da Biblioteca mexeu no arquivo.");HideUndo();
  // Deleting asks first, and only the yes goes ahead.
  await Press("Todos os arquivos");var asked=0;askedToDelete=(_,text)=>{Check(text.Contains("Lixeira do Windows"),"A pergunta não diz para onde o arquivo vai.");return ++asked>1;};
  try{await DeleteFiles([IdOf("catalogo.pdf")]);Check(Titled("catalogo.pdf") is not null,"O arquivo foi excluído sem a confirmação.");await DeleteFiles([IdOf("catalogo.pdf")]);Check(asked==2&&Titled("catalogo.pdf") is null&&!File.Exists(Path.Combine(folder,"catalogo.pdf")),"O arquivo não foi excluído.");}finally{askedToDelete=null;}

  // The folders themselves, one level at a time, without what is hidden.
  File.WriteAllText(Path.Combine(folder,".env"),"CHAVE=1");await Press("Arquivos do sistema");Check(Seen(filesMain).Contains("só para ver")&&Named("Abrir a pasta Contexto dos agentes") is not null,"As pastas não apareceram: "+Seen(filesMain));await Screenshot("--library-system-screenshot");
  await Press("Abrir a pasta "+S(Rows(filesTree,"entries").First(e=>S(e,"name").Contains("Escritor")),"name"));Check(Named("Abrir a pasta src") is not null&&!Seen(filesMain).Contains(".env"),"A pasta do agente não abriu como devia: "+Seen(filesMain));await Screenshot("--library-folder-screenshot");
  await Press("Abrir a pasta src");await Press("Abrir frete.py");Check(closeFile is not null&&Descendants<TextBox>(fileLayer!).Any(b=>b.Text.Contains("def frete")),"O arquivo da pasta não abriu.");await Press("Fechar o arquivo");await Press("Ir para Arquivos do sistema");
  // From the file to the conversation it came from.
  await Press("Todos os arquivos");await Press("Abrir guia-do-frete.md");await Press("Ver na conversa");await Until(()=>route=="Agentes"&&chat==talk,"O arquivo não levou à conversa dele.");
  await Navigate("Biblioteca");
 }
}
