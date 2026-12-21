using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Alvis.Native;
// A new agent is made on a page beside the list: its pet changes as the person chooses, and a suggestion fills everything at once.
public partial class MainWindow
{
 sealed class AgentStart
 {
  public const string Unnamed="Novo agente";
  public JsonNode? Machine;
  public string RemoteProvider="codex";
  public string Name=Unnamed,Purpose="",Provider="claude",Model="",Effort="",Folder="",Problem="";public PetLook Look=new();public bool Making;
  public readonly string Request=Guid.NewGuid().ToString();
  public bool Ready=>Name.Trim()!=""&&!Making;
 }
 // The draft waits here while the person looks at another page. Creating or cancelling ends it.
 AgentStart? agentStart;
 static readonly (string Name,string About,string Purpose,string Coat,string Wear)[] agentIdeas=[
  ("Revisor de código","Lê as mudanças e aponta o que pode quebrar antes de publicar.","Revise as mudanças de código deste projeto. Aponte erros, riscos e testes que faltam, do mais grave ao mais simples, com o arquivo e a linha de cada um.","sky","glasses"),
  ("Planejador","Transforma uma ideia em etapas pequenas, com prazo e prioridade.","Transforme objetivos em planos com etapas pequenas, prioridade e prazo. Pergunte o que faltar e mantenha a lista atualizada.","honey","star"),
  ("Pesquisador","Procura, compara fontes e entrega um resumo fácil de conferir.","Pesquise os assuntos que eu pedir, compare fontes confiáveis e responda com um resumo curto, os pontos em que elas discordam e os links.","mint","glasses"),
  ("Redator","Escreve e melhora textos no tom certo para cada leitor.","Ajude a escrever, resumir e revisar textos em português. Pergunte para quem é o texto e mantenha o meu jeito de falar.","rose","none"),
  ("Professor","Explica aos poucos, com exemplos e exercícios.","Ensine os assuntos que eu quiser aprender. Explique em passos curtos, com exemplos, e faça perguntas para ver se entendi.","lilac","phones"),
  ("Assistente do dia a dia","Organiza tarefas, lembretes e decisões da rotina.","Ajude a organizar minhas tarefas, compromissos e decisões do dia. Seja breve e diga o que fazer primeiro.","peach","none")];

