using System.IO;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ReferencePreview()
 {
  var fixture=await api.Call("/api/ping");
  if(S(fixture,"nativeTestFixture")!="true")throw new IOException("A prévia de referência exige dados isolados.");
  var created=await Workspace("add-workspace",new{name="Estúdio Atlas"});workspace=S(created,"id");
  string first="";
  foreach(var (name,providerName) in new[]{("Revisão de código","codex"),("Documentação","claude"),("Pesquisa","claude"),("Planejamento","claude"),("Publicação","codex"),("Qualidade","codex")}) {
   var agentResult=await Workspace("add-agent",new{name,provider=providerName,request=Guid.NewGuid().ToString(),path=S(fixture,"nativeTestProject")});
   project=S(agentResult,"project");if(first=="")first=S(agentResult,"id");
  }
  await ExerciseEmptyTasks();await Agents();await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==first));
  prompt!.Text="Revise a versão antes da entrega.";await Send();await WaitForFakeTurn();
  await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  await Screenshot("--chat-screenshot");
  if(rail?.ActualWidth!=56||chatGrid?.ColumnDefinitions[0].ActualWidth!=288||messages?.MaxWidth!=732)
   throw new IOException("A navegação, a lista de agentes ou o rodapé da conversa mudou de estrutura.");
  if(prompt.FontSize!=14||send?.Height!=28)
   throw new IOException("Tamanho inesperado no campo de mensagem ou no botão de envio.");
  await Agents();
  var family=new System.Windows.Media.Typeface(FontFamily,System.Windows.FontStyles.Normal,System.Windows.FontWeights.Normal,System.Windows.FontStretches.Normal);
  if(!family.TryGetGlyphTypeface(out var glyph)||!glyph.FamilyNames.Values.Any(name=>name.Contains("Inter")))throw new IOException("A fonte Inter não foi carregada na interface nativa. Fonte: "+FontFamily.Source+"; recursos: "+string.Join(", ",System.Windows.Media.Fonts.GetFontFamilies(new Uri("pack://application:,,,/Fonts/")).Select(f=>f.Source)));
 }
}
