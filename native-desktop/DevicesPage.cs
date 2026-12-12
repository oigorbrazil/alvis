using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 async Task Devices()
 {
  var data=await api.Call("/api/agent-device",new{action="status"});bool linked=True(data,"linked"),online=True(data,"online");
  var badge=Pill(linked?online?"Conectado":"Vinculado · offline":"Não vinculado",linked&&online);badge.Margin=new Thickness(0,0,0,14);
  var body=Stack(badge,Label(linked?S(data,"label"):Environment.MachineName,18,true));var detail=Muted(linked?S(data,"email"):"Vincule o computador para acessar os projetos permitidos em outros dispositivos.",14);detail.Margin=new Thickness(0,8,0,18);body.Children.Add(detail);
  if(S(data,"offlineReason")!=""){var reason=Muted(S(data,"offlineReason"));reason.Margin=new Thickness(0,0,0,16);body.Children.Add(reason);}
  if(linked){body.Children.Add(Row(Button(True(data,"autostart")?"Desativar início automático":"Iniciar com Windows",async()=>{await api.Call("/api/agent-device",new{action="autostart",enabled=!True(data,"autostart")});await Devices();}),Button("Desvincular computador",async()=>{if(MessageBox.Show(this,"Desvincular este computador?","Dispositivos",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes){await api.Call("/api/agent-device",new{action="unlink"});await Devices();}})));}
  else body.Children.Add(ActionButton("Vincular computador","plus",()=>Form("Vincular computador",[new("origin","Endereço HTTPS do serviço"),new("label","Nome do computador",Environment.MachineName),new("code","Código de vinculação")],async values=>{values["action"]="pair";await api.Call("/api/agent-device",values);await Devices();}),true));
  var instructions=Stack(Label("Como conectar",16,true),Muted("Gere um código no serviço de dispositivos e informe o endereço do serviço ao vincular este computador."));((TextBlock)instructions.Children[1]).Margin=new Thickness(0,4,0,16);instructions.Children.Add(ItemDivider(WithIcon("laptop","Mantenha o computador ligado para executar os agentes.")));instructions.Children.Add(ItemDivider(WithIcon("folder","Libere as pastas nas configurações de cada projeto.")));instructions.Children.Add(ItemDivider(WithIcon("shield","As permissões de leitura e alterações são definidas por pasta.")));
  var card=Card(body,"Pane",20);card.Margin=new Thickness(0,0,0,16);SettingsPage("Dispositivos","Seu computador e os projetos que você escolheu compartilhar.",Stack(card,Card(instructions,"Surface",20)),IconButton("refresh","Atualizar dispositivos",Devices));
 }
}
