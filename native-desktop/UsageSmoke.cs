using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
// The test of Uso e limites. The numbers are invented by the service of the test.
public partial class MainWindow
{
 async Task ExerciseUsage(Action<bool,string> check)
 {
  async Task Idle(){while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);if(lastActionError is not null)throw new IOException(lastActionError);}
  async Task Pick(string name,string value){var box=Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)==name);box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==value);await Idle();}
  async Task Press(string name){await InvokeNativeButton(Descendants<Button>(settingsDetail!).Last(b=>AutomationProperties.GetName(b)==name));await Idle();}
  string Text()=>settingsDetail is null?"":string.Join(" ",Descendants<TextBlock>(settingsDetail).Where(b=>b.IsVisible).Select(b=>b.Inlines.Count==0?b.Text:string.Concat(b.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text))));
  await api.Call("/api/native-test/computer",new{part="usage"});await OpenAppSettings("limits");await Idle();
  foreach(var part in new[]{"US$","12,84","23 conversas","Custo por dia","Totais","Lidos do cache","Detalhamento","3 pedidos do Codex terminaram sem informar tokens","Sem preço na tabela","Contagem desde","CPU","RAM"})check(Text().Contains(part),"Falta no uso: "+part);
  check(!Text().Contains("Quem usa a assinatura"),"A explicação das estimativas deve começar fechada.");
  var chart=Descendants<UsageChart>(settingsDetail!).Single();chart.PointAt(29);await Idle();check(Text().Contains("mensagens")&&AutomationProperties.GetItemStatus(chart).Contains("Claude US$"),"O gráfico não disse o que há no dia: "+AutomationProperties.GetItemStatus(chart));
  await Screenshot("--usage-screenshot");chart.PointAt(-1);
  check(Math.Abs(UsageChart.Step(.85)-.5)<1e-9&&Math.Abs(UsageChart.Step(40)-10)<1e-9&&UsageChart.Step(0)==1,"As linhas do gráfico devem ter números redondos.");
  await Press("Agente");check(Text().Contains("Agentes apagados"),"O uso de quem foi apagado sumiu.");await Press("Dia");await Press("Mostrar todos");check(Descendants<Button>(settingsDetail!).All(b=>AutomationProperties.GetName(b)!="Mostrar todos"),"Os dias não apareceram todos.");
  await Press("Modelo");await Pick("Medida do uso","tokens");check(Text().Contains("Tokens por dia")&&Text().Contains("dos tokens"),"A medida em tokens não apareceu.");await Screenshot("--usage-tokens-screenshot");await Pick("Medida do uso","cost");
  await Pick("Período do uso","365");check(Text().Contains("Custo por semana"),"Um ano deve ir por semanas.");await Pick("Período do uso","30");
  await Press("Sobre estas estimativas");check(Text().Contains("Quem usa a assinatura"),"A explicação das estimativas não abriu.");await Press("Sobre estas estimativas");
  await Press("Limites");check(Text().Contains("Cota restante")&&!Text().Contains("Detalhamento"),"Os limites não abriram.");await Press("Uso");check(Text().Contains("Detalhamento"),"O uso não voltou.");
  await api.Call("/api/native-test/computer",new{part="usage-none"});await Press("Atualizar uso");check(Text().Contains("Nada usado neste período"),"O período sem pedidos não foi explicado.");
  await api.Call("/api/native-test/computer",new{part="usage-end"});
 }
}
