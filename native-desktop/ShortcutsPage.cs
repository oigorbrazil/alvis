using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
// Configurações → Atalhos: the keys that already work. Each one is handled where it is used, so change this list together with it.
public partial class MainWindow
{
 record Shortcut(string Keys,string Does);
 (string Title,string Detail,Shortcut[] Keys)[] ShortcutGroups()
 {
  string line=SendsWithCtrl?"Enter":"Shift+Enter",other=S(behavior,"during")=="now"?"Pôr a mensagem na fila enquanto o agente trabalha":"Parar o agente e enviar a mensagem agora";
  return [
   ("Em qualquer tela","O Ctrl+B vale nas telas em que a lista lateral pode ser escondida.",[
    new("Ctrl+K","Buscar em tudo, ou fechar a busca"),
    new("Ctrl+Shift+A","Ver os avisos, ou fechar a lista"),
    new("Ctrl+B","Mostrar ou esconder a lista lateral"),
    new("Alt+←","Voltar no histórico"),new("Alt+→","Avançar no histórico")]),
   ..TalkKey is {} talk&&(VoiceModel.Ready||Smoke)?[("Falar com o assistente","Vale em qualquer programa. Para trocar, abra Seu Alvis → Microfone e leitura.",new Shortcut[]{new(talk.Name.Replace(" ",""),"Segurar para falar e soltar para enviar; também interrompe a resposta")})]:Array.Empty<(string,string,Shortcut[])>(),
   ("Escrever mensagens","A tecla de enviar segue a sua escolha em Mensagens.",[
    new(SendKey,"Enviar a mensagem"),new(line,"Quebrar a linha"),
    new("Ctrl+Shift+Enter",other),
    new("Ctrl+V","Colar texto, ou anexar a imagem ou os arquivos copiados")]),
   ("Lista de conversas","Use a tecla Tab até chegar à conversa na lista lateral.",[
    new("F2","Renomear a conversa"),new("Delete","Mandar a conversa para a Lixeira")]),
   ("Busca","Com a busca em tudo aberta.",[new("↑ ↓","Escolher um resultado"),new("Enter","Abrir o resultado"),new("Esc","Fechar a busca")]),
   ("Formulários","Nas janelas de criar, editar e renomear.",[new("Enter","Confirmar, fora dos campos de várias linhas"),new("Esc","Cancelar e fechar")])
  ];
 }
 static UIElement KeyCaps(string keys)
 {
  var row=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
  foreach(var key in keys.Split('+',' ')){
   var name=Label(key,12.5,true);name.TextAlignment=TextAlignment.Center;
   row.Children.Add(new Border{Child=name,MinWidth=26,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1,1,1,2),CornerRadius=new CornerRadius(6),Padding=new Thickness(7,3,7,3),Margin=new Thickness(5,0,0,0)});
  }
  return row;
 }
 UIElement ShortcutOptions()
 {
  var body=new StackPanel();
  foreach(var (title,detail,keys) in ShortcutGroups()){
   var rows=new StackPanel();
   foreach(var shortcut in keys){
    var caps=KeyCaps(shortcut.Keys);var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
    var does=Label(shortcut.Does,14);does.VerticalAlignment=VerticalAlignment.Center;does.Margin=new Thickness(0,0,20,0);Grid.SetColumn(caps,1);row.Children.Add(does);row.Children.Add(caps);
    AutomationProperties.SetName(does,shortcut.Does+": "+shortcut.Keys);rows.Children.Add(new Border{Child=row,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,11,0,11)});
   }
   if(title=="Escrever mensagens"){var change=Button("Mudar a tecla de enviar",()=>OpenAppSettings("conversations"));change.HorizontalAlignment=HorizontalAlignment.Left;change.Margin=new Thickness(0,4,0,0);rows.Children.Add(change);}
   body.Children.Add(SettingGroup(title,rows,detail));
  }
  return body;
 }
}
