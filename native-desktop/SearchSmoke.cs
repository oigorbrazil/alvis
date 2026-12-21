using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // Uses a stand-in for the clipboard: the one of the computer stays as it was.
 async Task ExerciseAttachments()
 {
  async Task Quiet(){await Task.Delay(60);for(int i=0;i<150&&operations>0;i++)await Task.Delay(20);}
  static void Refused(string? error,string part){if(error?.Contains(part)!=true)throw new IOException("A recusa esperada ("+part+") não apareceu: "+error);}
  await NewAgentChat();var fresh=DraftKey;prompt!.Text="Veja a imagem";
  var pixels=new byte[320*180*4];for(int i=0;i<pixels.Length;i+=4){pixels[i]=(byte)(i/900%255);pixels[i+1]=120;pixels[i+2]=210;}
  var copied=new DataObject();copied.SetImage(BitmapSource.Create(320,180,96,96,PixelFormats.Bgra32,null,pixels,320*4));
  var clipboard=readClipboard;var folder=Directory.CreateTempSubdirectory("alvis-test-");
  try{
   readClipboard=()=>copied;ApplicationCommands.Paste.Execute(null,prompt);await Quiet();
   if(lastActionError is not null||selectedAttachments.Count!=1||!attachmentPictures.ContainsKey(S(selectedAttachments[0],"id")))throw new IOException("A imagem colada não virou anexo: "+lastActionError);
   if(chat==""||prompt.Text!="Veja a imagem"||drafts.ContainsKey(fresh))throw new IOException("Colar em uma conversa nova perdeu o rascunho ou o deixou para a próxima.");
   var cells=new DataObject();cells.SetText("Texto copiado");cells.SetImage((BitmapSource)copied.GetImage());if(OffersAttachment(cells))throw new IOException("Texto copiado com imagem deve continuar texto.");
   string Make(string name,string text="conteúdo"){var path=Path.Combine(folder.FullName,name);File.WriteAllText(path,text);return path;}
   var good=Make("relatório de vendas.md");
   await Run(()=>AttachPaths([good,Make("programa.exe")]));Refused(lastActionError,"programa.exe");
   await Run(()=>AttachPaths([folder.FullName]));Refused(lastActionError,"é uma pasta");
   if(selectedAttachments.Count!=1)throw new IOException("Um conjunto recusado deixou anexos para trás.");
   var dropped=new DataObject(DataFormats.FileDrop,new[]{good});await Run(()=>AttachData(dropped));
   if(selectedAttachments.Count!=2||S(selectedAttachments[1],"name")!="relatório de vendas.md")throw new IOException("O arquivo solto na conversa não foi anexado: "+lastActionError);
   await Run(()=>AttachPaths([good,good,good,good]));Refused(lastActionError,"até 5 anexos");
   if(!messages!.AllowDrop||!prompt.AllowDrop)throw new IOException("A conversa não aceita arquivos arrastados.");
   status.Text="";await Screenshot("--attachments-screenshot");
   foreach(var name in new[]{"relatório de vendas.md",S(selectedAttachments[0],"name")})await InvokeNativeButton(Descendants<Button>(attachmentChips!).Single(b=>AutomationProperties.GetName(b)=="Remover anexo "+name));
   if(selectedAttachments.Count!=0)throw new IOException("Remover não tirou os anexos.");
   prompt.Clear();await NewAgentChat();if(prompt!.Text!=""||selectedAttachments.Count!=0)throw new IOException("O rascunho anterior voltou em uma conversa nova.");
   await AttachData(copied);if(selectedAttachments.Count!=1)throw new IOException("Colar não anexou o arquivo à conversa nova.");
   prompt.Clear();selectedAttachments.Clear();UpdateAttachmentChips();status.Text="";
  }finally{readClipboard=clipboard;folder.Delete(true);}
 }
 async Task ExerciseSearch()
 {
  async Task Look(string words){searchInput!.Text=words;searchPause.Stop();await FindEverywhere();}
  Finding Find(string group,string part)=>findings.Select(f=>f.Item).FirstOrDefault(f=>f.Group==group&&(f.Title+f.Snippet).Contains(part))??throw new IOException($"A busca não trouxe “{part}” em {group}: "+string.Join(" | ",findings.Select(f=>f.Item.Group+": "+f.Item.Title)));
  void Press(Key key)=>searchInput!.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(searchInput)!,0,key){RoutedEvent=Keyboard.PreviewKeyDownEvent});
  async Task Opened(){await Task.Delay(60);for(int i=0;i<200&&operations>0;i++)await Task.Delay(20);if(SearchOpen||lastActionError is not null)throw new IOException("O resultado da busca não abriu: "+lastActionError);}
  var home=workspace;OpenSearch();await FindEverywhere();
  if(findings.Count==0||findings.Any(f=>f.Item.Group!="Histórico recente"))throw new IOException("A busca vazia deve mostrar as conversas recentes.");
  Press(Key.Escape);if(SearchOpen)throw new IOException("Esc não fechou a busca.");
  OpenSearch();await Look("zzz nada");if(findings.Count!=0||!searchNote!.Text.StartsWith("Nada encontrado"))throw new IOException("A busca sem resultado não explicou.");
  await Look("notificacoes");Find("Configurações","Notificações");
  await Look("PROXIMAS");Find("Notas","Próximas entregas");
  await Look("native");Find("Agentes","Native test agent");var hit=Find("Histórico","Native context marker");
  if(hit.Snippet!=""||Find("Histórico","Continue in a second chat").Snippet=="")throw new IOException("O resultado não mostrou o trecho da conversa: "+string.Join(" / ",findings.Select(f=>f.Item.Group+"·"+f.Item.Title+"·"+f.Item.Snippet)));
  await Screenshot("--search-screenshot");
  int first=searchPick;Press(Key.Down);if(searchPick!=first+1)throw new IOException("A seta não escolheu o próximo resultado.");
  PickFinding(findings.FindIndex(f=>f.Item==hit));
  // Enter needs the keyboard, which Windows may have given to another window while the tests run.
  if(searchInput!.IsKeyboardFocused)Press(Key.Enter);else await OpenPicked();
  await Opened();
  if(route!="Agentes"||!turnCards.Any())throw new IOException("A conversa encontrada não abriu.");
  // Another profile: the result says so and opening it switches.
  var other=S(await Workspace("add-workspace",new{name="Perfil vizinho"}),"id");
  await Workspace("add-agent",new{workspace=other,name="Agente vizinho",provider="claude",request=Guid.NewGuid().ToString(),path=""});
  OpenSearch();await Look("vizinho");var near=Find("Agentes","Agente vizinho");if(!near.Detail.Contains("Perfil vizinho"))throw new IOException("O resultado de outro perfil não informou o perfil.");
  await OpenFinding(near);await Opened();if(workspace!=other||S(Rows(projectData,"profiles").First(p=>S(p,"id")==agent),"name")!="Agente vizinho")throw new IOException("Abrir um agente de outro perfil não trocou o perfil.");
  OpenSearch();await Look("proximas");await OpenFinding(Find("Notas","Próximas entregas"));await Opened();if(route!="Second Brain"||S(currentNote,"title")!="Próximas entregas")throw new IOException("A nota encontrada não abriu.");
  OpenSearch();await Look("lixeira");await OpenFinding(Find("Configurações","Lixeira"));await Opened();if(route!="Configurações"||settingsSection!="trash")throw new IOException("A seção encontrada não abriu.");
  await CloseAppSettings();workspace=home;await Navigate("Agentes");await Workspace("trash-workspace",new{workspace=other});await Workspace("purge",new{id=other});await Agents();
 }
}
