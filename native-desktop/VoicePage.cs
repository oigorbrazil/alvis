using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
// The Voz tab: who the voice assistant is, what it passed to the agents, and how it listens and reads.
public partial class MainWindow
{
 sealed class VoiceDraft(JsonNode saved)
 {
  static readonly string[] keys=["name","call","tone","length","city","web","instructions","provider","model"];
  readonly Dictionary<string,string> now=keys.ToDictionary(k=>k,k=>S(saved,k));
  public string Id=>S(saved,"id");
  public string this[string key]{get=>now[key];set=>now[key]=value;}
  public bool Dirty=>keys.Any(k=>now[k].Trim()!=S(saved,k));
  // Saved by another way while this one was open: only the fields that were being written stay as they are.
  public VoiceDraft Onto(JsonNode next,IEnumerable<string> changed){var after=new VoiceDraft(next);foreach(var k in keys.Except(changed))if(now[k].Trim()!=S(saved,k))after[k]=now[k];return after;}
  public JsonObject Fields(){var fields=new JsonObject();foreach(var k in keys)fields[k]=now[k].Trim();return fields;}
 }
 const string VoiceKeywords="voz falar microfone ouvir hey alvis fala chamar ditar ler alta ilha resposta assistente personalidade tom tratamento pet mascote pelo acessório popup cor internet pesquisar";
 static readonly (string Id,string Name)[] voiceTabs=[("assistant","Assistente"),("audio","Microfone e leitura"),("access","Acesso ao PC"),("activity","Atividade")];
 VoiceDraft? voiceDraft;string voiceTab="assistant",voiceShown="";

