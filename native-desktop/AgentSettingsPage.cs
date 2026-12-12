using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using System.IO;

namespace OpusAgent.Native;
public partial class MainWindow
{
 sealed class AgentSettingsDraft
 {
  public string Name="",Model="",Instructions="";
  public JsonNode Original=new JsonObject();
  public bool Dirty=>Name!=S(Original,"name")||Model!=S(Original,"model")||Instructions!=S(Original,"instructions");
 }
 AgentSettingsDraft? agentDraft;
 bool agentSettingsDocked;
 bool LeaveAgentSettings()
 {
  if(agentSettingsOpen&&agentDraft?.Dirty==true&&MessageBox.Show(this,"Sair das configurações sem salvar as alterações deste agente?","Alterações não salvas",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
  if(agentSettingsDocked&&contextPane is not null){contextPane.Content=null;contextOpen=false;ArrangeChat();}
  agentSettingsOpen=false;agentSettingsDocked=false;agentDraft=null;return true;
 }
 async Task OpenAgentSettings(string section="agent",string query="",string quotaProvider="")
 {
  if(!agentSettingsOpen){
   RememberComposer();projectData=await Workspace("project");
   var owner=Rows(projectData,"profiles").Single(x=>S(x,"id")==agent&&!True(x,"execution_only"));
   agentDraft=new(){Name=S(owner,"name"),Model=S(owner,"model"),Instructions=S(owner,"instructions"),Original=owner.DeepClone()};
   settingsQuery="";
  }
  agentSettingsDocked=chatGrid is not null&&messages is not null&&route=="Agentes";
  agentSettingsOpen=true;settingsSection=section;if(section=="usage")quotaDetailsProvider=quotaProvider;
  if(agentSettingsDocked)BuildAgentSettingsPane();
  else {generation++;messages=null;BuildSettingsFrame("Configurações do agente",agentDraft!.Name+" · alterações aplicadas aos próximos pedidos.",agentSettingsSections,CloseAgentSettings,id=>OpenAgentSettings(id));}
  switch(section){
   case "knowledge":await AgentKnowledge(query);break;
   case "context":await AgentContextSettings();break;
   case "access":await ProjectSettings(projectData["project"]!);break;
   case "usage":await AgentUsageSettings();break;
   default:await AgentIdentitySettings();break;
  }
 }
 async Task CloseAgentSettings(){var docked=agentSettingsDocked;if(!LeaveAgentSettings())return;settingsDetail=null;if(docked)return;projectData=await Workspace("project");await ChatScreen();}
 async Task SaveAgentSettings()
 {
  var draft=agentDraft!;
  var saved=await Workspace("edit-agent",new{agent,revision=int.Parse(S(draft.Original,"revision")),name=draft.Name,model=draft.Model,instructions=draft.Instructions});
  draft.Original=saved["profile"]!.DeepClone();draft.Name=S(draft.Original,"name");draft.Model=S(draft.Original,"model");draft.Instructions=S(draft.Original,"instructions");
  projectData=await Workspace("project");catalog=await Workspace("projects");if(chatAgentTitle is not null)chatAgentTitle.Text=draft.Name;updateRoster?.Invoke();await OpenAgentSettings("agent");status.Text="Configurações do agente salvas.";
 }
 async Task AgentIdentitySettings()
 {
  var draft=agentDraft!;
  var name=new TextBox{Text=draft.Name,MaxLength=80,Margin=new Thickness(0,6,0,16)};name.TextChanged+=(_,_)=>draft.Name=name.Text;
  var modelList=await api.Call("/api/models");var models=new ComboBox{IsEditable=true,MinWidth=0,Margin=new Thickness(0,6,0,16),ItemsSource=Rows(modelList["catalog"]?["providers"],S(draft.Original,"provider")).Select(m=>S(m,"id")).ToArray(),Text=draft.Model};
  models.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,_)=>draft.Model=models.Text));
  var instructions=new TextBox{Text=draft.Instructions,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=150,MaxHeight=280,MaxLength=7000,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,6,0,12)};instructions.TextChanged+=(_,_)=>draft.Instructions=instructions.Text;
  System.Windows.Automation.AutomationProperties.SetName(name,"Nome do agente");System.Windows.Automation.AutomationProperties.SetName(models,"Modelo padrão do agente");System.Windows.Automation.AutomationProperties.SetName(instructions,"Instruções do agente");
  var identity=Stack(Label("Nome",13,true),name,Muted("Provedor · "+(S(draft.Original,"provider")=="claude"?"Claude":"Codex")));
  var instructionsTitle=Label("Instruções",13,true);instructionsTitle.Margin=new Thickness(0,16,0,0);
  var behavior=Stack(Label("Modelo padrão",13,true),models,Muted("Deixe vazio para usar o padrão do provedor. O modelo de um pedido pode ser escolhido no chat.",12),instructionsTitle,instructions,Muted("Estas instruções acompanham os próximos pedidos deste agente, em todos os seus chats.",12));
  var discard=Button("Descartar alterações",async()=>{var original=draft.Original;agentDraft=new(){Name=S(original,"name"),Model=S(original,"model"),Instructions=S(original,"instructions"),Original=original};await OpenAgentSettings("agent");});
  ShowSettingsContent("Agente","Configure apenas este agente. Os chats e o provedor permanecem vinculados a ele.",Stack(Section("Identidade","Como o agente aparece neste perfil.",identity),Section("Modelo e instruções","O pedido em andamento mantém a configuração com que iniciou.",behavior),discard),ActionButton("Salvar alterações","check",SaveAgentSettings,true));
 }
 async Task AgentContextSettings()
 {
  var data=await Workspace("agent-context",new{agent});var markdown=S(data,"markdown");
  var actions=Row(ActionButton("Copiar","copy",()=>{Clipboard.SetText(markdown);return Task.CompletedTask;}),ActionButton("Salvar .md","file",async()=>{var save=new SaveFileDialog{Filter="Markdown|*.md",FileName="context.md"};if(save.ShowDialog(this)==true)await File.WriteAllTextAsync(save.FileName,markdown);}));
  var body=Stack(Muted("Atualizado automaticamente com as memórias essenciais e os trechos recentes. O histórico completo fica nos chats deste agente."),MarkdownView.Render(markdown));
  ShowSettingsContent("Contexto .md","Resumo compartilhado entre os chats deste agente.",body,actions);
 }
}
