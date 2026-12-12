using System.IO;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;

namespace OpusAgent.Native;
public partial class MainWindow
{
 async Task SettingsButtonNamed(string name)
 {
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await InvokeNativeButton(Descendants<Button>(root).Single(b=>AutomationProperties.GetName(b)==name));
 }
 async Task ExerciseSettingsNavigation()
 {
  var originalChat=chat;var originalAgent=agent;
  prompt!.Text="Rascunho preservado ao configurar";
  await SettingsButtonNamed("Configurações do agente");
  if(messages is null||historyScroll is null)throw new IOException("Abrir as configurações não pode desmontar o chat.");
  await Screenshot("--agent-settings-screenshot");
  var input=Descendants<TextBox>(root).Single(t=>AutomationProperties.GetName(t)=="Instruções do agente");
  ((IValueProvider)UIElementAutomationPeer.CreatePeerForElement(input)!.GetPattern(PatternInterface.Value)!).SetValue("Native settings marker: preserve the existing chats.");
  await SettingsButtonNamed("Salvar alterações");
  var profile=Rows((await Workspace("project")),"profiles").Single(p=>S(p,"id")==originalAgent);
  if(!S(profile,"instructions").Contains("Native settings marker"))throw new IOException("As instruções do agente não foram salvas.");
  await SettingsButtonNamed("Contexto .md");await SettingsButtonNamed("Agente");
  await SettingsButtonNamed("Uso restante");await Screenshot("--quota-screenshot");await SettingsButtonNamed("Agente");
  if(messages is null||prompt?.Text!="Rascunho preservado ao configurar")throw new IOException("O painel deve preservar o chat enquanto as configurações estão abertas.");
  await SettingsButtonNamed("Fechar configurações do agente");
  if(chat!=originalChat||agent!=originalAgent||prompt?.Text!="Rascunho preservado ao configurar")throw new IOException("Configurar o agente perdeu a conversa ou o rascunho.");
  await InvokeNativeButton(settingsButton!);
  if(navigationButtons.Count!=3||route!="Configurações")throw new IOException("O dock deve reunir as três áreas de trabalho e a engrenagem.");
  await Screenshot("--settings-screenshot");
  await SettingsButtonNamed("Aparência");await Screenshot("--appearance-screenshot");
  await SettingsButtonNamed("Notificações");
  var query=Descendants<TextBox>(root).Single(t=>AutomationProperties.GetName(t)=="Buscar configurações...");
  ((IValueProvider)UIElementAutomationPeer.CreatePeerForElement(query)!.GetPattern(PatternInterface.Value)!).SetValue("RTK");
  await SettingsButtonNamed("Skills e integrações");
  await SettingsButtonNamed("Voltar");
  if(chat!=originalChat||agent!=originalAgent||prompt?.Text!="Rascunho preservado ao configurar")throw new IOException("As configurações do aplicativo perderam o rascunho.");
  prompt!.Clear();
 }
}
