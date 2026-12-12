using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 async Task AppPreferenceContent(string section)
 {
  var item=appSettingsSections.Single(x=>x.Id==section);var body=new StackPanel();
  if(section=="appearance"){
   var choices=new StackPanel();foreach(var (name,mode,detail) in new[]{("Claro","light","Superfícies claras em tons quentes."),("Escuro","dark","Superfícies escuras para ambientes com menos luz."),("Acompanhar Windows","system","Usa a preferência de aparência deste computador.")}){
    var radio=new RadioButton{Content=Stack(Label(name,15,true),Muted(detail,12)),Foreground=Tone("Ink"),IsChecked=NativeTheme.Mode==mode,GroupName="appearance",Margin=new Thickness(0,0,0,18)};
    System.Windows.Automation.AutomationProperties.SetName(radio,name);
    radio.Checked+=async(_,_)=>await Run(async()=>{NativeTheme.Save(mode);BuildShell();DesktopIntegration.Caption(this);await OpenAppSettings("appearance");});choices.Children.Add(radio);
   }
   body.Children.Add(Section("Tema","A alteração vale para este aplicativo neste computador.",choices));
  }else if(section=="notifications"){
   var enabled=new CheckBox{Content="Notificações de agentes",IsChecked=NotificationsEnabled(),Margin=new Thickness(0,0,0,10)};
   enabled.Click+=async(_,_)=>await Run(()=>{try{SaveNotifications(enabled.IsChecked==true);}catch{enabled.IsChecked=!enabled.IsChecked;throw;}return Task.CompletedTask;});
   body.Children.Add(Section("Avisos em segundo plano","Receba um aviso quando o agente concluir, falhar ou precisar de uma resposta.",Stack(enabled,Muted("O Windows também controla a exibição das notificações. O conteúdo das mensagens não aparece no aviso."))));
  }else if(section=="updates"){
   var result=new StackPanel();
   var check=ActionButton("Verificar atualizações","refresh",async()=>{
    var data=await api.Call("/api/updates");result.Children.Clear();result.Children.Add(ReadableText(S(data,"howto")+"\n\n"+S(data["latest"],"title")));
   });
   body.Children.Add(Section("Opus Agent","Versão instalada · "+AppVersion,Stack(check,result),"cloud"));
  }else{
   var device=await api.Call("/api/agent-device",new{action="status"});
   if(True(device,"autostartAvailable")){
    var startup=new CheckBox{Content="Iniciar o serviço com o Windows",IsChecked=True(device,"autostart")};
    startup.Click+=async(_,_)=>{startup.IsEnabled=false;try{await api.Call("/api/agent-device",new{action="autostart",enabled=startup.IsChecked==true});}catch(Exception e){startup.IsChecked=!startup.IsChecked;status.Text=e.Message;}finally{startup.IsEnabled=true;}};
    body.Children.Add(Section("Inicialização","Mantém o computador disponível para os dispositivos vinculados ao entrar no Windows.",startup));
   }
   body.Children.Add(Section("Sobre o Opus Agent","Versão "+AppVersion,Muted("Cada perfil organiza seus projetos e agentes. Os chats e o contexto compartilhado pertencem ao agente; suas notas ficam no Second Brain.")));
  }
  ShowSettingsContent(item.Name,item.Description,body,null);
 }
 static string AppVersion=>typeof(MainWindow).Assembly.GetName().Version?.ToString(2)??"";
}
