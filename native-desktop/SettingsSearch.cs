using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;
// Every option of the settings, in the order of its page. The side list, its search and Ctrl+K read from here.
// The mark is what finds the option on the page: the title of its section or the accessible name of its control.
public partial class MainWindow
{
 record SettingsOption(string Section,string Name,string Detail,string Keywords="",string Mark="");
 record SettingsHit(SettingsDestination Section,SettingsOption? Option){public string Name=>Option?.Name??Section.Name;}
 const int SettingsShown=12;
 static readonly SettingsOption[] settingsOptions=[
  new("appearance","Tema","Claro, escuro ou igual ao do Windows.","modo noturno dark light sistema"),
  new("appearance","Tamanho do texto","Pequeno, padrão, grande ou muito grande.","letra fonte zoom escala aumentar diminuir maior menor"),
  new("appearance","Fonte do chat","Fonte das mensagens e respostas dos agentes.","letra conversa inter serifa georgia segoe ui consolas monoespaçada prévia"),
  new("appearance","Fonte do código","Fonte dos trechos de código e comandos.","letra monoespaçada terminal"),
  new("conversations","Tecla para enviar","Enter ou Ctrl+Enter.","quebrar linha mensagem"),
  new("conversations","Mensagem enviada durante o trabalho","Orientar o agente, esperar na fila ou parar e enviar agora.","orientar interromper parar fila ocupado"),
  new("conversations","Mostrar os passos abertos","O que o agente leu, alterou e executou em cada resposta.","atividade ferramentas detalhes"),
  new("notifications","Perguntas","Avisar quando um agente ou workflow espera por você.","aviso alerta aprovação"),
  new("notifications","Conclusões","Avisar quando um agente terminar.","aviso alerta pronto terminou"),
  new("notifications","Falhas","Avisar quando um pedido falhar ou a cota acabar.","aviso alerta erro"),
  new("notifications","Avisos de workflows","Avisar quando um workflow terminar ou falhar.","alerta agendamento rotina automação",Mark:"Workflows"),
  new("notifications","Mostrar um trecho da mensagem","O começo da resposta aparece no aviso.","prévia privacidade esconder conteúdo"),
  new("notifications","Som","Som de notificação do Windows.","barulho áudio mudo"),
  new("notifications","Silenciar agora","Por 1 hora, 4 horas ou até amanhã.","não perturbe incomodar pausar avisos",Mark:"Silenciar avisos"),
  new("notifications","Silenciar todos os dias","Um horário fixo de silêncio.","noite não perturbe incomodar horário"),
  new("notifications","Perguntas passam pelo silêncio","Avisar mesmo em silêncio quando um agente espera você.","exceção"),
  new("notifications","Enviar aviso de teste","Ver como o aviso aparece.","testar notificação"),
  new("accounts","Conta do Alvis","Criar conta, entrar, nome, aparelhos e sair.","login entrar criar cadastro sair e-mail google microsoft github apple discord perfil aparelhos sessões",Mark:"Conta do Alvis"),
  new("accounts","Atividade","Tokens, mensagens e dias ativos do último ano.","uso estatística sequência pico modelo custo",Mark:"Conta do Alvis"),
  new("providers","Provedor padrão","Com qual IA os novos agentes começam.","claude codex novo agente"),
  new("providers","Adicionar provedor","Conectar uma conta de IA.","login conectar outra conta"),
  new("providers","Conta do Codex","Plano, validade, outras contas e login.","openai chatgpt login entrar sair plano assinatura aparelhos",Mark:"Codex"),
  new("providers","Conta do Claude","Plano, organização, outras contas e login.","anthropic login entrar sair plano assinatura aparelhos",Mark:"Claude"),
  new("limits","Uso e custo","Custo estimado e tokens por dia, modelo e agente.","gasto consumo gráfico preço estatística dólar cache",Mark:"Detalhamento"),
  new("limits","Cota restante","Quanto resta do Claude e do Codex.","uso consumo limite tokens semana 5 horas"),
  new("limits","Avisar sobre a cota","Avisar quando restar 10%, 20% ou 30%.","alerta limite acabando"),
  new("limits","Quando a cota acabar","Perguntar antes ou continuar com o outro provedor.","trocar limite reserva"),
  new("limits","Leituras ao mesmo tempo","Quantos pedidos de leitura rodam juntos.","paralelo simultâneo"),
  new("connectors","Adicionar por endereço","Conectar um serviço que tem um servidor MCP.","conector personalizado mcp url"),
  new("behavior","Alvis Pratiques","Modo de trabalho dos agentes.","rápido inteligente rigoroso práticas testes revisão planejamento","Modo de trabalho"),
  new("behavior","Abrir com o Windows","Iniciar junto com o computador.","inicialização automático ligar"),
  new("behavior","Continuar em segundo plano","Ficar ao lado do relógio ao fechar a janela.","bandeja minimizar sair encerrar"),
  new("behavior","Reabrir onde parei","Voltar à última conversa ao abrir.","restaurar sessão"),
  new("behavior","Ligar o agendador automaticamente","Para os workflows rodarem no horário.","automação rotina"),
  new("behavior","Manter o computador acordado","Na tomada, enquanto houver algo agendado.","suspender dormir energia"),
  new("data","Fazer cópia de segurança","Um arquivo com agentes, conversas e workflows.","backup exportar salvar",Mark:"Fazer cópia"),
  new("data","Restaurar cópia","Voltar ao estado de uma cópia.","backup importar recuperar"),
  new("data","Prazo da Lixeira","Por quanto tempo dá para restaurar.","dias excluir apagar"),
  new("data","Onde ficam os arquivos","Abrir as pastas de dados.","disco pasta lugar local"),
  new("storage","Limpar cópias antigas","Liberar espaço das versões anteriores.","espaço disco apagar gb",Mark:"Limpar"),
  new("updates","Verificar atualizações","Procurar uma versão nova.","atualizar github"),
  new("updates","Sobre o Alvis","Versão instalada.","aplicativo número")
 ];
 IEnumerable<SettingsOption> SettingsOptions()=>settingsOptions.Concat(ShortcutGroups().SelectMany(g=>g.Keys).Select(k=>new SettingsOption("shortcuts",k.Does,k.Keys,"tecla teclado atalho",k.Does+": "+k.Keys)));
 // A title that starts with the words comes first, then one that has them, then the rest of what describes it.
 List<SettingsHit> FindSettings(string query,int most=SettingsShown)
 {
  query=query.Trim();if(query=="")return[];var sections=appSettingsSections.ToDictionary(s=>s.Id);
  int Rank(string name,string rest)=>reading.IsPrefix(name,query,Loose)?0:reading.IndexOf(name,query,Loose)>=0?1:Matches(name,query)?2:Matches(name+" "+rest,query)?3:-1;
  return appSettingsSections.Select(s=>(Hit:new SettingsHit(s,null),Rank:Rank(s.Name,s.Description+" "+s.Keywords)))
   .Concat(SettingsOptions().Select(o=>(Hit:new SettingsHit(sections[o.Section],o),Rank:Rank(o.Name,o.Detail+" "+o.Keywords+" "+sections[o.Section].Name))))
   .Where(x=>x.Rank>=0).OrderBy(x=>x.Rank).Select(x=>x.Hit).Take(most).ToList();
 }
 Task OpenSetting(SettingsHit hit)=>OpenAppSettings(hit.Section.Id,hit.Option is {} option?option.Mark==""?option.Name:option.Mark:"");
 FrameworkElement? SettingOnPage(string mark)
 {
  if(settingsDetail is null)return null;var all=Descendants<FrameworkElement>(settingsDetail).ToList();
  return all.FirstOrDefault(part=>part is Border{Tag:string title}&&title==mark)??all.FirstOrDefault(part=>(part is Control||part is TextBlock)&&AutomationProperties.GetName(part)==mark);
 }
 // Brings the option to the upper part of the page, gives it the keyboard and marks it for a moment.
 async void ShowSetting(string mark)
 {
  var detail=settingsDetail;while(operations>0)await Task.Delay(15);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Loaded);
  if(detail is null||detail!=settingsDetail||SettingOnPage(mark) is not {} found)return;
  if(Descendants<ScrollViewer>(detail).FirstOrDefault() is {Content:UIElement content} view)view.ScrollToVerticalOffset(Math.Max(0,found.TranslatePoint(new Point(),content).Y-view.ViewportHeight*.22));
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Loaded);
  var fields=(found is Control own?[own]:Descendants<Control>(found)).Where(c=>c.Focusable&&c.IsTabStop&&c.IsEnabled&&c.IsVisible&&c is not ScrollViewer).ToList();
  fields.FirstOrDefault()?.Focus();Spotlight.On(found,found is Border);
 }
 // The side list of the app: groups of sections or, with words in the field, the options that match.
 void FillSettingsNav(StackPanel entries,TextBox input,SettingsDestination[] destinations,Func<string,Task> select)
 {
  entries.Children.Clear();var query=input.Text.Trim();
  Button Entry(UIElement content,string name,string help,bool selected,Func<Task> open)
  {
   var row=Plain(content,name,open);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Margin=new Thickness(0,0,0,1);row.MinHeight=32;row.Padding=new Thickness(8,5,6,5);row.Background=selected?Tone("Selection"):Brushes.Transparent;
   Corner.SetRadius(row,new CornerRadius(8));
   AutomationProperties.SetHelpText(row,help);entries.Children.Add(row);return row;
  }
  if(destinations==agentSettingsSections&&query!=""){
   foreach(var section in destinations.Where(d=>Matches(d.Name+" "+d.Description+" "+d.Keywords,query)))
    Entry(WithIcon(section.Icon,section.Name,Tone("Ink")),section.Name,section.Description,section.Id==settingsSection,()=>select(section.Id));
   if(entries.Children.Count==0)entries.Children.Add(Muted("Nenhuma opção encontrada."));
   Entry(Muted("Limpar busca",12.5),"Limpar busca","Mostrar todas",false,()=>{input.Clear();return Task.CompletedTask;});return;
  }
  if(query==""){
   var group="";
   foreach(var item in destinations){
    if(item.Group!=group){
     if(group!=""){
      var rule=new Border{Height=1,Background=Tone("Edge"),Margin=new Thickness(8,11,8,11)};
      entries.Children.Add(rule);
     }
     group=item.Group;
    }
    var icon=Symbol(item.Icon,20,Tone("Ink"));icon.Margin=new Thickness(0,0,12,0);
    var text=Label(item.Name,14);text.VerticalAlignment=VerticalAlignment.Center;
    var line=new DockPanel();line.Children.Add(icon);line.Children.Add(text);
    AutomationProperties.SetName(line,item.Group);
    bool selected=item.Id==settingsSection;var row=Entry(line,item.Name,selected?"Seção atual":item.Description,selected,()=>select(item.Id));row.ToolTip=item.Description;
    if(selected)Dispatcher.BeginInvoke(()=>row.BringIntoView(),DispatcherPriority.Loaded);
   }
   return;
  }
  foreach(var hit in FindSettings(query)){
   var option=hit.Option;var where=OneLine(Muted(option is null?hit.Section.Description:hit.Section.Name,12));where.Margin=new Thickness(0,1,0,0);
   var mark=Symbol(hit.Section.Icon,20,Tone("Ink"));mark.VerticalAlignment=VerticalAlignment.Top;mark.Margin=new Thickness(0,1,10,0);var name=Marked(hit.Name,query,13.5,true);name.TextWrapping=TextWrapping.Wrap;
   var line=new DockPanel();DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);line.Children.Add(Stack(name,where));
   Entry(line,hit.Name,option is null?"Seção":hit.Section.Name+". "+option.Detail,false,()=>OpenSetting(hit)).ToolTip=option?.Detail??hit.Section.Description;
  }
  if(Matches("Seu Alvis "+VoiceKeywords,query))Entry(WithIcon("mark","Seu Alvis",Tone("Muted")),"Configurar Seu Alvis","Nome, jeito de falar e voz do agente principal.",false,()=>Navigate("Voz"));
  if(entries.Children.Count==0){var none=Muted($"Nada encontrado para “{query}”. Tente outra palavra.",12.5);none.Margin=new Thickness(10,0,10,8);entries.Children.Add(none);}
  Entry(Muted("Limpar busca",12.5),"Limpar busca","Mostra todas as seções.",false,()=>{input.Clear();return Task.CompletedTask;});
 }
 void SettingsKeys(TextBox input,StackPanel entries,Func<Task> close)
 {
  input.PreviewKeyDown+=async(_,e)=>{
   var first=entries.Children.OfType<Button>().FirstOrDefault();
   if(e.Key==Key.Escape){e.Handled=true;if(input.Text!="")input.Clear();else await Run(close);}
   else if(e.Key==Key.Down&&first is not null){e.Handled=true;first.Focus();}
   else if(e.Key==Key.Enter&&input.Text.Trim()!=""){e.Handled=true;if(e.IsRepeat)return;if(agentSettingsOpen){if(first!=null)first.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));return;}if(FindSettings(input.Text).FirstOrDefault() is {} hit)await Run(()=>OpenSetting(hit));else if(Matches("Seu Alvis "+VoiceKeywords,input.Text.Trim()))await Run(()=>Navigate("Voz"));}
  };
  entries.PreviewKeyDown+=(_,e)=>{
   if(e.Key is not(Key.Down or Key.Up)||Keyboard.FocusedElement is not Button here)return;e.Handled=true;
   if(e.Key==Key.Up&&here==entries.Children.OfType<Button>().First())input.Focus();else here.MoveFocus(new TraversalRequest(e.Key==Key.Down?FocusNavigationDirection.Next:FocusNavigationDirection.Previous));
  };
 }
}
// A frame over the option that was searched for. It takes no room and no click, and leaves by itself.
internal sealed class Spotlight:Adorner
{
 readonly bool section;internal static Spotlight? Last;static SolidColorBrush Accent=>(SolidColorBrush)Application.Current.Resources["Accent"];
 Spotlight(UIElement element,bool section):base(element){this.section=section;IsHitTestVisible=false;}
 protected override void OnRender(DrawingContext drawing)
 {
  // A section has its own room above and below; a single control has none.
  var size=AdornedElement.RenderSize;var area=section?new Rect(-12,9,size.Width+24,Math.Max(0,size.Height-23)):new Rect(-9,-8,size.Width+18,size.Height+16);
  var fill=Accent.Clone();fill.Opacity=.1;drawing.DrawRoundedRectangle(fill,new Pen(Accent,1.5),area,10,10);
 }
 internal static async void On(UIElement element,bool section)
 {
  if(AdornerLayer.GetAdornerLayer(element) is not {} layer)return;Last?.Leave();var spot=Last=new(element,section);layer.Add(spot);
  await Task.Delay(1700);if(SystemParameters.ClientAreaAnimation){spot.BeginAnimation(OpacityProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(450)));await Task.Delay(460);}spot.Leave();
 }
 void Leave(){(Parent as AdornerLayer??VisualTreeHelper.GetParent(this) as AdornerLayer)?.Remove(this);if(Last==this)Last=null;}
}
