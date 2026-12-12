using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace OpusAgent.Native;
public partial class MainWindow
{
 static string InstallationLabel(string value)=>value switch{"managed"=>"Gerenciada pelo Opus","local"=>"Instalação local","missing"=>"Não instalada","existing"=>"Instalação externa",_=>"Estado indisponível"};
 async Task Integrations()
 {
  var data=await api.Call("/api/components");var components=new StackPanel();
  foreach(var component in Rows(data,"components")){
   var clients=Row(Pill("Codex · "+InstallationLabel(S(component,"codex"))),Pill("Claude · "+InstallationLabel(S(component,"claude"))));clients.Margin=new Thickness(0,8,0,14);
   var install=Button("Instalar",async()=>{await api.Call("/api/components",new{name=S(component,"name"),action="install"});await Integrations();},true);install.IsEnabled=S(component,"codex")=="missing"||S(component,"claude")=="missing";
   var update=Button("Atualizar",async()=>{await api.Call("/api/components",new{name=S(component,"name"),action="update"});await Integrations();});update.IsEnabled=S(component,"codex")=="managed"||S(component,"claude")=="managed";
   components.Children.Add(ItemDivider(Stack(Label(S(component,"name"),17,true),clients,Row(install,update))));
  }
  if(!Rows(data,"components").Any())components.Children.Add(Muted("As skills disponíveis serão exibidas quando o serviço local informar o estado da instalação."));
  var content=Stack(Section("Skills","Instale e atualize os componentes em cada cliente. Cópias locais acompanham o próprio repositório.",components,"sparkles"));
  var tools=new StackPanel();foreach(var client in new[]{"codex","claude"}) {
   var result=new StackPanel();var controls=Row(Button("Configurar Context7",async()=>{await api.Call("/api/integrations/context7",new{client});result.Children.Clear();result.Children.Add(Pill("Context7 configurado",true));}),Button("Verificar RTK",async()=>{var status=await api.Call("/api/integrations/rtk");result.Children.Clear();if(S(status,"state")!="installed"){result.Children.Add(Muted("O RTK ainda não está instalado neste computador."));if(S(status,"install")!=""){result.Children.Add(ReadableText(S(status,"install")));result.Children.Add(IconButton("copy","Copiar comando de instalação",()=>{Clipboard.SetText(S(status,"install"));return Task.CompletedTask;}));}return;}bool configured=S(status["clients"],client)=="configured";result.Children.Add(Pill(configured?"RTK ativo neste cliente":"RTK disponível",configured));result.Children.Add(Button(configured?"Desativar RTK":"Ativar RTK",async()=>{await api.Call("/api/integrations/rtk",new{client,action=configured?"disable":"enable"});result.Children.Clear();result.Children.Add(Pill(configured?"RTK desativado":"RTK ativado",!configured));}));}));
   tools.Children.Add(ItemDivider(Stack(Label(client=="codex"?"Codex":"Claude",17,true),controls,result)));
  }
  content.Children.Add(Section("Ferramentas dos agentes","Context7 consulta documentação de bibliotecas. RTK organiza a saída dos comandos para reduzir o contexto.",tools,"plug"));
  var actions=Row(ActionButton("Detectar CLIs","search",async()=>{var clis=await api.Call("/api/clis");ReadDocument("Agentes instalados",string.Join("\n\n",Rows(clis,"clis").Select(c=>"## "+S(c,"label")+"\n\n"+(True(c,"installed")?"Instalado":"Não instalado")+" · "+S(c,"version"))));}),IconButton("cloud","Verificar atualizações",async()=>{var update=await api.Call("/api/updates");ReadDocument("Atualização do Opus Agent","Versão local · "+S(update,"version")+"\n\n"+S(update,"howto")+"\n\n"+S(update["latest"],"title"));}));
  SettingsPage("Integrações","Skills e ferramentas que acompanham o trabalho dos seus agentes.",content,actions);
 }
}
