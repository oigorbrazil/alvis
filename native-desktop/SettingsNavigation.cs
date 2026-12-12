using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpusAgent.Native;
public partial class MainWindow
{
 record SettingsDestination(string Id,string Name,string Icon,string Description,string Keywords);
 static readonly SettingsDestination[] appSettingsSections=[
  new("general","Geral","settings","Inicialização e informações do aplicativo.","iniciar windows computador versão sobre"),
  new("appearance","Aparência","sparkles","Escolha como o aplicativo aparece neste computador.","tema claro escuro sistema cores"),
  new("notifications","Notificações","bell","Avisos de conclusão e perguntas dos agentes.","avisos alertas segundo plano"),
  new("accounts","Contas e modelos","user","Logins e cotas dos provedores usados pelos agentes.","codex claude login tokens cota provedor"),
  new("integrations","Skills e integrações","plug","Componentes e ferramentas dos agentes.","memory orchestration context7 rtk cli"),
  new("devices","Dispositivos","laptop","Computador e acesso aos projetos compartilhados.","celular conectar vincular remoto"),
  new("updates","Atualizações","cloud","Versão instalada e atualizações do Opus Agent.","versão github atualizar")
 ];
 static readonly SettingsDestination[] agentSettingsSections=[
  new("agent","Agente","bot","Nome, modelo padrão e instruções deste agente.","nome codex claude modelo cérebro instruções"),
  new("knowledge","Conhecimento","book","Decisões essenciais e histórico pesquisável.","memória memorias histórico sabe busca"),
  new("context","Contexto .md","file","Resumo compartilhado entre os chats deste agente.","markdown context resumo arquivo"),
  new("access","Pastas e permissões","shield","Pastas do projeto e acesso por dispositivos.","arquivos projeto acesso leitura escrita celular")
  ,new("usage","Uso restante","clock","Cota compartilhada da conta no CLI.","5 horas semanal tokens uso restante")
 ];
 ContentControl? settingsDetail;
 string settingsSection="general",settingsQuery="";
 bool agentSettingsOpen;
 string returnRoute="Agentes",returnProject="",returnAgent="",returnChat="";
 readonly Dictionary<string,(string Profile,string Model,bool Write,bool Reset,string Folder)> composerSettings=new();

