using System.IO;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpusAgent.Native;
public partial class MainWindow
{
 async Task InvokeNavigation(string target)
 {
  if(target is "Contas" or "Integrações" or "Dispositivos"){
   if(route!="Configurações")await InvokeNativeButton(settingsButton!);
   var name=target=="Contas"?"Contas e modelos":target=="Integrações"?"Skills e integrações":target;
   var button=Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name);await InvokeNativeButton(button);
   if(route!="Configurações"||operations>0||lastActionError is not null)throw new IOException("A seção de configurações não abriu: "+target);
   return;
  }
  await InvokeNativeButton(navigationButtons[target]);
  if(route!=target||operations>0||lastActionError is not null)throw new IOException("A navegação nativa não concluiu: "+target+" "+lastActionError);
 }
 async Task InvokeNativeButton(Button button)
 {
  var peer=UIElementAutomationPeer.CreatePeerForElement(button);
  var invoke=peer?.GetPattern(PatternInterface.Invoke) as IInvokeProvider??throw new IOException("Navegação sem ação de acessibilidade.");
  invoke.Invoke();
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  for(int i=0;i<150&&operations>0;i++)await Task.Delay(20);
  if(operations>0||lastActionError is not null)throw new IOException("O controle nativo não concluiu a ação: "+lastActionError);
 }
 async Task SelectProviderWithAutomation(string profileId)
 {
  var peer=UIElementAutomationPeer.CreatePeerForElement(provider!);
  var expand=peer?.GetPattern(PatternInterface.ExpandCollapse) as IExpandCollapseProvider??throw new IOException("Seletor sem ação de expansão.");
  expand.Expand();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  if(!provider!.IsDropDownOpen)throw new IOException("O seletor de agentes não abriu.");
  var item=provider.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==profileId);
  var itemPeer=peer!.GetChildren()?.OfType<ItemAutomationPeer>().FirstOrDefault(child=>ReferenceEquals(child.Item,item));
  var select=itemPeer?.GetPattern(PatternInterface.SelectionItem) as ISelectionItemProvider??throw new IOException("Item sem ação de seleção.");
  select.Select();expand.Collapse();provider.Focus();
  if(provider.SelectedItem!=item||!provider.IsKeyboardFocusWithin)throw new IOException("A seleção ou o foco do agente falhou.");
  if(!provider.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next))||!model!.IsKeyboardFocusWithin)throw new IOException("A tecla Tab não alcançou o seletor de modelos.");
  var modelPeer=UIElementAutomationPeer.CreatePeerForElement(model);
  var value=modelPeer?.GetPattern(PatternInterface.Value) as IValueProvider??throw new IOException("Modelo editável sem padrão de valor.");
  var original=model.Text;value.SetValue("native-ui-probe");if(model.Text!="native-ui-probe")throw new IOException("A edição do modelo falhou.");value.SetValue(original);
 }
}
