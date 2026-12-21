using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Win32;

namespace Alvis.Native;

public partial class MainWindow
{
 sealed partial class NotebookPage
 {
  Button Tool(string icon,string name,Func<Task> action)=>BarButton(name,Symbol(icon,17),async()=>await Perform(action));
  MenuItem Item(string label,string icon,Func<Task> action)=>MainWindow.Choice(label,icon,action,Perform);
  static MenuItem Local(string label,Action action,string shortcut="",string icon="")
  {
   var item=new MenuItem{Header=label,InputGestureText=shortcut,Icon=icon==""?null:Symbol(icon,15)};
   AutomationProperties.SetName(item,label);item.Click+=(_,_)=>action();return item;
  }
  static void Popup(params Control[] items)
  {
   var menu=new ContextMenu{Placement=PlacementMode.MousePoint,MinWidth=205};
   foreach(var item in items)menu.Items.Add(item);
   menu.IsOpen=true;
  }
  void OpenFilter()=>Popup(
   Local("Todas as notas",()=>{checklists=false;queryTimer.Start();search.Focus();},icon:"list"),
   Local("Notas com listas de tarefas",()=>{checklists=true;queryTimer.Start();search.Focus();},icon:"check"),
   Item("Atualizar notas","refresh",()=>Switch(()=>Reload(true))));
  void ToggleSource()
  {
   loading=true;
   try{body.LoadText(body.Text,!body.Source);}
   finally{loading=false;ReadOnly(archived||showArchive);}
   status.Text=body.Source?"Editando Markdown":archived?"Nota arquivada. Restaure para editar.":"";
   body.Focus();
  }
  void FormatMenu()
  {
   if(body.Source||archived||showArchive){Popup(Local(body.Source?"Voltar à nota formatada":"Ver Markdown",ToggleSource));return;}
   Popup(Local("Título",()=>Prefix("# ")),Local("Cabeçalho",()=>Prefix("## ")),Local("Subtítulo",()=>Prefix("### ")),
    Local("Corpo",()=>Prefix("")),new Separator(),
    Local("Negrito",()=>body.Format(EditingCommands.ToggleBold),"Ctrl+B"),
    Local("Itálico",()=>body.Format(EditingCommands.ToggleItalic),"Ctrl+I"),
    Local("Sublinhado",()=>body.Format(EditingCommands.ToggleUnderline),"Ctrl+U"),
    new Separator(),Local("Lista com marcadores",()=>Prefix("- ")),Local("Lista numerada",()=>Prefix("1. ")),
    Local("Lista de tarefas",()=>Prefix("- [ ] ")),new Separator(),Local("Editar Markdown",ToggleSource));
  }
  void TableMenu()
  {
   if(!body.InTable){body.TableAction("insert");return;}
   Popup(Local("Adicionar linha abaixo",()=>body.TableAction("row")),Local("Adicionar coluna à direita",()=>body.TableAction("col")),
    new Separator(),Local("Excluir linha",()=>body.TableAction("del-row")),Local("Excluir coluna",()=>body.TableAction("del-col")),
    Local("Excluir tabela",()=>body.TableAction("remove")));
  }
  string Markdown()=>(title.Text.Trim()==""?"":"# "+title.Text.Trim()+"\n\n")+body.Text;
  async Task Export(bool send)
  {
   var name=string.Concat(title.Text.Trim().Split(Path.GetInvalidFileNameChars()));
   var picker=new SaveFileDialog{Title=send?"Salvar uma cópia para compartilhar":"Exportar nota",Filter="Markdown|*.md",FileName=(name==""?"Nota":name)+".md"};
   if(picker.ShowDialog(host)!=true)return;
   await File.WriteAllTextAsync(picker.FileName,Markdown());
   if(send)await host.ShareSelection([picker.FileName]);
  }
  void OpenShare()=>Popup(Item("Copiar nota","copy",()=>{Clipboard.SetText(Markdown());return Task.CompletedTask;}),
   Item("Salvar em Markdown…","file",()=>Export(false)),Item("Compartilhar uma cópia…","share",()=>Export(true)));
 }
}
