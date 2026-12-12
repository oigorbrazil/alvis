using System.IO;

namespace OpusAgent.Native;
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
  await Agents();await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==first));
  prompt!.Text="Revise a versão antes da entrega.";await Send();await WaitForFakeTurn();await Agents();
  var family=new System.Windows.Media.Typeface(FontFamily,System.Windows.FontStyles.Normal,System.Windows.FontWeights.Normal,System.Windows.FontStretches.Normal);
  if(!family.TryGetGlyphTypeface(out var glyph)||!glyph.FamilyNames.Values.Any(name=>name.Contains("Inter")))throw new IOException("A fonte Inter não foi carregada na interface nativa. Fonte: "+FontFamily.Source+"; recursos: "+string.Join(", ",System.Windows.Media.Fonts.GetFontFamilies(new Uri("pack://application:,,,/Fonts/")).Select(f=>f.Source)));
 }
}