 async Task CreateAgent()
 {
  if(!LeaveAgentSettings())return;
  RememberComposer();settingsDetail=null;var from=route=="Agentes"&&messages is not null&&!VoiceChat?(Agent:agent,Chat:chat):("","");
  catalog=await Workspace("projects");
  generation++;chat="";activeRequest="";messages=null;historyScroll=null;contextOpen=false;
  ShowAgentStart(async()=>{
   if(from.Item1==""||Rows(catalog,"bots").All(b=>S(b,"id")!=from.Item1)){await Agents();return;}
   agent=from.Item1;chat=from.Item2;await ChatScreen();
  });
 }
 AgentStart NewAgentStart()
 {
  var bots=Rows(catalog,"bots").ToList();var used=bots.Select(b=>LookFor(S(b,"id")).Coat).ToHashSet();
  var free=PetLook.Colors.Select(c=>c.Id).Where(c=>!used.Contains(c)).ToArray();var coats=free.Length>0?free:PetLook.Colors.Select(c=>c.Id).ToArray();
  return new(){Provider=NewAgentProvider(),Look=new(coats[Random.Shared.Next(coats.Length)],PetLook.Accessories[Random.Shared.Next(PetLook.Accessories.Length)].Value,PetLook.Natures[Random.Shared.Next(PetLook.Natures.Length)].Value)};
 }
 void ShowAgentStart(Func<Task>? leave)
 {
  var draft=agentStart??=NewAgentStart();Action paint=()=>{};
  PetView Pet(Func<PetLook> look){var pet=NewPet(look(),()=>PetMood.Idle,true);paint+=()=>{if(pet.Look!=look())pet.SetLook(look());};return pet;}
  static Border Sized(UIElement view,double size)=>new(){Width=size,Height=size,Child=view,IsHitTestVisible=false};
  void Change(){draft.Problem="";paint();}

  // The choices under the live pet: its colour and what it wears.
  var live=Sized(Pet(()=>draft.Look),88);live.HorizontalAlignment=HorizontalAlignment.Center;live.Margin=new Thickness(0,0,0,12);
  var colors=Across();colors.HorizontalAlignment=HorizontalAlignment.Center;
  foreach(var tone in PetLook.Colors){
   var ring=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1.4),Child=new Ellipse{Width=18,Height=18,Fill=Brush(tone.Tint),Stroke=Tone("Edge"),StrokeThickness=1}};
   var pick=IconButton("plus","Cor "+tone.Name,()=>{draft.Look=draft.Look with{Coat=tone.Id};Change();return Task.CompletedTask;},32);pick.Content=ring;Corner.SetRadius(pick,new CornerRadius(16));colors.Children.Add(pick);
   paint+=()=>{bool on=draft.Look.Coat==tone.Id;ring.BorderBrush=on?Tone("Ink"):Brushes.Transparent;AutomationProperties.SetItemStatus(pick,on?"Escolhida":"");};
  }
  var faces=Across();faces.HorizontalAlignment=HorizontalAlignment.Center;faces.Margin=new Thickness(0,8,0,0);
  foreach(var (value,label) in PetLook.Accessories){
   var pick=IconButton("plus",label,()=>{draft.Look=draft.Look with{Wear=value};Change();return Task.CompletedTask;},46);pick.Content=Sized(Pet(()=>draft.Look with{Wear=value}),36);pick.Margin=new Thickness(2,0,2,0);pick.BorderThickness=new Thickness(1.4);Corner.SetRadius(pick,new CornerRadius(10));faces.Children.Add(pick);
   paint+=()=>{bool on=draft.Look.Wear==value;pick.BorderBrush=on?Tone("Ink"):Brushes.Transparent;AutomationProperties.SetItemStatus(pick,on?"Escolhido":"");};
  }

  var name=new TextBox{Text=draft.Name,MaxLength=80,FontSize=14,Margin=new Thickness(0)};AutomationProperties.SetName(name,"Nome do agente");
  var purpose=new TextBox{Text=draft.Purpose,MaxLength=7000,FontSize=14,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=58,MaxHeight=200,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};AutomationProperties.SetName(purpose,"Em que este agente deve ajudar?");
  var about=PromptField(purpose,"Revisar mudanças, pesquisar um assunto ou organizar a semana.",14);purpose.Margin=new Thickness(0);purpose.Padding=new Thickness(8,7,8,7);((FrameworkElement)about.Children[1]).Margin=new Thickness(11,8,10,0);
  FrameworkElement Titled(string title,UIElement field){var heading=Label(title,13);heading.Margin=new Thickness(1,0,0,6);var part=Stack(heading,field);part.Margin=new Thickness(0,0,0,12);return part;}
  static Border Boxed(UIElement view)=>new(){Child=view,Background=Tone("InputSurface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8)};

  // One line each: the name of the choice on the left, what was chosen on the right.
  (Button Line,StackPanel Value) Choosing(string title,Action<Button> open)
  {
   var value=Across();value.HorizontalAlignment=HorizontalAlignment.Right;var row=new DockPanel();var words=Label(title,13.5);words.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(words,Dock.Left);row.Children.Add(words);row.Children.Add(value);
   Button line=null!;line=Plain(row,title,()=>{open(line);return Task.CompletedTask;});line.HorizontalContentAlignment=HorizontalAlignment.Stretch;line.Padding=new Thickness(11,0,9,0);line.MinHeight=40;line.Background=Tone("InputSurface");line.BorderBrush=Tone("Edge");line.BorderThickness=new Thickness(1);line.Margin=new Thickness(0,0,0,8);Corner.SetRadius(line,new CornerRadius(8));return(line,value);
  }
  UIElement Arrow(){var arrow=Symbol("chevron",13,Tone("Muted"));arrow.Margin=new Thickness(8,0,0,0);return arrow;}
  var pickAi=new AiPick("do novo agente",true,()=>new(){["provider"]=draft.Provider,["model"]=draft.Model,["effort"]=draft.Effort},
   provider=>{if(draft.Provider!=provider){draft.Provider=provider;draft.Model="";}Change();},model=>{draft.Model=model.Trim();Change();},effort=>{draft.Effort=effort;Change();},Types:true);
  var (machine,machineValue)=Choosing("Máquina do agente",button=>{
   var menu=new ContextMenu{MinWidth=240};
   void Pick(JsonNode? pc,string label){
    var item=Choice(label,S(draft.Machine,"id")==S(pc,"id")?"check":"laptop",()=>{
     draft.Machine=pc?.DeepClone();Change();return Task.CompletedTask;
    },Run);
    item.IsEnabled=pc==null||True(pc,"online");menu.Items.Add(item);
   }
   Pick(null,"Este computador · "+Environment.MachineName);
   foreach(var pc in computers.Where(x=>S(x,"scope")==""))
    Pick(pc,S(pc,"name")+(True(pc,"online")?"":" · Offline"));
   menu.Items.Add(new Separator());
   menu.Items.Add(Choice("Gerenciar dispositivos","devices",()=>Navigate("Computadores"),Run));
   DropEnd(menu,button);
  });
  paint+=()=>{
   machine.IsEnabled=!draft.Making;
   string where=draft.Machine==null?"Este computador · "+Environment.MachineName:S(draft.Machine,"name");
   machineValue.Children.Clear();machineValue.Children.Add(Symbol("laptop",16));
   var label=OneLine(Label(where,13.5));label.Margin=new Thickness(8,0,0,0);label.MaxWidth=215;
   machineValue.Children.Add(label);machineValue.Children.Add(Arrow());
   AutomationProperties.SetHelpText(machine,where);
  };
  var (ai,aiValue)=Choosing("Modelo",button=>OpenAiPicker(pickAi,button));
  var (folder,folderValue)=Choosing("Pasta do projeto",button=>{var picker=new Microsoft.Win32.OpenFolderDialog{Title="Pasta em que o agente vai trabalhar"};if(Directory.Exists(draft.Folder))picker.InitialDirectory=draft.Folder;if(picker.ShowDialog(this)!=true)return;draft.Folder=picker.FolderName;Change();});
  var clear=IconButton("close","Tirar a pasta",()=>{draft.Folder="";Change();return Task.CompletedTask;},26);clear.VerticalAlignment=VerticalAlignment.Top;clear.HorizontalAlignment=HorizontalAlignment.Right;clear.Margin=new Thickness(0,7,7,0);
  var place=new Grid();place.Children.Add(folder);place.Children.Add(clear);
  paint+=()=>{
   var model=OneLine(Label(ShownModel(draft.Provider,draft.Model),13.5));model.MaxWidth=200;model.Margin=new Thickness(8,0,0,0);aiValue.Children.Clear();aiValue.Children.Add(Symbol(ProviderIcon(draft.Provider),16));aiValue.Children.Add(model);
   string effort=draft.Effort==""?"":EffortName(draft.Effort);if(effort!=""){var more=Muted("· "+effort,13.5);more.Margin=new Thickness(5,0,0,0);aiValue.Children.Add(more);}aiValue.Children.Add(Arrow());
   AutomationProperties.SetHelpText(ai,$"{ProviderName(draft.Provider)}, {model.Text}"+(effort==""?"":", esforço "+effort.ToLowerInvariant()));
   bool linked=draft.Folder!="";var where=OneLine(linked?Label(System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(draft.Folder)) is {Length:>0} last?last:draft.Folder,13.5):Muted("Opcional",13.5));where.MaxWidth=230;folderValue.Children.Clear();folderValue.Children.Add(where);folderValue.Children.Add(linked?new Border{Width=26}:Arrow());
   clear.Visibility=linked?Visibility.Visible:Visibility.Collapsed;folder.ToolTip=linked?draft.Folder:"Sem pasta, o agente trabalha em uma só dele.";AutomationProperties.SetHelpText(folder,linked?draft.Folder:"Opcional");
  };

  var problem=Muted("",12.5);problem.Foreground=Tone("Danger");problem.TextAlignment=TextAlignment.Center;problem.Margin=new Thickness(0,4,0,0);AutomationProperties.SetLiveSetting(problem,AutomationLiveSetting.Assertive);
  var make=Button("Criar agente",()=>MakeAgent(draft,paint),true);make.HorizontalAlignment=HorizontalAlignment.Center;make.MinWidth=132;make.HorizontalContentAlignment=HorizontalAlignment.Center;make.MinHeight=34;make.Margin=new Thickness(0,12,0,0);
  var remoteAI=HostedProviders(draft.RemoteProvider);
  remoteAI.SelectionChanged+=(_,_)=>draft.RemoteProvider=HostedChoice(remoteAI);
  var remoteChoice=Titled("Provedor no destino",remoteAI);
  var hostInfo=Muted("Começa em leitura. O limite de edição e execução é definido em Dispositivos → Permissões no outro PC.",12.5);
  hostInfo.Margin=new Thickness(0,0,0,10);
  paint+=()=>{
   ai.Visibility=place.Visibility=draft.Machine==null?Visibility.Visible:Visibility.Collapsed;
   remoteAI.IsEnabled=!draft.Making;remoteChoice.Visibility=hostInfo.Visibility=draft.Machine==null?Visibility.Collapsed:Visibility.Visible;
  };
  var form=Stack(live,colors,faces,new Border{Height=16},Titled("Nome",name),Titled("Em que este agente deve ajudar?",Boxed(about)),machine,remoteChoice,hostInfo,ai,place,problem,make);
  form.MaxWidth=420;form.VerticalAlignment=VerticalAlignment.Center;form.Margin=new Thickness(24,28,24,24);

  // A suggestion fills the name, the purpose and the pet. The model stays as chosen.
  var cards=new StackPanel{Orientation=Orientation.Horizontal};
  foreach(var idea in agentIdeas){
   var look=new PetLook(idea.Coat,idea.Wear);var title=Label(idea.Name,15);var words=Muted(idea.About,13);words.Margin=new Thickness(0,4,0,0);words.TextWrapping=TextWrapping.Wrap;
   var row=new DockPanel{MinHeight=66};var face=Sized(NewPet(look,()=>PetMood.Idle,true),46);face.VerticalAlignment=VerticalAlignment.Top;face.Margin=new Thickness(0,0,12,0);DockPanel.SetDock(face,Dock.Left);row.Children.Add(face);row.Children.Add(Stack(title,words));
   var card=Plain(row,"Sugestão "+idea.Name,()=>{draft.Look=look with{Nature=draft.Look.Nature};draft.Name=idea.Name;draft.Purpose=idea.Purpose;Change();return Task.CompletedTask;});
   AutomationProperties.SetHelpText(card,idea.About);card.Width=272;card.MinHeight=92;card.Padding=new Thickness(14,13,14,13);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.VerticalContentAlignment=VerticalAlignment.Stretch;card.BorderThickness=new Thickness(1);card.Margin=new Thickness(0,0,12,0);Corner.SetRadius(card,new CornerRadius(12));cards.Children.Add(card);
   paint+=()=>{bool on=draft.Name==idea.Name&&draft.Purpose==idea.Purpose&&(draft.Look.Coat,draft.Look.Wear)==(idea.Coat,idea.Wear);card.BorderBrush=Tone(on?"Ink":"Edge");card.Background=on?Tone("Selection"):Brushes.Transparent;AutomationProperties.SetItemStatus(card,on?"Escolhida":"");};
  }
  var strip=new ScrollViewer{Content=cards,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};DragSideways(strip);
  var above=Muted("Sugestões",13);above.Margin=new Thickness(1,0,0,8);var offers=Stack(above,strip);offers.Margin=new Thickness(24,0,0,20);

  var body=new Grid();body.RowDefinitions.Add(new());body.RowDefinitions.Add(new(){Height=GridLength.Auto});body.Children.Add(form);Grid.SetRow(offers,1);body.Children.Add(offers);
  var view=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
  view.SizeChanged+=(_,_)=>body.MinHeight=view.ActualHeight;

  bool first=!Rows(catalog,"bots").Any();var called=OneLine(Label("",14,true));called.Margin=new Thickness(9,0,0,0);AutomationProperties.SetHeadingLevel(called,AutomationHeadingLevel.Level1);
  Task Leave(){agentStart=null;return leave?.Invoke()??Agents();}
  var cancel=BarButton("Cancelar",Label("Cancelar",13.5),()=>_=Run(Leave),double.NaN,30);cancel.Padding=new Thickness(10,0,10,0);cancel.ToolTip="Cancelar · Esc";
  paint+=()=>{
   // Writing in a field only comes back to it when something else changed the text.
   if(name.Text!=draft.Name)name.Text=draft.Name;if(purpose.Text!=draft.Purpose)purpose.Text=draft.Purpose;
   called.Text=draft.Name.Trim()==""?AgentStart.Unnamed:draft.Name.Trim();problem.Text=draft.Problem;problem.Visibility=draft.Problem==""?Visibility.Collapsed:Visibility.Visible;
   make.IsEnabled=draft.Ready;((TextBlock)make.Content).Text=draft.Making?"Criando agente…":"Criar agente";cancel.IsEnabled=!draft.Making;foreach(FrameworkElement part in new FrameworkElement[]{colors,faces,name,purpose,ai,place,offers})part.IsEnabled=!draft.Making;
  };
  name.TextChanged+=(_,_)=>{if(draft.Name==name.Text)return;draft.Name=name.Text;Change();};
  purpose.TextChanged+=(_,_)=>{if(draft.Purpose==purpose.Text)return;draft.Purpose=purpose.Text;Change();};
  name.KeyDown+=async(_,e)=>{if(e.Key!=Key.Enter||e.IsRepeat)return;e.Handled=true;if(draft.Ready)await Run(()=>MakeAgent(draft,paint));};
  name.GotKeyboardFocus+=(_,_)=>{if(name.Text==AgentStart.Unnamed)name.SelectAll();};
  if(!first)view.KeyDown+=async(_,e)=>{if(e.Key!=Key.Escape||draft.Making)return;e.Handled=true;await Run(Leave);};

  var bar=Across(Sized(Pet(()=>draft.Look),22),called);paint();Show(SplitPage(Roster(),view));SetTitle(bar,first?null:cancel);
  int turn=generation;Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,()=>{if(turn==generation)name.Focus();});
  if(!Rows(Ais,"ais").Any())_=Names();async Task Names(){try{await LoadSpaces();}catch(Exception e)when(e is IOException or HttpRequestException){return;}paint();}
 }
 // The strip follows the wheel and the pointer that drags it. A short press still chooses the card.
 static void DragSideways(ScrollViewer strip)
 {
  double from=0,at=0;bool pressed=false,moving=false;
  strip.PreviewMouseWheel+=(_,e)=>{if(strip.ScrollableWidth<=0)return;double next=Math.Clamp(strip.HorizontalOffset-e.Delta,0,strip.ScrollableWidth);if(next==strip.HorizontalOffset)return;strip.ScrollToHorizontalOffset(next);e.Handled=true;};
  strip.PreviewMouseLeftButtonDown+=(_,e)=>{pressed=strip.ScrollableWidth>0;moving=false;from=e.GetPosition(strip).X;at=strip.HorizontalOffset;};
  strip.PreviewMouseMove+=(_,e)=>{
   if(!pressed||e.LeftButton!=MouseButtonState.Pressed)return;double far=e.GetPosition(strip).X-from;if(!moving&&Math.Abs(far)<6)return;
   if(!moving){moving=true;strip.CaptureMouse();strip.Cursor=Cursors.SizeWE;}strip.ScrollToHorizontalOffset(at-far);e.Handled=true;
  };
  void Stop(){pressed=false;if(!moving)return;moving=false;strip.Cursor=null;if(strip.IsMouseCaptured)strip.ReleaseMouseCapture();}
  strip.PreviewMouseLeftButtonUp+=(_,e)=>{if(moving)e.Handled=true;Stop();};strip.LostMouseCapture+=(_,e)=>{if(e.OriginalSource==strip)Stop();};
 }
 async Task MakeAgent(AgentStart draft,Action paint)
 {
  if(!draft.Ready)return;
  int turn=generation;JsonNode made;draft.Problem="";draft.Making=true;paint();
  try{
   if(draft.Machine is {} pc){
    var entry=await CreateHosted(pc,draft);
    agentStart=null;
    if(generation==turn)ShowHosted(entry);
    return;
   }
   made=await Workspace("add-agent",new{name=draft.Name.Trim(),provider=draft.Provider,model=draft.Model,effort=draft.Effort,path=draft.Folder,instructions=draft.Purpose.Trim(),request=draft.Request});
  }catch(Exception e)when(e is IOException or HttpRequestException or UnauthorizedAccessException){draft.Problem=Reason(e);return;}
  finally{draft.Making=false;paint();}
  agentStart=null;string id=S(made,"id");
  try{SaveLook(id,draft.Look);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){Warn("O agente foi criado, mas o pet não foi guardado: "+e.Message);}
  await Greet(S(made,"project"),id);
  if(turn!=generation)return; // the person went to another page meanwhile
  catalog=await Workspace("projects");await OpenAgent(Rows(catalog,"bots").First(b=>S(b,"id")==id));
 }
 // The agent speaks first: who it is, one question and three first requests. The conversation opens with that already on its way.
 async Task Greet(string home,string id)
 {
  try{
   string talk=S(await Workspace("new-chat",new{project=home,agent=id,direct=true,request=Guid.NewGuid().ToString()}),"id");
   await Workspace("send",new{project=home,chat=talk,profile=id,hello=true,request=Guid.NewGuid().ToString()});
  }catch(Exception e)when(e is IOException or HttpRequestException){Warn("O agente foi criado, mas não conseguiu se apresentar: "+Reason(e));}
 }
 // One press sends the request. What the person was writing stays in the field.
 StackPanel FirstRequests(JsonNode turn)
 {
  var list=new StackPanel{Margin=new Thickness(0,6,0,10),MaxWidth=460,HorizontalAlignment=HorizontalAlignment.Left};if(!Rows(turn,"starts").Any())list.Margin=new Thickness(0);
  foreach(var start in Rows(turn,"starts")){
   string title=S(start,"title"),words=S(start,"prompt");var row=new DockPanel();var arrow=Symbol("chevron",13,Tone("Muted"));arrow.Margin=new Thickness(14,0,0,0);DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);row.Children.Add(OneLine(Label(title,14)));
   var ask=Plain(row,"Pedir: "+title,async()=>{
    if(prompt is null||sending)return;
    if(words.EndsWith(':')||words.Contains('[')){prompt.Text=words+" ";prompt.CaretIndex=prompt.Text.Length;prompt.Focus();return;} // it still waits for something from the person
    var writing=prompt.Text;prompt.Text=words;
    try{await Send();}finally{if(prompt is not null&&(writing!=""||prompt.Text==words))prompt.Text=writing;}
   });
   ask.ToolTip=words;ask.HorizontalContentAlignment=HorizontalAlignment.Stretch;ask.Padding=new Thickness(14,0,12,0);ask.MinHeight=42;ask.MinWidth=320;ask.BorderThickness=new Thickness(1);ask.BorderBrush=Tone("Edge");ask.Margin=new Thickness(0,0,0,6);Corner.SetRadius(ask,new CornerRadius(10));list.Children.Add(ask);
  }
  return list;
 }
}
