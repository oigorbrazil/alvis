using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ExerciseTrash()
 {
  var own=profilePhotos;profilePhotos=Path.Combine(Path.GetTempPath(),"alvis-photos-"+Guid.NewGuid().ToString("N"));var home=workspace;
  bool Listed(string id)=>Rows(catalog,"bots").Any(b=>S(b,"id")==id);
  async Task<string> NewAgent(string name)=>S(await Workspace("add-agent",new{name,provider="claude",request=Guid.NewGuid().ToString(),path=""}),"id");
  try{
   Directory.CreateDirectory(profilePhotos);
   // An open agent: its screen closes, undo brings it back.
   var spare=await NewAgent("Agente descartável");await Agents();await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==spare));
   AgentMenu(Rows(catalog,"bots").Single(b=>S(b,"id")==spare)).Items.OfType<MenuItem>().Single(i=>i.Header.ToString()=="Excluir agente").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
   for(int i=0;i<100&&(undoButton is null||operations>0);i++)await Task.Delay(50);
   if(undoButton is null||messages is null||agent==spare||Listed(spare)||places.Any(p=>p.Agent==spare))throw new IOException("Excluir o agente não o tirou da tela: "+lastActionError);
   await Screenshot("--undo-screenshot");
   await InvokeNativeButton(undoButton);if(!Listed(spare)||undoBar.IsVisible)throw new IOException("Desfazer não devolveu o agente.");
   // Deleting another agent keeps the open conversation.
   var other=Rows(catalog,"bots").First(b=>S(b,"id")!=spare&&S(b,"latest_chat")!="");await OpenAgent(other);var kept=chat;var keptProject=project;prompt!.Text="Rascunho durante a exclusão";
   await DeleteAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==spare));
   if(chat!=kept||prompt.Text!="Rascunho durante a exclusão"||Listed(spare))throw new IOException("Excluir outro agente afetou a conversa aberta.");prompt.Clear();
   // A profile whose agents move, with its photo, and back again.
   workspace=S(await Workspace("add-workspace",new{name="Perfil descartável"}),"id");var profile=workspace;var moving=await NewAgent("Agente que muda");await Agents();
   File.WriteAllText(PhotoPath(profile),"foto");await TrashProfile(home);
   if(workspace!=home||!Listed(moving)||File.Exists(PhotoPath(profile))||Rows(catalog,"workspaces").Any(w=>S(w,"id")==profile))throw new IOException("Excluir o perfil não moveu o agente.");
   await InvokeNativeButton(undoButton!);
   if(workspace!=profile||!Listed(moving)||!File.Exists(PhotoPath(profile)))throw new IOException("Desfazer não devolveu o perfil com o agente e a foto.");
   await TrashProfile("");if(workspace==profile||Listed(moving))throw new IOException("O perfil não foi para a Lixeira.");
   await OpenAppSettings("trash");await Workspace("trash-chat",new{chat=kept,workspace=home,project=keptProject});await OpenAppSettings("trash");await Screenshot("--trash-screenshot");
   await SettingsButtonNamed("Restaurar "+S(Rows(await Workspace("trash"),"items").Single(i=>S(i,"kind")=="chat"),"name"));
   await SettingsButtonNamed("Restaurar Agente descartável");if(!Rows((await Workspace("trash")),"items").All(i=>S(i,"id")==profile))throw new IOException("Restaurar pela Lixeira falhou.");
   await Purge(profile);if(Rows(await Workspace("trash"),"items").Any()||Directory.GetFiles(profilePhotos).Length>0)throw new IOException("A exclusão definitiva deixou restos.");
   await CloseAppSettings();workspace=home;await Agents();await DeleteAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==spare));await Workspace("purge",new{id=spare});HideUndo();
  }finally{profilePhotos=own;if(workspace!=home){workspace=home;await Agents();}}
 }
}
