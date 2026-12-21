using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// What each block shows: its fields, where it is in the run, and the last answer. The side panel reads an answer in full.
public partial class MainWindow
{
 readonly Dictionary<string,Action> flowPaint=[];

 BoardView.Block FlowCard(JsonObject node)
 {
  string id=S(node,"id");var kind=KindOf(node);bool note=kind.Kind=="note";
  var body=new StackPanel();foreach(var part in FlowFields(node,kind))body.Children.Add(part);
  var name=OneLine(Muted(FlowName(node),12.5));name.Margin=new Thickness(7,0,6,0);name.FontWeight=FontWeights.SemiBold;
  Button more=null!;more=IconButton("more","Ações de "+FlowName(node),()=>{BlockMenu(id,more);return Task.CompletedTask;},22);more.Content=Symbol("more",14);DockPanel.SetDock(more,Dock.Right);
  var state=OneLine(Muted("",12));state.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(state,Dock.Right);var mark=Symbol(kind.Icon,13);DockPanel.SetDock(mark,Dock.Left);
  var head=new DockPanel{Height=BoardView.Head,Background=Brushes.Transparent,Margin=new Thickness(2,0,0,0),Cursor=Cursors.SizeAll};foreach(var part in new UIElement[]{mark,more,state,name})head.Children.Add(part);
  head.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2){e.Handled=true;RenameBlock(id);}};
  // The answer is one button: what fits here, and everything in the panel.
  var preview=Muted("",12.5);preview.MaxHeight=54;preview.TextTrimming=TextTrimming.CharacterEllipsis;preview.LineHeight=18;preview.HorizontalAlignment=HorizontalAlignment.Left;
  var read=Plain(preview,"Ler a resposta de "+FlowName(node),()=>OpenFlowResult(id));read.HorizontalContentAlignment=HorizontalAlignment.Stretch;read.Padding=new Thickness(10,8,10,8);read.Margin=new Thickness(0,8,0,0);read.Background=Tone("Pane");Corner.SetRadius(read,new CornerRadius(9));
  var decide=new UniformGrid{Columns=2,Margin=new Thickness(-3,8,-3,0)};var yes=ActionButton("Aprovar","check",()=>AnswerFlow(id,true),true);var no=ActionButton("Recusar","close",()=>AnswerFlow(id,false));
  foreach(var button in new[]{yes,no}){button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Center;button.Margin=new Thickness(3,0,3,0);decide.Children.Add(button);}
  Button? go=null;
  if(kind.Takes){go=ActionButton("Executar este bloco","play",()=>RunFlow(id,true));go.HorizontalAlignment=HorizontalAlignment.Stretch;}
  else if(kind.Kind=="trigger"){go=ActionButton("Executar workflow","play",()=>RunFlow(),true);go.HorizontalAlignment=HorizontalAlignment.Stretch;}
  if(go is not null){go.Tag=(Action)(()=>go.IsEnabled=!FlowBusy);go.HorizontalContentAlignment=HorizontalAlignment.Center;go.Margin=new Thickness(0,10,0,0);go.Padding=new Thickness(10,6,10,6);}
  foreach(var part in new UIElement?[]{read,decide,go})if(part is not null&&!note)body.Children.Add(part);
  var card=new Border{Child=body,Background=Tone(note?"Selection":"InputSurface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(note?6:12)};if(OneGrey)card.Resources["ButtonSurface"]=Tone("Surface");
  var whole=new StackPanel{Background=Brushes.Transparent};whole.Children.Add(head);whole.Children.Add(card);AutomationProperties.SetName(whole,"Bloco "+FlowName(node));
  whole.GotKeyboardFocus+=(_,_)=>flowBoard?.Choose(id);whole.MouseRightButtonUp+=(_,e)=>{if(e.OriginalSource is DependencyObject from&&Within<TextBox>(from,whole))return;e.Handled=true;flowBoard?.Choose(id);BlockMenu(id,null);};
  flowPaint[id]=()=>{
   var step=FlowStep(id);string at=S(step,"state"),gap=S(flowPage["workflow"]?["missing"],id);var (text,ink)=FlowState(at);
   if(True(step,"asking"))(text,ink)=("Tem uma pergunta","Warn");else if(at=="done"&&kind.Kind=="condition")(text,ink)=(S(step,"branch")=="yes"?"Sim":"Não","Good");else if(True(step,"reused"))(text,ink)=("Resposta anterior","Muted");
   if(kind.Kind is "trigger" or "text"||at=="skipped"&&!FlowBusy&&gap!="")text="";
   state.Text=text;state.Foreground=Tone(ink);state.ToolTip=S(step,"detail")==""?null:S(step,"detail");
   // Only a failure or an answer speaks here; a block that is still incomplete says what it needs.
   string answer=S(step,"result"),said=at is "failed" or "stopped"?S(step,"detail"):kind.Kind is "text" or "trigger"?"":at is "done" or "approval" or "rejected"?answer:"";bool asks=True(step,"asking");
   if(asks)said="Abra para responder ao agente.";bool hint=said==""&&gap!="";
   preview.Inlines.Clear();preview.Text=hint?gap:PlainText(said);preview.Foreground=Tone(hint?"Warn":at=="failed"?"Danger":"Muted");read.Visibility=said!=""||hint?Visibility.Visible:Visibility.Collapsed;read.IsHitTestVisible=read.Focusable=!hint;read.Background=hint?Brushes.Transparent:Tone("Pane");read.Padding=hint?new Thickness(2,2,2,0):new Thickness(10,8,10,8);
   decide.Visibility=at=="approval"&&flowOld==""?Visibility.Visible:Visibility.Collapsed;if(go is not null)go.Visibility=at=="approval"&&flowOld==""?Visibility.Collapsed:Visibility.Visible;if(go is not null)go.IsEnabled=!FlowBusy;
   bool chosen=flowBoard?.Selected==id;card.BorderBrush=Tone(chosen?"Accent":at switch{"running"=>"Accent","approval"=>"Warn","failed"=>"Danger",_=>"Edge"});
  };
  return new(id,whole,new(Whole(node,"x"),Whole(node,"y")),kind.Width,kind.Takes,!kind.Gives?[]:kind.Kind=="condition"?["yes","no"]:[""]);
 }
 static bool Within<T>(DependencyObject from,DependencyObject limit)where T:DependencyObject{for(DependencyObject? node=from;node is not null&&node!=limit;node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node))if(node is T)return true;return false;}
 // A preview is not the place for headings and bold marks.
 static string PlainText(string text)=>System.Text.RegularExpressions.Regex.Replace(string.Join("\n",text.Split('\n').Select(l=>l.Trim().TrimStart('#','>').Trim()).Where(l=>l!="").Take(6)),@"\*\*|__|`","");

 IEnumerable<UIElement> FlowFields(JsonObject node,FlowKind kind)
 {
  string id=S(node,"id"),name=FlowName(node);
  switch(kind.Kind){
   case "trigger":
    yield return FlowChoice(id,"when","Quando começa",[("manual","Quando eu mandar"),("hourly","De hora em hora"),("daily","Todos os dias"),("weekdays","Dias úteis"),("weekly","Uma vez por semana"),("cron","Agenda cron")]);
    var when=S(node,"when");if(when is ""or "manual")break;
    if(when=="cron"){yield return FlowText(id,"cron","minuto hora dia mês semana",false,0);}
    else{
     var line=new DockPanel();
     if(when=="weekly"){var day=FlowChoice(id,"weekday","Dia da semana",[("1","Segunda"),("2","Terça"),("3","Quarta"),("4","Quinta"),("5","Sexta"),("6","Sábado"),("0","Domingo")],true);day.Margin=new Thickness(0,0,6,8);DockPanel.SetDock(day,Dock.Left);day.Width=130;line.Children.Add(day);}
     line.Children.Add(FlowTime(id,when=="hourly"));yield return line;
    }
    yield return FlowSchedule();break;
   case "text":yield return FlowText(id,"text","O que os próximos blocos devem saber");break;
   case "agent":
    yield return FlowAgent(id);yield return FlowText(id,"prompt","O que este agente deve fazer?");
    var permission=TaskPermission(()=>S(FlowNode(id),"mode")=="write",on=>EditFlow(()=>FlowNode(id)!["mode"]=on?"write":"read-only",draw:false));AutomationProperties.SetName(permission,"Permissão de "+name);permission.Margin=new Thickness(-6,0,0,0);
    Button place=null!;void Where(){bool same=S(FlowNode(id),"answers")!="new";var words=OneLine(Muted(same?"Mesma conversa":"Conversa nova",12.5));words.Margin=new Thickness(6,0,0,0);place.Content=Across(Symbol("chat",13),words);place.ToolTip=same?"Cada execução continua na mesma conversa. Clique para abrir uma nova por vez.":"Cada execução abre uma conversa. Clique para usar sempre a mesma.";}
    place=Plain(new TextBlock(),"Onde "+name+" responde",()=>{EditFlow(()=>{var now=FlowNode(id)!;now["answers"]=S(now,"answers")=="new"?"same":"new";},draw:false);Where();return Task.CompletedTask;});place.HorizontalAlignment=HorizontalAlignment.Left;place.Padding=new Thickness(8,4,8,4);Where();
    var options=new WrapPanel();options.Children.Add(permission);options.Children.Add(place);yield return options;break;
   case "condition":
    yield return FlowChoice(id,"test","Como decide",[("contains","O texto contém"),("lacks","O texto não contém"),("ask","Um agente responde")]);
    if(S(node,"test")=="ask"){yield return FlowAgent(id);yield return FlowText(id,"value","Pergunta de Sim ou Não");}else yield return FlowText(id,"value","Palavra ou trecho",false,0);break;
   case "approval":yield return FlowText(id,"text","O que você precisa conferir?",true,40);break;
   case "output":
    yield return FlowChoice(id,"to","Para onde vai",[("notify","Aviso do Windows"),("note","Nota no Cérebro")]);
    yield return S(node,"to")=="note"?FlowText(id,"text","Título da nota",false,0):FlowText(id,"text","Vazio, mostra o que chegou",true,40);break;
   default:yield return FlowText(id,"text","Escreva um lembrete",true,70,true);break;
  }
 }
 ComboBox FlowChoice(string id,string key,string title,(string Value,string Label)[] options,bool number=false)
 {
  var name=title+" · "+FlowName(FlowNode(id));var box=new ComboBox{Margin=new Thickness(0,0,0,8)};AutomationProperties.SetName(box,name);foreach(var (value,label) in options)box.Items.Add(new ComboBoxItem{Content=label,Tag=value});
  var now=S(FlowNode(id),key);box.SelectedItem=box.Items.Cast<ComboBoxItem>().FirstOrDefault(i=>(string)i.Tag==now);if(box.SelectedIndex<0)box.SelectedIndex=0;
  box.SelectionChanged+=(_,_)=>{
   if(box.SelectedItem is not ComboBoxItem {Tag:string value}||FlowNode(id) is null)return;EditFlow(()=>{var node=FlowNode(id)!;if(number)node[key]=int.Parse(value);else node[key]=value;if(key=="test"&&value=="ask"&&S(node,"agent")=="")node["agent"]=S(LastUsed(FlowTeam),"id");});
   // The card was drawn again: the keyboard stays where it was.
   _=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(flowBoard?.Blocks.TryGetValue(id,out var block)==true)Descendants<ComboBox>(block.Body).FirstOrDefault(b=>AutomationProperties.GetName(b)==name)?.Focus();});
  };return box;
 }
 FrameworkElement FlowText(string id,string key,string hint,bool many=true,double least=72,bool bare=false)
 {
  var input=new TextBox{Text=S(FlowNode(id),key),AcceptsReturn=many,TextWrapping=many?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=many?least:34,MaxHeight=many?220:34,FontSize=13,VerticalScrollBarVisibility=many?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,MaxLength=key is "prompt" or "text"&&S(FlowNode(id),"kind") is "agent" or "text"?20000:S(FlowNode(id),"kind")=="note"?4000:1000};
  AutomationProperties.SetName(input,hint+" · "+FlowName(FlowNode(id)));var field=PromptField(input,hint);var words=(TextBlock)field.Children[1];words.FontSize=13;words.Margin=new Thickness(11,8,8,0);
  input.Margin=new Thickness(0);input.Padding=new Thickness(8,7,8,7);if(!bare){input.Background=Tone("Surface");input.BorderThickness=new Thickness(1);}field.Margin=new Thickness(0,0,0,bare?0:8);
  input.TextChanged+=(_,_)=>{if(FlowNode(id) is not null)EditFlow(()=>FlowNode(id)![key]=input.Text,id+key,false);};return field;
 }
 FrameworkElement FlowTime(string id,bool minutes)
 {
  var node=FlowNode(id);string Shown()=>minutes?$"{Whole(FlowNode(id),"minute"):00}":$"{Whole(FlowNode(id),"hour"):00}:{Whole(FlowNode(id),"minute"):00}";
  var input=new TextBox{Text=Shown(),MinHeight=34,Margin=new Thickness(8,0,0,8),Width=74,FontSize=13,Padding=new Thickness(9,6,9,6),MaxLength=5,VerticalContentAlignment=VerticalAlignment.Center};AutomationProperties.SetName(input,(minutes?"Minuto":"Horário")+" · "+FlowName(node));
  void Keep()
  {
   var parts=input.Text.Trim().Replace('h',':').Split(':');bool good=minutes?int.TryParse(parts[0],out var minute)&&minute is >=0 and <60:(int.TryParse(parts[0],out var hour)&hour is >=0 and <24)&(int.TryParse(parts.ElementAtOrDefault(1) is {Length:>0} m?m:"0",out minute)&minute is >=0 and <60);
   if(good&&FlowNode(id) is {} now)EditFlow(()=>{now["minute"]=minute;if(!minutes)now["hour"]=int.Parse(parts[0]);},draw:false);input.Text=Shown();
  }
  input.LostKeyboardFocus+=(_,_)=>Keep();input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Keep();}};var text=Muted(minutes?"No minuto":"Às",13);text.Margin=new Thickness(2,0,0,8);var line=Across(text,input);line.HorizontalAlignment=HorizontalAlignment.Left;return line;
 }
 // When it runs next, or what is missing for that.
 FrameworkElement FlowSchedule()
 {
  var text=Muted("",12.5);text.Margin=new Thickness(2,0,0,0);var start=Button("Ligar o agendador",StartScheduler);start.Margin=new Thickness(0,8,0,0);start.Padding=new Thickness(10,5,10,5);
  flowPaint["schedule"]=()=>{
   var flow=flowPage["workflow"];bool on=True(flow,"enabled");start.Visibility=on&&!flowClock?Visibility.Visible:Visibility.Collapsed;
   text.Text=on&&!flowClock?"O agendador está desligado.":on?"Próxima: "+(DateTime.TryParse(S(flow,"next_run"),out var next)?next.ToString(next.Date==DateTime.Today?"'hoje às' HH:mm":next.Date==DateTime.Today.AddDays(1)?"'amanhã às' HH:mm":"dd MMM 'às' HH:mm",System.Globalization.CultureInfo.GetCultureInfo("pt-BR")):""):"Agenda pausada. Ative no alto do quadro.";
  };return Stack(text,start);
 }
 Button FlowAgent(string id)
 {
  Button pick=null!;void Paint()
  {
   var agent=FlowTeam.FirstOrDefault(a=>S(a,"id")==S(FlowNode(id),"agent"));var name=OneLine(Label(agent is null?"Escolha um agente":TeamName(agent,FlowTeam),13.5,agent is not null));name.Margin=new Thickness(9,0,6,0);name.MaxWidth=210;name.HorizontalAlignment=HorizontalAlignment.Left;
   var arrow=Symbol("chevron-down",11);DockPanel.SetDock(arrow,Dock.Right);FrameworkElement face=agent is null?Symbol("bot",18):Avatar(agent,24);DockPanel.SetDock(face,Dock.Left);var line=new DockPanel();line.Children.Add(arrow);line.Children.Add(face);line.Children.Add(name);pick.Content=line;AutomationProperties.SetHelpText(pick,S(agent,"name"));
  }
  pick=Plain(new TextBlock(),"Agente de "+FlowName(FlowNode(id)),()=>{OpenTaskTeam(pick,S(FlowNode(id),"agent"),a=>{EditFlow(()=>FlowNode(id)!["agent"]=S(a,"id"),draw:false);Paint();},team:FlowTeam);return Task.CompletedTask;});
  pick.HorizontalContentAlignment=HorizontalAlignment.Stretch;pick.Padding=new Thickness(7,6,10,6);pick.Margin=new Thickness(0,0,0,8);pick.BorderBrush=Tone("Edge");pick.BorderThickness=new Thickness(1);pick.Background=Tone("Surface");Corner.SetRadius(pick,new CornerRadius(8));Paint();return pick;
 }

 void RenameBlock(string id)=>_=Form("Nome do bloco",[new("name","Nome",FlowName(FlowNode(id)))],values=>{var name=((string)values["name"]).Trim();if(name.Length>80)throw new ArgumentException("Use até 80 caracteres.");EditFlow(()=>FlowNode(id)!["name"]=name);return Task.CompletedTask;},height:300);
 void BlockMenu(string id,Button? from)
 {
  if(FlowNode(id) is not {} node||flowBoard is not {} board)return;var kind=KindOf(node);var menu=new ContextMenu{PlacementTarget=(UIElement?)from??board,MaxHeight=460};if(from is not null)menu.Placement=PlacementMode.Bottom;
  void Add(string title,Func<Task> action,bool on=true,string keys=""){var item=new MenuItem{Header=title,IsEnabled=on,InputGestureText=keys};item.Click+=async(_,_)=>await Run(action);menu.Items.Add(item);}
  Task Do(Action act){act();return Task.CompletedTask;}
  if(kind.Takes){Add("Executar só este bloco",()=>RunFlow(id,true),!FlowBusy);Add("Executar daqui em diante",()=>RunFlow(id),!FlowBusy);menu.Items.Add(new Separator());}
  if(kind.Gives){
   var targets=FlowNodes.Where(n=>S(n,"id")!=id&&KindOf(n).Takes).ToList();string[] gives=kind.Kind=="condition"?["yes","no"]:[""];
   foreach(var branch in gives)foreach(var target in targets)if(!board.Links.Any(l=>l.From==id&&l.To==S(target,"id")&&l.Branch==branch))Add((branch==""?"Ligar a ":branch=="yes"?"Sim: ligar a ":"Não: ligar a ")+"“"+FlowName(target)+"”",()=>Do(()=>JoinFlow(id,S(target,"id"),branch)));
   if(menu.Items.Count>0&&menu.Items[^1] is not Separator)menu.Items.Add(new Separator());
  }
  Add("Renomear",()=>Do(()=>RenameBlock(id)));if(kind.Kind!="trigger")Add("Duplicar",()=>Do(()=>CopyBlock(id)));Add("Remover",()=>Do(()=>RemoveBlock(id)));menu.IsOpen=true;
 }

 // --- One answer, in full --------------------------------------------------------------------

 async Task OpenFlowResult(string id){flowResult=id;await PaintFlowResult();if(flowResult==id)flowBoard?.Reveal(id);}
 void CloseFlowResult(){flowResult="";if(flowSide is not null){flowSide.Visibility=Visibility.Collapsed;flowSide.Child=null;ArrangeFlow();}flowBoard?.Focus();}
 Task OpenStepChat(JsonNode place)=>OpenFoundChat(new JsonObject{["workspace"]=S(place,"workspace"),["project"]=S(place,"project"),["agent"]=S(place,"agent"),["id"]=S(place,"id")});
 async Task PaintFlowResult()
 {
  string id=flowResult,run=S(flowPage["run"],"id");if(flowSide is not {} side||FlowNode(id) is not {} node||FlowStep(id) is not {} step){CloseFlowResult();return;}
  var answer=S(step,"result");if(True(step,"long")){answer=S(await Flow("result",flowOpen,new(){["run"]=run,["node"]=id}),"result");if(flowResult!=id||flowSide!=side||S(flowPage["run"],"id")!=run)return;}
  var kind=KindOf(node);var (text,ink)=FlowState(S(step,"state"));if(True(step,"asking"))(text,ink)=("Tem uma pergunta","Warn");
  var close=IconButton("close","Fechar painel",()=>{CloseFlowResult();return Task.CompletedTask;});close.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(close,Dock.Right);var mark=Symbol(kind.Icon,18,Tone("Ink"));mark.Margin=new Thickness(0,2,10,0);mark.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(mark,Dock.Left);
  var title=OneLine(Label(FlowName(node),15,true));AutomationProperties.SetHeadingLevel(title,AutomationHeadingLevel.Level2);var state=OneLine(Label(text+(S(step,"finished")==""?"":" · "+ShortTime(S(step,"finished"))),12.5));state.Foreground=Tone(ink);state.Margin=new Thickness(0,3,0,0);
  var line=new DockPanel();line.Children.Add(close);line.Children.Add(mark);line.Children.Add(Stack(title,state));var head=new Border{Child=line,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(16,12,8,12)};DockPanel.SetDock(head,Dock.Top);
  var body=new StackPanel{Margin=new Thickness(16,12,16,16)};
  if(S(step,"detail")!=""){var detail=Muted(S(step,"detail"),13);if(S(step,"state")=="failed")detail.Foreground=Tone("Danger");detail.Margin=new Thickness(0,0,0,14);body.Children.Add(detail);}
  if(answer!="")body.Children.Add(MarkdownView.Render(answer,chat:true));else if(S(step,"detail")=="")body.Children.Add(Muted(S(step,"state")=="running"?"A resposta aparece aqui quando o agente terminar.":"Este bloco não tem texto.",13));
  var actions=new WrapPanel{Margin=new Thickness(16,10,10,6)};bool busy=FlowBusy;
  if(S(step,"state")=="approval"&&flowOld==""){actions.Children.Add(ActionButton("Aprovar","check",()=>AnswerFlow(id,true),true));actions.Children.Add(ActionButton("Recusar","close",()=>AnswerFlow(id,false)));}
  if(step["chat"] is JsonNode place)actions.Children.Add(ActionButton(True(step,"asking")?"Responder na conversa":"Abrir na conversa","chat",()=>OpenStepChat(place)));
  if(kind.Takes&&!busy)actions.Children.Add(ActionButton("Executar daqui","play",()=>RunFlow(id)));
  if(answer!="")actions.Children.Add(ActionButton("Copiar","copy",()=>{Clipboard.SetText(answer);status.Text="Resposta copiada.";return Task.CompletedTask;}));
  var foot=new Border{Child=actions,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0)};DockPanel.SetDock(foot,Dock.Bottom);
  var all=new DockPanel();all.Children.Add(head);all.Children.Add(foot);all.Children.Add(new ScrollViewer{Content=body});side.Child=all;side.Visibility=Visibility.Visible;ArrangeFlow();AutomationProperties.SetName(side,"Resposta de "+FlowName(node));
 }
}
