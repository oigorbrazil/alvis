using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;

public partial class MainWindow
{
 NotebookPage? notebook;
 async Task OpenNotebook()
 {
  if(notebook is {Pending:false}&&notebook.Appearance!=NativeTheme.Palette.Preview)
   notebook=new NotebookPage(this,notebook);
  notebook??=new NotebookPage(this);
  Show(notebook.Layout);notebook.Resize();
  await notebook.Start();
 }
 async Task<bool> LeaveNotebook()
 {
  if(notebook is null||!notebook.Pending)return true;
  await notebook.SavePending();
  if(!notebook.Pending)return true;
  if(InApp.Show(this,"Não foi possível salvar a nota. Descartar as alterações locais?","Anotações",
   MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
  notebook=null;
  return true;
 }

 sealed partial class NotebookPage
 {
  readonly MainWindow host;
  internal readonly NativeTheme.Background Appearance=NativeTheme.Palette.Preview;
  readonly Brush ink=Tone("Ink"),muted=Tone("Muted"),rule=Tone("Edge"),selection=Tone("Selection");
  internal readonly Grid Layout=new();
  readonly StackPanel list=new(),tree=new();
  readonly TextBox search;
  internal readonly TextBox title;
  internal readonly NotebookEditor body;
  readonly TextBlock status=Muted("",13),date=Muted("",12.5);
  readonly Button archive,copy,share,sidebar,clear,check,table;
  readonly ScrollViewer editor=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(850)};
  readonly DispatcherTimer queryTimer=new(){Interval=TimeSpan.FromMilliseconds(250)};
  string id="",revision="",noteFolder="";
  string? folder;
  bool loading,pinned,archived,showArchive,dirty,busy,autoSaving,checklists,showFolders;
  int page;
  internal bool Pending=>dirty||busy;
  internal async Task SavePending()
  {
   while(busy)await Task.Delay(20);
   if(dirty)await Perform(Flush);
  }
  TextBox Input(string name,int limit,double size)
  {
   var field=new TextBox{MaxLength=limit,Background=Brushes.Transparent,BorderThickness=new Thickness(0),
    Padding=new Thickness(0),Margin=new Thickness(0),MinHeight=0,VerticalContentAlignment=VerticalAlignment.Center,
    Foreground=ink,SelectionBrush=Tone("Accent"),CaretBrush=Tone("Accent"),FontSize=size};
   AutomationProperties.SetName(field,name);return field;
  }
  static Grid Placeholder(TextBox field,string hint)
  {
   var grid=new Grid();
   var label=Muted(hint,field.FontSize);label.FontWeight=field.FontWeight;
   label.Margin=new Thickness(2,0,0,0);label.IsHitTestVisible=false;
   field.TextChanged+=(_,_)=>label.Visibility=field.Text==""?Visibility.Visible:Visibility.Collapsed;
   grid.Children.Add(field);grid.Children.Add(label);return grid;
  }
  static void DockAt(DockPanel dock,UIElement child,Dock side=Dock.Top)
  {
   DockPanel.SetDock(child,side);dock.Children.Add(child);
  }
  void Panel(UIElement contents,int column,Brush background)
  {
   var pane=new Border{Background=background,BorderBrush=rule,BorderThickness=new Thickness(0,0,1,0),Child=contents};
   Grid.SetColumn(pane,column);Layout.Children.Add(pane);
  }
  static ScrollViewer Scroll(StackPanel content)=>new(){Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  internal void Resize()
  {
   double width=Layout.ActualWidth;
   bool narrow=width>0&&width<928;
   sidebar.Visibility=narrow?Visibility.Visible:Visibility.Collapsed;
   double left=narrow?(showFolders?Math.Min(228,width*.30):0):228;
   Layout.ColumnDefinitions[0].Width=new GridLength(left);
   Layout.ColumnDefinitions[1].Width=new GridLength(narrow?(showFolders?0:Math.Min(288,width*.37)):294);
   host.AlignTitleBar(left>0?left:Layout.ColumnDefinitions[1].Width.Value);
  }
  internal NotebookPage(MainWindow host,NotebookPage? previous=null)
  {
   this.host=host;
   Layout.Background=Tone("Surface");
   for(int i=0;i<3;i++)Layout.ColumnDefinitions.Add(new());
   var left=new DockPanel();
   var foldersBar=new DockPanel{Height=52,Margin=new Thickness(18,0,10,0)};
   DockAt(foldersBar,Tool("plus","Nova pasta",()=>FolderForm("create-folder")),Dock.Right);
   foldersBar.Children.Add(Label("Pastas",14,true));
   DockAt(left,foldersBar);
   left.Children.Add(Scroll(tree));Panel(left,0,Tone("Pane"));

   var middle=new DockPanel();
   var box=new DockPanel{Height=52,Margin=new Thickness(12,0,8,0)};
   var (wrapper,field)=SearchBox("Buscar nas notas",true);
   wrapper.VerticalAlignment=VerticalAlignment.Center;
   search=field;search.MaxLength=300;search.FontSize=13;
   clear=BarButton("Limpar busca",Symbol("close",14),()=>{ResetSearch();queryTimer.Start();},26,26);
   clear.Visibility=Visibility.Collapsed;clear.HorizontalAlignment=HorizontalAlignment.Right;
   wrapper.Children.Add(clear);
   var filter=BarButton("Filtrar notas",Symbol("settings",17),OpenFilter);
   filter.Margin=new Thickness(4,0,0,0);DockAt(box,filter,Dock.Right);
   box.Children.Add(wrapper);DockAt(middle,box);
   middle.Children.Add(Scroll(list));Panel(middle,1,Tone("Surface"));

   title=Input("Título da nota",180,24);
   title.FontWeight=FontWeights.SemiBold;title.TextWrapping=TextWrapping.Wrap;
   body=new NotebookEditor(host.FontFamily,ink,muted,rule,Tone("Accent")){VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
   sidebar=BarButton("Alternar pastas e notas",Symbol("sidebar",17),()=>{showFolders=!showFolders;Resize();});
   archive=Tool("archive","Arquivar nota",()=>ChangeNote(id,archiveNote:true));
   share=BarButton("Compartilhar nota",Symbol("share",17),OpenShare);
   check=BarButton("Lista de tarefas",Symbol("tasks",18),()=>Prefix("- [ ] "));
   table=BarButton("Inserir ou editar tabela",Symbol("table",17),TableMenu);
   var aa=Label("Aa",14,true);aa.Foreground=muted;
   var toolbar=new DockPanel{Height=52,Margin=new Thickness(12,0,14,0)};
   var add=BarButton("Nova nota (Ctrl+N)",WithIcon("compose","Nova nota",ink),async()=>await Perform(NewNote),106,30);
   add.Background=Tone("Bubble");add.Margin=new Thickness(8,0,0,0);
   DockAt(toolbar,Across(archive,share,add),Dock.Right);
   toolbar.Children.Add(Across(sidebar,BarButton("Formatar texto",aa,FormatMenu),check,table));
   var right=new DockPanel();Grid.SetColumn(right,2);Layout.Children.Add(right);
   DockAt(right,new Border{BorderBrush=rule,BorderThickness=new Thickness(0,0,0,1),Child=toolbar});
   copy=BarButton("Salvar uma cópia",Label("Salvar cópia",13,true),async()=>await Perform(async()=>{
    id=NewId();revision="";archived=showArchive=false;Mark();await Flush();
   }),110);
   copy.Visibility=Visibility.Collapsed;
   var feedback=new DockPanel{Margin=new Thickness(28,0,16,0)};
   DockAt(feedback,copy,Dock.Right);feedback.Children.Add(status);DockAt(right,feedback,Dock.Bottom);
   date.Margin=new Thickness(2,7,0,0);
   var sheet=Stack(Placeholder(title,"Título"),date,body);
   sheet.Margin=new Thickness(30,28,30,48);sheet.MaxWidth=800;
   body.Margin=new Thickness(-3,20,0,0);body.MinHeight=220;
   editor.Content=sheet;right.Children.Add(editor);
   editor.PreviewMouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource==editor.Content){body.Focus();body.CaretPosition=body.Document.ContentEnd;}};
   title.TextChanged+=(_,_)=>Mark();body.TextChanged+=(_,_)=>Mark();
   title.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;body.Focus();}};
   Layout.SizeChanged+=(_,_)=>Resize();
   Layout.PreviewKeyDown+=async(_,e)=>{
    if(Keyboard.Modifiers==ModifierKeys.Control){
     if(e.Key==Key.S){e.Handled=true;await Perform(Flush);}
     if(e.Key==Key.N){e.Handled=true;await Perform(NewNote);}
     if(e.Key==Key.F){e.Handled=true;showFolders=false;Resize();search.Focus();search.SelectAll();}
    }
    if(e.Key==Key.Escape&&search.IsKeyboardFocused){e.Handled=true;ResetSearch();queryTimer.Start();}
   };
   if(previous!=null){
    folder=previous.folder;showArchive=previous.showArchive;showFolders=previous.showFolders;
    checklists=previous.checklists;search.Text=previous.search.Text;page=previous.page;
    collapsed.UnionWith(previous.collapsed);
   }
   search.TextChanged+=(_,_)=>{queryTimer.Stop();queryTimer.Start();};
   queryTimer.Tick+=async(_,_)=>{if(busy)return;queryTimer.Stop();page=0;await Perform(()=>Switch(()=>Reload(true)));};
   saveTimer.Tick+=async(_,_)=>{
    if(busy)return;
    saveTimer.Stop();autoSaving=true;
    try{await Perform(Flush);}finally{autoSaving=false;}
   };
   Set(null);
   if(previous!=null)id=previous.id;
  }
  Task<JsonNode> Call(string op,object args)
  {
   var data=System.Text.Json.JsonSerializer.SerializeToNode(args)!.AsObject();
   data["op"]=op;
   return host.Workspace("notebook",data);
  }
  internal Task Start()=>Perform(()=>Switch(()=>Reload(true)));
  async Task Perform(Func<Task> action)
  {
   // A click during background autosave must still open the chosen note.
   while(autoSaving&&busy)await Task.Delay(15);
   if(busy)return;
   busy=true;status.Text="";
   try{await action();}
   catch(Exception e){status.Text=e.Message;if(dirty)copy.Visibility=Visibility.Visible;}
   finally{busy=false;}
  }
  void ReadOnly(bool value)
  {
   title.IsReadOnly=body.IsReadOnly=value;
   check.IsEnabled=table.IsEnabled=!value&&!body.Source;
  }
  async Task Switch(Func<Task> action)
  {
   ReadOnly(true);
   try{await Flush();await action();}
   finally{ReadOnly(archived||showArchive);}
  }
  static string NewId()=>Guid.NewGuid().ToString("N")+".md";
  Task NewNote()=>Switch(async()=>{
   showArchive=showFolders=false;Resize();ResetSearch();page=0;
   await Reload();Set(null);title.Focus();
  });
  static DateTime LocalTime(JsonNode? row)=>row==null?DateTime.Now:DateTimeOffset.FromUnixTimeMilliseconds((long)Number(row,"modified")).LocalDateTime;
  static string When(JsonNode? row)=>LocalTime(row).ToString("d 'de' MMMM 'de' yyyy 'às' HH:mm",CultureInfo.GetCultureInfo("pt-BR"));
  void Set(JsonNode? row)
  {
   loading=true;saveTimer.Stop();dirty=false;
   try{
    id=row is null?NewId():S(row,"id");revision=S(row,"revision");
    pinned=True(row,"pinned");archived=True(row,"archived");noteFolder=row==null?folder??"":S(row,"folder");
    title.IsUndoEnabled=false;title.Text=S(row,"title");title.IsUndoEnabled=true;
    body.Text=S(row,"text");editor.ScrollToHome();
    copy.Visibility=Visibility.Collapsed;
    date.Text=When(row);date.ToolTip="Salvamento automático no Cérebro";
    status.Text=archived?"Nota arquivada. Restaure para editar.":"";
   }finally{loading=false;}
   Paint();
  }
  void Paint()
  {
   archive.ToolTip=archived?"Restaurar nota":"Arquivar nota";
   AutomationProperties.SetName(archive,(string)archive.ToolTip);
   archive.Content=Symbol(archived?"undo":"archive",17);
   share.IsEnabled=archive.IsEnabled=revision!=""||dirty;
   foreach(var b in list.Children.OfType<Button>().Where(x=>x.Tag is string))
    b.Background=(string)b.Tag==id?selection:Brushes.Transparent;
  }
  void Mark()
  {
   if(loading)return;
   dirty=revision!=""||!string.IsNullOrWhiteSpace(title.Text)||!string.IsNullOrWhiteSpace(body.Text);
   date.ToolTip=dirty?"Alterações pendentes":"Nova nota";
   saveTimer.Stop();if(dirty)saveTimer.Start();
   share.IsEnabled=archive.IsEnabled=revision!=""||dirty;
  }
  internal async Task Flush()
  {
   saveTimer.Stop();
   if(!dirty)return;
   var draft=new{id,revision,title=title.Text,text=body.Text,folder=noteFolder,pinned,archived};
   date.ToolTip="Salvando…";
   var saved=await Call(revision==""?"record":"update",draft);
   revision=S(saved,"revision");id=S(saved,"id");
   dirty=title.Text!=draft.title||body.Text!=draft.text;
   if(!dirty){date.Text=When(saved);date.ToolTip="Salva no Cérebro";copy.Visibility=Visibility.Collapsed;}
   else saveTimer.Start();
   await Reload();
  }
  internal void Prefix(string prefix)=>body.Prefix(prefix);
 }
}
