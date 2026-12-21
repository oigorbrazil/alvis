using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;

public partial class MainWindow
{
 static readonly (string Id,string Name,string Description,string Icon)[] approvalLevels=[
  ("ask","Pedir aprovação","O Codex pede sua autorização para editar arquivos protegidos ou acessar a rede por comandos.","shield"),
  ("auto","Aprovar por mim","O Codex edita o projeto e avalia solicitações adicionais. Ações de risco podem ser bloqueadas ou exigir sua aprovação.","sparkles"),
  ("full","Acesso total","Permite ao Codex acessar a internet e alterar arquivos em todo o computador, com as permissões do seu usuário.","laptop")];

 JsonNode? ChatRights()=>S(ProfileOf(agent),"preferences") is {Length:>0} raw?JsonNode.Parse(raw):null;
 string ApprovalLevel=>S(ChatRights(),"approval") switch{"full"=>"full","auto"=>"auto",_=>"ask"};
 string ApprovalName(string provider)=>S(ChatRights(),"autonomy")=="suggest"?"Só sugerir":
  approvalLevels.First(o=>o.Id==(provider=="codex"?ApprovalLevel:"ask")).Name;
 bool ConfirmFull(string name)=>InApp.Show(this,
  $"Permitir acesso total a {name} nas conversas locais com Codex?\n\nO agente poderá executar comandos, usar a internet e alterar ou excluir arquivos fora do projeto sem pedir nova confirmação. A escolha vale para as próximas mensagens, inclusive nas divisões.",
  "Ativar acesso total?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;

 async Task SaveApproval(string owner,int revision,string level)
 {
  await Workspace("permissions",new{agent=owner,revision,approval=level,confirmed=level=="full"});
  if(agent!=owner||messages is null)return;
  var fresh=await Workspace("project");
  if(agent!=owner)return;
  projectData=fresh;
  if(agentDraft!=null&&ProfileOf(owner) is {} profile)agentDraft.Original=profile.DeepClone();
  if(write!=null)write.IsChecked=EditsByDefault();
  paintComposer?.Invoke();PaintPanel();
  if(Deck is {} group)foreach(var side in group.Items)side.PaintApproval?.Invoke();
 }
 UIElement ApprovalSettings()
 {
  var profile=SavedAgent;var current=ApprovalLevel;
  var owner=agent;var old=AgentOptions();
  var intro=Label("Como o agente deve aprovar ações?",15,true);
  intro.Margin=new Thickness(0,0,0,5);
  var help=Muted("Vale para o chat principal e todas as divisões deste agente com Codex. A mudança se aplica aos próximos pedidos.");
  help.Margin=new Thickness(0,0,0,12);
  var panel=Stack(intro,help);
  if(S(old,"autonomy")=="suggest")panel.Children.Add(Muted("Este agente está em Só sugerir. Escolha uma opção para sair desse modo."));
  foreach(var choice in approvalLevels){
   bool selected=choice.Id==current&&S(old,"autonomy")!="suggest";
   var line=new DockPanel();
   var ink=Tone(choice.Id=="full"?"Warn":selected?"Accent":"Muted");
   var icon=Symbol(choice.Icon,18,ink);icon.Margin=new Thickness(0,0,12,0);
   DockPanel.SetDock(icon,Dock.Left);line.Children.Add(icon);
   if(selected){var check=Symbol("check",18,ink);check.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(check,Dock.Right);line.Children.Add(check);}
   var title=Label(choice.Name,14,true);if(choice.Id=="full")title.Foreground=ink;
   var note=Muted(choice.Description,13);note.Margin=new Thickness(0,3,0,0);
   line.Children.Add(Stack(title,note));
   var row=Plain(line,choice.Name,async()=>{
    if(agent!=owner||selected||choice.Id=="full"&&!ConfirmFull(S(profile,"name")))return;
    await SaveApproval(owner,int.Parse(S(profile,"revision")),choice.Id);
    if(agent==owner&&settingsSection=="rules")await AgentOptionsPage("rules");
   });
   row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
   row.Padding=new Thickness(13,11,13,11);row.Margin=new Thickness(0,1,0,1);
   Corner.SetRadius(row,new CornerRadius(10));row.Background=selected?Tone("Selection"):Brushes.Transparent;
   AutomationProperties.SetHelpText(row,choice.Description);AutomationProperties.SetItemStatus(row,selected?"Selecionado":"");
   panel.Children.Add(row);
  }
  var detail=Muted("Com Claude e Antigravity, o Alvis pergunta antes de permitir edições no projeto. Conectores, controle do PC e dispositivos mantêm suas permissões próprias.",12.5);
  detail.Margin=new Thickness(0,12,0,14);panel.Children.Add(detail);
  return panel;
 }
 // The local choice travels with the message. The service checks it again when the queue starts it.
 bool PrepareApproval(JsonObject command,string provider,bool other=false)
 {
  if(VoiceChat)return true;
  if(S(ChatRights(),"autonomy")=="suggest"){command["mode"]="read-only";return true;}
  if(provider=="codex"&&!other){
   command["approval"]=ApprovalLevel;
   return true;
  }
  if(Smoke)return true;
  var answer=InApp.Show(this,"Permitir que este pedido altere arquivos do projeto?\n\nEscolha Não para enviar somente em leitura ou Cancelar para voltar à mensagem.",
   "Permissão do pedido",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
  if(answer==MessageBoxResult.Cancel)return false;
  command["mode"]=answer==MessageBoxResult.Yes?"write":"read-only";
  return true;
 }
}