 bool LeaveVoice()
 {
  if(voiceDraft?.Dirty==true&&InApp.Show(this,"Sair sem salvar as mudanças no assistente de voz?","Alterações não salvas",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
  CancelTuning();ClosePopupPreview();voiceDraft=null;return true;
 }
 async Task VoicePage(string tab=""){if(tab!="")voiceTab=tab;var data=await Assistant(workspace);if(route=="Voz")await ShowVoice(data);}
 // Tasks and conversations move on by themselves; only their list is drawn again.
 async Task RefreshVoice()
 {
  if(voiceTab!="activity"||tuningVoice)return;var data=await Assistant(workspace);if(route!="Voz"||voiceTab!="activity"||data.ToJsonString()==voiceShown)return;
  double at=Descendants<ScrollViewer>(page).FirstOrDefault()?.VerticalOffset??0;await ShowVoice(data);
  await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.Loaded);Descendants<ScrollViewer>(page).FirstOrDefault()?.ScrollToVerticalOffset(at);
 }
 async Task ShowVoice(JsonNode data)
 {
  CancelTuning();ClosePopupPreview();voiceShown=data.ToJsonString();
  var body=voiceTab switch{"activity"=>VoiceActivity(data),"audio"=>VoiceAudio(),"access"=>Stack(await PermissionOptions()),_=>await VoiceAssistantForm(data)};if(route!="Voz")return;
  var (state,tone)=!VoiceModel.Ready?("Falta baixar o reconhecimento de fala","Warn"):!VoiceOn?("O chamado está desligado","Muted"):voiceProblem!=""?("O microfone não está ouvindo","Danger"):($"Ouvindo “Hey, {CallName}”","Good");
  ShowVoiceStudio(data,body,state,tone);
 }
 async Task TurnVoice(bool on)
 {
  if(on)StartListeningOrFail();SaveVoice("enabled",on);if(!on){voiceStep++;StopListening();VoiceView?.Leave();}await VoicePage();
 }

 // Who it is.
 async Task<StackPanel> VoiceAssistantForm(JsonNode data)
 {
  var me=data["assistant"]!;if(voiceDraft?.Id!=S(me,"id"))voiceDraft=null;var draft=voiceDraft??=new(me.DeepClone());int Limit(string key)=>int.Parse(S(data["limits"],key));
  Action rename=()=>{};Button keep=null!;var state=Muted("",12.5);state.VerticalAlignment=VerticalAlignment.Center;state.Margin=new Thickness(12,0,0,0);
  void Changed(){if(keep is null)return;keep.IsEnabled=draft.Dirty&&draft["name"].Trim()!="";state.Text=draft["name"].Trim()==""?"Dê um nome ao assistente.":draft.Dirty?"Alterações não salvas":"";}
  TextBox Field(string title,string key,double width=double.NaN)
  {
   var box=new TextBox{Text=draft[key],MaxLength=Limit(key),Width=width,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,6,0,6)};AutomationProperties.SetName(box,title);box.TextChanged+=(_,_)=>{draft[key]=box.Text;if(key=="name")rename();Changed();};return box;
  }
  ComboBox Pick(string title,string key,(string,string)[] choices){var box=Choice(title,choices,draft[key],value=>{draft[key]=value;Changed();});box.HorizontalAlignment=HorizontalAlignment.Stretch;return box;}
  var extra=Field("Outras instruções","instructions",double.NaN);extra.HorizontalAlignment=HorizontalAlignment.Stretch;extra.AcceptsReturn=true;extra.TextWrapping=TextWrapping.Wrap;extra.MinHeight=104;extra.MaxHeight=260;extra.VerticalContentAlignment=VerticalAlignment.Top;extra.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;

  // One line says who answers; the choice is in the same panel of the chat.
  if(!Rows(Ais,"ais").Any())await LoadSpaces();
  Button who=null!;void Who()
  {
   string name=ShownModel(draft["provider"],draft["model"]);var arrow=Symbol("chevron-down",12,Tone("Muted"));arrow.Margin=new Thickness(8,0,0,0);var words=OneLine(Label(name,14));words.MaxWidth=260;words.Margin=new Thickness(8,0,0,0);
   who.Content=Across(Symbol(ProviderIcon(draft["provider"]),16),words,arrow);AutomationProperties.SetHelpText(who,ProviderName(draft["provider"])+", "+name);who.ToolTip=ProviderName(draft["provider"])+"\nEscolher o provedor e o modelo";Changed();
  }
  var pick=new AiPick("do assistente",true,()=>new(){["provider"]=draft["provider"],["model"]=draft["model"]},value=>{if(value==draft["provider"])return;draft["provider"]=value;draft["model"]="";Who();},value=>{draft["model"]=value;Who();},Types:true);
  who=Plain(new TextBlock(),"Modelo do assistente",()=>{OpenAiPicker(pick,who);return Task.CompletedTask;});who.Padding=new Thickness(10,7,10,7);Corner.SetRadius(who,new CornerRadius(8));who.VerticalAlignment=VerticalAlignment.Center;Who();
  var about=Muted("Usa a cota da sua conta.",13.5);about.Margin=new Thickness(0,4,0,0);var answers=new DockPanel();DockPanel.SetDock(who,Dock.Right);answers.Children.Add(who);answers.Children.Add(Stack(Label("Quem responde",15,true),about));

  // The call follows the name, so the note shows it while it is written.
  var callNote=ChoiceNote("");void Calling()=>callNote.Text=$"É também como você o chama por voz: “Hey, {VoiceWords.Callable(draft["name"])}”. Nomes curtos, de uma ou duas palavras, são mais fáceis de ouvir.";Calling();rename=Calling;
  keep=ActionButton("Salvar","check",async()=>{
   var saved=await Workspace("voice",new{fields=draft.Fields()});voiceDraft=null;LearnTeam(saved["assistant"]!,Rows(saved,"agents"));KeepListening();await ShowVoice(saved);status.Text="Salvo. Vale a partir do próximo pedido por voz.";
  },true);keep.Margin=new Thickness(0);Changed();
  studioSave=Across(keep,state);studioSave.Margin=new Thickness(0,0,0,14);
  Grid Pair(UIElement left,UIElement right){
   var pair=new Grid();pair.ColumnDefinitions.Add(new());pair.ColumnDefinitions.Add(new(){Width=new GridLength(16)});pair.ColumnDefinitions.Add(new());
   Grid.SetColumn(right,2);pair.Children.Add(left);pair.Children.Add(right);return pair;
  }
  return Stack(
   Section("Como ele trata você","O nome, o jeito de falar e as instruções valem para todos os perfis.",Stack(
    Pair(Stack(Label("Nome do assistente",14,true),Field("Nome do assistente","name")),Stack(Label("Como ele chama você",14,true),Field("Como ele chama você","call"))),callNote,
    Pair(Stack(Label("Jeito de falar",14,true),Pick("Jeito de falar","tone",[("friendly","Próximo e simpático"),("direct","Direto, sem rodeios"),("formal","Formal"),("playful","Bem-humorado")])),
         Stack(Label("Tamanho das respostas",14,true),Pick("Tamanho das respostas","length",[("short","Curtas"),("normal","Médias"),("long","Longas")]))),Gap(),
    Label("Outras instruções",14,true),extra,Muted("Exemplo: antes de sugerir mudanças, explique o impacto no projeto.",12.5))),
   Section("Neste computador","Para usar programas por você, ele precisa do Controle do PC. Os arquivos quem altera são os agentes, com a permissão de cada um.",Stack(
    PcControlOption(),LinkRow("shield","Permissões dos agentes","Veja quem pode ler ou alterar arquivos.",()=>VoicePage("access")))),
   Section("Internet","Ele pesquisa o que precisar para responder. Dólar, euro, bitcoin, clima e notícias vêm prontos, de fontes diretas.",Stack(
    Label("Pesquisar na internet",14.5,true),Pick("Pesquisar na internet","web",[("on","Quando o pedido precisar"),("off","Nunca")]),Gap(),
    Label("Sua cidade",14.5,true),Field("Sua cidade","city"),ChoiceNote("Para o clima, quando você não disser a cidade. Só o nome dela vai para o Open-Meteo. As cotações vêm da AwesomeAPI e as notícias, da Agência Brasil. As outras pesquisas são feitas pelo Claude ou pelo Codex, com as palavras que ele escolher a partir do pedido."))),
   new Border{Child=answers,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(0,16,0,20)});
 }