 void RememberComposer()
 {
  if(prompt is null||messages is null)return;
  composerSettings[DraftKey]=((provider?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"",model?.Text??"",
   write?.IsChecked==true,reset?.IsChecked==true,(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"");
 }
 void RestoreComposer()
 {
  if(!composerSettings.TryGetValue(DraftKey,out var saved))return;
  if(provider is not null)provider.SelectedItem=provider.Items.Cast<ComboBoxItem>().FirstOrDefault(x=>x.Tag?.ToString()==saved.Profile)??provider.SelectedItem;
  if(model is not null)model.Text=saved.Model;
  if(write is not null)write.IsChecked=saved.Write;
  if(reset is not null)reset.IsChecked=saved.Reset;
  if(folderPicker is not null)folderPicker.SelectedItem=folderPicker.Items.Cast<ComboBoxItem>().FirstOrDefault(x=>x.Tag?.ToString()==saved.Folder)??folderPicker.SelectedItem;
 }
 async Task OpenAppSettings(string section="general")
 {
  var restoreAgent=messages is not null||agentSettingsOpen;
  if(!LeaveAgentSettings())return;
  if(route=="Second Brain"&&!LeaveNote())return;
  if(route!="Configurações"){
   RememberComposer();returnRoute=route;returnProject=project;returnAgent=restoreAgent?agent:"";returnChat=chat;
   settingsQuery="";if(route=="Second Brain")noteEditing=false;
  }
  route="Configurações";agentSettingsOpen=false;generation++;messages=null;settingsSection=section;UpdateNavigation();
  BuildSettingsFrame("Configurações","Preferências do aplicativo e deste computador.",appSettingsSections,CloseAppSettings,
   id=>OpenAppSettings(id));
  switch(section){
   case "accounts":await Accounts();break;
   case "integrations":await Integrations();break;
   case "devices":await Devices();break;
   default:await AppPreferenceContent(section);break;
  }
 }
 async Task CloseAppSettings()
 {
  settingsDetail=null;route=returnRoute;project=returnProject;agent=returnAgent;chat=returnChat;UpdateNavigation();
  if(route=="Agentes"&&agent!="") {projectData=await Workspace("project");await ChatScreen();}
  else await Navigate(route);
 }
 void BuildSettingsFrame(string title,string subtitle,SettingsDestination[] destinations,Func<Task> close,Func<string,Task> select)
 {
  var nav=new StackPanel();var (search,input)=SearchBox("Buscar...");System.Windows.Automation.AutomationProperties.SetName(input,"Buscar configurações...");input.Text=settingsQuery;search.Margin=new Thickness(0,0,0,16);
  var entries=new StackPanel();nav.Children.Add(search);nav.Children.Add(entries);
  void Populate(){
   entries.Children.Clear();
   foreach(var item in destinations.Where(d=>System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(d.Name+" "+d.Keywords,input.Text.Trim(),System.Globalization.CompareOptions.IgnoreCase|System.Globalization.CompareOptions.IgnoreNonSpace)>=0)){
    var row=Button(item.Name,()=>select(item.Id));row.Content=WithIcon(item.Icon,item.Name,item.Id==settingsSection?Tone("Ink"):Tone("Muted"));row.ToolTip=item.Description;row.HorizontalAlignment=HorizontalAlignment.Stretch;
    row.HorizontalContentAlignment=HorizontalAlignment.Left;row.Margin=new Thickness(0,0,0,2);row.Padding=new Thickness(10,8,10,8);
    row.Background=item.Id==settingsSection?Tone("Selection"):Brushes.Transparent;row.BorderThickness=new Thickness(0);
    System.Windows.Automation.AutomationProperties.SetHelpText(row,item.Id==settingsSection?"Seção atual":item.Description);entries.Children.Add(row);
   }
   if(entries.Children.Count==0)entries.Children.Add(Muted("Nenhuma opção encontrada. Tente outro termo.",12));
  }
  input.TextChanged+=(_,_)=>{settingsQuery=input.Text;Populate();};Populate();
  var top=new DockPanel{Margin=new Thickness(0,0,0,12)};var back=IconButton("back",agentSettingsOpen?"Voltar ao chat":"Voltar",close);DockPanel.SetDock(back,Dock.Left);top.Children.Add(back);var heading=OneLine(Label(title,15,true));heading.Margin=new Thickness(8,0,0,0);heading.ToolTip=subtitle;top.Children.Add(heading);
  var sidebar=new DockPanel();DockPanel.SetDock(top,Dock.Top);sidebar.Children.Add(top);sidebar.Children.Add(new ScrollViewer{Content=nav});
  settingsDetail=new ContentControl{Focusable=false,Content=LoadingPage("Carregando configurações…")};
  Show(SplitPage(sidebar,settingsDetail,260));
 }
 void ShowSettingsContent(string title,string subtitle,StackPanel body,UIElement? actions)
 {
  if(agentSettingsDocked&&settingsDetail is not null){var heading=Stack(Label(title,18,true),Muted(subtitle,12.5));heading.Margin=new Thickness(0,0,0,16);var panel=new DockPanel();DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);if(actions is not null){actions.SetValue(MarginProperty,new Thickness(0,0,0,12));DockPanel.SetDock(actions,Dock.Top);panel.Children.Add(actions);}body.Margin=new Thickness(0,0,14,16);panel.Children.Add(new ScrollViewer{Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});settingsDetail.Content=panel;return;}
  if(settingsDetail is not null)settingsDetail.Content=CenteredPage(title,subtitle,body,actions);
 }
}
