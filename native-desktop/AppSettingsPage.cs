using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task AppPreferenceContent(string section)
 {
  var item=appSettingsSections.Single(x=>x.Id==section);var body=new StackPanel();
  if(section=="appearance"){
   body.Children.Add(AppearanceOptions());
  }else if(section=="shortcuts"){
   body.Children.Add(ShortcutOptions());
  }else if(section=="notifications"){
   body.Children.Add(NotificationOptions());
  }else if(section=="behavior"){
   var preferences=await Workspace("limits");
   var practices=SavedChoice("Modo de trabalho",[("fast","Rápido"),("smart","Inteligente"),("rigorous","Rigoroso")],
    S(preferences,"pratiques") is "fast" or "rigorous" ? S(preferences,"pratiques") : "smart",
    async value=>{await Workspace("limits",new{pratiques=value});});
   body.Children.Add(SettingGroup("Alvis Pratiques",SettingLine("Modo de trabalho","Vale para os próximos pedidos aos agentes deste computador.",practices,
    "Rápido vai direto ao pedido. Inteligente adapta as verificações à tarefa. Rigoroso orienta o agente a planejar, testar e revisar cada mudança.")));
   body.Children.Add(BehaviorOptions());
  }else if(section=="limits"){
   await UsageAndLimits();return;
  }else if(section=="conversations"){
   body.Children.Add(ConversationOptions());
  }else if(section=="data"){
   body.Children.Add(await DataOptions());
  }else if(section=="updates"){
   var result=new StackPanel();
   var check=ActionButton("Verificar atualizações","refresh",async()=>{
    var data=await api.Call("/api/updates");result.Children.Clear();result.Children.Add(ReadableText(S(data,"howto")+"\n\n"+S(data["latest"],"title")));
   });
   body.Children.Add(Section("Verificar atualizações","Procura uma versão mais nova que a deste computador.",Stack(check,result)));
   body.Children.Add(Section("Sobre o Alvis","Versão instalada · "+AppVersion,Muted("Cada perfil organiza seus projetos e agentes. Os chats e o contexto compartilhado pertencem ao agente; suas notas ficam no Cérebro.")));
  }
  if(section is "notifications" or "behavior" or "shortcuts")ShowSettingsContent("","",body,null);
  else ShowSettingsContent(item.Name,section is "appearance" or "conversations"?"":item.Description,body,null);
 }
 static string AppVersion=>typeof(MainWindow).Assembly.GetName().Version?.ToString(2)??"";
}
