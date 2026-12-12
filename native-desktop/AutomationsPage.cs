using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 async Task Automations()
 {
  var data=await api.Call("/api/automations");bool running=True(data,"running");
  var scheduler=new DockPanel();var toggle=ActionButton(running?"Desligar":"Ligar agendador",running?"stop":"play",async()=>{await api.Call("/api/automations",new{action=running?"stop-scheduler":"start-scheduler"});await Automations();});DockPanel.SetDock(toggle,Dock.Right);scheduler.Children.Add(toggle);var state=Pill(running?"Agendador em execução":"Agendador desligado",running);state.Margin=new Thickness(0,0,0,8);scheduler.Children.Add(Stack(state,Muted("Os horários são executados neste computador enquanto o agendador estiver ligado.")));
  var schedulerCard=Card(scheduler,"Pane",18);schedulerCard.Margin=new Thickness(0,0,0,18);var content=Stack(schedulerCard);
  foreach(var item in Rows(data,"automations")) {
   string id=S(item,"id");bool enabled=True(item,"enabled");var title=new DockPanel();var badge=Pill(enabled?"Ativa":"Pausada",enabled);DockPanel.SetDock(badge,Dock.Right);title.Children.Add(badge);title.Children.Add(Label(S(item,"name"),16,true));
   var prompt=Muted(S(item,"prompt"),14);prompt.MaxHeight=66;prompt.Margin=new Thickness(0,12,0,12);prompt.LineHeight=22;
   var cron=S(item,"cron");var daily=Regex.Match(cron,@"^(\d+) (\d+) \* \* \*$");var schedule=daily.Success?$"Todos os dias às {daily.Groups[2].Value.PadLeft(2,'0')}:{daily.Groups[1].Value.PadLeft(2,'0')}":"Agenda personalizada · "+cron;
   var check=S(item,"check_mode") switch{"git_changes"=>"Somente se o Git mudou","script"=>"Script local: "+S(item,"check_script"),_=>"Sempre executar"};
   var details=Muted((S(item,"agent")=="claude"?"Claude":"Codex")+" · "+schedule+" · "+(S(item,"mode")=="write"?"Pode alterar arquivos":"Somente leitura")+"\n"+check,12);details.Margin=new Thickness(0,0,0,16);
   var run=ActionButton("Executar agora","play",async()=>{await api.Call("/api/automations",new{action="run",id});await Automations();});run.IsEnabled=running;
   var actions=Row(run,ActionButton("Editar","pencil",()=>AutomationForm(item)),Button(enabled?"Pausar":"Ativar",async()=>{await api.Call("/api/automations",new{action="edit",id,data=new{enabled=!enabled}});await Automations();}),ActionButton("Histórico","clock",async()=>{var history=await api.Call("/api/automations",new{action="runs",id});var rows=Rows(history,"runs").ToList();ReadDocument("Histórico de execuções",rows.Count==0?"Nenhuma execução registrada.":string.Join("\n\n",rows.Select(r=>"## "+DateLabel(S(r,"created"),true)+" · "+StateName(S(r,"status"))+"\n\n"+S(r,"detail")+"\n\n"+S(r,"result"))));}),IconButton("trash","Excluir automação",async()=>{if(MessageBox.Show(this,"Excluir esta automação?","Excluir automação",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes){await api.Call("/api/automations",new{action="remove",id});await Automations();}}));
   var card=Card(Stack(title,prompt,details,actions),"Surface",20);card.Margin=new Thickness(0,0,0,12);content.Children.Add(card);
  }
  if(!Rows(data,"automations").Any())content.Children.Add(Card(EmptyPanel("zap","Crie sua primeira automação","Defina o pedido, as pastas e o horário. O agente executa e mantém um histórico para você consultar.",ActionButton("Criar automação","plus",()=>AutomationForm(null),true))));
  SettingsPage("Automações","Pedidos recorrentes, com horário e histórico.",content,ActionButton("Nova automação","plus",()=>AutomationForm(null),true));
 }
}
