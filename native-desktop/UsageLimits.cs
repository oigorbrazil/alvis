using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Alvis.Native;
// Configurações → Uso e limites. What must hold with the app closed is kept by the service; the notice is this window's.
public partial class MainWindow
{
 // Logins: Claude and Codex always; Antigravity when the service reads its quota.
 static readonly string[] loginProviders=["claude","codex"];
 IEnumerable<string> QuotaProviders=>agentQuota?["providers"]?["agy"] is null?loginProviders:[..loginProviders,"agy"];
 StackPanel? quotaPanel;
 string QuotaAlert=>NotificationPreferences()["quotaAlert"]?.ToString()??"10";

 void FillQuotaPanel(StackPanel panel)
 {
  panel.Children.Clear();var columns=new UniformGrid{Columns=QuotaProviders.Count()};
  foreach(var name in QuotaProviders){
   var entry=agentQuota?["providers"]?[name];var title=WithIcon(ProviderIcon(name),ProviderName(name),Tone("Ink"));title.SetValue(MarginProperty,new Thickness(0,4,0,10));var column=Stack(title,QuotaWindows(entry));column.Margin=new Thickness(0,0,28,0);columns.Children.Add(column);
  }
  panel.Children.Add(columns);
 }
 async Task<UIElement> LimitOptions()
 {
  var limits=await Workspace("limits");
  quotaPanel=new StackPanel();FillQuotaPanel(quotaPanel);_ = RefreshAgentQuota();
  var check=ActionButton("Verificar novamente","refresh",()=>RefreshAgentQuota(true));check.Margin=new Thickness(0,16,0,8);
  var quota=Section("Cota restante","É a cota do seu login em cada CLI. Todos os agentes compartilham o mesmo uso.",Stack(quotaPanel,check));
  var low=SettingLine("Quando a cota estiver acabando","Vale para cada período do provedor, como as 5 horas e a semana.",
   SavedChoice("Avisar sobre a cota",[("","Não avisar"),("10","Avisar quando restar 10%"),("20","Avisar quando restar 20%"),("30","Avisar quando restar 30%")],QuotaAlert,value=>{SaveNotification("quotaAlert",value);return Task.CompletedTask;}),
   "Um aviso por período, com o aplicativo aberto. Fica guardado no sino. Som e silêncio seguem a seção Notificações.");
  var ended=SettingLine("Quando a cota acabar no meio de um pedido","Vale para as conversas e para o que roda com horário.",
   SavedChoice("Quando a cota acabar",[("ask","Perguntar antes de trocar"),("switch","Continuar com o outro provedor")],S(limits,"on_limit"),async value=>{await Workspace("limits",new{on_limit=value});}),
   "Ao continuar sozinho, o outro provedor recebe o pedido, o que já foi feito e a mesma permissão de arquivos, e gasta a cota dele. Se os dois acabarem, o pedido espera você.");
  var together=SettingLine("Leituras ao mesmo tempo","Quantos pedidos de somente leitura rodam juntos em cada projeto.",
   SavedChoice("Leituras ao mesmo tempo",[("1","Uma por vez"),("2","2 leituras"),("3","3 leituras"),("4","4 leituras"),("5","5 leituras"),("6","6 leituras")],S(limits,"parallel_reads"),async value=>{await Workspace("limits",new{parallel_reads=value});}),
   "Mais leituras juntas terminam antes, mas gastam a cota mais rápido. Pedidos que alteram arquivos sempre rodam sozinhos.");
  return Stack(quota,low,ended,together);
 }

 // Each period warns once and can warn again after it renews.
 List<Notice> LowQuota(JsonNode? quota)
 {
  var found=new List<Notice>();if(!double.TryParse(QuotaAlert,NumberStyles.Float,CultureInfo.InvariantCulture,out var limit))return found;
  var before=(NotificationPreferences()["quotaWarned"] as JsonArray)?.Select(item=>item?.ToString()??"").ToHashSet()??[];var warned=new HashSet<string>(before);
  foreach(var name in QuotaProviders)foreach(var window in Rows(quota?["providers"]?[name],"windows").Where(w=>S(w,"id")!="opus")){
   if(!double.TryParse(S(window,"remainingPercent"),NumberStyles.Float,CultureInfo.InvariantCulture,out var left))continue;
   var key=name+":"+S(window,"id");if(left>limit){warned.Remove(key);continue;}
   if(!warned.Add(key))continue;
   var renews=S(window,"resetsAt")==""?"":$" Renova em {DateLabel(S(window,"resetsAt"),true)}.";
   found.Add(new(key+":"+S(window,"resetsAt"),"quota",$"Cota do {ProviderName(name)} acabando",$"{S(window,"label")}: restam {Percent(window["remainingPercent"])}.{renews}",true,"",new(){["type"]="limits"}));
  }
  if(!warned.SetEquals(before))SaveNotification("quotaWarned",new JsonArray(warned.Select(key=>(JsonNode?)JsonValue.Create(key)).ToArray()));
  return found;
 }
 async Task WatchQuota()
 {
  // The queue needs fresh quota readings even if low-quota notifications are off.
  await RefreshAgentQuota();
  if(QuotaAlert=="")return;
  // While the person is here, the ring on the side already shows it; the notice waits until they leave.
  if(agentQuota is null||AtWindow)return;
  Tell(LowQuota(agentQuota));
 }
}
