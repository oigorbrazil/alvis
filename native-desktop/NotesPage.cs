using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 JsonNode notesCatalog=new JsonObject();
 JsonNode? currentNote;
 string notesQuery="",notesGroup="";
 int notesPage;
 bool noteEditing;
 TextBox? noteEditor,notesSearch;
 Button? notesSave,notesEdit,notesSearchButton,notesNext;
 ContentControl? noteReader;
 ScrollViewer? notesList;
 readonly Dictionary<string,Button> noteRows=new();
 readonly Dictionary<string,Button> noteGroups=new();
 bool NoteDirty=>noteEditing&&noteEditor is not null&&noteEditor.Text!=S(currentNote,"text");
 bool LeaveNote()
 {
  if(NoteDirty&&InApp.Show(this,"Sair da edição e descartar as alterações não salvas?","Nota em edição",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
  return true;
 }
 async Task Notes(string query="",string group="",int number=0)
 {
  if(!LeaveNote())return;
  notesQuery=query;notesGroup=group;notesPage=number;
  notesCatalog=await Library(new{kind="notes",action="list",query,group,page=number});
  noteEditing=false;
  if(currentNote is not null&&!Rows(notesCatalog,"entries").Any(n=>S(n,"id")==S(currentNote,"id")))currentNote=null;
  LightBrain();RenderNotes();_=LoadBrain();
 }
 void RenderNotes()
 {
  var sections=new WrapPanel{Margin=new Thickness(0,10,0,8)};noteGroups.Clear();
  void Group(string id,string label){var button=ViewTab(label,label,()=>Notes(notesQuery,id));PaintTab(button,id==notesGroup);button.Margin=new Thickness(0,0,2,2);sections.Children.Add(button);noteGroups[id]=button;}
  Group("","Todas as notas");foreach(var group in Rows(notesCatalog,"groups"))Group(S(group,"id"),S(group,"label"));
  var list=new DockPanel();var top=new DockPanel{Margin=new Thickness(9,0,0,10)};
  var tools=new StackPanel{Orientation=Orientation.Horizontal};tools.Children.Add(IconButton("folder","Abrir pasta do Second Brain",async()=>{await Library(new{kind="notes",action="reveal"});}));tools.Children.Add(IconButton("refresh","Atualizar notas",()=>Notes(notesQuery,notesGroup,notesPage)));
  var create=IconButton("plus","Nova nota",NewNote,32);create.Content=Symbol("plus",18,Tone("Surface"));create.Background=Tone("Ink");create.Margin=new Thickness(6,0,0,0);Corner.SetRadius(create,new CornerRadius(17));tools.Children.Add(create);
  DockPanel.SetDock(tools,Dock.Right);top.Children.Add(tools);top.Children.Add(OneLine(Label("Cérebro",15,true)));DockPanel.SetDock(top,Dock.Top);list.Children.Add(top);
  var (search,input)=SearchBox("Buscar notas...");notesSearch=input;input.Text=notesQuery;input.MaxLength=300;input.ToolTip="Buscar por título ou conteúdo";input.KeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Run(()=>Notes(input.Text,notesGroup));}};
  notesSearchButton=IconButton("search","Buscar notas",()=>Notes(input.Text,notesGroup));notesSearchButton.Margin=new Thickness(6,0,0,0);
  var searchRow=new DockPanel();DockPanel.SetDock(notesSearchButton,Dock.Right);searchRow.Children.Add(notesSearchButton);searchRow.Children.Add(search);DockPanel.SetDock(searchRow,Dock.Top);list.Children.Add(searchRow);DockPanel.SetDock(sections,Dock.Top);list.Children.Add(sections);
  int total=int.TryParse(S(notesCatalog,"total"),out var parsedTotal)?parsedTotal:Rows(notesCatalog,"entries").Count();int size=int.TryParse(S(notesCatalog,"pageSize"),out var parsedSize)?parsedSize:30;
  var previous=IconButton("chevron-left","Página anterior",()=>Notes(notesQuery,notesGroup,Math.Max(0,notesPage-1)));previous.IsEnabled=notesPage>0;var next=IconButton("chevron","Próxima página",()=>Notes(notesQuery,notesGroup,notesPage+1));next.IsEnabled=(notesPage+1)*size<total;
  notesNext=next;
  var pagination=new DockPanel{Margin=new Thickness(9,6,0,8)};var controls=Row(previous,next);controls.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(controls,Dock.Right);pagination.Children.Add(controls);pagination.Children.Add(Muted($"{total} {(total==1?"nota":"notas")}",12));DockPanel.SetDock(pagination,Dock.Bottom);list.Children.Add(pagination);
  var rows=new StackPanel();noteRows.Clear();
  foreach(var note in Rows(notesCatalog,"entries")) {
   var name=OneLine(Label(S(note,"title"),13.5,true));var meta=Muted(DateLabel(S(note,"updated")),12);meta.Margin=new Thickness(0,3,0,0);
   var button=Plain(Stack(name,meta),S(note,"title"),()=>OpenNote(S(note,"id")));button.ToolTip=S(note,"title");button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new Thickness(8,6,8,6);button.Margin=new Thickness(0,0,0,2);Corner.SetRadius(button,new CornerRadius(10));rows.Children.Add(button);var id=S(note,"id");noteRows[id]=button;button.MouseEnter+=(_,_)=>brain?.Point(id);button.MouseLeave+=(_,_)=>brain?.Point("");
  }
  if(rows.Children.Count==0){var empty=Muted(notesQuery==""?"Nenhuma nota nesta seção.":"Nenhuma nota corresponde à busca.");empty.Margin=new Thickness(8,12,8,0);rows.Children.Add(empty);}
  notesList=new ScrollViewer{Content=rows};list.Children.Add(notesList);noteReader=new ContentControl{Focusable=false};
  RenderNote();Show(SplitPage(list,noteReader,300));
 }
 async Task OpenNote(string id)
 {
  if(!LeaveNote())return;
  currentNote=await Library(new{kind="notes",action="read",id});noteEditing=false;RenderNote();
 }
 void RenderNote()
 {
  if(noteReader is null)return;
  foreach(var entry in noteRows){bool selected=entry.Key==S(currentNote,"id");entry.Value.Background=selected?Tone("Selection"):Brushes.Transparent;}
  if(currentNote is null){noteReader.Content=BrainPage();return;}
  var frame=new DockPanel();brainBack=ActionButton("Cérebro","back",ShowBrain);brainBack.ToolTip="Ver todas as notas no cérebro";brainBack.HorizontalAlignment=HorizontalAlignment.Left;brainBack.Margin=new Thickness(-8,-10,0,10);brainBack.Background=Brushes.Transparent;brainBack.BorderThickness=new Thickness(0);DockPanel.SetDock(brainBack,Dock.Top);frame.Children.Add(brainBack);var heading=new DockPanel{Margin=new Thickness(0,0,0,4)};var actions=new WrapPanel();
  if(noteEditing){
   notesSave=ActionButton("Salvar","check",SaveNote,true);actions.Children.Add(notesSave);actions.Children.Add(Button("Cancelar",()=>{if(LeaveNote()){noteEditing=false;RenderNote();}return Task.CompletedTask;}));
  }else{
   var copyNote=IconButton("copy","Copiar nota",()=>{Clipboard.SetText(S(currentNote,"text"));status.Text="Nota copiada.";return Task.CompletedTask;});copyNote.Margin=new Thickness(0,0,4,8);actions.Children.Add(copyNote);notesEdit=ActionButton("Editar","pencil",()=>{noteEditing=true;RenderNote();noteEditor?.Focus();return Task.CompletedTask;});actions.Children.Add(notesEdit);
  }
  DockPanel.SetDock(actions,Dock.Right);heading.Children.Add(actions);var title=Label(S(currentNote,"title"),22,true);title.Margin=new Thickness(0,0,12,0);heading.Children.Add(title);DockPanel.SetDock(heading,Dock.Top);frame.Children.Add(heading);
  var location=Muted(S(currentNote,"id"),12);location.Margin=new Thickness(0,0,0,16);DockPanel.SetDock(location,Dock.Top);frame.Children.Add(location);
  if(noteEditing){noteEditor=new TextBox{Text=S(currentNote,"text"),AcceptsReturn=true,AcceptsTab=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,Margin=new Thickness(0),Padding=new Thickness(16),FontSize=14};System.Windows.Automation.AutomationProperties.SetName(noteEditor,"Conteúdo da nota");frame.Children.Add(noteEditor);}
  else {var document=MarkdownView.Render(S(currentNote,"text"));var reading=Stack(document);if(LinkedNotes(S(currentNote,"id")) is UIElement linked)reading.Children.Add(linked);frame.Children.Add(new ScrollViewer{Content=reading});}
  noteReader.Content=NoteSurface(frame);
 }
 static Border NoteSurface(UIElement child)=>new(){Child=child,MaxWidth=844,Padding=new Thickness(24,22,24,16)};
 async Task SaveNote()
 {
  if(currentNote is null||noteEditor is null)return;
  var updated=await Library(new{kind="notes",action="update",id=S(currentNote,"id"),revision=S(currentNote,"revision"),text=noteEditor.Text});currentNote=updated;noteEditing=false;RenderNote();status.Text="Nota salva.";_=LoadBrain();
 }
 async Task NewNote()
 {
  if(!LeaveNote())return;if(noteEditing){noteEditing=false;RenderNote();}
  await Form("Nova nota",[new("title","Título"),new("group","Seção",notesGroup==""?"00-Inbox":notesGroup,Rows(notesCatalog,"groups").Select(g=>S(g,"id")).DefaultIfEmpty("00-Inbox").ToArray()),new("type","Tipo","nota",["nota","meeting","decisao","estudo","ideia","daily"]),new("tags","Tags separadas por vírgula"),new("text","Conteúdo","",null,false,true)],async values=>{values["kind"]="notes";values["action"]="record";var note=await Library(values);await Notes("",notesGroup);await OpenNote(S(note,"id"));});
 }
}
