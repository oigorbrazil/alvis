using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 IEnumerable<Button> ChatButtons()=>chatTabs!.Children.OfType<Grid>().Select(row=>(Button)row.Children[0]);
 async Task ExerciseChats()
 {
  string Title(Button row)=>row.ToolTip?.ToString()??"";
  async Task Choose(string id,string action)
  {
   ChatMenu(Rows(projectData,"chats").Single(c=>S(c,"id")==id)).Items.OfType<MenuItem>().Single(i=>i.Header.ToString()==action).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
   await Task.Delay(50);for(int i=0;i<150&&operations>0;i++)await Task.Delay(20);if(operations>0||lastActionError is not null)throw new IOException(action+" não concluiu: "+lastActionError);
  }
  bool Archived(string id)=>Rows(projectData,"chats").Any(c=>S(c,"id")==id&&True(c,"archived"));
  var kept=chat;prompt!.Text="Rascunho ao organizar";var others=AgentChats(false).Where(c=>S(c,"id")!=kept).Select(c=>S(c,"id")).ToList();var (pinned,archived,deleted)=(others[^1],others[0],others[1]);
  await Workspace("rename-chat",new{chat=pinned,title="Plano da versão nova"});await Workspace("rename-chat",new{chat=archived,title="Ideias antigas"});await ReloadChats();
  await Choose(pinned,"Fixar no topo");if(Title(ChatButtons().First())!="Plano da versão nova")throw new IOException("A conversa fixada não foi para o topo.");
  int before=ChatButtons().Count();await Choose(archived,"Arquivar");
  if(!Archived(archived)||ChatButtons().Count()!=before-1||undoButton is null)throw new IOException("A conversa arquivada continuou na lista.");
  await Choose(deleted,"Excluir conversa");if(Rows(projectData,"chats").Any(c=>S(c,"id")==deleted))throw new IOException("A conversa excluída continuou na lista.");
  await InvokeNativeButton(undoButton!);if(!Rows(projectData,"chats").Any(c=>S(c,"id")==deleted))throw new IOException("Desfazer não devolveu a conversa.");
  if(chat!=kept||prompt.Text!="Rascunho ao organizar")throw new IOException("Organizar outra conversa afetou a que estava aberta.");
  await InvokeNativeButton(chatTabs!.Children.OfType<Button>().Single());if(Title(ChatButtons().Last())!="Ideias antigas")throw new IOException("A lista de arquivadas não abriu.");
  agentRosterOpen=true;ArrangeChat();chatRail!.ScrollToEnd();await Screenshot("--archived-screenshot");chatRail.ScrollToTop();
  // The open conversation: another takes its place, and undo opens it again with its draft.
  await Choose(kept,"Excluir conversa");if(chat==kept||chat==archived||places.Any(p=>p.Chat==kept))throw new IOException("Excluir a conversa aberta não abriu outra.");
  await InvokeNativeButton(undoButton!);if(chat!=kept||prompt!.Text!="Rascunho ao organizar")throw new IOException("Desfazer não reabriu a conversa com o rascunho.");
  await Choose(archived,"Desarquivar");if(Archived(archived))throw new IOException("A conversa não saiu das arquivadas.");
  prompt.Clear();archivedOpen=false;UpdateChatTabs();
 }
}
