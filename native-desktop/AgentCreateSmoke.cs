using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // A new agent from the empty profile to its first words, and the request it offers.
 async Task ExerciseAgentStart()
 {
  static void Check(bool good,string message){if(!good)throw new IOException("Criação do agente: "+message);}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  Button? Named(string name)=>Descendants<Button>(root).FirstOrDefault(b=>b.IsVisible&&AutomationProperties.GetName(b)==name);
  TextBox Field(string name)=>Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)==name);
  async Task Press(string name){await Idle();(Named(name)??throw new IOException("Criação do agente: falta "+name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();}
  string State(string name)=>AutomationProperties.GetItemStatus(Named(name)!);
  async Task Until(Func<bool> ready,string message){for(int i=0;i<200&&!ready();i++){await Task.Delay(50);if(messages is not null)await RefreshChat();}await Idle();Check(ready(),message);}

  workspace=S(await Workspace("add-workspace",new{name="Criação de agente"}),"id");agentStart=null;
  await Navigate("Agentes");await Idle();
  Check(Named("Criar agente") is {IsEnabled:true}&&Named("Cancelar") is null&&Field("Nome do agente").Text=="Novo agente","o perfil vazio não abriu na criação.");
  var prior=computers;
  computers=[new System.Text.Json.Nodes.JsonObject{["id"]="fake",["name"]="Notebook simulado",["online"]=true,["peer"]="peer"}];
  try{
   await Press("Máquina do agente");
   var list=droppedMenu??throw new IOException("Sem seletor de máquina.");
   var remote=list.Items.OfType<MenuItem>().Single(i=>i.Header?.ToString()=="Notebook simulado");
   list.IsOpen=false;remote.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Idle();
   Check(S(agentStart!.Machine,"id")=="fake"&&Named("Pasta do projeto")==null,"não selecionou a máquina remota.");
   var ai=Descendants<ComboBox>(page).Single(b=>AutomationProperties.GetName(b)=="Provedor remoto"&&b.IsVisible);
   ai.SelectedIndex=1;await Idle();Check(agentStart.RemoteProvider=="claude","a criação não guardou Claude.");
   ai.SelectedIndex=0;await Idle();Check(agentStart.RemoteProvider=="codex","a criação não voltou ao Codex.");
   var levels=HostedLevels("Permissões do agente remoto","");
   Check(HostedChoice(levels)=="read"&&levels.Items.Cast<ComboBoxItem>().Select(i=>i.Tag?.ToString()).SequenceEqual(new[]{"read","ask","auto","full"}),"níveis de acesso remoto incorretos.");
   await Press("Máquina do agente");var local=droppedMenu!.Items.OfType<MenuItem>().First();droppedMenu.IsOpen=false;
   local.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Idle();
   Check(agentStart.Machine==null&&Named("Pasta do projeto")!=null,"não voltou ao projeto local.");
  }finally{computers=prior;}
  await Screenshot("--agent-first-screenshot");
  Field("Nome do agente").Text="  ";await Idle();Check(Named("Criar agente")!.IsEnabled==false,"criou sem nome.");
  await Press("Cor Menta");await Press("Óculos");Check(State("Cor Menta")=="Escolhida"&&State("Óculos")=="Escolhido"&&agentStart!.Look is {Coat:"mint",Wear:"glasses"},"a cor ou o acessório não ficou escolhido.");
  agentStart.Provider="codex";await Press("Sugestão Revisor de código");
  Check(Field("Nome do agente").Text=="Revisor de código"&&Field("Em que este agente deve ajudar?").Text.StartsWith("Revise")&&State("Sugestão Revisor de código")=="Escolhida"&&agentStart.Look is {Coat:"sky",Wear:"glasses"}&&agentStart.Provider=="codex","a sugestão não preencheu tudo ou trocou o modelo.");
  Check(Descendants<PetView>(barTitle!).Single().Look.Coat=="sky"&&Descendants<TextBlock>(barTitle!).Any(t=>t.Text=="Revisor de código"),"o título não acompanhou o rascunho.");
  Field("Em que este agente deve ajudar?").Text+=" Responda em português.";await Idle();Check(State("Sugestão Revisor de código")=="","a sugestão continuou marcada depois de mudar.");
  await Navigate("Biblioteca");await Navigate("Agentes");await Idle();Check(Field("Nome do agente").Text=="Revisor de código","trocar de tela perdeu o rascunho.");
  agentStart!.Effort="high";agentStart.Folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"pasta-que-nao-existe-"+Guid.NewGuid().ToString("N"));
  await Press("Criar agente");Check(agentStart?.Problem is {Length:>0}&&Field("Nome do agente").Text=="Revisor de código"&&Named("Criar agente")!.IsEnabled,"o erro não apareceu na página ou apagou o rascunho.");
  agentStart!.Folder="";Field("Nome do agente").Text="Revisor";await Idle();await Screenshot("--agent-create-screenshot");
  await Press("Criar agente");
  Check(messages is not null&&agentStart is null&&S(ProfileOf(agent),"name")=="Revisor"&&S(ProfileOf(agent),"effort")=="high","o agente não abriu ou perdeu o esforço.");
  string made=agent;Check(LookFor(made) is {Coat:"sky",Wear:"glasses"}&&AgentTone(made).Color==Brush(coatTones[5]).Color&&((System.Windows.Media.SolidColorBrush)send!.Background).Color==AgentTone(made).Color,"a seta não ficou com a cor do pet.");
  await Until(()=>Named("Pedir: Revisar a última mudança") is not null,"o agente não se apresentou com os primeiros pedidos.");
  Check(Descendants<Border>(messages!).All(b=>AutomationProperties.GetName(b)!="Sua mensagem"),"o pedido de apresentação apareceu como mensagem da pessoa.");
  await Screenshot("--agent-hello-screenshot");
  prompt!.Text="Rascunho";await Press("Pedir: Revisar a última mudança");
  await Until(()=>activeRequest==""&&turnCards.Count==2,"o pedido oferecido não foi enviado.");
  Check(prompt!.Text=="Rascunho"&&Named("Pedir: Achar riscos no projeto") is null&&Descendants<Border>(messages!).Any(b=>AutomationProperties.GetName(b)=="Sua mensagem"),"o rascunho sumiu ou os pedidos continuaram na tela.");
  prompt.Text="";string talk=chat;
  await CreateAgent();await Idle();Check(messages is null&&Named("Cancelar") is not null&&agentStart!.Look.Coat!="sky","o segundo agente repetiu a cor ou não tem Cancelar.");
  // The same page with a folder, then in a narrow and short window.
  agentStart.Folder=System.IO.Path.GetTempPath();Field("Nome do agente").Text="Planejador";await Press("Sugestão Planejador");
  await Screenshot("--agent-folder-screenshot");
  Check(Named("Tirar a pasta") is not null,"a pasta escolhida não aparece.");
  var (wide,tall,least)=(Width,Height,MinWidth);MinWidth=600;Width=760;Height=600;await Task.Delay(250);await Idle();await Screenshot("--agent-narrow-screenshot");
  Check(Descendants<ScrollViewer>(page).Any(v=>v.ScrollableHeight>0)&&Field("Nome do agente").ActualWidth>300,"a página não cabe na janela pequena.");Width=wide;Height=tall;MinWidth=least;
  await Press("Tirar a pasta");Check(Named("Tirar a pasta") is null&&agentStart.Folder=="","a pasta não saiu.");
  Field("Nome do agente").RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this)!,0,Key.Escape){RoutedEvent=Keyboard.KeyDownEvent});await Idle();
  Check(messages is not null&&agent==made&&chat==talk&&agentStart is null,"Esc não voltou para a conversa.");
 }
}
