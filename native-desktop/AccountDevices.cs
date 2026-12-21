using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 Border DevicesSection()
 {
  var body=new StackPanel();
  var devices=opusData?["devices"] is JsonArray?Rows(opusData,"devices").OrderByDescending(d=>True(d,"here")).ToList():null;
  if(opusStale)body.Children.Add(Muted("Sem conexão com o serviço de contas. Atualize para ver os aparelhos.",13));
  else if(True(opusData,"devicesMissing"))body.Children.Add(Muted("A lista de aparelhos está indisponível.",13));
  else if(devices is null)body.Children.Add(Muted("Lendo os aparelhos…",13));
  else foreach(var device in devices)body.Children.Add(DeviceRow(device));
  if(opusStale||devices is null||!devices.Any(d=>True(d,"here")))body.Children.Add(Button("Sair da conta",SignOutAlvis));
  if(phoneError!="")body.Children.Add(Muted(phoneError,13));
  if(devices?.Count>1)
  {
   var others=Button("Sair dos outros aparelhos",async()=>{
    if(!Smoke&&InApp.Show(this,"Sair da conta nos outros aparelhos? Eles podem levar até uma hora para pedir um novo login.","Outros aparelhos",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    await RevokePhone();
    try{await Alvis(new{action="leave-others"});Told("Os outros aparelhos saíram da conta.");PaintAccounts();}
    finally{ResumePhone();}
   });
   others.Margin=new Thickness(0,14,0,0);body.Children.Add(others);
  }
  return Section("Aparelhos","Escolha o que cada aparelho pode acessar neste PC enquanto o Alvis estiver aberto. Para conectar, transferir arquivos ou pedir tarefas de leitura, abra Dispositivos.",body,"laptop");
 }

 readonly HashSet<string> openPermissions=new();
 // What sits at the end of a row has one height, and no room of its own below it.
 const int RowControl=30;
 static void RowShape(Button button)
 {
  button.Height=RowControl;button.Margin=new Thickness(0);button.Padding=new Thickness(11,0,11,0);button.Background=Brushes.Transparent;button.VerticalAlignment=VerticalAlignment.Center;
 }
 // The arrow turns with the permissions it opens under the row.
 Button PermissionsToggle(string id,string name,StackPanel options)
 {
  var turn=new RotateTransform(options.Visibility==Visibility.Visible?270:90);var arrow=Symbol("chevron",13,Tone("Muted"));arrow.Margin=new Thickness(7,0,0,0);arrow.RenderTransformOrigin=new Point(.5,.5);arrow.RenderTransform=turn;
  var button=Button("Permissões",()=>{
   bool open=options.Visibility!=Visibility.Visible;options.Visibility=open?Visibility.Visible:Visibility.Collapsed;turn.Angle=open?270:90;
   if(open)openPermissions.Add(id);else openPermissions.Remove(id);return Task.CompletedTask;
  });
  button.Content=Across(Label("Permissões",13),arrow);RowShape(button);button.Padding=new Thickness(11,0,9,0);button.Margin=new Thickness(0,0,4,0);button.ToolTip="O que "+name+" pode acessar neste PC";return button;
 }
 UIElement DeviceRow(JsonNode device)
 {
  string id=S(device,"id"),name=S(device,"name"),system=S(device,"system"),seen=S(device,"seen");
  bool here=True(device,"here"),android=device["permissions"] is JsonArray;
  var line=new DockPanel{MinHeight=60};
  var icon=Symbol(android?"phone":system.StartsWith("Linux")?"server":"laptop",19);
  icon.Margin=new Thickness(2,0,14,0);
  DockPanel.SetDock(icon,Dock.Left);line.Children.Add(icon);
  var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  DockPanel.SetDock(actions,Dock.Right);line.Children.Add(actions);
  // A repaint after a refresh keeps the permissions the person opened.
  var options=new StackPanel{Visibility=openPermissions.Contains(id)?Visibility.Visible:Visibility.Collapsed,Margin=new Thickness(32,0,0,12)};
  var heading=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
  heading.Children.Add(OneLine(Label(name,14,true)));
  if(here)
  {
   var badge=Pill("Este aparelho");badge.Margin=new Thickness(10,0,0,0);heading.Children.Add(badge);
   var leave=Button("Sair da conta",SignOutAlvis);RowShape(leave);actions.Children.Add(leave);
  }
  else
  {
   if(S(device,"pc")!="")ComputerPermissions(device,actions,options);
   if(android)
   {
    actions.Children.Add(PermissionsToggle(id,name,options));
    var checks=new Dictionary<string,CheckBox>();
    void Permission(string key,string title,string detail)
    {
     var check=Option(title,detail,device["permissions"]!.AsArray().Any(v=>v?.ToString()==key),_=>Task.CompletedTask);
     checks[key]=check;options.Children.Add(check);
    }
    var coverage=Muted(True(device,"limited")?"As permissões anteriores valem nos projetos já autorizados. Ao salvar, a seleção valerá para todos os projetos com pasta deste PC.":"As permissões valem neste PC, para todos os projetos com pasta.",13);
    coverage.Margin=new Thickness(0,12,0,8);options.Children.Add(coverage);
    Permission("manage","Gerenciar projetos","Ver arquivos, configurar agentes, responder aprovações e criar rotinas de leitura.");
    Permission("write","Editar arquivos","Permitir que os agentes alterem os arquivos dos projetos.");
    Permission("notebook","Anotações","Consultar e editar as anotações de todos os projetos.");
    Permission("notes","Second Brain","Consultar e editar todo o cofre, inclusive as anotações.");
    options.Children.Add(Button("Salvar permissões",async()=>{
     var permissions=checks.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).ToArray();
     await Alvis(new{action="device-rights",device=id,permissions});PaintAccounts();
     status.Text="Permissões atualizadas. Atualize a sessão no celular.";
    },true));
   }
   var remove=IconButton("trash","Remover",async()=>{
    if(!Smoke&&InApp.Show(this,$"Desvincular {name} da sua conta? Para conectar novamente, será preciso entrar nesse aparelho. Os dados locais serão preservados.","Remover aparelho",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    await Alvis(new{action="remove-device",device=id});Told("Aparelho removido.");StopComputer(id);PaintAccounts();_=SyncPhones();
   },RowControl);
   remove.Content=Symbol("trash",16,Tone("Muted"));remove.MouseEnter+=(_,_)=>remove.Content=Symbol("trash",16,Tone("Danger"));remove.MouseLeave+=(_,_)=>remove.Content=Symbol("trash",16,Tone("Muted"));
   remove.ToolTip="Desvincular "+name;remove.VerticalAlignment=VerticalAlignment.Center;Corner.SetRadius(remove,new CornerRadius(8));System.Windows.Automation.AutomationProperties.SetHelpText(remove,"Desvincular "+name);actions.Children.Add(remove);
  }
  var about=Stack(heading,Muted(system+(seen==""?"":" · Último contato em "+DateLabel(seen,true)),12));
  if(!here && S(device,"pc")!="")
  {
   var access=new List<string>();
   if(True(device,"screen")&&True(device,"automatic"))access.Add("Tela sem confirmação");
   if(True(device,"mouse"))access.Add("Mouse");
   if(True(device,"keyboard"))access.Add("Teclado");
   if(True(device,"clipboard"))access.Add("Área de transferência");
   if(True(device,"audio"))access.Add("Áudio");
   if(S(device,"transfer")!="")access.Add("Transferência de arquivos");
   if(S(device,"agent")!="")access.Add("Agente em leitura");
   about.Children.Add(Muted(id[..Math.Min(8,id.Length)]+" · "+(access.Count==0?"Sem acesso a este PC":string.Join(" · ",access)),12));
  }
  about.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(about);
  return new Border{Child=Stack(line,options),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1)};
 }
}
