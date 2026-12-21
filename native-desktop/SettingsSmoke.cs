using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task SettingsButtonNamed(string name)
 {
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await InvokeNativeButton(Descendants<Button>(root).Single(b=>AutomationProperties.GetName(b)==name));
 }
 async Task ExerciseSplit()
 {
  var original=chat;var owner=agent;
  prompt!.Text="Rascunho do chat principal";
  await SettingsButtonNamed("Repartir chat");
  var group=splits[agent];var side=group.Items.Single();
  if(!SplitVisible||!side.Draft.IsVisible)throw new IOException("A segunda parte não abriu.");
  side.Draft.Text="Confira os prazos da semana.";
  await SettingsButtonNamed("Enviar no chat temporário");
  side.Draft.Text="Liste também as prioridades.";SendSplit(side);
  await side.Work.WaitAsync(TimeSpan.FromSeconds(14));
  if(side.Reply==""||side.Pending.Count!=0||side.Thread.Children.Count!=4)throw new IOException("Falha na fila da divisão. "+side.Info.Text);
  side.Draft.Text="Rascunho temporário";
  for(int i=0;i<5;i++)await SettingsButtonNamed("Repartir chat");
  if(group.Items.Count!=6||!group.Items.Last().Draft.IsVisible)throw new IOException("Não abriu todas as divisões.");
  var last=group.Items.Last();
  var document=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".txt");
  try{
   File.WriteAllText(document,"Material de teste");
   await AttachSplit(last,[document]);
   if(last.Files.Count!=1||side.Files.Count!=0)throw new IOException("Anexo na divisão errada.");
   last.Draft.Text="Monte o roteiro da reunião.";SendSplit(last);
  }finally{File.Delete(document);}
  await last.Work.WaitAsync(TimeSpan.FromSeconds(14));
  if(last.Reply=="")throw new IOException("Sem resposta na última divisão.");
  var second=await Workspace("add-agent",new{name="Outro agente",provider="codex",path="",request=Guid.NewGuid().ToString()});
  catalog=await Workspace("projects");
  await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(second,"id")));
  if(SplitVisible)throw new IOException("Outra conversa viu o chat temporário.");
  await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==owner));
  if(!SplitVisible||splits[owner]!=group)throw new IOException("A troca de agente perdeu as divisões.");
  await SettingsButtonNamed("Divisão anterior");
  RevealSplit(group,side);
  if(side.Draft.Text!="Rascunho temporário")throw new IOException("O rascunho temporário sumiu.");
  foreach(var item in group.Items.Skip(1).Take(4).ToArray())await CloseSplit(item);
  await Screenshot("--split-screenshot");
  await CloseSplit(side);
  if(group.Items.Count!=1||group.Items[0]!=last||last.Reply=="")throw new IOException("Fechar uma divisão removeu outra.");
  await SettingsButtonNamed("Fechar chat temporário");
  if(splits.Count!=0||SplitVisible||chat!=original||prompt.Text!="Rascunho do chat principal")
   throw new IOException("Fechar a segunda parte alterou a conversa ou o rascunho.");
 }
 async Task ExerciseSettingsNavigation()
 {
  var originalChat=chat;var originalAgent=agent;
  prompt!.Text="Rascunho preservado ao configurar";
  await SettingsButtonNamed("Configurações do agente");
  if(messages is null||historyScroll is null)throw new IOException("Abrir as configurações não pode desmontar o chat.");
  if(!Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Pet do agente"))throw new IOException("O perfil não mostra o pet.");
  await Screenshot("--agent-settings-screenshot");
  if(page.Content!=settingsScene||settingsSheet is null||settingsView==null)throw new IOException("As configurações não abriram na janela própria.");
  var lookup=Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)=="Buscar configurações...");
  lookup.Text="autonomia";await SettingsButtonNamed("Permissões");
  if(settingsSection!="rules"||route!="Agentes")throw new IOException("Busca de configurações do agente saiu da janela.");
  lookup.Clear();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  foreach(var dest in agentSettingsSections.Skip(1)){
   await SettingsButtonNamed(dest.Name);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   if(settingsSection!=dest.Id || settingsDetail?.Content==null)throw new IOException("Seção incorreta: "+dest.Name);
   if(dest.Id is "instructions" or "rules")await Screenshot("--agent-"+dest.Id+"-screenshot");
  }
  await SettingsButtonNamed("Perfil");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  // The name is saved when the field is left, without a button.
  var called=Descendants<TextBox>(root).Single(t=>AutomationProperties.GetName(t)=="Nome do agente");var before=called.Text;
  async Task Rename(string words){called.Text=words;var press=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,System.Windows.PresentationSource.FromVisual(called)!,0,System.Windows.Input.Key.Enter){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};called.RaiseEvent(press);for(int i=0;i<200&&(S(agentDraft!.Original,"name")!=words||operations>0);i++)await Task.Delay(20);}
  await Rename("Nome de teste");if(S(Rows(await Workspace("project"),"profiles").Single(p=>S(p,"id")==originalAgent),"name")!="Nome de teste"||chatTitle.Text!="Nome de teste"&&!chatAgentTitle.Text.Contains("Nome de teste"))throw new IOException("O nome do agente não foi salvo ao sair do campo: "+chatTitle.Text+" / "+chatAgentTitle.Text);await Rename(before);
  await SettingsButtonNamed("Personalidade");
  var input=Descendants<TextBox>(root).Single(t=>AutomationProperties.GetName(t)=="Instruções do agente");
  ((IValueProvider)UIElementAutomationPeer.CreatePeerForElement(input)!.GetPattern(PatternInterface.Value)!).SetValue("Native settings marker: preserve the existing chats.");
  await SettingsButtonNamed("Salvar instruções");
  var profile=Rows((await Workspace("project")),"profiles").Single(p=>S(p,"id")==originalAgent);
  if(!S(profile,"instructions").Contains("Native settings marker"))throw new IOException("As instruções do agente não foram salvas.");
  // Preferences are saved with the agent, reach the open composer and go along with a copy.
  ComboBox Pick(string name)=>Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)==name);
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  await SettingsButtonNamed("Inteligência");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  Pick("Esforço").SelectedIndex=3;
  for(int i=0;i<200&&(S(agentDraft!.Original,"effort")!="high"||operations>0);i++)await Task.Delay(20);
  await SettingsButtonNamed("Permissões");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Allow(int choice,bool edits){
   await SettingsButtonNamed(approvalLevels[choice].Name);
   if(ApprovalLevel!=approvalLevels[choice].Id||EditsByDefault()!=edits)throw new IOException("A aprovação do agente não mudou.");
  }
  await Allow(1,true);await SettingsButtonNamed("Notificações");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var notice=Descendants<CheckBox>(root).Single(b=>AutomationProperties.GetName(b)=="Avisos do agente");((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(notice)!.GetPattern(PatternInterface.Toggle)!).Toggle();
  for(int i=0;i<200&&(True(agentDraft!.Original,"notify")||operations>0);i++)await Task.Delay(20);await Screenshot("--preferences-screenshot");
  profile=Rows((await Workspace("project")),"profiles").Single(p=>S(p,"id")==originalAgent);
  if(S(JsonNode.Parse(S(profile,"preferences")),"approval")!="auto"||S(profile,"effort")!="high"||True(profile,"notify")||write!.IsChecked!=true||!S(profile,"instructions").Contains("Native settings marker"))throw new IOException("As preferências do agente não foram salvas na hora.");
  await SettingsButtonNamed("Permissões");await SettingsButtonNamed("Pastas");if(settingsSection!="access")throw new IOException("As pastas não abriram.");await SettingsButtonNamed("Perfil");
  var draftText=prompt!.Text;await DuplicateAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==originalAgent));
  if(agent==originalAgent||chat!=""||S(agentDraft?.Original,"effort")!="high"||write!.IsChecked!=true||!S(Rows(catalog,"bots").Single(b=>S(b,"id")==agent),"name").EndsWith(" (cópia)"))throw new IOException("A cópia do agente não abriu com a mesma configuração.");
  await Screenshot("--duplicate-screenshot");var duplicate=Rows(catalog,"bots").Single(b=>S(b,"id")==agent);
  await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==originalAgent));if(chat!=originalChat)await SelectAgentChat(originalChat);
  await Workspace("trash-agent",new{agent=S(duplicate,"id")});await Workspace("purge",new{id=S(duplicate,"id")});await ReloadAgents();ForgetPlaces(p=>p.Agent==S(duplicate,"id"));
  if(prompt!.Text!=draftText||write!.IsChecked!=true)throw new IOException("Voltar ao agente perdeu o rascunho ou a permissão padrão.");
  await SettingsButtonNamed("Configurações do agente");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await SettingsButtonNamed("Permissões");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Allow(0,false);
  if(write!.IsChecked!=false)throw new IOException("A permissão padrão não voltou para somente leitura.");
  const string up="Perfil";await SettingsButtonNamed("Memória");await Screenshot("--agent-knows-screenshot");await SettingsButtonNamed(up);await SettingsButtonNamed("Conhecimento");await SettingsButtonNamed(up);
  await ExerciseAgentWork();
  await SettingsButtonNamed(up);await SettingsButtonNamed("Uso e limites");await Screenshot("--quota-screenshot");await SettingsButtonNamed(up);
  if(messages is null||prompt?.Text!="Rascunho preservado ao configurar")throw new IOException("O painel deve preservar o chat enquanto as configurações estão abertas.");
  await SettingsButtonNamed("Fechar configurações do agente");
  if(!Descendants<Button>(root).Any(b=>b.IsVisible&&AutomationProperties.GetName(b)=="Configurações do agente"))throw new IOException("O cabeçalho do chat não voltou.");
  if(chat!=originalChat||agent!=originalAgent||prompt?.Text!="Rascunho preservado ao configurar")throw new IOException("Configurar o agente perdeu a conversa ou o rascunho.");
  if(args.Contains("--exercise-agent-settings"))return;
  await InvokeNativeButton(settingsButton!);
  if(navigationButtons.Count!=areas.Length||route!="Configurações")throw new IOException("A barra deve reunir todas as áreas e a engrenagem.");
  await Screenshot("--settings-screenshot");
  // Opening grows from the gear and leaves nothing behind.
  if(System.Windows.SystemParameters.ClientAreaAnimation){
   Expand(settingsSheet!,settingsButton);await Task.Delay(60);if(settingsSheet!.RenderTransform is not System.Windows.Media.ScaleTransform{ScaleX:>.12 and <1} small||small.ScaleX!=small.ScaleY&&Math.Abs(small.ScaleX-small.ScaleY)>.05||settingsSheet.RenderTransformOrigin is not {X:<0.1,Y:>.8})throw new IOException("As configurações não se expandem a partir da engrenagem: "+settingsSheet.RenderTransformOrigin);
   await Screenshot("--settings-expand-screenshot");
   for(var since=DateTime.UtcNow;settingsSheet.CacheMode is not null;await Task.Delay(30))if(DateTime.UtcNow-since>TimeSpan.FromSeconds(5))throw new IOException("A expansão não terminou.");if(settingsSheet.RenderTransform!=System.Windows.Media.Transform.Identity)throw new IOException("A expansão deixou a tela fora do tamanho.");
  }
  // Closing goes back into the gear, and a click outside the sheet closes it. One inside, or one that only ends outside, does not.
  async Task ClickAt(System.Windows.UIElement down,System.Windows.UIElement up)
  {
   foreach(var (on,what) in new[]{(down,System.Windows.UIElement.MouseLeftButtonDownEvent),(up,System.Windows.UIElement.MouseLeftButtonUpEvent)})on.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=what});
   await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);for(var since=DateTime.UtcNow;operations>0&&DateTime.UtcNow-since<TimeSpan.FromSeconds(8);)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  }
  {
   var sheet=settingsSheet!;var around=(Border)sheet.Parent;
   await ClickAt(sheet,sheet);await ClickAt(sheet,around);if(route!="Configurações")throw new IOException("Um clique dentro das configurações as fechou.");
   if(System.Windows.SystemParameters.ClientAreaAnimation){
    var leaving=Shrink(sheet,settingsButton);await Task.Delay(120);if(sheet.RenderTransform is not System.Windows.Media.ScaleTransform{ScaleX:<1 and >.04})throw new IOException("As configurações não encolhem ao fechar.");
    await Screenshot("--settings-shrink-screenshot");await leaving;if(sheet.IsVisible||route!="Configurações")throw new IOException("A saída das configurações não terminou.");
   }
   await ClickAt(around,around);if(route!="Agentes"||chat!=originalChat)throw new IOException("O clique fora não fechou as configurações: "+route);
   await InvokeNativeButton(settingsButton!);
  }
  await SettingsButtonNamed("VPS");
  if(settingsSection!="vps"||!Descendants<Button>(settingsDetail!).Any(b=>AutomationProperties.GetName(b)=="Salvar instalador do VPS"))throw new IOException("O instalador do VPS não apareceu nas configurações.");
  await SettingsButtonNamed("Aparência");await ExerciseAppearance(originalAgent,originalChat);
  await SettingsButtonNamed("Notificações");
  await ExerciseNotifications(originalAgent,originalChat);
  await ExercisePermissions(originalAgent,originalChat);await ExercisePcControl();await VoicePage("assistant");await ShowConversation(originalAgent,originalChat);await OpenAppSettings("notifications");
  await ExerciseBehavior(originalAgent,originalChat);
  var query=Descendants<TextBox>(root).Single(t=>AutomationProperties.GetName(t)=="Buscar configurações...");
  ((IValueProvider)UIElementAutomationPeer.CreatePeerForElement(query)!.GetPattern(PatternInterface.Value)!).SetValue("Abrir com");
  await ExerciseSettingsSearch();
  await SettingsButtonNamed("Dados");
  await SettingsButtonNamed("Voltar");
  if(chat!=originalChat||agent!=originalAgent||prompt?.Text!="Rascunho preservado ao configurar")throw new IOException("As configurações do aplicativo perderam o rascunho.");
  await ExerciseTitleBar(originalChat);
  prompt!.Clear();
 }
 // The tab shows the workflows of this agent and nothing from the others.
 async Task ExerciseAgentWork()
 {
  List<string> Listed()=>Descendants<Button>(settingsDetail!).Select(AutomationProperties.GetName).ToList();
  await SettingsButtonNamed("Automações");if(!Listed().Contains("Abrir Workflows")||Listed().Contains("Revisão da semana"))throw new IOException("A página Rotinas não abriu vazia.");
  string mine=Guid.NewGuid().ToString("N"),empty=Guid.NewGuid().ToString("N");
  try{
   await Flow("create",mine,new JsonObject{["model"]="draft",["agent"]=agent});await Flow("rename",mine,new JsonObject{["name"]="Revisão da semana"});
   await Flow("create",empty,new JsonObject{["model"]="blank",["agent"]=""});await Flow("rename",empty,new JsonObject{["name"]="Quadro de ninguém"});
   await SettingsButtonNamed("Perfil");await SettingsButtonNamed("Automações");await Screenshot("--agent-works-screenshot");
   if(!Listed().Contains("Revisão da semana")||Listed().Contains("Quadro de ninguém"))throw new IOException("A página Rotinas não mostrou o que é deste agente: "+string.Join(", ",Listed()));
  }finally{
   await Flow("remove",mine);await Flow("remove",empty);
  }
  await SettingsButtonNamed("Perfil");await SettingsButtonNamed("Automações");if(Listed().Contains("Revisão da semana"))throw new IOException("A página Rotinas guardou itens removidos.");
 }
 // Every option the search knows is on the page it points to, and opening one leads right to it.
 async Task ExerciseSettingsSearch()
 {
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  List<string> Listed()=>Descendants<Button>(page).Select(AutomationProperties.GetName).ToList();
  TextBox Field()=>Descendants<TextBox>(page).Single(t=>AutomationProperties.GetName(t)=="Buscar configurações...");
  foreach(var group in SettingsOptions().GroupBy(o=>o.Section)){
   await OpenAppSettings(group.Key);await Idle();
   // Uso e limites shows one of its two parts: the option chooses which.
   foreach(var option in group){string mark=option.Mark==""?option.Name:option.Mark;if(group.Key=="limits"){await OpenAppSettings(group.Key,mark);await Idle();}if(SettingOnPage(mark) is null)throw new IOException($"A busca aponta para uma opção que não existe em {group.Key}: {option.Name}");}
  }
  if(FindSettings("tema")[0].Name!="Tema"||FindSettings("nao perturbe").All(h=>h.Name!="Silenciar agora")||FindSettings("backup")[0].Section.Id!="data"||FindSettings("ctrl+k").All(h=>h.Section.Id!="shortcuts")||FindSettings("a").Count!=SettingsShown||FindSettings("zzz").Count!=0)throw new IOException("A busca das configurações não ordenou ou não encontrou as opções.");
  await OpenAppSettings("appearance");await Idle();Field().Clear();await Idle();var all=Listed();
  if(!appSettingsSections.All(s=>all.Contains(s.Name))||new[]{"Você","Agentes","Este computador"}.Any(name=>Descendants<DockPanel>(page).All(p=>AutomationProperties.GetName(p)!=name)))throw new IOException("As seções não apareceram em grupos.");
  Field().Text="silenc";await Idle();await Screenshot("--settings-search-screenshot");if(!Listed().Contains("Silenciar todos os dias")||Listed().Contains("Tema"))throw new IOException("A busca não mostrou as opções: "+string.Join(", ",Listed()));
  await SettingsButtonNamed("Silenciar todos os dias");for(int i=0;i<100&&Spotlight.Last is null;i++)await Task.Delay(20);
  if(settingsSection!="notifications"||Spotlight.Last?.AdornedElement is not CheckBox marked||AutomationProperties.GetName(marked)!="Silenciar todos os dias")throw new IOException("A opção encontrada não foi destacada.");
  var view=Descendants<ScrollViewer>(settingsDetail!).First();double at=marked.TranslatePoint(new(),view).Y;if(at<0||at>view.ViewportHeight-40)throw new IOException("A opção encontrada ficou fora da tela.");
  await Screenshot("--settings-found-screenshot");for(int i=0;i<200&&Spotlight.Last is not null;i++)await Task.Delay(20);if(Spotlight.Last is not null)throw new IOException("O destaque não saiu.");
  await SettingsButtonNamed("Limpar busca");if(!Listed().Contains("Aparência"))throw new IOException("Limpar a busca não trouxe as seções de volta.");
  Field().Text="";await Idle();
 }
 async Task ExerciseBehavior(string originalAgent,string originalChat)
 {
  // Never the preferences or the Windows startup list of the person running the tests.
  var file=behaviorFile;string run=StartupEntry.Run,approved=StartupEntry.Approved,trial=@"Software\Alvis Test "+Guid.NewGuid().ToString("N");var here=route;
  behaviorFile=Path.Combine(Path.GetTempPath(),"alvis-behavior-"+Guid.NewGuid().ToString("N"),"behavior.json");StartupEntry.Run=trial+@"\Run";StartupEntry.Approved=trial+@"\Approved";LoadBehavior();
  try{
   await SettingsButtonNamed("Funcionamento");
   if(Descendants<CheckBox>(root).Count()!=5||Descendants<CheckBox>(root).Any(b=>b.IsChecked==true))throw new IOException("O funcionamento deve começar com tudo desligado.");
   foreach(var name in new[]{"Abrir com o Windows","Continuar em segundo plano","Reabrir onde parei","Ligar o agendador automaticamente","Manter o computador acordado"})await ToggleOption(name);
   await Screenshot("--behavior-screenshot");
   using(var entry=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupEntry.Run))if(entry?.GetValue("Alvis")?.ToString()?.EndsWith("\" --background")!=true||!StartupEntry.Enabled())throw new IOException("A abertura com o Windows não foi registrada.");
   using(var mark=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(StartupEntry.Approved))mark.SetValue("Alvis",new byte[]{3,0,0,0});
   if(StartupEntry.Enabled())throw new IOException("Desligar no Gerenciador de Tarefas deve aparecer nas configurações.");
   StartupEntry.Set(true);if(!StartupEntry.Enabled())throw new IOException("Ligar de novo deve valer depois do Gerenciador de Tarefas.");
   if(!True(await api.Call("/api/automations"),"running"))throw new IOException("O agendador não ligou com uma automação ativa.");
   bool plugged=System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus!=System.Windows.Forms.PowerLineStatus.Offline;if(awake!=plugged)throw new IOException("O computador só deve ficar acordado na tomada.");
   Close();if(IsVisible||notificationIcon is null)throw new IOException("Fechar deve manter o aplicativo ao lado do relógio.");
   Reveal();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);if(!IsVisible||route!=here)throw new IOException("A janela não voltou como estava.");
   // Opening again finds the same conversation, and one that no longer exists leaves a new one ready.
   await SettingsButtonNamed("Voltar");RememberPlace();LoadBehavior();if(S(behavior["place"],"chat")!=originalChat)throw new IOException("O lugar em que o trabalho parou não foi guardado.");
   await Navigate("Second Brain");behavior["place"]=new JsonObject{["route"]="Agentes",["workspace"]=workspace,["project"]=project,["agent"]=originalAgent,["chat"]=originalChat};
   await Reopen();if(agent!=originalAgent||chat!=originalChat)throw new IOException("O aplicativo não reabriu na última conversa.");
   await Navigate("Agentes");behavior["place"]=new JsonObject{["route"]="Agentes",["workspace"]=workspace,["project"]=project,["agent"]="excluido",["chat"]="excluido"};
   await Reopen();if(agent=="excluido"||messages is null)throw new IOException("Um agente excluído não pode ser reaberto.");
   await ShowConversation(originalAgent,originalChat);await OpenAppSettings("behavior");
   foreach(var name in new[]{"Abrir com o Windows","Continuar em segundo plano","Manter o computador acordado"})await ToggleOption(name);
   if(StartupEntry.Enabled()||notificationIcon is not null||awake)throw new IOException("Desligar o funcionamento deixou algo ativo.");
   await api.Call("/api/automations",new{action="stop-scheduler"});
  }finally{
   KeepAwake(false);RemoveTray();Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(trial,false);var folder=Path.GetDirectoryName(behaviorFile)!;if(Directory.Exists(folder))Directory.Delete(folder,true);
   behaviorFile=file;StartupEntry.Run=run;StartupEntry.Approved=approved;behavior=new();
  }
  await OpenAppSettings("notifications");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
 }
 async Task ExerciseTitleBar(string originalChat)
 {
  await InvokeNativeButton(barBack!);
  if(route!="Configurações"||places[placeIndex].Section!="data")throw new IOException("Voltar no histórico não abriu a seção anterior.");
  if(barSidebar!.IsEnabled)throw new IOException("A navegação das configurações não pode ser escondida.");
  await InvokeNativeButton(barForward!);
  if(route!="Agentes"||chat!=originalChat||prompt?.Text!="Rascunho preservado ao configurar")throw new IOException("Avançar no histórico não voltou à conversa com o rascunho.");
  await InvokeNativeButton(barProjects!);if(!rosterProjects)throw new IOException("A barra não mostrou os projetos.");
  await InvokeNativeButton(barAgents!);if(rosterProjects)throw new IOException("A barra não mostrou os agentes.");
  if(chatNarrow){agentRosterOpen=false;ArrangeChat();}
  await ExerciseProfilePhoto();
  foreach(var _ in new[]{0,1}){
   bool before=chatGrid!.Children[0].IsVisible;await InvokeNativeButton(barSidebar!);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   if(chatGrid.Children[0].IsVisible==before)throw new IOException("O botão da lista lateral não respondeu.");
  }
 }
 async Task ExerciseProfilePhoto()
 {
  // Never the folder of the person running the tests: the default profile has the same id everywhere.
  var own=profilePhotos;profilePhotos=Path.Combine(Path.GetTempPath(),"alvis-photos-"+Guid.NewGuid().ToString("N"));
  try{
   Directory.CreateDirectory(profilePhotos);var source=Path.Combine(profilePhotos,"source.png");
   var sample=new System.Windows.Media.Imaging.RenderTargetBitmap(900,600,96,96,System.Windows.Media.PixelFormats.Pbgra32);var paint=new System.Windows.Media.DrawingVisual();
   using(var draw=paint.RenderOpen()){draw.DrawRectangle(Brush("#7DB9B2"),null,new(0,0,900,600));draw.DrawEllipse(Brush("#F4F2EB"),null,new(450,260),130,130);draw.DrawEllipse(Brush("#F4F2EB"),null,new(450,620),230,200);}
   sample.Render(paint);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(sample));using(var file=File.Create(source))encoder.Save(file);
   SavePhoto(source);var saved=ReadPhoto(PhotoPath(workspace));
   if(saved is not{PixelWidth:256,PixelHeight:256}||((Grid)profileButton!.Content).Children[0] is not System.Windows.Shapes.Ellipse)throw new IOException("A foto do perfil não foi salva ou exibida.");
   await Screenshot("--profile-screenshot");
   // Phones store a portrait photo sideways plus a note to turn it: the left half must end up on top.
   var half=new System.Windows.Media.DrawingVisual();using(var draw=half.RenderOpen()){draw.DrawRectangle(Brush("#0000FF"),null,new(0,0,900,600));draw.DrawRectangle(Brush("#FF0000"),null,new(0,0,450,600));}
   var sideways=new System.Windows.Media.Imaging.RenderTargetBitmap(900,600,96,96,System.Windows.Media.PixelFormats.Pbgra32);sideways.Render(half);
   var note=new System.Windows.Media.Imaging.BitmapMetadata("jpg");note.SetQuery("/app1/ifd/{ushort=274}",(ushort)6);
   var jpeg=new System.Windows.Media.Imaging.JpegBitmapEncoder();jpeg.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(sideways,null,note,null));var phone=Path.Combine(profilePhotos,"celular.jpg");using(var file=File.Create(phone))jpeg.Save(file);
   SavePhoto(phone);var upright=new System.Windows.Media.Imaging.FormatConvertedBitmap(ReadPhoto(PhotoPath(workspace))!,System.Windows.Media.PixelFormats.Bgra32,null,0);var pixel=new byte[4];
   upright.CopyPixels(new System.Windows.Int32Rect(200,20,1,1),pixel,4,0);if(pixel[2]<200||pixel[0]>60)throw new IOException("A foto de celular ficou deitada.");
   var text=Path.Combine(profilePhotos,"texto.png");File.WriteAllText(text,"sem imagem");
   try{SavePhoto(text);throw new InvalidDataException();}catch(InvalidDataException){throw new IOException("Um arquivo inválido foi aceito como foto.");}catch(IOException){}
   if(ReadPhoto(PhotoPath(workspace)) is null)throw new IOException("A foto anterior se perdeu após um arquivo inválido.");
   var remove=ProfileMenu().Items.OfType<MenuItem>().Single(i=>AutomationProperties.GetName(i)=="Remover foto");remove.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
   if(File.Exists(PhotoPath(workspace)))throw new IOException("A foto do perfil não foi removida.");
  }finally{if(Directory.Exists(profilePhotos))Directory.Delete(profilePhotos,true);profilePhotos=own;PaintProfile();}
 }
}
