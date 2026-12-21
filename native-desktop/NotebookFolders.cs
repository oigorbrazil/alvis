using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;

public partial class MainWindow
{
 sealed partial class NotebookPage
 {
  const string NoteDrag="Alvis.Notebook.Note";
  JsonObject folders=new();
  readonly HashSet<string> collapsed=new();
  bool searching=>search.Text.Trim()!=""||checklists;
  string FolderName(string key)=>key==""?"Notas":S(folders[key],"name");
  IEnumerable<string> Parents(string key)
  {
   while(key!=""&&folders[key]!=null){
    yield return key;key=S(folders[key],"parent");
   }
  }
  string FolderPath(string key)=>key==""?"Notas":string.Join("   ›   ",Parents(key).Reverse().Select(FolderName));
  string[] Destinations(string? except=null)=>["",..folders.Select(x=>x.Key).Where(x=>except==null||!Parents(x).Contains(except)).OrderBy(FolderPath)];
  void ResetSearch()
  {
   search.Clear();checklists=false;queryTimer.Stop();clear.Visibility=Visibility.Collapsed;
  }
  Task SelectFolder(string? key,bool archiveView=false)=>Switch(async()=>{
   folder=key;showArchive=archiveView;page=0;ResetSearch();
   showFolders=false;Resize();await Reload(true);
  });
  Task FolderForm(string op,string key="")=>Switch(async()=>{
   bool create=op=="create-folder",move=op=="move-folder";
   var fields=new List<Field>();
   if(!move)fields.Add(new("name","Nome",create?"":FolderName(key)));
   if(create||move)fields.Add(new("parent","Local",create?key:S(folders[key],"parent"),
     Destinations(create?null:key),Name:k=>k==""?"Nível principal":FolderPath(k)));
   string? changed=null;
   await host.Form(create?"Nova pasta":move?"Mover pasta":"Renomear pasta",fields.ToArray(),async v=>{
    var result=await Call(op,new{folder=key,name=v.GetValueOrDefault("name"),parent=v.GetValueOrDefault("parent")});
    changed=S(result,"id");
   },create?"Criar":move?"Mover":"Salvar","",create?385:320);
   if(changed!=null){
    folder=changed;showArchive=showFolders=false;Resize();page=0;ResetSearch();
    collapsed.Remove(key);await Reload(true);
    foreach(var ancestor in Parents(changed))collapsed.Remove(ancestor);
    DrawTree();
   }
  });
  Task RemoveFolder(string key)=>Switch(async()=>{
   if(InApp.Show(host,$"Excluir a pasta “{FolderName(key)}”? Só é possível excluir pastas vazias.","Anotações",
     MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   await Call("remove-folder",new{folder=key});
   if(folder==key)folder=null;
   collapsed.Remove(key);await Reload(true);
  });
  Task MoveNote(string key,string current)=>host.Form("Mover nota",
   [new("folder","Pasta",current,Destinations(),Name:FolderPath)],v=>ChangeNote(key,destination:(string)v["folder"]),"Mover","",310);
  async Task ChangeNote(string key,string? destination=null,bool archiveNote=false,bool togglePin=false)
  {
   bool selected=key==id;
   await Switch(async()=>{
    // Saving a draft replaces its provisional id with the actual file name.
    if(selected)key=id;
    var row=await Call("read",new{id=key});
    row["id"]=key;
    if(destination!=null)row["folder"]=destination;
    if(archiveNote)row["archived"]=!True(row,"archived");
    if(togglePin)row["pinned"]=!True(row,"pinned");
    await Call("update",row);
    await Reload(true);
   });
  }
  void FolderRow(string? key,string label,int depth,bool expandable,bool archiveView=false)
  {
   bool selected=archiveView?showArchive:!showArchive&&folder==key;
   var row=new DockPanel();
   DockAt(row,Symbol(archiveView?"archive":key==null?"book":"folder",17,selected?ink:muted),Dock.Left);
   var text=OneLine(Label(label,13.5,selected));text.Margin=new Thickness(8,0,0,0);
   row.Children.Add(text);
   var b=BarButton(label,row,async()=>await Perform(()=>SelectFolder(key,archiveView)),double.NaN,32);
   b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   b.Padding=new Thickness(20+depth*12,0,8,0);
   if(selected)b.Background=selection;
   var cell=new Grid{Margin=new Thickness(8,0,8,1)};cell.Children.Add(b);tree.Children.Add(cell);
   if(expandable&&key!=null){
    bool open=!collapsed.Contains(key);
    var arrow=BarButton(open?"Recolher pasta":"Expandir pasta",Symbol(open?"chevron-down":"chevron",12),()=>{
     if(!collapsed.Add(key))collapsed.Remove(key);DrawTree();
    },20,28);
    arrow.HorizontalAlignment=HorizontalAlignment.Left;arrow.Margin=new Thickness(depth*12,0,0,0);cell.Children.Add(arrow);
   }
   var menu=new ContextMenu();
   menu.Items.Add(Item("Nova pasta","plus",()=>FolderForm("create-folder")));
   if(!string.IsNullOrEmpty(key)){
    menu.Items.Add(Item("Nova subpasta","folder",()=>FolderForm("create-folder",key)));
    menu.Items.Add(Item("Renomear pasta","pencil",()=>FolderForm("rename-folder",key)));
    menu.Items.Add(Item("Mover pasta…","folder",()=>FolderForm("move-folder",key)));
    menu.Items.Add(new Separator());
    menu.Items.Add(Item("Excluir pasta vazia","trash",()=>RemoveFolder(key)));
   }
   menu.Items.Add(Item("Atualizar notas","refresh",()=>Switch(()=>Reload(true))));
   b.ContextMenu=menu;
   if(key==null)return;
   cell.AllowDrop=true;
   cell.DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent(NoteDrag)?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
   cell.Drop+=async(_,e)=>{
    if(e.Data.GetData(NoteDrag) is string note){
     e.Handled=true;await Perform(()=>ChangeNote(note,destination:key));
    }
   };
  }
  bool hasArchive;
  void DrawTree()
  {
   tree.Children.Clear();
   FolderRow(null,"Todas as notas",0,false);
   FolderRow("","Notas",0,false);
   var children=folders.ToLookup(pair=>S(pair.Value,"parent"),pair=>pair.Key);
   void Branch(string parent,int depth){
    foreach(string key in children[parent].OrderBy(FolderName)){
     FolderRow(key,FolderName(key),depth,children.Contains(key));
     if(!collapsed.Contains(key))Branch(key,depth+1);
    }
   }
   Branch("",0);
   if(hasArchive||showArchive)FolderRow(null,"Arquivadas",0,false,true);
  }
  void NoteRow(JsonNode row,bool showPath)
  {
   string key=S(row,"id"),section=S(row,"folder");
   var modified=LocalTime(row);
   var heading=new DockPanel();
   var time=Muted(modified.ToString(modified.Date==DateTime.Today?"HH:mm":"dd/MM/yyyy"),11.5);
   time.Margin=new Thickness(8,0,0,0);DockAt(heading,time,Dock.Right);
   bool pinnedHere=True(row,"pinned");
   if(pinnedHere){
    var pin=Symbol("pin",14,ink);pin.Margin=new Thickness(0,0,6,0);DockAt(heading,pin,Dock.Left);
   }
   heading.Children.Add(OneLine(Label(S(row,"title"),14,true)));
   var tile=Stack(heading);
   var preview=Regex.Replace(S(row,"preview"),@"(\*\*|</?u>|~~|^#{1,3} )","").Replace("- [ ] ","☐ ").Replace("- [x] ","☑ ");
   if(preview!=""||!showPath){
    var summary=OneLine(Muted(preview==""?"Sem texto adicional":preview,13));
    summary.Margin=new Thickness(0,4,0,0);tile.Children.Add(summary);
   }
   if(showPath){
    var path=OneLine(Muted(FolderName(section),12));path.Margin=new Thickness(5,0,0,0);
    var trail=new DockPanel{Margin=new Thickness(0,5,0,0)};
    DockAt(trail,Symbol("folder",14),Dock.Left);trail.Children.Add(path);tile.Children.Add(trail);
   }
   var button=BarButton(S(row,"title"),tile,async()=>await Perform(()=>Switch(async()=>{
    Set(await Call("read",new{id=key}));
   })),double.NaN,double.NaN);
   button.Tag=key;button.Margin=new Thickness(9,0,9,2);button.Padding=new Thickness(12,10,12,10);
   button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   var menu=new ContextMenu();
   if(!showArchive){
    menu.Items.Add(Item(pinnedHere?"Desafixar nota":"Fixar nota","pin",()=>ChangeNote(key,togglePin:true)));
    menu.Items.Add(Item("Mover para…","folder",()=>MoveNote(key,section)));
    menu.Items.Add(new Separator());
    Point? start=null;
    button.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(button);
    button.PreviewMouseMove+=(_,e)=>{
     if(e.LeftButton!=MouseButtonState.Pressed||start is not Point origin)return;
     var delta=e.GetPosition(button)-origin;
     if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
     start=null;button.ReleaseMouseCapture();
     DragDrop.DoDragDrop(button,new DataObject(NoteDrag,key),DragDropEffects.Move);
    };
   }
   menu.Items.Add(Item(showArchive?"Restaurar nota":"Arquivar nota",showArchive?"undo":"archive",()=>ChangeNote(key,archiveNote:true)));
   button.ContextMenu=menu;list.Children.Add(button);
  }
  async Task Reload(bool select=false)
  {
   string? target=searching||showArchive?null:folder;
   var result=await Call("list",new{query=search.Text,page,archived=showArchive,folder=target,catalog=true,checklists});
   int total=Whole(result,"total");
   if(page>0&&page*30>=total){page--;await Reload(select);return;}
   folders=result["folders"] as JsonObject??new();
   hasArchive=True(result,"hasArchived");
   DrawTree();
   clear.Visibility=searching?Visibility.Visible:Visibility.Collapsed;
   search.Margin=new Thickness(0,0,searching?18:0,0);
   search.ToolTip=checklists?"Notas com listas de tarefas":"Buscar em todas as notas";
   list.Children.Clear();
   var rows=Rows(result,"entries").ToList();
   if(checklists)list.Children.Add(BarButton("Remover filtro",Label("Listas de tarefas   ×",13,true),()=>{checklists=false;queryTimer.Start();},double.NaN));
   if(rows.Count==0){
    var hint=Muted(searching?"Nenhum resultado":showArchive?"Nenhuma nota arquivada":"Nenhuma nota",14);
    hint.HorizontalAlignment=HorizontalAlignment.Center;hint.Margin=new Thickness(0,28,0,0);list.Children.Add(hint);
   }
   foreach(var row in rows)NoteRow(row,target==null);
   if(total>30){
    var nav=Across();list.Children.Add(nav);
    Button Step(string label,int amount)=>BarButton(label,Label(label,13),async()=>await Perform(()=>Switch(async()=>{
     page+=amount;await Reload(true);
    })),96);
    if(page>0)nav.Children.Add(Step("Anterior",-1));
    if((page+1)*30<total)nav.Children.Add(Step("Próxima",1));
   }
   if(select&&!dirty){
    var picked=rows.FirstOrDefault(x=>S(x,"id")==id)??rows.FirstOrDefault();
    Set(picked==null?null:await Call("read",new{id=S(picked,"id")}));
   }
   Paint();
  }
 }
}
