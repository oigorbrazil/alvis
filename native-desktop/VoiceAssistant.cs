using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Alvis.Native;
// “Hey, Alvis”: the pet on top of the screen, from the call to the answer. Everything is off until the person turns it on.
public partial class MainWindow
{
 string voiceFile=Path.Combine(AppFolder.Home,"voice.json");
 JsonObject voice=new();
 VoiceEars? ears;Microphone? microphone;Transcriber? transcriber;IslandWindow? island;SoundBars? voiceBars;
 DateTime nextListen=DateTime.MinValue;string voiceProblem="",listeningName="";
 int voiceStep; // every new stage of the island makes the pending ones give up
 (string Workspace,string Chat,DateTime Until) voiceTalk;
 readonly HashSet<string> voiceTurns=[];
 bool VoiceOn=>True(voice,"enabled");
 void LoadVoice()
 {
  try{voice=JsonNode.Parse(File.ReadAllText(voiceFile)) as JsonObject??new();}catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){voice=new();}
  // Choices of the voices that are gone, with the key of an outside service among them.
  if(goneVoice.Any(voice.ContainsKey))try{SaveVoice(voice);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
 static readonly string[] goneVoice=["natural","naturalKey","naturalVoice","naturalVoices","reader","local","popup"];
 void SaveVoice(string key,JsonNode? value)
 {
  var next=(JsonObject)voice.DeepClone();next[key]=value;SaveVoice(next);
 }
 void SaveVoice(JsonObject next)
 {
  foreach(var key in goneVoice)next.Remove(key);
  Directory.CreateDirectory(Path.GetDirectoryName(voiceFile)!);var draft=voiceFile+".new";File.WriteAllText(draft,next.ToJsonString());File.Move(draft,voiceFile,true);voice=next;
 }
 void UseVoice()
 {
  if(RunningCopy.TestFile(args) is string test){voiceFile=Path.Combine(Path.GetDirectoryName(test)!,"voice.json");VoiceModel.File=Path.Combine(Path.GetDirectoryName(test)!,"voice","model.bin");LocalVoiceModel.Folder=Path.Combine(Path.GetDirectoryName(test)!,"voice","supertonic-3");}
  if(Smoke)LocalVoice.Stand=(_,_,_,_)=>new byte[200];else LoadVoice();Closed+=(_,_)=>{StopListening();transcriber?.Dispose();Hush();localVoice?.Dispose();island?.Close();};
 }
 // The microphone can be unplugged or busy: the follow-up timer tries again.
 void KeepListening()
 {
  if(groupCalling)return;
  // Another name is another call. Never in the middle of a request.
  if(ears is not null&&listeningName!=CallName&&!VoiceOpen)StopListening();
  UseTalkKey();transcriber?.Rest();localVoice?.Rest();if(Smoke||!VoiceOn||ears is not null||DateTime.UtcNow<nextListen)return;
  try{StartListening(true);}catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException){StopListening();voiceProblem=e.Message;nextListen=DateTime.UtcNow.AddSeconds(15);}
 }
 void StartListening(bool waits)
 {
  if(!VoiceModel.Ready)throw new IOException("Baixe o reconhecimento de fala para usar a voz.");
  if(waits&&!WakeWord.Available)throw new IOException("O Windows deste computador não tem o reconhecimento de fala em inglês, usado para ouvir o chamado. Adicione-o em Configurações do Windows → Hora e idioma → Fala.");
  transcriber??=new(VoiceModel.File,VoiceModel.PreciseReady?VoiceModel.PreciseFile:"");var heard=ears=new((audio,names)=>transcriber.Write(audio,names),waits,CallName);transcriber.Name=listeningName=CallName;heard.Held=voiceHeld;var source=microphone=new(S(voice,"microphone"));
  heard.Called+=()=>Dispatcher.BeginInvoke(()=>{if(ears==heard)_=VoiceCalled();});
  heard.Level+=loudness=>Dispatcher.BeginInvoke(DispatcherPriority.Background,()=>{voiceBars?.Hear(loudness);ShowLoudness(Math.Sqrt(loudness)*3.2);});
  heard.Finished+=(audio,spoke,called)=>Dispatcher.BeginInvoke(()=>{if(ears==heard)_=VoiceFinished(audio,spoke,called);});
  source.Data+=heard.Take;source.Lost+=()=>Dispatcher.BeginInvoke(()=>{if(microphone!=source)return;StopListening();voiceProblem="O microfone parou de responder.";nextListen=DateTime.UtcNow.AddSeconds(5);if(voiceBars is not null)_=VoiceSay("O microfone parou de responder.");});
  voiceProblem="";
 }
 void StopListening(){var source=microphone;var heard=ears;microphone=null;ears=null;source?.Dispose();heard?.Dispose();}
 void RestartListening(){StopListening();nextListen=DateTime.MinValue;KeepListening();}

