using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Text.Json.Nodes;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task VpsPage()
 {
  var devices=new StackPanel();
  devices.Children.Add(Muted("Consultando a conta…"));
  var setup=Stack(
   Section("Servidor Linux","Use um VPS com systemd e Python 3.11 ou mais recente. O pacote inclui o instalador e o guia em português.",
    ActionButton("Salvar instalador do VPS","cloud",SaveVpsPackage,true),"cloud"),
   Section("Como configurar","1. Envie o ZIP ao servidor e extraia a pasta Alvis-VPS. Entre por SSH como um usuário dedicado e execute o instalador.",
    Stack(Label("cd Alvis-VPS && bash install.sh",14,true),
     Muted("\n2. Entre com a conta do Android. Selecione o celular e as pastas que ele poderá acessar em cada perfil.\n\n3. Conecte o Codex ou o Claude no próprio servidor. No Android, abra Sessões e escolha o nome do servidor."))),
   Section("Aparelhos Linux","O último contato indica quando o aparelho se comunicou com a conta. Confira a disponibilidade em Sessões no Android.",devices),
   LinkRow("user","Gerenciar conta","Veja os aparelhos vinculados ao Alvis.",()=>OpenAppSettings("accounts")));
  SettingsPage("VPS","Use os agentes pelo Android com o PC desligado. Os perfis, arquivos e logins do servidor são independentes dos deste computador.",setup,IconButton("refresh","Atualizar servidores",VpsPage));
  await LoadOpus();
  if(OpusIn)await RefreshOpus();
  devices.Children.Clear();
  if(!OpusIn){devices.Children.Add(Muted("Entre na conta do Alvis para ver seus aparelhos."));return;}
  if(opusStale||opusData?["devices"] is not JsonArray){devices.Children.Add(Muted("Não foi possível atualizar os aparelhos. Confira sua conexão."));return;}
  foreach(var device in Rows(opusData,"devices").Where(d=>S(d,"system").StartsWith("Linux",StringComparison.OrdinalIgnoreCase))){
   var seen=S(device,"seen");
   devices.Children.Add(Stack(Label(S(device,"name"),14,true),Muted(S(device,"system")+(seen==""?"":" · Último contato em "+DateLabel(seen,true)))));
  }
  if(devices.Children.Count==0)devices.Children.Add(Muted("Nenhum aparelho Linux vinculado a esta conta."));
 }

 async Task SaveVpsPackage()
 {
  var folder=Path.GetDirectoryName(S(PhoneLauncher(),"script"));
  if(string.IsNullOrWhiteSpace(folder))throw new IOException("Não foi possível localizar os arquivos do Alvis.");
  var source=Path.GetFullPath(Path.Combine(folder,"..","assets","alvis-vps.zip"));
  if(!File.Exists(source))throw new IOException("Instale a versão completa do Alvis para obter o pacote do VPS.");
  var dialog=new Microsoft.Win32.SaveFileDialog{Title="Salvar instalador do VPS",FileName="Alvis-VPS.zip",Filter="Arquivo ZIP|*.zip"};
  if(dialog.ShowDialog(this)!=true)return;
  var destination=dialog.FileName;
  await Task.Run(()=>File.Copy(source,destination,true));
  status.Text="Instalador do VPS salvo em "+destination;
 }
}