 static UIElement Gap()=>new Border{Height=14};
 // What it did.
 StackPanel VoiceActivity(JsonNode data)
 {
  var me=data["assistant"]!;var tasks=new StackPanel();var talks=new StackPanel();
  Button Line(UIElement mark,string title,string detail,string when,string name,Func<Task> open)
  {
   var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
   var text=detail==""?Stack(OneLine(Label(title,14))):Stack(OneLine(Label(title,14)),OneLine(Muted(detail,12.5)));text.Margin=new Thickness(12,0,12,0);text.VerticalAlignment=VerticalAlignment.Center;var time=Muted(when,12);Grid.SetColumn(text,1);Grid.SetColumn(time,2);grid.Children.Add(mark);grid.Children.Add(text);grid.Children.Add(time);
   var row=Plain(grid,name,open);row.Padding=new Thickness(10,9,10,9);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;Corner.SetRadius(row,new CornerRadius(10));return row;
  }
  Task Open(string home,string who,string id,string place="")=>OpenFoundChat(new JsonObject{["workspace"]=place==""?workspace:place,["project"]=home,["agent"]=who,["id"]=id});
  foreach(var task in Rows(data,"tasks"))tasks.Children.Add(Line(Avatar(new JsonObject{["id"]=S(task,"agent")},30),S(task,"prompt"),S(task,"name")+" · "+S(task,"profile")+" · "+StateName(S(task,"state")),ShortTime(S(task,"created")),"Abrir a tarefa de "+S(task,"name"),()=>Open(S(task,"project"),S(task,"agent"),S(task,"chat"),S(task,"workspace"))));
  foreach(var talk in Rows(data,"chats"))talks.Children.Add(Line(Symbol("chat",18),S(talk,"title"),"",ShortTime(S(talk,"updated")),"Abrir "+S(talk,"title"),()=>Open(S(me,"project_id"),S(me,"id"),S(talk,"id"))));
  if(tasks.Children.Count==0)tasks.Children.Add(Muted("Nenhuma tarefa ainda. Diga, por exemplo: “Hey, "+CallName+", revisa o texto da página inicial”.",13));
  if(talks.Children.Count==0)talks.Children.Add(Muted("Nenhuma conversa ainda.",13));
  return Stack(Section("Tarefas passadas aos agentes","Cada tarefa abre uma conversa nova com o agente que você escolheu, com a permissão dele.",tasks),
   Section("Conversas com "+S(me,"name"),"Chamar de novo em até 10 minutos continua a mesma conversa.",talks));
 }

