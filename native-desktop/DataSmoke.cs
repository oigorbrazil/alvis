using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // The file dialogs and the confirmation belong to Windows; everything after them runs here for real.
 async Task ExerciseData()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  bool Says(string text)=>Descendants<TextBlock>(root).Any(t=>t.Text.Contains(text));
  var file=behaviorFile;var saved=behavior;string owner=agent,talk=chat;
  var folder=Path.Combine(Path.GetTempPath(),"alvis-data-"+Guid.NewGuid().ToString("N"));behaviorFile=Path.Combine(folder,"behavior.json");behavior=new();
  try{
   Directory.CreateDirectory(folder);var copy=Path.Combine(folder,"copia.zip");await OpenAppSettings("data");await Idle();
   Check(Says("Você ainda não fez nenhuma cópia"),"A seção Dados não explicou que falta uma cópia.");
   await SaveBackup(copy);await Idle();Check(File.Exists(copy)&&Says("Última cópia:")&&status.Text.StartsWith("Cópia pronta:"),"A cópia de segurança não ficou pronta: "+status.Text);
   status.Text="";await Screenshot("--data-screenshot");
   var term=Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)=="Prazo da Lixeira");term.SelectedItem=term.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()=="0");await Idle();
   Check(lastActionError is null&&TrashTime=="até você apagar","O prazo da Lixeira não mudou: "+lastActionError);
   await OpenAppSettings("trash");await Idle();Check(Says("Nada é apagado sozinho."),"A Lixeira não mostrou o prazo novo.");
   var late=S(await Workspace("add-agent",new{name="Criado depois da cópia",provider="codex",request=Guid.NewGuid().ToString(),path=""}),"id");
   await RestoreBackup(copy);await Idle();
   Check(route=="Agentes"&&messages is not null&&agent!=late&&!Rows(catalog,"bots").Any(b=>S(b,"id")==late)&&Rows(catalog,"bots").Any(b=>S(b,"id")==owner)&&TrashDays==30,"A cópia não trouxe de volta o estado guardado.");
   Check(status.Text.Contains("restaurada")&&File.Exists(status.Text[(status.Text.IndexOf("está em ")+8)..]),"O estado anterior não foi guardado: "+status.Text);
   status.Text="";bool refused=false;File.WriteAllText(copy,"nada");try{await RestoreBackup(copy);}catch(IOException e){refused=e.Message.Contains("não é uma cópia");}Check(refused,"Um arquivo errado foi aceito como cópia.");status.Text="";
  }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);behaviorFile=file;behavior=saved;}
  project=S(Rows(catalog,"bots").Single(b=>S(b,"id")==owner),"project_id");projectData=await Workspace("project");await ShowConversation(owner,talk);
 }
}
