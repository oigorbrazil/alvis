using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 record SettingsDestination(string Id,string Name,string Icon,string Description,string Keywords="",string Group="");
 static readonly SettingsDestination[] appSettingsSections=[
  new("accounts","Conta","user","Seu perfil, sua atividade e seus aparelhos.","atividade tokens sequência estatísticas opus google perfil nome login entrar sair contas e-mail aparelhos sessões sincronização","Você"),
  new("appearance","Aparência","palette","Tema, tamanho do texto e fontes do chat e do código.","tema claro escuro sistema tamanho texto letra fonte chat código zoom maior menor","Você"),
  new("conversations","Mensagens","chat","Como você envia mensagens e acompanha as respostas.","enviar enter ctrl tecla mensagem quebrar linha passos abertos fila parar agora durante trabalho chat","Você"),
  new("notifications","Notificações","bell","O que o Alvis avisa e quando fica em silêncio.","avisos alertas perguntas conclusões falhas workflows som silenciar teste segundo plano","Você"),
  new("shortcuts","Atalhos","keyboard","Teclas que já funcionam no aplicativo.","teclado tecla atalho ctrl alt enter esc buscar enviar renomear f2 delete","Você"),
  new("providers","Provedores de IA","bot","As contas que os seus agentes usam.","padrão versão atualizar claude codex chatgpt adicionar provedor entrar contas assinatura saldo login trocar","Agentes"),
  new("connectors","Conectores","plug","Serviços que os agentes podem usar, como Notion e Google Agenda.","conectar conectado integração notion gmail google agenda drive canva github stripe meta mcp login permissão serviço aplicativo","Agentes"),
  new("limits","Uso e limites","gauge","O que foi usado, quanto custaria e quanto resta de cota.","cota uso restante aviso acabando trocar provedor codex claude leituras ao mesmo tempo paralelo renovação","Agentes"),
  new("vps","VPS","server","Servidores Linux para usar os agentes com o PC desligado.","servidor hospedagem ubuntu debian android remoto ssh 24 horas perfis","Agentes"),
  new("behavior","Funcionamento","monitor","Como o aplicativo inicia e trabalha neste computador.","iniciar windows segundo plano bandeja fechar sair agendador workflow suspender acordado reabrir","Este computador"),
  new("data","Dados","folder","Cópia de segurança, prazo da Lixeira e lugar dos arquivos.","backup cópia segurança restaurar exportar salvar arquivos pasta disco lixeira prazo dias onde ficam","Este computador"),
  new("storage","Armazenamento","archive","Quanto o Alvis ocupa e o que dá para limpar.","espaço disco tamanho gb limpar liberar cópias antigas cache vozes modelos","Este computador"),
  new("updates","Atualizações","refresh","Versão instalada e atualizações do Alvis.","versão github atualizar sobre","Este computador"),
  new("trash","Lixeira","trash","Agentes, perfis e conversas excluídos.","excluir apagar restaurar recuperar agente perfil conversa","Este computador")
 ];
 static readonly SettingsDestination[] agentSettingsSections=[
  new("agent","Perfil","user","Nome, pet, função e descrição.","identidade avatar objetivo","Identidade"),
  new("instructions","Personalidade","chat","Instruções, tom e formato das respostas.","estilo testar comportamento","Identidade"),
  new("intelligence","Inteligência","brain","Provedor, modelo, esforço e alternativa.","cota raciocínio codex claude","Identidade"),
  new("voice","Voz","mic","Voz, velocidade e idioma.","leitura fala","Identidade"),
  new("knowledge","Memória","book","Memórias e histórico de conversas.","aprendizado decisões","Conhecimento"),
  new("context","Conhecimento","library","Contexto, arquivos e Cérebro.","notas biblioteca resumo","Conhecimento"),
  new("skills","Habilidades","zap","Skills e especialização.","pratiques","Conhecimento"),
  new("evolve","Evolução","sparkles","Rever e corrigir aprendizados.","automáticas comportamento","Conhecimento"),
  new("connect","Conectores","plug","Serviços disponíveis para o agente.","integrações aplicativos","Ações"),
  new("partners","Colaboração","team","Compartilhar e delegar pedidos.","agentes equipe","Ações"),
  new("work","Automações","flow","Rotinas e horários.","workflow agenda","Ações"),
  new("rules","Permissões","shield","Autonomia, ações e pastas.","arquivos internet controle computador comandos aprovação aprovar acesso total","Ações"),
  new("alerts","Notificações","bell","Conclusões, perguntas e erros.","avisos","Gestão"),
  new("usage","Uso e limites","gauge","Cota e limite diário.","consumo","Gestão"),
  new("advanced","Avançado","settings","Duplicar, exportar, restaurar ou excluir.","cópia apagar redefinir","Gestão")
 ];
 ContentControl? settingsDetail;
 string settingsSection="appearance",settingsQuery="";
 bool agentSettingsOpen;
 string returnRoute="Agentes",returnProject="",returnAgent="",returnChat="";
 readonly Dictionary<string,(string Profile,string Model,bool Reset,string Folder)> composerSettings=new();

 void RememberComposer()
 {
  if(prompt is null||messages is null)return;
  composerSettings[DraftKey]=(chatExecutor,chatModel,
   reset?.IsChecked==true,(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"");
 }
 void RestoreComposer()
 {
  if(!composerSettings.TryGetValue(DraftKey,out var saved))return;
  if(ProfileOf(saved.Profile) is not null||providerKeys.Contains(saved.Profile)){ChooseExecutor(saved.Profile);ChooseModel(saved.Model);}
  if(write is not null)write.IsChecked=EditsByDefault();
  if(reset is not null)reset.IsChecked=saved.Reset;
  if(folderPicker is not null)folderPicker.SelectedItem=folderPicker.Items.Cast<ComboBoxItem>().FirstOrDefault(x=>x.Tag?.ToString()==saved.Folder)??folderPicker.SelectedItem;
 }
 async Task OpenAppSettings(string section="appearance",string option="")
 {
  var restoreAgent=messages is not null||agentSettingsOpen;
  if(!LeaveAgentSettings())return;
  if(route=="Anotações"&&!await LeaveNotebook())return;
  if(route=="Second Brain"&&!LeaveNote())return;
  bool opens=route!="Configurações";
  if(opens){
   RememberComposer();returnRoute=route;returnProject=project;returnAgent=restoreAgent?agent:"";returnChat=chat;
   settingsQuery="";if(route=="Second Brain")noteEditing=false;
   ReleaseSettingsBehind();settingsBehind=Snapshot();settingsView=page.Content as UIElement;
  }
  route="Configurações";agentSettingsOpen=false;generation++;messages=null;quotaPanel=null;settingsSection=section;usageBody=null;UsageOpens(option);UpdateNavigation();
  // Only the detail changes between sections: the frame stays, and what it showed stays until the next one is ready.
  if(!opens&&settingsScene is not null&&page.Content==settingsScene&&settingsDetail is not null&&settingsNav is not null){
   if(settingsDetail.Content is UIElement before){settingsDetail.Content=null;settingsDetail.Content=new Border{Child=before,IsHitTestVisible=false};}settingsNav();
  }else BuildSettingsFrame("Configurações","Preferências do aplicativo e deste computador.",appSettingsSections,CloseAppSettings,
   id=>OpenAppSettings(id));
  if(opens&&!Smoke)Expand(settingsSheet!,settingsButton);
  switch(section){
   case "accounts":await Accounts();break;
   case "providers":await ProvidersPage(option);break;
   case "storage":await StoragePage();break;
   case "connectors":await ConnectorsPage();break;
   case "vps":await VpsPage();break;
   case "trash":await TrashPage();break;
   default:await AppPreferenceContent(section);break;
  }
  RecordPlace();if(option!="")ShowSetting(option);
 }
 async Task CloseAppSettings()
 {
  if(!Smoke&&settingsSheet is {} sheet&&settingsBehind is not null&&page.Content==settingsScene)await Shrink(sheet,settingsButton);
  // What was behind stays on view until its real screen is ready; Show lets it go.
  settingsDetail=null;route=returnRoute;project=returnProject;agent=returnAgent;chat=returnChat;UpdateNavigation();
  if(route=="Agentes"&&agent!="") {projectData=await Workspace("project");await ChatScreen();}
  else await Navigate(route);
 }
 UIElement? settingsBehind,settingsView;Grid? settingsScene;Border? settingsSheet;Action? settingsNav;
 // Grows out of the button that opened it, at full colour. While it moves it is a picture, so the text does not tremble.
 static void Expand(FrameworkElement view,FrameworkElement? from)
 {
  if(!SystemParameters.ClientAreaAnimation)return;
  var size=new ScaleTransform(.12,.12);var picture=new BitmapCache();view.RenderTransform=size;view.CacheMode=picture;
  void Start(object? sender,RoutedEventArgs e)
  {
   view.Loaded-=Start;ScaleFrom(view,from,size);
   var grow=new System.Windows.Media.Animation.DoubleAnimation(.12,1,TimeSpan.FromMilliseconds(280)){EasingFunction=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut}};
   grow.Completed+=(_,_)=>{if(view.RenderTransform==size)view.RenderTransform=Transform.Identity;if(view.CacheMode==picture)view.CacheMode=null;};
   size.BeginAnimation(ScaleTransform.ScaleXProperty,new System.Windows.Media.Animation.DoubleAnimation(.12,1,grow.Duration){EasingFunction=grow.EasingFunction});size.BeginAnimation(ScaleTransform.ScaleYProperty,grow);
  }
  if(view.IsLoaded)Start(null,null!);else view.Loaded+=Start;
 }
 // The size changes around the button, measured without the small size it starts with.
 static void ScaleFrom(FrameworkElement view,FrameworkElement? from,ScaleTransform size)
 {
  view.RenderTransformOrigin=new Point(.5,.5);
  if(from is {IsVisible:true}&&PresentationSource.FromVisual(from) is {} window&&window==PresentationSource.FromVisual(view)&&view.ActualWidth>0&&view.ActualHeight>0){
   view.RenderTransform=Transform.Identity;var middle=from.TranslatePoint(new Point(from.ActualWidth/2,from.ActualHeight/2),view);view.RenderTransformOrigin=new Point(middle.X/view.ActualWidth,middle.Y/view.ActualHeight);
  }
  view.RenderTransform=size;
 }
 // And goes back into the button when it closes, a little faster, while the screen behind gets its light back.
 static async Task Shrink(FrameworkElement view,FrameworkElement? from)
 {
  if(!SystemParameters.ClientAreaAnimation||!view.IsLoaded)return;
  var size=new ScaleTransform(1,1);view.CacheMode=new BitmapCache();view.IsHitTestVisible=false;ScaleFrom(view,from,size);
  var ease=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseIn};var time=TimeSpan.FromMilliseconds(200);
  System.Windows.Media.Animation.DoubleAnimation To(double end)=>new(end,time){EasingFunction=ease};
  var done=new TaskCompletionSource();var small=To(.04);small.Completed+=(_,_)=>{view.Visibility=Visibility.Hidden;done.TrySetResult();};
  if((view.Parent as Border)?.Background is SolidColorBrush{IsFrozen:false} dim)dim.BeginAnimation(System.Windows.Media.Brush.OpacityProperty,To(0));
  size.BeginAnimation(ScaleTransform.ScaleXProperty,To(.04));size.BeginAnimation(ScaleTransform.ScaleYProperty,small);
  await Task.WhenAny(done.Task,Task.Delay(600)); // a hidden window does not animate
 }
 // The detail keeps what it showed until the section arrives, so moving between sections does not flash.
 UIElement SettingsLoading()=>Snapshot(settingsDetail)??new Border{Background=Brushes.Transparent};
 void Detach(UIElement element)
 {
  switch(LogicalTreeHelper.GetParent(element)??VisualTreeHelper.GetParent(element)){
   case Panel panel:panel.Children.Remove(element);break;
   case ContentControl holder:holder.Content=null;break;
   case Decorator frame:frame.Child=null;break;
  }
 }
 // Another theme: what is open changes colour where it is, and so do the screens kept for later.
 void Recolour()
 {
  foreach(var kept in shownAreas.Values)Repaint(kept);
  if(page.Content is DependencyObject shown)Repaint(shown);
  // Behind the settings there is only a picture: it is taken again from the real screen, with nothing drawn in between.
  if(settingsView is not null&&cover.Content==settingsView)cover.Content=null;
  if(settingsScene is not {} scene||page.Content!=scene||settingsBehind is null||settingsView is not FrameworkElement{Parent:null} view)return;
  Repaint(view);page.Content=view;UpdateLayout();var picture=Snapshot();page.Content=scene;
  if(picture is null)return;picture.IsHitTestVisible=false;scene.Children.Remove(settingsBehind);scene.Children.Insert(0,settingsBehind=picture);UpdateLayout();
 }
 static void Repaint(DependencyObject part,HashSet<DependencyObject>? seen=null)
 {
  if(!(seen??=[]).Add(part))return;
  foreach(var (property,_,now) in Followed(part))part.SetValue(property,now);
  foreach(var child in LogicalTreeHelper.GetChildren(part).OfType<DependencyObject>().ToList())Repaint(child,seen);
  if(part is Visual)for(int i=0;i<VisualTreeHelper.GetChildrenCount(part);i++)Repaint(VisualTreeHelper.GetChild(part,i),seen);
 }
 // The brushes of one element that belong to the theme: the one it has and the one it should have.
 static List<(DependencyProperty Property,SolidColorBrush Was,SolidColorBrush Now)> Followed(DependencyObject part)
 {
  var found=new List<(DependencyProperty,SolidColorBrush,SolidColorBrush)>();var values=part.GetLocalValueEnumerator();
  while(values.MoveNext())if(!values.Current.Property.ReadOnly&&values.Current.Value is SolidColorBrush was&&NativeTheme.Remake(was) is {} now)found.Add((values.Current.Property,was,now));
  return found;
 }
 void ReleaseSettingsBehind(){settingsBehind=settingsView=null;settingsScene=null;}
 void BuildSettingsFrame(string title,string subtitle,SettingsDestination[] destinations,Func<Task> close,Func<string,Task> select)
 {
  var nav=new StackPanel();var (search,input)=SearchBox("Procurar",compact:true);System.Windows.Automation.AutomationProperties.SetName(input,"Buscar configurações...");input.Text=settingsQuery;search.Margin=new Thickness(0,0,0,12);
  var entries=new StackPanel();nav.Children.Add(search);nav.Children.Add(entries);
  input.TextChanged+=(_,_)=>{settingsQuery=input.Text;FillSettingsNav(entries,input,destinations,select);};FillSettingsNav(entries,input,destinations,select);settingsNav=()=>{if(input.Text!=settingsQuery)input.Text=settingsQuery;else FillSettingsNav(entries,input,destinations,select);};SettingsKeys(input,entries,close);
  {
   var header=new DockPanel{Height=44};
   var dismiss=IconButton("close",agentSettingsOpen?"Fechar configurações do agente":"Voltar",close,30);dismiss.Content=Symbol("close",20,Tone("Ink"));dismiss.ToolTip="Fechar configurações";dismiss.Margin=new Thickness(0,0,6,0);
   DockPanel.SetDock(dismiss,Dock.Right);header.Children.Add(dismiss);
   if(agentSettingsOpen){
    var pet=agentFace=new Border{Child=Avatar(AgentBot(),32)};pet.Margin=new Thickness(14,0,8,0);DockPanel.SetDock(pet,Dock.Left);header.Children.Add(pet);
    agentHeader=OneLine(Label(S(agentDraft!.Original,"name"),15,true));agentHeader.VerticalAlignment=VerticalAlignment.Center;
    agentHeader.MaxWidth=260;DockPanel.SetDock(agentHeader,Dock.Left);header.Children.Add(agentHeader);
   }
   var name=Label(title,agentSettingsOpen?13:15,!agentSettingsOpen);if(agentSettingsOpen)name.Foreground=Tone("Muted");name.VerticalAlignment=VerticalAlignment.Center;name.Margin=new Thickness(16,0,0,0);header.Children.Add(name);
   var line=new Border{Child=header,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1)};
   var columns=new DockPanel();
   // The overlay scrollbar needs its own gutter at larger text scales.
   nav.Margin=new Thickness(0,0,12,0);
   var left=new Border{Width=220,Background=Tone("Surface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,1,0),
    CornerRadius=new CornerRadius(0,0,0,14),Padding=new Thickness(16,16,4,12),Child=new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
   DockPanel.SetDock(left,Dock.Left);columns.Children.Add(left);
   settingsDetail=new ContentControl{Focusable=false,Content=SettingsLoading(),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
   columns.Children.Add(settingsDetail);
   DockPanel.SetDock(line,Dock.Top);
   var sheet=new Border{MaxWidth=1024,MaxHeight=800,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),
    CornerRadius=new CornerRadius(15),Child=new DockPanel{Children={line,columns}}};
   settingsSheet=sheet;var surround=new Border{Background=Tone("Backdrop"),Child=sheet};
   surround.SizeChanged+=(_,_)=>{
    left.Width=surround.ActualWidth<750?198:220;
    sheet.Margin=surround.ActualWidth<950||surround.ActualHeight<710?new Thickness(0):new Thickness(16);
   };
   // A click outside the sheet closes it, like the X. It has to start and end there: selecting text may end outside.
   bool outside=false;surround.MouseLeftButtonDown+=(_,e)=>outside=e.OriginalSource==surround;
   surround.MouseLeftButtonUp+=async(_,e)=>{if(outside&&e.OriginalSource==surround){outside=false;await Run(close);}};
   // The screen it was opened from stays behind the sheet, dimmed and out of reach.
   var scene=new Grid{ClipToBounds=true};
   if(settingsBehind is not null){
    Detach(settingsBehind);settingsBehind.IsHitTestVisible=false;scene.Children.Add(settingsBehind);
    surround.Background=new SolidColorBrush(Color.FromArgb(0x99,0,0,0));
   }
   scene.Children.Add(surround);settingsScene=scene;Show(scene);return;
  }
 }
 void ShowSettingsContent(string title,string subtitle,StackPanel body,UIElement? actions)
 {
  if(settingsDetail is null)return;
  {
   var intro=Stack(Label(title,15,true));intro.Margin=new Thickness(0,0,0,4);
   if(!string.IsNullOrWhiteSpace(subtitle)){
    var summary=Muted(subtitle,13.5);summary.Margin=new Thickness(0,4,0,8);intro.Children.Add(summary);
   }
   var content=new StackPanel();var heading=new DockPanel{Margin=new Thickness(0,0,0,actions is null?0:8)};
   if(actions!=null){actions.SetValue(MarginProperty,new Thickness(16,0,0,0));actions.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);DockPanel.SetDock(actions,Dock.Right);heading.Children.Add(actions);}
   if(title!="")heading.Children.Add(intro);content.Children.Add(heading);
   content.Children.Add(body);content.Margin=new Thickness(16,16,16,24);
   settingsDetail.Content=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
   return;
  }
 }
}
