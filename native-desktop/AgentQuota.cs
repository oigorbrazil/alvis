using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 JsonNode? agentQuota;
 Button? agentQuotaButton;
 bool quotaBusy;
 string quotaDetailsProvider="";
 DateTimeOffset nextQuotaCheck=DateTimeOffset.MinValue;
 string SelectedQuotaProvider()=>S(Rows(projectData,"profiles").FirstOrDefault(p=>S(p,"id")==((provider?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??agent)),"provider");
 static string Percent(JsonNode? value)=>double.TryParse(value?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var n)?n.ToString("0.#",CultureInfo.GetCultureInfo("pt-BR"))+"%":"indisponível";
 void UpdateQuotaButton()
 {
  UpdateQuotaRail();
  if(agentQuotaButton is null)return;
  var name=SelectedQuotaProvider();var entry=agentQuota?["providers"]?[name];var title=(name=="claude"?"Claude":"Codex")+" · "+(entry?["remainingPercent"] is not null?Percent(entry["remainingPercent"])+" restante":quotaBusy?"consultando cota…":"cota indisponível");
  agentQuotaButton.Content=Muted(title,11.5);agentQuotaButton.ToolTip="Cota do login no CLI, compartilhada pelos agentes. Clique para ver os limites e a renovação.";System.Windows.Automation.AutomationProperties.SetName(agentQuotaButton,title);
 }
 async Task RefreshAgentQuota(bool force=false)
 {
  if(quotaBusy||!force&&DateTimeOffset.UtcNow<nextQuotaCheck)return;
  quotaBusy=true;UpdateQuotaButton();
  try{agentQuota=await api.Call("/api/agent-usage");nextQuotaCheck=DateTimeOffset.UtcNow.AddMinutes(5);}
  catch{agentQuota=null;nextQuotaCheck=DateTimeOffset.UtcNow.AddMinutes(1);}
  finally{quotaBusy=false;UpdateQuotaButton();if(agentSettingsOpen&&settingsSection=="usage")RenderAgentUsage();}
 }
 Task AgentUsageSettings(){RenderAgentUsage();_ = RefreshAgentQuota();return Task.CompletedTask;}
 void RenderAgentUsage()
 {
  var name=quotaDetailsProvider==""?S(agentDraft?.Original,"provider"):quotaDetailsProvider;var entry=agentQuota?["providers"]?[name];var body=new StackPanel();
  var scope=Muted("Cota da conta "+(name=="claude"?"Claude":"Codex")+" no CLI. Todos os agentes desse login compartilham o uso. Não é a janela de contexto do chat.",12);scope.Margin=new Thickness(0,0,0,16);body.Children.Add(scope);
  var windows=Rows(entry,"windows").ToList();
  foreach(var window in windows){var remaining=window["remainingPercent"];var line=Stack(Label(S(window,"label"),14,true),Label(remaining is null?"Sem leitura atual":Percent(remaining)+" restante",17,true));if(remaining is not null&&double.TryParse(remaining.ToString(),CultureInfo.InvariantCulture,out var value))line.Children.Add(new ProgressBar{Maximum=100,Value=value,Height=5,Margin=new Thickness(0,10,0,8),Foreground=Tone("Primary"),Background=Tone("Edge")});if(S(window,"resetsAt")!="")line.Children.Add(Muted("Renova em "+DateLabel(S(window,"resetsAt"),true),11));body.Children.Add(ItemDivider(line));}
  if(S(entry,"state")!="ok")body.Children.Add(Muted(quotaBusy?"Consultando o provedor…":S(entry,"message")==""?"A leitura de cota ainda não está disponível.":S(entry,"message"),12));
  if(S(entry,"observedAt")!="")body.Children.Add(Muted("Última leitura: "+DateLabel(S(entry,"observedAt"),true),11));
  body.Children.Add(Muted("A consulta respeita o intervalo e os limites do provedor.",11));
  ShowSettingsContent("Uso restante","Limites informados pelo provedor.",body,ActionButton("Verificar novamente","refresh",async()=>await RefreshAgentQuota(true)));
 }
}
