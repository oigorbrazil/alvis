using System.IO;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ExerciseNotes()
 {
  if(S(await api.Call("/api/ping"),"nativeTestFixture")!="true")throw new IOException("O teste de notas exige o serviço isolado.");
  await ExerciseBrain();const string id="30-Projetos/decisoes-atlas.md";
  await InvokeNativeButton(noteRows[id]);await InvokeNativeButton(notesEdit!);
  if(!noteEditing||noteEditor is null)throw new IOException("O editor da nota não abriu.");
  noteEditor.Text+="\n\nAtualização do teste nativo.";await Screenshot("--notes-edit-screenshot");await InvokeNativeButton(notesSave!);
  if(noteEditing||!S(currentNote,"text").Contains("Atualização do teste nativo"))throw new IOException("A nota não foi salva na interface.");
  notesSearch!.Text="troca de provedor";await InvokeNativeButton(notesSearchButton!);if(noteRows.Count!=1)throw new IOException("A busca de notas não filtrou a lista.");
  notesSearch!.Text="";await InvokeNativeButton(notesSearchButton!);await InvokeNativeButton(notesNext!);if(notesPage!=1||noteRows.Count!=1)throw new IOException("A paginação de notas falhou.");
  await InvokeNativeButton(noteGroups["30-Projetos"]);if(notesPage!=0||noteRows.Count!=2)throw new IOException("A seção de notas não filtrou a lista.");
  await InvokeNativeButton(noteRows[id]);
  await InvokeNativeButton(notesEdit!);noteEditor!.Text+="\nRascunho em conflito.";
  await api.Call("/api/native-test/note-conflict",new{id});bool rejected=false;
  try{await InvokeNativeButton(notesSave!);}catch(IOException){rejected=true;}
  if(!rejected||!NoteDirty||!noteEditor.Text.Contains("Rascunho em conflito"))throw new IOException("O conflito de edição não preservou o rascunho.");
  noteEditing=false;currentNote=await Library(new{kind="notes",action="read",id});lastActionError=null;status.Text="";RenderNote();
 }
}
