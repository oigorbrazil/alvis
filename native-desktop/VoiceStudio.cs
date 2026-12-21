using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;

public partial class MainWindow
{
 void ShowLoudness(double volume){petLevel=volume;petLevelAt=Environment.TickCount64;}
 IslandWindow NewVoicePopup()=>new(NewPet(AssistantLook,DashboardMood),()=>CallName,CancelTalk);
 IslandWindow? popupPreview;
 void ClosePopupPreview(){var old=popupPreview;popupPreview=null;old?.Close();}
 void PreviewVoicePopup(Grid owner)
 {
  if(VoiceOpen||tuningVoice)throw new IOException("Termine a fala atual antes de testar o popup.");
  ClosePopupPreview();
  var mood=PetMood.Listening;var bars=new SoundBars(IslandWindow.Wave,false);
  var preview=popupPreview=new IslandWindow(NewPet(AssistantLook,()=>mood),()=>CallName,ClosePopupPreview){Tag=owner};
  preview.Fall(()=>preview.Present(IslandWindow.Caption("Ouvindo…",bars),IslandWindow.PillWidth,IslandWindow.PillHeight,"Prévia do popup"));
  // Only this demonstration supplies simulated levels. It never opens the microphone.
  int tick=0;var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
  timer.Tick+=(_,_)=>{
   if(!preview.Open||popupPreview!=preview){timer.Stop();return;}
   tick++;
   if(tick<22)bars.Hear(.065+.05*Math.Sin(tick*.75));
   if(tick==22){
    mood=PetMood.Thinking;
    preview.Present(IslandWindow.Caption("Pensando…",new SoundBars(IslandWindow.Wave,true,dots:true)),IslandWindow.PillWidth,IslandWindow.PillHeight,"Pensando");
   }
   if(tick==37){
    mood=PetMood.Speaking;
    const string answer="Suas respostas aparecem aqui. Você pode abrir a conversa ou falar comigo de novo.";
    var words=Words(answer,14.5,220);words.Margin=new Thickness(20,16,20,20);
    preview.Present(words,IslandWindow.CardWidth,null,answer);
   }
   if(tick>=82){timer.Stop();preview.Leave();}
  };
  preview.Gone+=()=>{if(preview==popupPreview)ClosePopupPreview();};
  preview.Closed+=(_,_)=>timer.Stop();timer.Start();
 }
 StackPanel? studioSave;
 bool tuningVoice;
 int tuningStep;
 string studioFeedback="";TextBlock? studioHint;bool tuneBusy;
 void TuneSays(string text){studioFeedback=text;if(studioHint is not null)studioHint.Text=text;}
 void CancelTuning()
 {
  if(tuningVoice&&voiceStep==tuningStep){
   voiceStep++;ears?.Cancel();voiceReply=null;
   if(!VoiceOn)StopListening();
  }
  tuningVoice=false;
 }
 async Task TuneByVoice(FrameworkElement owner,TextBlock hint)
 {
  if(tuneBusy)return;
  if(tuningVoice){CancelTuning();hint.Text="Personalização cancelada.";return;}
  if(!VoiceModel.Ready){await Run(()=>VoicePage("audio"));return;}
  if(VoiceOpen||voiceReply!=null||dictating||voiceWriting){hint.Text="Termine a fala atual antes de personalizar.";return;}
  ClosePopupPreview();
  var step=tuningStep=++voiceStep;tuningVoice=true;
  hint.Text="Ouvindo… Clique novamente para cancelar.";
  try{
   Hush();if(ears==null&&!Smoke)StartListening(VoiceOn&&WakeWord.Available);
   var said=await HearReply(step);
   if(step!=voiceStep||!owner.IsLoaded||route!="Voz")return;
   if(string.IsNullOrWhiteSpace(said)){hint.Text=said==null?"Confira o microfone e tente novamente.":"Não ouvi o pedido. Tente de novo.";return;}
   tuningVoice=false;
   await TuneAssistant(said);
  }catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException){hint.Text=e.Message;}
  finally{
   if(step==tuningStep){
    tuningVoice=false;
    if(step==voiceStep&&!VoiceOn&&!VoiceOpen&&voiceReply==null)StopListening();
   }
  }
 }

 // The provider reads what was said about the assistant itself and answers with what to change. It is never a conversation nor a task.
 static readonly string[] localTunes=["petCoat","speak","rate","localEffect","localVoice"];
 JsonObject Tuning(JsonNode me)
 {
  var now=new VoiceDraft(me).Fields();
  now["petCoat"]=AssistantLook.Coat;now["speak"]=True(voice,"speak")?"on":"off";now["rate"]=S(voice,"rate") is {Length:>0} rate?rate:"0";now["localEffect"]=S(voice,"localEffect") is {Length:>0} effect?effect:"none";now["localVoice"]=LocalName;return now;
 }
 async Task TuneAssistant(string spoken)
 {
  var text=spoken.Trim();if(text==""||tuneBusy)return;
  tuneBusy=true;TuneSays("Lendo o pedido…");
  try{
   string request=Guid.NewGuid().ToString();var now=Tuning((await Assistant(workspace))["assistant"]!);JsonNode answer;
   for(var started=DateTime.UtcNow;;await Task.Delay(400)){
    answer=await Workspace("voice-tune",new{request,prompt=text,now});if(S(answer,"state")!="running")break;
    if(DateTime.UtcNow-started>TimeSpan.FromMinutes(2))throw new IOException("A IA demorou demais para ler o pedido. Tente de novo.");
   }
   if(S(answer,"state")!="done")throw new IOException(S(answer,"error"));
   var changes=new JsonObject();var before=new JsonObject();
   foreach(var (key,value) in answer["changes"]!.AsObject())if(S(now,key)!=value!.ToString()){changes[key]=value.ToString();before[key]=S(now,key);}
   if(changes.ContainsKey("provider")){changes["model"]="";before["model"]=S(now,"model");}
   string said=S(answer,"said");if(changes.Count==0){TuneSays(said==""?"Não encontrei o que mudar nesse pedido.":said);return;}
   studioFeedback=said==""?"Pronto. Já está valendo.":said;await PutTuning(changes);
   OfferUndo(string.Join(" · ",changes.Select(c=>TuneText(c.Key,S(changes,c.Key))).Where(x=>x!=""))+".",()=>PutTuning(before));
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException){TuneSays(Reason(e));}
  finally{tuneBusy=false;}
 }
 async Task PutTuning(JsonObject changes)
 {
  var local=changes.Where(c=>localTunes.Contains(c.Key)).ToList();var mine=changes.Where(c=>!localTunes.Contains(c.Key)).ToList();
  if(changes["petCoat"] is JsonValue coat&&PetLook.Colors.Any(c=>c.Id==coat.ToString()))
   SaveLook(AssistantPet,AssistantLook with{Coat=coat.ToString()});
  local.RemoveAll(pair=>pair.Key=="petCoat");
  if(local.Count>0){
   var next=(JsonObject)voice.DeepClone();
   foreach(var (key,value) in local)next[key]=key=="speak"?value!.ToString()=="on":key=="localEffect"&&value!.ToString()=="none"?"":value!.ToString();
   SaveVoice(next);readingProblem="";Hush();
  }
  var data=await Assistant(workspace);
  if(mine.Count>0){
   var fields=new VoiceDraft(data["assistant"]!).Fields();foreach(var (key,value) in mine)fields[key]=value!.ToString();
   var open=voiceDraft;data=await Workspace("voice",new{fields});LearnTeam(data["assistant"]!,Rows(data,"agents"));KeepListening();
   voiceDraft=open?.Onto(data["assistant"]!.DeepClone(),mine.Select(c=>c.Key)); // what was being written in the other fields stays
  }
  if(route=="Voz"&&!tuningVoice)await ShowVoice(data);
 }
 static string TuneText(string key,string value)=>key switch{
  "name"=>"Nome: "+value,"call"=>value==""?"Sem tratamento":"Chama você de "+value,"city"=>value==""?"Sem cidade":"Cidade: "+value,
  "tone"=>"Jeito de falar: "+(value switch{"direct"=>"direto","formal"=>"formal","playful"=>"bem-humorado",_=>"próximo e simpático"}),
  "length"=>"Respostas "+(value switch{"short"=>"curtas","long"=>"longas",_=>"médias"}),"web"=>"Internet "+(value=="on"?"ligada":"desligada"),
  "provider"=>"Quem responde: "+ProviderName(value),"instructions"=>value==""?"Instruções apagadas":"Instruções atualizadas",
  "petCoat"=>"Cor do pelo: "+PetLook.Colors.First(c=>c.Id==value).Name,"speak"=>"Leitura em voz alta "+(value=="on"?"ligada":"desligada"),
  "rate"=>"Leitura "+(value switch{"-2"=>"devagar","2"=>"rápida","4"=>"muito rápida",_=>"em velocidade normal"}),
  "localEffect"=>value=="none"?"Voz sem efeito":"Efeito metálico "+value,"localVoice"=>"Voz: "+LocalVoice.Voices.First(v=>v.Id==value).Name,_=>""};

 void ShowVoiceStudio(JsonNode data,StackPanel body,string state,string tone)
 {
  string name=S(data["assistant"],"name");
  if(voiceTab!="assistant")studioSave=null;
  var content=new Grid{MaxWidth=1140,Margin=new Thickness(24,20,24,20)};
  var title=Label("Seu Alvis",22,true);
  var head=new DockPanel{Margin=new Thickness(0,0,0,16)};
  var talk=ActionButton(VoiceModel.Ready?"Falar agora":"Preparar a voz","mic",async()=>{
   if(!VoiceModel.Ready){await VoicePage("audio");return;}
   if(tuningVoice)return;
   ListenNow();
  });
  talk.Margin=new Thickness(0);DockPanel.SetDock(talk,Dock.Right);head.Children.Add(talk);head.Children.Add(title);
  var tabs=new WrapPanel{Margin=new Thickness(0,0,0,14)};
  foreach(var (id,label) in voiceTabs){
   var tab=ViewTab(label,label,()=>VoicePage(id));PaintTab(tab,id==voiceTab);
   AutomationProperties.SetHelpText(tab,id==voiceTab?"Seção atual":"Abrir "+label);tabs.Children.Add(tab);
  }
  var right=Stack(head,tabs);
  if(voiceTab=="assistant"&&studioSave!=null)right.Children.Add(studioSave);
  right.Children.Add(body);
  var hint=studioHint=Muted(studioFeedback==""?tuneBusy?"Lendo o pedido…":(VoiceModel.Ready?"Clique no pet para personalizar por voz.":"Clique no pet para preparar a voz."):studioFeedback,13);
  studioFeedback="";hint.TextAlignment=TextAlignment.Center;hint.Margin=new Thickness(4,0,4,10);
  AutomationProperties.SetLiveSetting(hint,AutomationLiveSetting.Polite);
  Button ball=null!;
  ball=PetButton(name,()=>{_=TuneByVoice(ball,hint);return Task.CompletedTask;});
  ball.Width=ball.Height=242;ball.Margin=new Thickness(0,-16,0,-10);
  ball.ToolTip="Clique para personalizar por voz.";
  AutomationProperties.SetName(ball,"Personalizar por voz");
  var field=new TextBox{MinWidth=0,MaxLength=2000,Margin=new Thickness(0),Padding=new Thickness(10,8,10,8)};
  Task Apply(){if(!tuningVoice)_=TuneAssistant(field.Text);return Task.CompletedTask;}
  var send=SendButton("Aplicar pedido",Apply);send.IsEnabled=false;
  field.TextChanged+=(_,_)=>send.IsEnabled=field.Text.Trim()!="";
  field.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(!e.IsRepeat)await Run(Apply);}};
  var input=new DockPanel();DockPanel.SetDock(send,Dock.Right);input.Children.Add(send);input.Children.Add(PromptField(field,"Como você quer que ele seja?"));
  AutomationProperties.SetName(field,"Pedido de personalização");
  field.Margin=new Thickness(0);field.VerticalContentAlignment=VerticalAlignment.Center;
  var promptCard=ComposerCard(input);promptCard.Padding=new Thickness(6,4,4,4);
  var identity=OneLine(Label(name,18,true));identity.TextAlignment=TextAlignment.Center;
  var caption=Muted(state,12);caption.Foreground=Tone(tone);caption.TextAlignment=TextAlignment.Center;caption.Margin=new Thickness(0,5,0,0);
  var left=Stack(identity,caption,AssistantStyle(name,(PetView)ball.Content),ball,hint,promptCard);
  var example=Muted("A IA lê o pedido e faz os ajustes. Ex.: “fale como o Jarvis, me chame de senhor e leia mais devagar”.",12);
  example.Margin=new Thickness(0,9,0,0);left.Children.Add(example);
  Border Rule()=>new(){Height=1,Background=Tone("Edge"),Margin=new Thickness(0,16,0,12)};
  left.Children.Add(Rule());
  var preview=Plain(Muted("Testar",12.5),"Testar popup",()=>{PreviewVoicePopup(content);return Task.CompletedTask;});
  preview.HorizontalAlignment=HorizontalAlignment.Right;preview.ToolTip="Simular uma conversa sem usar o microfone";
  var popupTitle=new DockPanel();DockPanel.SetDock(preview,Dock.Right);popupTitle.Children.Add(preview);popupTitle.Children.Add(Label("Popup de voz",14,true));
  left.Children.Add(popupTitle);
  var popupNote=Muted("Fora do Dashboard, o pet aparece no topo da tela. A faixa se expande para mostrar a resposta.",12);popupNote.Margin=new Thickness(0,6,0,0);left.Children.Add(popupNote);
  var pane=Card(left,"Pane",22,20);pane.VerticalAlignment=VerticalAlignment.Top;
  content.ColumnDefinitions.Add(new());content.ColumnDefinitions.Add(new());
  content.RowDefinitions.Add(new());content.RowDefinitions.Add(new(){Height=GridLength.Auto});
  var portrait=new ScrollViewer{Content=pane,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
  var settings=new ScrollViewer{Content=right,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  content.Children.Add(portrait);content.Children.Add(settings);
  var outer=new ScrollViewer{Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  bool? compact=null;
  void Fit(){
   bool narrow=outer.ActualWidth<880;if(compact==narrow)return;compact=narrow;
   outer.VerticalScrollBarVisibility=narrow?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
   portrait.VerticalScrollBarVisibility=narrow?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto;
   settings.VerticalScrollBarVisibility=narrow?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto;
   content.ColumnDefinitions[0].Width=narrow?new GridLength(1,GridUnitType.Star):new GridLength(348);
   content.ColumnDefinitions[1].Width=narrow?new GridLength(0):new GridLength(1,GridUnitType.Star);
   content.RowDefinitions[0].Height=narrow?GridLength.Auto:new GridLength(1,GridUnitType.Star);
   Grid.SetColumn(settings,narrow?0:1);Grid.SetRow(settings,narrow?1:0);
   right.Margin=narrow?new Thickness(0,24,0,0):new Thickness(36,4,16,0);
  }
  outer.SizeChanged+=(_,_)=>Fit();Fit();
  // The outgoing page is unloaded several frames after the replacement is already interactive.
  outer.Unloaded+=(_,_)=>{if(ReferenceEquals(popupPreview?.Tag,content))ClosePopupPreview();};
  var screen=new Border{Background=Tone("Surface"),Child=outer};Show(screen);if(shownAreas.ContainsKey("Voz"))shownAreas["Voz"]=screen; // comes back on the same tab
 }
}
