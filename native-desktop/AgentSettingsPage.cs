using System.Text.Json.Nodes;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using System.IO;

namespace Alvis.Native;
public partial class MainWindow
{
 // Only the instructions wait for a button. Everything else is saved as it is chosen.
 sealed class AgentSettingsDraft
 {
  public string Instructions;
  public JsonNode Original;
  public AgentSettingsDraft(JsonNode saved){Original=saved;Instructions=S(saved,"instructions");}
  public bool Dirty=>Instructions!=S(Original,"instructions");
 }
 AgentSettingsDraft? agentDraft;
 bool agentSettingsDocked;
 bool LeaveAgentSettings()
 {
  if(!LeaveVoice())return false;
  if(agentSettingsOpen&&agentDraft?.Dirty==true&&InApp.Show(this,"Sair das configurações sem salvar as instruções deste agente?","Alterações não salvas",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
  if(agentSettingsOpen){
   EndAgentPreview();
   if(page.Content==settingsScene && settingsView is {} screen){
    Show(screen);
    if(screen==chatGrid)SetTitle(ChatTitle(ProfileOf(agent)),ChatTools());
   }
   settingsDetail=null;settingsNav=null;agentHeader=null;agentFace=null;
  }
  agentSettingsOpen=false;agentSettingsDocked=false;agentDraft=null;return true;
 }
 async Task OpenAgentSettings(string section="agent",string query="",string quotaProvider="")
 {
  // The voice assistant is set up in its own tab.
  if(VoiceChat){await(section=="usage"?OpenAppSettings("limits","Cota restante"):Navigate("Voz"));return;}
  if(!agentSettingsOpen){
   RememberComposer();projectData=await Workspace("project");
   var owner=Rows(projectData,"profiles").Single(x=>S(x,"id")==agent&&!True(x,"execution_only"));
   agentDraft=new(owner.DeepClone());
   settingsQuery="";ReleaseSettingsBehind();settingsBehind=Snapshot();settingsView=page.Content as UIElement;
  }
  var opening=!agentSettingsOpen;
  agentSettingsDocked=messages is not null;
  if(!opening)EndAgentPreview();
  agentSettingsOpen=true;settingsSection=section;if(section=="usage")quotaDetailsProvider=quotaProvider;
  if(opening){
   BuildSettingsFrame("Configurações do agente","",agentSettingsSections,CloseAgentSettings,id=>OpenAgentSettings(id));
   settingsSheet!.KeyDown+=async(_,e)=>{
    if(e.Key==System.Windows.Input.Key.Escape&&!e.Handled&&!e.IsRepeat){e.Handled=true;await Run(CloseAgentSettings);}
   };
   if(!Smoke)Expand(settingsSheet!,null);
  }else settingsNav?.Invoke();
  switch(section){
   case "knowledge":await AgentKnowledge(query);break;
   case "context":await AgentContextSettings();break;
   case "access":await ProjectSettings(projectData["project"]!);break;
   case "usage":todayCount=S(await Workspace("agent-options",new{agent}),"today");if(agentSettingsOpen&&settingsSection=="usage")await AgentUsageSettings();break;
   case "work":await AgentWorkSettings();break;
   case "instructions":AgentInstructions();break;
   case "agent":AgentOverview();break;
   default:await AgentOptionsPage(section);break;
  }
 }
 async Task CloseAgentSettings(){
  if(!agentSettingsOpen)return;
  await agentSave.WaitAsync();agentSave.Release();
  if(!Smoke && agentDraft?.Dirty==false && settingsSheet is {} sheet)await Shrink(sheet,null);
  if(!LeaveAgentSettings())return;
  RememberComposer();PaintChatTitle();if(chatGrid!=null)ArrangeChat();
 }
 readonly SemaphoreSlim agentSave=new(1,1);
 // Two choices in a row wait for each other: each one is written over the last saved version.
 async Task SaveAgent(string field,JsonNode value,Action<JsonObject>? change=null)
 {
  var owner=agent;await agentSave.WaitAsync();
  try{
   if(agentDraft is not {} draft||agent!=owner||JsonNode.DeepEquals(draft.Original[field],value))return;
   var saved=draft.Original;var call=new JsonObject{["agent"]=owner,["revision"]=int.Parse(S(saved,"revision")),["name"]=S(saved,"name"),["model"]=S(saved,"model"),["instructions"]=S(saved,"instructions"),["default_mode"]=S(saved,"default_mode"),["effort"]=S(saved,"effort"),["notify"]=True(saved,"notify")};
   if(change!=null){
    var prefs=AgentOptions();change(prefs);call["preferences"]=prefs;
    if(S(prefs,"autonomy")=="suggest")call["default_mode"]="read-only";
    if(S(prefs,"provider")!=S(AgentOptions(),"provider"))call["model"]="";
   }else call[field]=value;
   var done=(await Workspace("edit-agent",call))["profile"]!.DeepClone();draft.Original=done;
   if(agentHeader!=null)agentHeader.Text=S(done,"name");
   if(field=="default_mode"&&write is not null)write.IsChecked=S(done,"default_mode")=="write";
   projectData=await Workspace("project");catalog=await Workspace("projects");PaintChatTitle();updateRoster?.Invoke();
  }finally{agentSave.Release();}
 }
 void AgentOverview()
 {
  var saved=SavedAgent;
  var name=new TextBox{Text=S(saved,"name"),MaxLength=80,Margin=new Thickness(0,6,0,0)};AutomationProperties.SetName(name,"Nome do agente");
  async Task Rename(){var words=name.Text.Trim();if(words==""){name.Text=S(agentDraft?.Original??saved,"name");return;}if(words==S(agentDraft?.Original??saved,"name"))return;await Run(async()=>{await SaveAgent("name",words);Told("Nome: "+words+".");});}
  name.LostKeyboardFocus+=async(_,_)=>await Rename();name.PreviewKeyDown+=async(_,e)=>{if(e.Key!=System.Windows.Input.Key.Enter)return;e.Handled=true;await Rename();};
  var pet=Avatar(AgentBot(),72);pet.Margin=new Thickness(0,0,16,0);DockPanel.SetDock(pet,Dock.Left);
  var who=new DockPanel{Margin=new Thickness(0,12,0,12),Children={pet,Stack(Label("Nome",14),name)}};
  var look=Button(LookFor(agent).Description,()=>{
   if(EditPet(agent,S(saved,"name"))){
    if(agentFace!=null)agentFace.Child=Avatar(AgentBot(),32);
    AgentOverview();PaintChatTitle();
   }
   return Task.CompletedTask;
  });
  AutomationProperties.SetName(look,"Pet do agente");
  var folders=Rows(projectData,"folders").ToList();var main=folders.FirstOrDefault(f=>S(f,"id")==S(projectData["project"],"primary_folder"));
  var memory=Muted("Consultando…");var flows=Muted("Consultando…");
  var model=ProviderName(AgentProvider)+" · "+ModelName(AgentProvider,S(saved,"model"));
  var summary=Stack(SettingLine("Máquina do agente","Este computador",Muted(Environment.MachineName)),
   SettingLine("Modelo","",Muted(model)),
   SettingLine("Memórias","",memory),SettingLine("Automações","",flows),
   SettingLine("Pasta principal","",Muted(main==null?"Nenhuma":S(main,"label"))));
  var title=Label("Visão geral",15,true);title.Margin=new Thickness(0,26,0,4);
  ShowSettingsContent("Perfil","",Stack(who,
   SettingLine("Pet do agente","Personalize a cor, o acessório e os movimentos.",look),
   OptionField("role","Função","Ex. Revisor de código"),OptionField("description","Descrição","Objetivo deste agente",600),
   title,summary),ActionButton("Testar agente","play",()=>OpenAgentSettings("instructions")));
  _=Count();
  async Task Count(){
   string owner=agent;
   try{
    var data=await Workspace("memory",new{agent=owner,query=""});memory.Text=Rows(data,"memories").Count().ToString();
    if(!agentSettingsOpen||agent!=owner||settingsSection!="agent")return;
    var list=await Workspace("workflows");
    flows.Text=Rows(list,"workflows").Count(w=>Rows(w,"agents").Any(a=>a.ToString()==owner)).ToString();
   }catch(Exception e)when(Expected(e)){memory.Text=flows.Text="Indisponível";}
  }
 }
 static T? Ancestor<T>(DependencyObject? from) where T:DependencyObject{while(from is not null and not T)from=System.Windows.Media.VisualTreeHelper.GetParent(from)??LogicalTreeHelper.GetParent(from);return from as T;}
 static TextBlock FieldNote(string text,double bottom=18){var note=Muted(text,12);note.Margin=new Thickness(0,2,0,bottom);return note;}
 void AgentInstructions()
 {
  var draft=agentDraft!;var save=ActionButton("Salvar instruções","check",async()=>{await SaveAgent("instructions",draft.Instructions);Told("Instruções salvas.");if(agentSettingsOpen&&settingsSection=="instructions"){EndAgentPreview();AgentInstructions();}},true);save.IsEnabled=draft.Dirty;save.Tag=(Action)(()=>save.IsEnabled=draft.Dirty);
  var text=new TextBox{Text=draft.Instructions,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=260,MaxHeight=520,MaxLength=7000,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,8)};AutomationProperties.SetName(text,"Instruções do agente");
  text.TextChanged+=(_,_)=>{draft.Instructions=text.Text;save.IsEnabled=draft.Dirty;};
  ShowSettingsContent("Personalidade","Use o teste para experimentar as instruções antes de salvar.",Stack(
   OptionChoice("tone","Tom de voz",[("","Padrão"),("Direto","Direto"),("Acolhedor","Acolhedor"),("Técnico","Técnico"),("Formal","Formal")]),
   OptionChoice("style","Formato da resposta",[("","Padrão"),("Breve","Breve"),("Passo a passo","Passo a passo"),("Detalhado","Detalhado")]),
   Section("Instruções","Valem para os próximos pedidos deste agente.",text),PreviewControls()),save);
 }
 async Task AgentWorkSettings()
 {
  var flows=new StackPanel();
  foreach(var item in Rows(await Workspace("workflows"),"workflows").Where(w=>Rows(w,"agents").Any(a=>a.ToString()==agent))){var id=S(item,"id");flows.Children.Add(LinkRow("flow",S(item,"name"),S(item,"schedule")==""?"Executa quando você pedir":S(item,"schedule")+(True(item,"enabled")?"":" · agenda desligada"),async()=>{if(LeaveAgentSettings())await OpenFlowPage(id);}));}
  if(!agentSettingsOpen||settingsSection!="work")return;
  if(flows.Children.Count==0)flows.Children.Add(Muted("Nenhum workflow usa este agente.",13));
  ShowSettingsContent("Rotinas","Os workflows em que este agente tem uma etapa.",flows,ActionButton("Abrir Workflows","flow",()=>Navigate("Automações")));
 }
 async Task AgentContextSettings()
 {
  var data=await Workspace("agent-context",new{agent});var markdown=S(data,"markdown");
  var actions=Row(ActionButton("Copiar","copy",()=>{Clipboard.SetText(markdown);return Task.CompletedTask;}),ActionButton("Salvar .md","file",async()=>{var save=new SaveFileDialog{Filter="Markdown|*.md",FileName="context.md"};if(save.ShowDialog(this)==true)await File.WriteAllTextAsync(save.FileName,markdown);}));
  var body=Stack(Muted("Atualizado automaticamente com as memórias essenciais e os trechos recentes. O histórico completo fica nos chats deste agente."),MarkdownView.Render(markdown));
  if(!agentSettingsOpen||settingsSection!="context")return;
  body.Children.Insert(0,KnowledgeLinks());
  ShowSettingsContent("Conhecimento","Fontes e contexto compartilhado.",body,actions);
 }
}
