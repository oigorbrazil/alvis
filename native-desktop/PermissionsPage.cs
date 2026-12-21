using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
// Seu Alvis → Acesso ao PC: every agent in one list, with the same choice each one has on its own page.
public partial class MainWindow
{
 async Task<UIElement> PermissionOptions()
 {
  var saved=await Workspace("permissions");
  var agents=Rows(saved,"agents").ToList();bool several=agents.Select(a=>S(a,"workspace_name")).Distinct().Count()>1;
  var people=new StackPanel();
  foreach(var item in agents){
   var id=S(item,"id");var name=S(item,"name");int revision=int.Parse(S(item,"revision"));
   people.Children.Add(PermissionRow(Avatar(item,34),name,string.Join(" · ",new[]{ProviderName(S(item,"provider")),several?"perfil "+S(item,"workspace_name"):"",S(item,"project_name")}.Where(x=>x!="")),S(item,"approval"),async level=>{
    if(level=="full"&&!ConfirmFull(name))throw new OperationCanceledException("Acesso total cancelado.");
    await SaveApproval(id,revision,level);revision++;
   }));
  }
  if(agents.Count==0)people.Children.Add(Muted("Nenhum agente por enquanto.",13));
  var meaning=Stack();
  foreach(var level in approvalLevels){
   var title=Label(level.Name,14,true);title.Margin=new Thickness(0,10,0,3);
   meaning.Children.Add(title);meaning.Children.Add(Muted(level.Description,13));
  }
  return Stack(Section("Aprovação de ações","Nos chats locais com Codex. Outros provedores pedem confirmação para editar o projeto.",meaning),
   Section("Agentes","A escolha vale também para as divisões. Novos agentes começam pedindo aprovação.",people),
   Section("Controle do PC","Para pedidos como “abra a Calculadora e some 12 com 30”.",PcControlOption()));
 }
 ComboBox PermissionChoice(string name,string selected,Func<string,Task> save)=>SavedChoice(name,permissionChoices,selected,save,220);
 UIElement PermissionRow(UIElement face,string name,string detail,string mode,Func<string,Task> save,bool enabled=true)
 {
  var line=new Grid();line.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});line.ColumnDefinitions.Add(new ColumnDefinition());line.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});line.Children.Add(face);
  var labels=Stack(OneLine(Label(name,14,true)),Muted(detail,12.5));labels.Margin=new Thickness(13,0,16,0);labels.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(labels,1);line.Children.Add(labels);
  var choice=PermissionChoice("Permissão de "+name,mode,save);CompactChoice(choice);choice.IsEnabled=enabled;choice.VerticalAlignment=VerticalAlignment.Center;AutomationProperties.SetHelpText(choice,detail);Grid.SetColumn(choice,2);line.Children.Add(choice);
  var row=ItemDivider(line);row.Padding=new Thickness(0,12,0,12);return row;
 }
}