 // How it listens and reads.
 StackPanel VoiceAudio()
 {
  if(!VoiceModel.Ready)return Stack(Section("Preparar a voz","O Alvis entende a sua fala neste computador, sem mandar o áudio para a internet. Para isso, precisa baixar uma vez o reconhecimento de fala.",VoiceDownload(hearingModel)),VoicePrivacy());
  var problem=Muted(voiceProblem,13);problem.Foreground=Tone("Danger");problem.Margin=new Thickness(27,-12,0,18);problem.Visibility=VoiceOn&&voiceProblem!=""?Visibility.Visible:Visibility.Collapsed;
  var names=Microphone.Names();var saved=S(voice,"microphone");List<(string,string)> devices=[("","Padrão do Windows"),..names.Select(n=>(n,n))];if(saved!=""&&!names.Contains(saved))devices.Add((saved,saved+" (desconectado)"));
  var device=SavedChoice("Microfone",devices.ToArray(),saved,value=>{SaveVoice("microphone",value);RestartListening();return Task.CompletedTask;});
  var keyNote=ChoiceNote(talkKeyProblem!=""?talkKeyProblem:TalkKey is null?"Sem a tecla, use o chamado ou o botão Falar agora.":"Vale em qualquer programa, mesmo com o chamado desligado. Segure, fale e solte para enviar. Se ele estiver lendo ou pensando, a tecla interrompe.");if(talkKeyProblem!="")keyNote.Foreground=Tone("Danger");
  var listening=Section("Ouvir",$"Diga “Hey, {CallName}” e faça o pedido. A resposta aparece no topo da tela, mesmo com a janela fechada em segundo plano.",Stack(
   Option($"Ouvir “Hey, {CallName}”","O microfone fica ligado enquanto o Alvis estiver aberto.",VoiceOn,TurnVoice),problem,
   Label("Tecla para falar",14.5,true),SavedChoice("Tecla para falar",[..TalkKeys.Select(k=>(k.Key,k.Name)),("off","Nenhuma")],TalkKey?.Key??"off",async value=>{SaveVoice("key",value);UseTalkKey();await VoicePage();}),keyNote,
   Label("Microfone",14.5,true),device,ChoiceNote("Vale a partir de agora."),
   Label("Reconhecimento da fala",14.5,true),VoiceModel.PreciseReady?ChoiceNote("O mais preciso está ativo. Ele usa a placa de vídeo, com cerca de 1 GB da memória dela enquanto você fala. Se ela não der conta, o Alvis volta sozinho para o reconhecimento menor."):Stack(ChoiceNote("O Alvis usa o reconhecimento menor. O mais preciso erra menos palavras, mas precisa de uma placa de vídeo."),VoiceDownload(preciseModel))));

  var reading=new StackPanel();reading.Children.Add(Option("Ler as respostas em voz alta","Começa antes de a resposta terminar. Enquanto ele lê, o microfone não ouve. E-mails, telefones, documentos e senhas não são lidos.",True(voice,"speak"),on=>{SaveVoice("speak",on);if(!on)Hush();return Task.CompletedTask;}));
  reading.Children.Add(ChoiceNote("A voz roda neste computador, sem internet e sem custo. Usa cerca de 630 MB de memória enquanto lê."));
  if(!LocalVoiceModel.Ready)reading.Children.Add(VoiceDownload(readingModel));
  else{
   if(readingProblem!=""){var trouble=ChoiceNote(readingProblem);trouble.Foreground=Tone("Danger");reading.Children.Add(trouble);}
   Task Keep(string key,string value){ChangeReader(key,value);return Task.CompletedTask;}
   reading.Children.Add(Label("Voz",14.5,true));reading.Children.Add(SavedChoice("Voz da leitura",LocalVoice.Voices,LocalName,value=>Keep("localVoice",value)));
   reading.Children.Add(Label("Efeito",14.5,true));reading.Children.Add(SavedChoice("Efeito na voz",[("","Nenhum"),("leve","Metálico leve"),("forte","Metálico")],S(voice,"localEffect"),value=>Keep("localEffect",value)));
   reading.Children.Add(Label("Velocidade",14.5,true));reading.Children.Add(SavedChoice("Velocidade da leitura",[("-2","Devagar"),("0","Normal"),("2","Rápida"),("4","Muito rápida")],S(voice,"rate")==""?"0":S(voice,"rate"),value=>Keep("rate",value)));
   var sample=ActionButton("Ouvir um exemplo","play",()=>{return Sample();});sample.Margin=new Thickness(0,6,0,0);reading.Children.Add(sample);
  }
  return Stack(listening,Section("Ler em voz alta","Para acompanhar sem olhar para a tela.",reading),VoicePrivacy());
 }
 async Task Sample()
 {
  Speak("Oi! É assim que eu leio as respostas para você.");await readingFetch;
  if(readingProblem!=""){var problem=readingProblem;await VoicePage();throw new IOException(problem);}
 }
 void StartListeningOrFail(){StopListening();try{StartListening(true);}catch{StopListening();throw;}}
 Border VoicePrivacy()=>Section("Privacidade","O que acontece com a sua voz.",Muted("O áudio é ouvido só neste computador, fica na memória por alguns segundos e não é gravado. Depois do chamado, o texto do pedido vai para o Codex ou o Claude, como uma mensagem digitada. O Windows mostra o ícone de microfone enquanto o aplicativo ouve.",13));
 // The download goes on if the person leaves the page.
 sealed class Fetching(string size,string source,Func<bool> ready,Func<Action<double>,CancellationToken,Task> get)
 {
  internal readonly string Size=size,Source=source;internal readonly Func<bool> Ready=ready;internal readonly Func<Action<double>,CancellationToken,Task> Get=get;internal CancellationTokenSource? Busy;internal Action? Paint;internal double Done;internal string Error="";
 }
 readonly Fetching hearingModel=new("190 MB","Modelo Whisper, da OpenAI, baixado do Hugging Face (ggerganov/whisper.cpp).",()=>VoiceModel.Ready,VoiceModel.Download),
  preciseModel=new("575 MB","Modelo Whisper large-v3-turbo, da OpenAI, baixado do Hugging Face (ggerganov/whisper.cpp). O áudio continua neste computador.",()=>VoiceModel.PreciseReady,VoiceModel.DownloadPrecise),
  readingModel=new("400 MB","Supertonic 3, da Supertone, baixado do Hugging Face (supertone-oss-archive). Até o download terminar, as respostas aparecem só na tela.",()=>LocalVoiceModel.Ready,LocalVoiceModel.Download);
 UIElement VoiceDownload(Fetching model)
 {
  var bar=new ProgressBar{Minimum=0,Maximum=1,Height=6,Width=340,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8),Foreground=Tone("Accent"),Background=Tone("Selection"),BorderThickness=new Thickness(0)};AutomationProperties.SetName(bar,"Progresso do download");
  var note=Muted("",13);var start=ActionButton($"Baixar ({model.Size})","arrow-down",()=>{_=FetchVoice(model);return Task.CompletedTask;},true);var stop=ActionButton("Cancelar","close",()=>{model.Busy?.Cancel();return Task.CompletedTask;});
  model.Paint=()=>{bool busy=model.Busy is not null;bar.Visibility=stop.Visibility=busy?Visibility.Visible:Visibility.Collapsed;start.Visibility=busy?Visibility.Collapsed:Visibility.Visible;bar.Value=model.Done;
   note.Text=busy?$"Baixando · {model.Done:P0}":model.Error!=""?model.Error:model.Source;note.Foreground=Tone(!busy&&model.Error!=""?"Danger":"Muted");};
  model.Paint();note.Margin=new Thickness(0,0,0,12);return Stack(bar,note,start,stop);
 }
 async Task FetchVoice(Fetching model)
 {
  if(model.Busy is not null)return;using var stop=model.Busy=new();model.Done=0;model.Error="";model.Paint?.Invoke();var painted=DateTime.MinValue;
  try{await Task.Run(()=>model.Get(done=>{if(DateTime.UtcNow-painted<TimeSpan.FromMilliseconds(200))return;painted=DateTime.UtcNow;Dispatcher.BeginInvoke(()=>{model.Done=done;model.Paint?.Invoke();});},stop.Token));}
  catch(OperationCanceledException){}catch(Exception e)when(e is IOException or UnauthorizedAccessException){model.Error=e.Message;}
  finally{model.Busy=null;}
  if(model==preciseModel&&model.Ready()){transcriber?.Dispose();transcriber=null;RestartListening();}
  if(model.Ready()&&route=="Voz")await Run(()=>VoicePage());else model.Paint?.Invoke();
 }
}
