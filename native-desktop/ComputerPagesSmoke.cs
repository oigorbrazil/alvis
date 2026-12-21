using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // The activity of Conta, the room in Armazenamento and the programs of the providers. The year, the old copies and the
 // versions are invented by the test: nothing of this computer is measured, cleared or updated.
 async Task ExerciseComputerPages()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  static string Seen(DependencyObject? view)=>view is null?"":string.Join(" ",Descendants<TextBlock>(view).Where(b=>b.IsVisible).Select(b=>b.Text));
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<480&&!ready();i++)await Task.Delay(25);if(!ready())throw new IOException(message+" | "+lastActionError+" | "+storageProblem+" | "+Seen(settingsDetail));await Settle();}
  Button? Named(string name)=>settingsDetail is null?null:Descendants<Button>(settingsDetail).FirstOrDefault(b=>b.IsEnabled&&AutomationProperties.GetName(b)==name);
  async Task Press(string name){await Until(()=>operations==0&&Named(name) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name)!);await Until(()=>operations==0,"A ação não terminou: "+name);}
  Task Stage(string part)=>api.Call("/api/native-test/computer",new{part});

  Check(Compact(999)=="999"&&Compact(1500)=="1,5 mil"&&Compact(421073)=="421 mil"&&Compact(999_600)=="1 mi"&&Compact(2_340_000)=="2,3 mi","Os números resumidos saíram errados.");

  // Conta: what this test really asked, then a whole year.
  await OpenAppSettings("accounts");await Until(()=>Seen(settingsDetail).Contains("Atividade neste computador"),"A atividade não apareceu.");
  Check(Amount(activity?["requests"])>0&&Amount(activity?["streak"]?["days"])==1,"Os pedidos deste teste não foram contados: "+activity?.ToJsonString());
  await Stage("year");await Press("Atualizar conta");await Until(()=>Seen(settingsDetail).Contains("1,2 mi"),"O ano não chegou.");
  foreach(var part in new[]{"Dia de pico","Mensagens","Sequência atual","12 dias","Maior sequência","30 dias","Resumo","Codex · 75%","quinta-feira","mais de US$ 3,40","Agentes mais ativos","Uso por modelo"})Check(Seen(settingsDetail).Contains(part),"Falta na conta: "+part);
  var map=Descendants<ActivityMap>(settingsDetail!).Single();var today=ActivityToday(activity!);string rest="dias ativos no último ano";
  // A real pointer over the map shows a day instead of the annual count.
  map.PointAt(null);Check(Seen(settingsDetail).Contains(rest),"Falta o total de dias ativos.");
  Check(map.Level(today)>0&&map.Level(today.AddDays(-12))==0&&Enumerable.Range(0,365).Select(n=>map.Level(today.AddDays(-n))).Distinct().Count()==ActivityMap.Levels+1,"O mapa não usa todos os níveis.");
  map.PointAt(today);await Settle();Check(Seen(settingsDetail).Contains(" · 5 mensagens · "),"O dia apontado não foi explicado.");map.PointAt(null);await Settle();Check(Seen(settingsDetail).Contains(rest),"O total não voltou.");
  await Screenshot("--year-screenshot");var view=(ScrollViewer)settingsDetail!.Content;view.ScrollToBottom();await Settle();await Screenshot("--year-end-screenshot");
  bool shared=false;shareOpened=window=>{shareOpened=null;shared=Descendants<Image>(window).Any(i=>i.Source is System.Windows.Media.Imaging.BitmapSource{PixelWidth:1120,PixelHeight:>300});if(Array.IndexOf(args,"--share-screenshot") is >=0 and var at)SavePicture((System.Windows.Media.Imaging.BitmapSource)Descendants<Image>(window).First().Source,args[at+1]);window.Close();};
  await Press("Compartilhar");Check(shared,"A imagem da atividade não foi feita.");

  // Armazenamento: what fills it, and a clearing that only goes on with a yes.
  await Stage("copies");storage=null;await OpenAppSettings("storage");await Until(()=>storage is not null&&!storageMeasuring,"A medição não terminou.");
  foreach(var part in new[]{"Alvis em","livres neste disco","Agentes e conversas","Cópias antigas","Maiores conversas","Versões antigas do aplicativo","Cópias antigas da skill","Dá para liberar"})Check(Seen(settingsDetail).Contains(part),"Falta no armazenamento: "+part);
  Check(Seen(settingsDetail).IndexOf("Limpar",StringComparison.Ordinal)<Seen(settingsDetail).IndexOf("Maiores conversas",StringComparison.Ordinal),"As cópias são quase tudo e a limpeza não veio primeiro.");
  await Screenshot("--storage-screenshot");((ScrollViewer)settingsDetail!.Content).ScrollToBottom();await Settle();await Screenshot("--storage-end-screenshot");
  string asked="";bool answer=false;storageConfirm=question=>{asked=question;return answer;};
  try{
   await Press("Limpar: Versões antigas do aplicativo");Check(asked.Contains("Não dá para desfazer")&&Rows(storage,"clean").Any(c=>S(c,"id")=="releases"),"A limpeza não esperou a confirmação.");
   answer=true;await Press("Limpar: Versões antigas do aplicativo");await Until(()=>!Seen(settingsDetail).Contains("Versões antigas do aplicativo"),"As versões antigas continuaram.");Check(status.Text.EndsWith("liberados."),"A limpeza não foi avisada: "+status.Text);
   Check(Named("Limpar: Cópias antigas da skill") is not null,"A limpeza levou mais do que o pedido.");
  }finally{storageConfirm=null;}
  string place=agent;await Press("Medir de novo");await Until(()=>!storageMeasuring,"A segunda medição não terminou.");
  var top=Rows(storage,"chats").First();await Press("Abrir a conversa "+S(top,"title"));await Until(()=>route=="Agentes"&&chat==S(top,"id"),"A maior conversa não abriu.");

  // Provedores de IA: who new agents start with and an update that only happens on a click.
  await OpenAppSettings("providers");await Until(()=>Seen(settingsDetail).Contains("Atualização disponível"),"A versão nova não foi oferecida.");
  Check(!Seen(settingsDetail).Contains("Atualizar todos"),"Só um provedor tem versão nova.");
  var choice=Descendants<ComboBox>(settingsDetail!).Single(b=>AutomationProperties.GetName(b)=="Provedor padrão");
  foreach(var wanted in new[]{"claude","codex"}){choice.SelectedItem=choice.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==wanted);await Until(()=>operations==0&&S(catalog,"newProvider")==wanted,"O provedor padrão não foi salvo.");Check(NewAgentStart().Provider==wanted,"O novo agente não começa com o provedor padrão.");}
  await Screenshot("--providers-screenshot");await Press("Claude");await Until(()=>Seen(settingsDetail).Contains("Versão 2.1.325 · 2.1.353 disponível"),"A versão do programa não apareceu.");await Screenshot("--provider-update-screenshot");
  await Press("Atualizar o Claude Code");await Until(()=>Seen(settingsDetail).Contains("Versão 2.1.353 · é a mais recente"),"A atualização não terminou.");Check(status.Text.Contains("2.1.353"),"A atualização não foi avisada: "+status.Text);
  await Stage("end");await CloseAppSettings();if(agent!=place&&place!="")await OpenAgent(Rows(catalog,"bots").First(b=>S(b,"id")==place));
 }
}
