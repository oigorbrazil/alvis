using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;

public partial class MainWindow
{
 ContextMenu RosterBackground()
 {
  var menu=RosterMenu();
  bool Here(Notice n)=>S(n.To,"type")=="chat"&&Rows(catalog,"bots").Concat(Rows(catalog,"groups")).Any(x=>S(x,"id")==S(n.To,"agent"));
  var read=Choice("Marcar todas como lidas","check",()=>{ReadNotices(Here);updateRoster?.Invoke();return Task.CompletedTask;},Run);
  menu.Items.Add(read);
  var order=new MenuItem{Header="Ordenar conversas",Icon=Symbol("sort",16)};
  foreach(var (key,label) in rosterOrders){
   var opt=Choice(label,"sort",()=>{Remember("rosterOrder",key);updateRoster?.Invoke();return Task.CompletedTask;},Run);
   opt.Icon=RosterOrder==key?Symbol("check",15):null;order.Items.Add(opt);
  }
  menu.Items.Add(order);menu.Items.Add(new Separator());
  var deleted=new MenuItem{Header="Grupos excluídos",Icon=Symbol("trash",16)};
  foreach(var team in Rows(catalog,"deleted_groups")){
   string id=S(team,"id"),name=S(team,"name");
   var entry=new MenuItem{Header=name,Icon=Symbol("team",15)};
   entry.Items.Add(Choice("Restaurar grupo","team",async()=>{await Organize(new{op="restore",id});await OpenTeam(id);},Run));
   entry.Items.Add(Choice("Excluir definitivamente","trash",async()=>{
    if(InApp.Show(this,$"Excluir “{name}” e todo o seu histórico definitivamente?","Excluir grupo",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
     await Organize(new{op="delete",id});
   },Run));
   deleted.Items.Add(entry);
  }
  if(!deleted.HasItems)deleted.Items.Add(new MenuItem{Header="Nenhum grupo excluído",IsEnabled=false});
  menu.Items.Add(deleted);
  void Refresh()=>read.IsEnabled=notices.Any(n=>!n.Read&&Here(n));
  Refresh();menu.Opened+=(_,_)=>Refresh();
  return menu;
 }

 ContextMenu FolderActions(JsonNode folder,List<JsonNode> sections)
 {
  string id=S(folder,"id"),parent=S(folder,"parent");
  var siblings=sections.Where(s=>S(s,"parent")==parent).Select(s=>S(s,"id")).ToList();
  int at=siblings.IndexOf(id);
  var menu=new ContextMenu{MinWidth=210};
  MenuItem Add(string label,string icon,Func<Task> action){
   var item=Choice(label,icon,action,Run);menu.Items.Add(item);return item;
  }
  Add("Renomear pasta","pencil",()=>EditSection(folder));
  Add("Nova subpasta","folder-plus",()=>EditSection(null,id));
  Add("Duplicar pasta","copy",()=>Organize(new{op="copy-folder",id}));
  var move=new MenuItem{Header="Mover para",Icon=Symbol("folder",15)};
  AutomationProperties.SetName(move,"Mover para");
  void To(string target,string label){
   var item=Choice(label,"folder",()=>Organize(new{op="nest",id,parent=target}),Run);
   item.IsEnabled=target!=parent;move.Items.Add(item);
  }
  To("","Fora das pastas");
  var children=sections.ToLookup(s=>S(s,"parent"));
  void Destinations(string root,string path){
   foreach(var dest in children[root]){
    string target=S(dest,"id"),label=path+S(dest,"name");
    if(target==id)continue;
    To(target,label);Destinations(target,label+" / ");
   }
  }
  Destinations("","");menu.Items.Add(move);
  Add("Mover para cima","chevron-up",()=>PlaceFolder(id,siblings[at-1])).IsEnabled=at>0;
  Add("Mover para baixo","chevron-down",()=>PlaceFolder(id,siblings.ElementAtOrDefault(at+2))).IsEnabled=at+1<siblings.Count;
  menu.Items.Add(new Separator());
  var remove=Add("Excluir pasta","trash",async()=>{
   if(InApp.Show(this,$"Excluir a pasta “{S(folder,"name")}”? Os agentes, grupos e subpastas serão movidos para o nível acima.","Excluir pasta",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
    rosterFolders.Remove(id);await Organize(new{op="unfolder",id});
   }
  });
  remove.Foreground=Tone("Danger");remove.Icon=Symbol("trash",15,Tone("Danger"));
  return menu;
 }
}
