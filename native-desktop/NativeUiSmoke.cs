using System.IO;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task InvokeNavigation(string target)
 {
  if(target=="Contas"){
   if(route!="Configurações")await InvokeNativeButton(settingsButton!);
   var button=Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Conta");await InvokeNativeButton(button);
   if(route!="Configurações"||operations>0||lastActionError is not null)throw new IOException("A seção de configurações não abriu: "+target);
   return;
  }
  // A second click on the open area leaves it as it is; the checks below that need fresh data load it again.
  if(route==target&&(target!="Espaço"||spaceOpen=="")){var before=page.Content;await InvokeNativeButton(navigationButtons[target]);if(page.Content!=before)throw new IOException("A área aberta recarregou com um segundo clique: "+target);await Run(()=>Navigate(target));}
  else await InvokeNativeButton(navigationButtons[target]);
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
 // Opens the panel of the models and uses it as a person would: the provider on the left, the model in the list, the rest below.
 async Task PickAi(Func<Button> from,string provider="",string model="",string effort="",string shot="",bool typed=false)
 {
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  for(int i=0;i<5&&flyout?.IsOpen!=true;i++){Activate();await InvokeNativeButton(from());await Settle();if(flyout?.IsOpen!=true)await Task.Delay(200);}
  if(flyout?.Child is not System.Windows.FrameworkElement view)throw new IOException("A lista de modelos não abriu.");
  Button Inside(string name)=>Descendants<Button>(view).FirstOrDefault(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name)??throw new IOException($"Falta {name} nos modelos: "+string.Join(", ",Descendants<Button>(view).Select(System.Windows.Automation.AutomationProperties.GetName)));
  if(provider!="")await InvokeNativeButton(Inside(provider));
  if(typed){var search=Descendants<TextBox>(view).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Buscar modelos");search.Text=model;await Settle();search.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,System.Windows.PresentationSource.FromVisual(view)!,0,System.Windows.Input.Key.Enter){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});await Settle();for(int i=0;i<200&&operations>0;i++)await Task.Delay(20);}
  else if(model!="")await InvokeNativeButton(Inside(model));
  if(effort!=""){var box=Descendants<ComboBox>(view).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Esforço");box.SelectedItem=box.Items.OfType<ComboBoxItem>().Single(i=>i.Content.ToString()==effort);await Settle();for(int i=0;i<200&&operations>0;i++)await Task.Delay(20);}
  await Settle();if(shot!=""){for(int i=0;i<100&&aiVersions is null;i++)await Task.Delay(50);await Settle();await Screenshot(shot,view);}
  CloseFlyout();await Settle();
 }
 async Task SelectProviderWithAutomation(string profileId)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  Button Picker()=>Descendants<Button>(root).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Modelo do próximo pedido");
  string Shown()=>System.Windows.Automation.AutomationProperties.GetHelpText(Picker());
  Check(Shown()=="Codex, Codex padrão, esforço automático","A linha não mostra quem responde: "+Shown());
  // Looking at another provider changes nothing until a model is chosen.
  await PickAi(Picker,"Claude",shot:"--chat-provider-screenshot");Check(ChatProvider=="codex","Olhar o outro provedor trocou quem responde.");
  await PickAi(Picker,"Claude","Opus 5.5",shot:"--chat-model-screenshot");Check(ChatProvider=="claude"&&ChatExecutor()==profileId&&chatModel=="claude-opus-5-5"&&Shown().StartsWith("Claude, Opus 5.5"),"A escolha do modelo falhou: "+Shown());await Screenshot("--chat-ai-screenshot");
  await PickAi(Picker,effort:"Alto");Check(chatEffort=="high"&&Shown().EndsWith("esforço alto"),"O esforço escolhido não ficou: "+chatEffort);chatEffort="";
  // Speed only goes with the provider that has it, and it stays in sight because it spends more.
  chatSpeed="fast";paintComposer!();Check(!Shown().Contains("rápido"),"A velocidade apareceu no Claude.");chatSpeed="";
  // Every choice fits under the message, also with the side panel open.
  contextUsed="64%";contextShare=.64;var room=composerWidth;write!.IsChecked=true;foreach(var (width,level) in new[]{(900d,0),(480d,1),(300d,2)}){
   FitComposer(width);Check(LineWidth(composerBar!)<=width&&composerCompact<=level,$"As opções não cabem abaixo do campo em {width}: {LineWidth(composerBar!):0}, {composerCompact}");if(level!=1)Check(composerCompact==level,$"As palavras não deram lugar aos ícones em {width}: {composerCompact}");
  }
  write!.IsChecked=false;contextUsed="";contextShare=0;FitComposer(room);paintComposer!();await Settle();
  await PickAi(Picker,model:"native-ui-probe",typed:true);Check(chatModel=="native-ui-probe"&&Shown().Contains("native-ui-probe"),"Um modelo digitado não foi aceito: "+Shown());
  await PickAi(Picker,model:"haiku",typed:true);Check(chatModel=="claude-haiku-5-5","A busca não escolheu o primeiro modelo: "+chatModel);
  await PickAi(Picker,model:"Padrão do Claude");Check(chatModel==""&&ChatExecutor()==profileId&&Shown().Contains("Claude padrão"),"O modelo padrão não voltou.");
 }

}
