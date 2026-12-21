using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Alvis.Native;
// Configurações → Dados: one file with everything the agents know, how long the trash keeps things, and where it all is.
public partial class MainWindow
{
 const string backupFiles="Cópia do Alvis|*.zip";
 async Task<UIElement> DataOptions()
 {
  var data=await Workspace("data");
  var save=ActionButton("Fazer cópia","copy",async()=>{
   var dialog=new SaveFileDialog{Title="Guardar cópia de segurança",Filter=backupFiles,DefaultExt=".zip",FileName=$"alvis-{DateTime.Now:yyyy-MM-dd}.zip"};
   if(dialog.ShowDialog(this)==true)await SaveBackup(dialog.FileName);
  },true);
  var restore=ActionButton("Restaurar cópia","refresh",async()=>{
   var dialog=new OpenFileDialog{Title="Restaurar cópia de segurança",Filter=backupFiles};
   if(dialog.ShowDialog(this)==true&&await ConfirmRestore(dialog.FileName))await RestoreBackup(dialog.FileName);
  });
  var last=behavior["backup"];var when=last is null?"Você ainda não fez nenhuma cópia por aqui.":$"Última cópia: {DateLabel(S(last,"at"),true)}, em {S(last,"path")}";
  var done=Label(when,13);done.Margin=new Thickness(0,8,0,6);
  var copy=Section("Cópia de segurança","Um arquivo com seus perfis, agentes, conversas, anexos, memórias e workflows.",Stack(Row(save,restore),done,
   ChoiceNote("Não entram as pastas dos seus projetos, as notas do Second Brain, seus logins e as preferências e fotos deste aplicativo. O arquivo não tem senha: guarde em um lugar seguro.")));
  var trash=SettingLine("Lixeira","Por quanto tempo dá para restaurar o que você exclui.",
   SavedChoice("Prazo da Lixeira",[("7","7 dias"),("30","30 dias"),("90","90 dias"),("0","Até eu apagar")],S(data,"trashDays"),async value=>{await Workspace("limits",new{trash_days=value});if(catalog is JsonObject known)known["trashDays"]=value;}),
   "Se você diminuir o prazo, o que já passou dele ainda fica por um dia.");
  trash.BorderThickness=new Thickness(0,1,0,0);
  var places=new StackPanel();
  places.Children.Add(FolderRow("Agentes, conversas e workflows",S(data,"home"),FileSize(S(data,"size"))));
  if(Directory.Exists(Path.Combine(S(data,"home"),"copias")))places.Children.Add(FolderRow("Cópias feitas antes de restaurar",Path.Combine(S(data,"home"),"copias")));
  if(S(data,"brain")!="")places.Children.Add(FolderRow("Second Brain",S(data,"brain")));
  if(Path.GetDirectoryName(behaviorFile) is string own&&Directory.Exists(own))places.Children.Add(FolderRow("Preferências deste aplicativo",own));
  return Stack(copy,trash,Section("Onde ficam os arquivos","Tudo fica neste computador. Evite mudar esses arquivos à mão.",places));
 }
 static string FileSize(string bytes)=>!double.TryParse(bytes,out var size)?"":size<1048576?$"{Math.Max(1,size/1024):0} KB":size<1073741824?(size/1048576).ToString("0.#",brazil)+" MB":(size/1073741824).ToString("0.#",brazil)+" GB";
 UIElement FolderRow(string name,string path,string size="")
 {
  var line=new DockPanel();var open=ActionButton("Abrir pasta","folder",()=>{Process.Start(new ProcessStartInfo(path){UseShellExecute=true})?.Dispose();return Task.CompletedTask;});AutomationProperties.SetName(open,"Abrir pasta: "+name);open.Margin=new Thickness(16,0,0,0);open.VerticalAlignment=VerticalAlignment.Center;
  DockPanel.SetDock(open,Dock.Right);line.Children.Add(open);var where=OneLine(Muted(path,12.5));where.ToolTip=path;
  var labels=Stack(Label(name+(size==""?"":" · "+size),14,true),where);labels.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(labels);return ItemDivider(line);
 }
 static string BackupContents(JsonNode? data)
 {
  string Amount(string key,string one,string many){var count=S(data?["counts"],key);return count+" "+(count=="1"?one:many);}
  return $"{Amount("profiles","perfil","perfis")}, {Amount("agents","agente","agentes")} e {Amount("chats","conversa","conversas")}";
 }
 // Attachments and private folders can be large, so these wait much longer than an ordinary request.
 Task<JsonNode> Backup(string action,string path)=>api.Call("/api/agent-workspace",new{action,path},seconds:3600);
 async Task SaveBackup(string path)
 {
  status.Text="Fazendo a cópia…";var made=await Backup("backup",path);
  SaveBehavior("backup",new JsonObject{["path"]=path,["at"]=S(made,"created")});
  await OpenAppSettings("data");var skipped=S(made,"skipped");
  status.Text=$"Cópia pronta: {BackupContents(made)} · {FileSize(S(made,"size"))}."+(skipped=="0"?"":$" {skipped} {(skipped=="1"?"arquivo aberto em outro programa ficou":"arquivos abertos em outro programa ficaram")} de fora.");
 }
 async Task<bool> ConfirmRestore(string path)
 {
  var found=await Backup("backup-info",path);
  return InApp.Show(this,$"Esta cópia é de {DateLabel(S(found,"created"),true)} e tem {BackupContents(found)}.\n\nEla substitui os agentes, conversas e workflows atuais. Antes, o estado atual é guardado em outro arquivo, para você poder voltar.\n\nRestaure só cópias feitas por você: os workflows e pedidos agendados delas podem executar comandos neste computador.","Restaurar cópia",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
 }
 async Task RestoreBackup(string path)
 {
  status.Text="Restaurando a cópia…";var result=await Backup("restore-backup",path);
  // Nothing on screen can be trusted to exist any more: start again from the list of agents.
  HideUndo();agentDraft=null;agentSettingsOpen=agentSettingsDocked=false;settingsDetail=null;composerSettings.Clear();drafts.Clear();attachmentDrafts.Clear();taskReplies.Clear();places.Clear();placeIndex=-1;
  project=agent=chat="";returnRoute="Agentes";returnProject=returnAgent=returnChat="";
  await Navigate("Agentes");PaintProfile();
  status.Text=$"Cópia de {DateLabel(S(result,"created"),true)} restaurada: {BackupContents(result)}. O estado anterior está em {S(result,"safety")}";
 }
}