 // Asked for with a click, so it works even with the call turned off.
 void ListenNow()
 {
  if(groupCalling)return;
  Hush();voiceReply=null;if(Smoke){_=VoiceCalled();return;}if(ears is null)try{StartListening(VoiceOn&&WakeWord.Available);}catch{StopListening();throw;}ears!.Begin();
 }
 // Looking at the dashboard, the talk happens there. The island is for any other moment.
 IVoicePlace Island()=>VoiceView??(VoiceAtHome?homeVoice!:ScreenIsland());
 // Alvis is one for every profile, made on the first use with the provider the person already works with.
 async Task<JsonNode> Assistant(string place)
 {
  var data=await Workspace("voice",new{workspace=place,provider=S(LastUsed(Rows(catalog,"bots")),"provider")});LearnTeam(data["assistant"]!,Rows(data,"agents"));return data;
 }
 bool VoiceFollows=>voiceTalk.Until>DateTime.UtcNow;
 string VoicePlace=>VoiceFollows?voiceTalk.Workspace:workspace;
 async Task VoiceCalled()
 {
  if(groupCalling)return;ClosePopupPreview();if(voiceReply is not null)return; // the island is the one asking
  Hush();int step=++voiceStep;var view=Island();
  if(CanRead&&True(voice,"speak"))_=Local.Warm();_=transcriber?.Write(new float[Sound.Rate/2]); // loads the model while the person is still talking
  void Listening(){if(step!=voiceStep)return;voiceBars=new(IslandWindow.Wave,false);view.Present(IslandWindow.Caption("Ouvindo…",voiceBars),IslandWindow.PillWidth,IslandWindow.PillHeight,"Ouvindo");}
  if(view.Open)Listening();else view.Fall(Listening);
  var place=VoicePlace;try{await Assistant(place);if(step==voiceStep)_=VoiceReady(place);}catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException){}
 }
 async Task VoiceFinished(float[] audio,bool spoke,bool called)
 {
  if(voiceReply is {} waiting){voiceReply=null;waiting.TrySetResult((audio,spoke));return;}
  // Out of noise alone the transcription may invent a request.
  if(!spoke&&!called){await VoiceHeard("",false);return;}
  int step=++voiceStep;voiceBars=null;Island().Present(IslandWindow.Caption("Entendendo…",new SoundBars(IslandWindow.Wave,true,dots:true)),IslandWindow.PillWidth,IslandWindow.PillHeight,"Entendendo");
  string heard;voiceWriting=true;try{heard=await transcriber!.Write(audio);}catch(Exception e)when(e is IOException or InvalidOperationException or Whisper.net.WhisperModelLoadException or DllNotFoundException){if(step==voiceStep)await VoiceSay("Não foi possível entender a fala. "+e.Message);return;}finally{voiceWriting=false;}
  if(step==voiceStep)await VoiceHeard(heard,called);
 }
 async Task VoiceHeard(string heard,bool called)
 {
  var request=VoiceWords.Request(heard,called,CallName);
  // Nobody called: it leaves without a word.
  if(request is null){voiceStep++;Island().Leave();return;}
  if(request==""){await VoiceSay($"Não ouvi um pedido. Diga “Hey, {CallName}” e fale em seguida.");return;}
  if(VoiceWords.Searches(request) is {} search&&await OpenResults(search))return;
  if(VoiceWords.Opens(request) is string wanted&&await OpenNamed(wanted))return;
  int step=++voiceStep;voiceBars=null;var place=VoicePlace;JsonNode data;
  try{data=await Assistant(place);}catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException){if(step==voiceStep)await VoiceSay(Reason(e));return;}
  if(step!=voiceStep)return;var team=Rows(data,"agents").OrderByDescending(a=>S(a,"workspace")==workspace).ToList(); // a repeated name means the one of this profile
  if(VoiceWords.Addressed(request,team.Select(a=>(S(a,"id"),S(a,"name")))) is var (key,rest)){
   // Whoever already said a name is not asked again. A provider means its agent used last.
   if((team.FirstOrDefault(a=>S(a,"id")==key)??LastUsed(team.Where(a=>S(a,"provider")==key))) is not JsonNode named){await VoiceSay($"Você não tem um agente do {ProviderName(key)}.");return;}
   if(rest==""){await VoiceSay($"Não ouvi o pedido para {S(named,"name")}. Diga “Hey, {CallName}”, o nome e o pedido na mesma frase.");return;}
   // Speech can be misheard, so an agent that changes files waits for a yes.
   if(S(named,"mode")=="write")await AskWho(place,data["assistant"]!,[named],S(named,"name")+" pode alterar arquivos.",rest,"");else await PassTask(place,named,rest,"",step,true);
   return;
  }
  await VoiceAsk(place,data,request,step);
 }
 // Opened at once, as the person asked, and only from the Start menu or the web. False leaves the request to the assistant.
 readonly List<string> opened=[]; // in the window tests nothing is opened
 async Task<bool> OpenNamed(string wanted)
 {
  int step=++voiceStep;
  try{
   if(await Task.Run(()=>PcHands.Named(wanted)) is not var (name,site,program))return step!=voiceStep;if(step!=voiceStep)return true;
   if(Smoke)opened.Add(site??program.Id);else await Task.Run(()=>PcHands.Launch(site,program));
   if(step!=voiceStep)return true;var text=$"Abrindo {name}.";if(True(voice,"speak"))Speak(text);await VoiceSay(text);return true;
  }catch(PcRefusal){return step!=voiceStep;}
  catch(Exception e)when(e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException){await VoiceSay($"Não consegui abrir {wanted}. {e.Message}");return true;}
 }
 // “Abre o Chrome e pesquisa passagem”, “procura jazz no YouTube”: the results of the place that was said, at once.
 async Task<bool> OpenResults((string Name,string Address,string Browser) search)
 {
  int step=++voiceStep;
  try{if(Smoke)opened.Add(search.Address);else await Task.Run(()=>PcHands.Launch(search.Address,search.Browser));}
  catch(Exception e)when(e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException){await VoiceSay("Não consegui abrir a pesquisa. "+e.Message);return true;}
  if(step!=voiceStep)return true;var text=$"Abrindo a pesquisa no {search.Name}.";if(True(voice,"speak"))Speak(text);await VoiceSay(text);return true;
 }
 // The pet stays over every window, so it would cover what is about to be clicked. The answer brings it back.
 void VoiceStepsAside(){if(island is {Open:true})island.Leave();}
 static string Reason(Exception e)=>e is System.Net.Http.HttpRequestException?"O serviço do Alvis não respondeu. Tente de novo.":e.Message;
 static JsonNode? LastUsed(IEnumerable<JsonNode> bots)=>bots.MaxBy(b=>Moment(S(b,"latest_updated"))??DateTimeOffset.MinValue);
 async Task VoiceAsk(string place,JsonNode data,string request,int step)
 {
  var me=data["assistant"]!;string home=S(me,"project_id"),turn=Guid.NewGuid().ToString(),talk="";bool sent=false,dropped=false;
  async Task Stop(){try{await Workspace("stop",new{workspace=place,project=home,chat=talk,request=turn});}catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException){}}
  // Stopped by the key: the conversation goes on with what the person says next, once it is free.
  async Task Yield()
  {
   dropped=true;if(talk=="")return;voiceTalk=(place,talk,DateTime.UtcNow.AddMinutes(10));if(sent)await Stop();
   for(int i=0;i<20;i++){
    try{if(Rows(await Workspace("chat",new{workspace=place,project=home,chat=talk}),"turns").FirstOrDefault(t=>S(t,"id")==turn) is JsonNode last&&!Underway(S(last,"state")))return;}catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException){break;}
    await Task.Delay(300);
   }
   if(voiceTalk.Chat==talk)voiceTalk=default;
  }
  DockPanel Head(string title,UIElement? beside)
  {
   var cancel=IslandButton("Cancelar",()=>{CancelTalk();return Task.CompletedTask;});cancel.Margin=new Thickness(14,0,0,0);
   var head=new DockPanel();DockPanel.SetDock(cancel,Dock.Right);head.Children.Add(cancel);head.Children.Add(beside is null?Who(me,title):Across(Who(me,title),beside));return head;
  }
  Island().Present(CardFor(me,"Pensando…",true,Head("Pensando…",new SoundBars(IslandAccent,true){Margin=new Thickness(12,0,0,0)}),Words(request,15.5,112)),IslandWindow.CardWidth,null,"Você pediu: "+request);
  voiceStop=Yield;
  try{
   await voiceSettled;if(dropped)return;
   // The one opened while the person was talking, or the conversation of the last minutes.
   talk=VoiceFollows&&voiceTalk.Workspace==place?voiceTalk.Chat:voiceNext.Workspace==place&&voiceNext.Chat!=""?voiceNext.Chat:Guid.NewGuid().ToString();
   voiceNext=default;voiceTalk=default; // deleted or busy, the conversation would refuse every later call
   voiceTurns.Add(turn);
   try{await Workspace("voice-send",new{workspace=place,chat=talk,request=turn,prompt=request});sent=true;}
   catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException){voiceTurns.Remove(turn);if(step==voiceStep)await VoiceSay(Reason(e));return;}
   if(dropped){await Stop();return;}
   var open=OpenTalk(place,home,S(me,"id"),talk);var reading=new Reading(this);bool shown=false;
   for(var started=DateTime.UtcNow;;){
    var waited=DateTime.UtcNow-started;await Task.Delay(waited<TimeSpan.FromSeconds(30)?350:2500);
    // Left for another request, or too long to keep the screen: the usual notice tells when it ends.
    if(step!=voiceStep){if(!dropped)voiceTurns.Remove(turn);return;}
    if(waited>TimeSpan.FromMinutes(5)){voiceTurns.Remove(turn);await VoiceSay("Ainda estou pensando nisso. Aviso quando terminar.");return;}
    JsonNode page;try{page=await Workspace("chat",new{workspace=place,project=home,chat=talk});}catch(Exception e)when(e is IOException or System.Net.Http.HttpRequestException){continue;}
    if(step!=voiceStep)continue;var state=Rows(page,"turns").FirstOrDefault(t=>S(t,"id")==turn);if(state is null)continue;
    if(Underway(S(state,"state"))){
     // Each sentence is shown and read as soon as it is whole, while the rest is still being written.
     var written=Sentences(PlainWords(S(state,"partial")),false);
     if(written.Count>0&&!shown){shown=true;Island().Present(CardFor(me,S(me,"name"),false,Head(S(me,"name"),null),Words(string.Join(" ",written),14.5,220)),IslandWindow.CardWidth,null,string.Join(" ",written));}
     if(written.Count>0)reading.Go(Sentences(Aloud.Safe(PlainWords(S(state,"partial"))),false));else if(waited>TimeSpan.FromSeconds(4.5))reading.Wait();
     continue;
    }
    if(voiceStop==Yield)voiceStop=null;
    if(S(state,"state")=="needs_input"){
     var question=PendingQuestion(state)??"Preciso da sua resposta.";
     ShowVoiceAnswer(me,"Tenho uma pergunta",question,0,("Responder",open));return;
    }
    if(state["limit"] is not null){ShowVoiceAnswer(me,"Cota acabou","O limite do provedor acabou. Escolha outro provedor para a voz na aba Seu Alvis.",0,("Abrir Seu Alvis",async()=>{voiceStep++;Island().Leave();Reveal();await Run(()=>Navigate("Voz"));}));return;}
    string answer=PlainWords(S(state,"result")),task=S(state,"task");
    if(answer==""&&task==""){ShowVoiceAnswer(me,"Não consegui responder",S(state,"error") is {Length:>0} error?error:"O pedido terminou sem resposta.",0,("Abrir conversa",open));return;}
    voiceTalk=(place,talk,DateTime.UtcNow.AddMinutes(10));reading.Go(Sentences(Aloud.Safe(answer),true));
    if(task!=""){
     // Alvis already knows who, when the person said it. An agent that changes files waits for a yes.
     var named=Rows(data,"agents").Where(a=>Named(state).Contains(S(a,"id"))).ToList();
     if(named is [var only]&&S(only,"mode")!="write")await PassTask(place,only,task,turn,++voiceStep,true);
     else await AskWho(place,me,named.Count>0?named:Rows(data,"agents"),named is [var one]?(answer+" "+S(one,"name")+" pode alterar arquivos.").Trim():answer,task,turn);
     return;
    }
    if(S(state,"needs")=="pc"&&pcControl is null){
     // The permission is of the person: the click turns it on, and the same request goes again.
     ShowVoiceAnswer(me,S(me,"name"),(answer+"\n\nCom o Controle do PC, o Alvis e os agentes leem os nomes dos botões e os textos das janelas, e isso vai para o Claude ou o Codex. "+(Prefers("pc-free")?"Você escolheu usar sem confirmação: ele faz tudo sem perguntar.":"Você aprova uma vez por pedido, e de novo antes do que pode enviar, apagar ou comprar.")).Trim(),40,
      ("Ligar e continuar",async()=>{
       try{await SavePcControl(true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException){await VoiceSay(Reason(e));return;}
       int again=++voiceStep;Hush();await VoiceAsk(place,data,request,again);
      }),("Agora não",()=>{voiceStep++;Hush();Island().Leave();return Task.CompletedTask;}));return;
    }
    bool asks=answer.EndsWith('?')&&ears is not null;
    var row=ShowVoiceAnswer(me,S(me,"name"),answer,0,("Abrir conversa",open),("Falar de novo",async()=>{try{ListenNow();}catch(Exception e)when(e is IOException or InvalidOperationException){await VoiceSay(e.Message);}}));
    if(asks){_=VoiceReady(place);await KeepTalking(voiceStep,row);}return;
   }
  }finally{if(voiceStop==Yield)voiceStop=null;}
 }
 // The whole sentences of a text; the last one may still be growing.
 internal static List<string> Sentences(string text,bool whole)
 {
  var parts=Regex.Split(text,@"(?<=[.!?…:][”""')]*)\s+|\n+").ToList();if(!whole)parts.RemoveAt(parts.Count-1);
  return parts.Select(p=>p.Trim()).TakeWhile(p=>!p.StartsWith("TAREFA")).Where(p=>p!="").ToList();
 }
 // Reads an answer while it is written: every sentence once, and the end of a long one stays in the conversation.
 sealed class Reading(MainWindow window)
 {
  readonly HashSet<string> read=[];int length;bool begun;
  bool On=>True(window.voice,"speak");
  void Say(string text){window.Speak(text,begun);begun=true;}
  internal void Wait(){if(On&&!begun)Say("Um instante.");}
  internal void Go(IEnumerable<string> sentences)
  {
   if(!On)return;
   foreach(var sentence in sentences){if(length>900||!read.Add(sentence))continue;length+=sentence.Length;Say(length>900?sentence+" O resto está na conversa.":sentence);}
  }
 }
 StackPanel ShowVoiceAnswer(JsonNode bot,string title,string text,double seconds,params (string Name,Func<Task> Action)[] actions)
 {
  int step=++voiceStep;voiceBars=null;var close=IslandButton("Fechar",()=>{voiceStep++;Hush();Island().Leave();return Task.CompletedTask;},"close");
  var head=new DockPanel();DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);head.Children.Add(Who(bot,title));
  var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,14,0,0)};foreach(var (name,action) in actions){var button=IslandButton(name,action);button.Margin=new Thickness(0,0,8,0);row.Children.Add(button);}
  var sheet=CardFor(bot,title,false,head,Words(text,14.5,220),row);var view=Island();void Put(){if(step==voiceStep)view.Present(sheet,IslandWindow.CardWidth,null,title+": "+text);}if(view.Open)Put();else view.Fall(Put);
  _=LeaveLater(step,TimeSpan.FromSeconds(seconds>0?seconds:Math.Clamp(8+text.Length/14.0,10,45)));return row;
 }
 // Long enough to read, and never while the pointer is on it or the voice is still reading.
 async Task LeaveLater(int step,TimeSpan time)
 {
  for(var left=time;left>TimeSpan.Zero;){await Task.Delay(250);if(step!=voiceStep)return;if((Smoke||VoiceView?.IsMouseOver!=true)&&readingNow==0&&voiceReply is null)left-=TimeSpan.FromMilliseconds(250);}
  voiceStep++;VoiceView?.Leave();
 }
 async Task VoiceSay(string text)
 {
  int step=++voiceStep;voiceBars=null;var view=Island();var words=Words(text,14,120);words.Margin=new Thickness(20,16,20,20);
  void Present(){if(step==voiceStep)view.Present(words,360,null,text);}
  if(view.Open)Present();else view.Fall(Present);await LeaveLater(step,TimeSpan.FromSeconds(5));
 }

 internal static string PlainWords(string markdown)
 {
  var text=Regex.Replace(markdown,@"```.*?(```|$)","(código na conversa)",RegexOptions.Singleline);text=Regex.Replace(text,@"!?\[([^\]]*)\]\([^)]*\)","$1");
  text=Regex.Replace(text,@"^\s*\|?[\s:|-]{3,}\|?\s*$","",RegexOptions.Multiline);text=Regex.Replace(text,@"^\s{0,3}(#{1,6}|>)\s*","",RegexOptions.Multiline);text=Regex.Replace(text,@"^(\s*)[-*+]\s+","$1• ",RegexOptions.Multiline);
  text=Regex.Replace(text,@"^\s*\|(.*)\|\s*$",m=>string.Join(" · ",m.Groups[1].Value.Split('|').Select(c=>c.Trim())),RegexOptions.Multiline);
  text=Regex.Replace(text,@"(\*\*|__|`)","");return Regex.Replace(text,@"\n{3,}","\n\n").Trim();
 }

 // The floating surface is always dark, whatever the theme of the window.
 static SolidColorBrush IslandAccent=>Brush(NativeTheme.DarkInk);
 static TextBlock IslandText(string text,double size,Brush ink,bool bold=false){var label=OneLine(Label(text,size,bold));label.Foreground=ink;return label;}
 VoiceSheet CardFor(JsonNode bot,string title,bool thinking,UIElement heading,params UIElement[] parts)
  =>new(title,LookFor(S(bot,"id")),thinking,heading,parts);
 UIElement Who(JsonNode bot,string title){
  var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
  string owner=S(bot,"id");var look=LookFor(owner);
  row.Children.Add(new Border{Width=30,Height=30,Child=NewPet(look,()=>readingNow>0?PetMood.Speaking:CompanionMood(PetKey(owner)),true)});var name=IslandText(title,14,IslandWindow.Soft,true);name.MaxWidth=250;name.Margin=new Thickness(10,0,0,0);row.Children.Add(name);return row;}
 static FrameworkElement Words(string text,double size,double tall)
 {
  var words=Label(text,size);words.Foreground=IslandWindow.Ink;words.LineHeight=size*1.45;
  var view=new ScrollViewer{Content=words,MaxHeight=tall,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false,Margin=new Thickness(0,12,0,0)};return view;
 }
 static ControlTemplate? islandButton;
 static ControlTemplate IslandButtonTemplate()
 {
  if(islandButton is not null)return islandButton;
  var face=new FrameworkElementFactory(typeof(Border),"face");face.SetValue(Border.BackgroundProperty,IslandWindow.Raised);face.SetValue(Border.CornerRadiusProperty,new CornerRadius(17));face.SetValue(Border.PaddingProperty,new TemplateBindingExtension(PaddingProperty));
  var inside=new FrameworkElementFactory(typeof(ContentPresenter));inside.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);inside.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);face.AppendChild(inside);
  var template=new ControlTemplate(typeof(Button)){VisualTree=face};
  foreach(var (when,color) in new[]{(IsMouseOverProperty,"#3A3A3E"),(ButtonBase.IsPressedProperty,"#4A4A4F")}){var trigger=new Trigger{Property=when,Value=true};trigger.Setters.Add(new Setter(Border.BackgroundProperty,Brush(color),"face"));template.Triggers.Add(trigger);}
  template.Seal();return islandButton=template;
 }
 internal static Button IslandButton(string name,Func<Task> action,string icon="")
 {
  var button=new Button{Content=icon==""?IslandText(name,13,IslandWindow.Ink,true):Symbol(icon,13,IslandWindow.Ink),Template=IslandButtonTemplate(),Height=30,Padding=icon==""?new Thickness(14,0,14,0):new Thickness(0),Margin=new Thickness(0),Focusable=false};
  if(icon!=""){button.Width=30;button.ToolTip=name;}AutomationProperties.SetName(button,name);button.Click+=async(_,_)=>await action();return button;
 }
}
