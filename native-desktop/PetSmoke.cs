using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alvis.Native;
public partial class MainWindow
{
 // Optional recording of the same native view and expressions used by the desktop.
 async Task PetFilm(string path)
 {
  Directory.CreateDirectory(path);
  var sample=new Grid{Width=480,Height=480,Background=Tone("Surface")};
  Show(new Border{Child=sample,Background=Tone("Surface")});
  var caption=Label("",19,true);caption.HorizontalAlignment=HorizontalAlignment.Center;
  caption.VerticalAlignment=VerticalAlignment.Bottom;caption.Margin=new Thickness(0,0,0,36);
  var canvas=new DrawingVisual();
  int n=0;
  foreach(var (state,title,look,count) in new (PetMood,string,PetLook,int)[]{
   (PetMood.Idle,"Alvis",new(),15),(PetMood.Listening,"Ouvindo",new(),20),
   (PetMood.Thinking,"Pensando",new("honey","glasses"),21),
   (PetMood.Working,"Trabalhando",new("sky","phones","lively"),24),
   (PetMood.Waiting,"Precisa de você",new("peach","star"),28),
   (PetMood.Speaking,"Falando",new(),24),(PetMood.Done,"Concluído",new(),20),
   (PetMood.Sleep,"Descansando",new(),20)}){
   sample.Children.Clear();caption.Text=title;
   var live=new PetView(look,()=>state,()=>.45+.4*Math.Sin(n*1.35)){Margin=new Thickness(0,0,0,40)};
   sample.Children.Add(live);sample.Children.Add(caption);sample.UpdateLayout();
   var time=System.Diagnostics.Stopwatch.StartNew();
   for(int f=0;f<count;f++,n++){
    await Task.Delay(Math.Max(1,(int)((f+1)*62.5-time.Elapsed.TotalMilliseconds)));
    using(var drawing=canvas.RenderOpen())drawing.DrawRectangle(new VisualBrush(sample),null,new Rect(0,0,480,480));
    var bitmap=new RenderTargetBitmap(480,480,96,96,PixelFormats.Pbgra32);bitmap.Render(canvas);
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
    using var file=File.Create(Path.Combine(path,$"pet-{n:000}.png"));encoder.Save(file);
   }
  }
 }
 // Optional recording of the actual startup frames in the isolated pet fixture.
 List<(long At,BitmapSource Shot)>? welcomeFrames;
 readonly System.Diagnostics.Stopwatch welcomeTime=new();
 void StartWelcomeFilm()
 {
  welcomeFrames=[];welcomeTime.Restart();
  CompositionTarget.Rendering+=WelcomeFrame;
 }
 void WelcomeFrame(object? sender,EventArgs args)
 {
  long now=welcomeTime.ElapsedMilliseconds;
  if(welcomeFrames==null||welcomeFrames.Count>=84||welcomeFrames.Count>0&&now-welcomeFrames[^1].At<42)return;
  var shot=new RenderTargetBitmap((int)(frame.ActualWidth/2),(int)(frame.ActualHeight/2),48,48,PixelFormats.Pbgra32);
  shot.Render(frame);shot.Freeze();welcomeFrames.Add((now,shot));
 }
 void SaveWelcomeFilm(string flag="--pet-welcome")
 {
  CompositionTarget.Rendering-=WelcomeFrame;
  var frames=welcomeFrames!;welcomeFrames=null;
  var encoder=new GifBitmapEncoder();
  for(int i=0;i<frames.Count;i++){
   var meta=new BitmapMetadata("gif");
   meta.SetQuery("/grctlext/Delay",(ushort)(i+1==frames.Count?115:Math.Clamp((frames[i+1].At-frames[i].At)/10,2,40)));
   encoder.Frames.Add(BitmapFrame.Create(frames[i].Shot,null,meta,null));
  }
  using var output=File.Create(args[Array.IndexOf(args,flag)+1]);encoder.Save(output);
 }
 async Task CheckOpening()
 {
  var view=opening??throw new IOException("Faltou a tela de abertura.");
  if(!view.IsVisible||work.IsEnabled||barLead!.IsVisible||!maximizeButton!.IsVisible||Descendants<PetView>(view).Single().Look!=AssistantLook)
   throw new IOException("A abertura não preservou o pet ou os controles da janela.");
  if(args.Contains("--pet-welcome"))StartWelcomeFilm();
  view.Report("Abrindo seu espaço de trabalho…");
  if(SystemParameters.ClientAreaAnimation){
   for(int i=0;i<60&&view.Pet.WavePose<4;i++)await Task.Delay(10);
   if(view.Pet.WavePose<4)throw new IOException("O pet não levantou a pata.");
  }
  await Screenshot("--pet-opening");
  if(welcomeFrames!=null){await Task.Delay(1050);return;}
  // Exercise the retry with a stand-in so the real service is started only once.
  bool retried=false;
  var failed=new OpeningScreen(NewPet(AssistantLook,DashboardMood),"Iniciando o Alvis…",()=>{retried=true;return Task.CompletedTask;});
  stage.Children.Add(failed);
  try{
   failed.Failed(string.Concat(Enumerable.Repeat("O serviço local não respondeu. ",20)));stage.UpdateLayout();
   var retry=Descendants<Button>(failed).Single();
   if(!retry.IsVisible||retry.TranslatePoint(new Point(0,retry.ActualHeight),stage).Y>stage.ActualHeight)
    throw new IOException("A abertura não ofereceu uma nova tentativa visível.");
   retry.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
   failed.Report("Iniciando o Alvis…");
   if(!retried||retry.IsVisible)throw new IOException("A nova tentativa não voltou à abertura.");
  }finally{stage.Children.Remove(failed);}
 }
 async Task CheckLanding(OpeningScreen splash)
 {
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  var pet=splash.Pet;
  if(splash.Destination is not {} button||button.Content!=pet||!pet.IsVisible||pet.ActualWidth!=button.ActualWidth||
     pet.ActualHeight!=button.ActualHeight||!pet.RenderTransform.Value.IsIdentity||!button.IsEnabled)
   throw new IOException("O pet da abertura não chegou ao botão do Dashboard.");
  await Screenshot("--pet-landing");
  if(welcomeFrames!=null)SaveWelcomeFilm();
 }
 bool testingFarewell;
 async Task ExerciseFarewell()
 {
  var saved=behavior;var here=route;var look=AssistantLook;
  bool exitReached=false;
  void HoldExit(object? sender,System.ComponentModel.CancelEventArgs e){
   if(!e.Cancel){exitReached=true;e.Cancel=true;}
  }
  async Task WaitForWave(){
   for(int i=0;i<120&&farewell!=null;i++)await Task.Delay(25);
   if(farewell!=null)throw new IOException("O tchau não terminou.");
  }
  try{
   testingFarewell=true;behavior=(JsonObject)saved.DeepClone();behavior["background"]=true;
   Close();
   if(SystemParameters.ClientAreaAnimation){
    var wave=farewell??throw new IOException("O tchau não apareceu.");
    if(args.Contains("--pet-farewell"))StartWelcomeFilm();
    Close();
    if(farewell!=wave||!IsVisible||wave.Pet.Look!=look||work.IsEnabled)
     throw new IOException("Fechar duas vezes interrompeu o tchau ou trocou o pet.");
    for(int i=0;i<50&&wave.Pet.WavePose<4;i++)await Task.Delay(12);
    if(wave.Pet.WavePose<4)throw new IOException("O pet não acenou ao sair.");
    await Screenshot("--pet-goodbye");
   }
   await WaitForWave();
   if(welcomeFrames!=null)SaveWelcomeFilm("--pet-farewell");
   if(IsVisible||notificationIcon==null)throw new IOException("O tchau não respeitou a bandeja.");
   Reveal();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   if(!work.IsEnabled||!IsVisible||route!=here||Descendants<OpeningScreen>(stage).Any())
    throw new IOException("A janela não voltou como estava após o tchau.");
   // Intercept only the final, approved close, so failures can still be reported.
   Closing+=HoldExit;Quit();
   if(SystemParameters.ClientAreaAnimation&&(exitReached||farewell==null))
    throw new IOException("Sair ignorou o tchau.");
   await WaitForWave();
   if(!exitReached||!work.IsEnabled)throw new IOException("O tchau não liberou o fechamento.");
  }finally{
   Closing-=HoldExit;testingFarewell=false;quitting=false;behavior=saved;RemoveTray();
  }
 }
 async Task ExercisePets()
 {
  if(!Smoke||S(await api.Call("/api/ping"),"nativeTestFixture")!="true"||!behaviorFile.StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase))
   throw new IOException("Os pets só podem ser testados com preferências e serviço isolados.");
  if(opening!=null||starting||!work.IsEnabled||!barLead!.IsVisible||Descendants<OpeningScreen>(stage).Any())
   throw new IOException("A tela de abertura não liberou a navegação.");
  static void Check(bool valid,string message){if(!valid)throw new IOException(message);}
  async Task Idle(){await Task.Delay(160);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  static T Find<T>(DependencyObject root,string name) where T:FrameworkElement=>
   Descendants<T>(root).FirstOrDefault(t=>AutomationProperties.GetName(t)==name)??throw new IOException("Não apareceu: "+name);
  static void Press(DependencyObject where,string key)=>Find<Button>(where,key).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
  await ExerciseAgentStart();
  var createdWorkspace=await Workspace("add-workspace",new{name="Teste do pet"});workspace=S(createdWorkspace,"id");
  var created=await Workspace("add-agent",new{name="Escritor",provider="codex",request=Guid.NewGuid().ToString(),path=""});
  string owner=S(created,"id");
  async Task<JsonNode> Add(string name)=>await Workspace("add-agent",new{name,provider="codex",request=Guid.NewGuid().ToString(),path=""});
  var reviewer=await Add("Revisor");var designer=await Add("Designer");
  await Add("Pesquisador");await Add("Planejador");await Add("Programador");
  string second=S(reviewer,"id"),third=S(designer,"id");
  await ExercisePlay();
  SaveBehavior("pets",new JsonObject{
   [AssistantPet]=new JsonObject{["mode"]="orb",["coat"]="honey",["wear"]="star",["nature"]="quiet"},
   [second]=new JsonObject{["mode"]="orb",["coat"]="mint",["wear"]="glasses",["nature"]="quiet"},
   [third]=new JsonObject{["mode"]="avatar",["coat"]="peach",["wear"]="star",["nature"]="curious"}});
  Check(LookFor(second)==new PetLook("mint","glasses","quiet")&&Avatar(designer).Child is PetView,
   "A configuração antiga ainda escolhe o tipo de visual.");
  await Navigate("Agentes");await Idle();
  var agents=Rows(catalog,"bots").ToList();
  Check(agents.Count>=6&&agents.All(b=>Avatar(b).Child is PetView)&&Descendants<PetView>(page).Count(p=>p.ActualWidth>=45)>=6,
   "Faltou o pet de algum agente na lista.");
  var looks=agents.ToDictionary(b=>S(b,"id"),b=>LookFor(S(b,"id")));
  Check(looks.Values.Select(p=>p.Coat).Distinct().Count()==looks.Count,"Os primeiros pets repetiram cores.");
  Check(S(behavior["pets"]?[second],"mode")=="pet"&&LookFor(third)==new PetLook("peach","star","curious"),
   "A migração não preservou o acessório ou a cor.");
  var group=TeamFace([created,reviewer]);
  Check(Descendants<PetView>(group).Count()==2,"Os membros do grupo ficaram sem pet.");
  await Screenshot("--pet-roster");
  var extra=await Add("Tradutor");
  AssignFaces(agents.AsEnumerable().Reverse().Append(extra));
  behavior=new();LoadBehavior();
  Check(looks.All(entry=>LookFor(entry.Key)==entry.Value),"A lista trocou os pets ao incluir outro agente.");
  var samples=Enumerable.Range(0,32).Select(i=>"auto-"+i).ToArray();
  EnsureAgentPets(samples);
  Check(samples.Select(LookFor).Select(p=>(p.Coat,p.Wear)).Distinct().Count()==32,"Há combinações repetidas antes de usar todas.");
  await Navigate("Voz");await Idle();
  Check(AssistantLook==new PetLook("honey","star","quiet")&&Descendants<PetView>(page).Any(p=>p.Look==AssistantLook),
   "O Alvis não preservou o pet salvo no perfil antigo.");
  Check(!Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b) is "Pet" or "Orbe"),"Sobrou um seletor no Seu Alvis.");
  IEnumerable<PetView> Rail()=>Descendants<PetView>(navigationButtons["Voz"]);
  Check(Rail().Single().Look==AssistantLook,"O pet antigo não apareceu na barra.");
  // Render from the surface origin, without the window's transparent monitor margins.
  Task PopupShot(string flag,IslandWindow popup){
   var size=popup.ShapeSize;var stage=(Canvas)popup.Content;
   var area=new Rect(popup.Surface.TranslatePoint(new Point(),stage),size);
   var frame=new Border{Background=new VisualBrush(stage){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=area}};
   frame.Measure(size);frame.Arrange(new Rect(size));return Screenshot(flag,frame);
  }
  async Task CheckPreview(bool capture){
   Press(page,"Testar popup");
   var preview=popupPreview??throw new IOException("O teste da prévia não abriu. "+lastActionError);
   for(int i=0;i<100&&preview.Open&&!preview.Resting;i++)await Task.Delay(25);
   Check(preview.Open&&preview.Resting&&preview.IsVisible&&preview==popupPreview,"A prévia de voz não estabilizou.");
   Check(Descendants<PetView>(preview).Single().Look==AssistantLook,"A prévia não respeitou o visual.");
   var stop=Find<Button>(preview,"Encerrar");var pet=Descendants<PetView>(preview).Single();
   var meter=Descendants<SoundBars>(preview).Single();
   double X(FrameworkElement item)=>item.TranslatePoint(new Point(),preview.Surface).X;
   Check(preview.ShapeSize==new Size(288,68)&&X(pet)<X(meter)&&X(meter)<X(stop)&&!stop.Focusable,"A faixa do popup não está compacta ou está fora de ordem.");
   if(capture){
    await Task.Delay(300);
    Check(meter.Children.Count==7&&meter.Children.OfType<FrameworkElement>().Any(b=>b.Height>7),"As ondas não reagiram ao volume.");
    await PopupShot("--pet-popup",preview);
    for(int i=0;i<130&&pet.State!=PetMood.Thinking;i++)await Task.Delay(25);
    Check(pet.State==PetMood.Thinking&&preview.ShapeSize.Height==68,"A espera expandiu antes da resposta.");
    for(int i=0;i<180&&(!preview.Resting||preview.ShapeSize.Height==68);i++)await Task.Delay(25);
    Check(preview.ShapeSize.Height>68&&preview.Resting&&Descendants<TextBlock>(preview.Surface).Any(t=>t.Text.Contains("Suas respostas")),"A prévia não mostrou a resposta.");
    Check(!preview.IsActive,"A prévia roubou o foco.");
   }
   Press(preview,"Encerrar");
   Check(popupPreview==null&&!preview.IsVisible&&microphone==null&&!VoiceOpen,"A prévia não fechou ou ligou a voz.");
  }
  await VoicePage("assistant");page.UpdateLayout();
  await CheckPreview(false);
  await Screenshot("--pet-studio");
  async Task Customize(bool assistant){
   Exception? failure=null;
   var steps=Dispatcher.InvokeAsync(async()=>{
    try{
     await Idle();
     var window=petEditor??throw new IOException("O editor não abriu.");
     Check(!Descendants<Button>(window).Any(b=>AutomationProperties.GetName(b) is "Pet" or "Orbe" or "Ícone"),
      "O editor ainda permite trocar o tipo de visual.");
     Check(Descendants<PetView>(window).Single().Look==(assistant?AssistantLook:looks[owner]),"O editor não abriu com o pet atual.");
     foreach(var (button,pose) in new[]{("Ler",PetMood.Reading),("Pesquisar",PetMood.Searching),("Comemorar",PetMood.Done)}){
      Press(window,button);await Idle();
      Check(Descendants<PetView>(window).Single().State==pose,"A prévia não mostrou "+button);
     }
     Press(window,assistant?"Branco-gelo":"Céu");
     Find<ComboBox>(window,"Acessório").SelectedIndex=assistant?0:2;
     Find<ComboBox>(window,"Jeito de se mover").SelectedIndex=assistant?0:2;
     if(assistant)Find<CheckBox>(window,"Mostrar na área de trabalho").IsChecked=true;
     await Idle();await Screenshot(assistant?"--pet-edit":"--pet-agent",window);
     Descendants<Button>(window).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }catch(Exception ex){failure=ex;petEditor?.Close();}
   },DispatcherPriority.Background);
   Press(page,assistant?"Personalizar pet":"Pet do agente");await steps.Task.Unwrap();
   if(failure!=null)throw failure;
   for(int i=0;i<160&&operations>0;i++)await Task.Delay(25);
   await Idle();
  }
  Find<TextBox>(page,"Pedido de personalização").Text="Meu rascunho";
  await Customize(true);
  Check(Find<TextBox>(page,"Pedido de personalização").Text=="Meu rascunho","O editor apagou o pedido ainda não enviado.");
  Check(Rail().Single().Look==AssistantLook,"O pet da barra não acompanhou a troca.");
  Check(desktopPet is {IsVisible:true},"O pet flutuante não abriu.");
  await Screenshot("--pet-desktop",(FrameworkElement)desktopPet!.Content);
  await CheckPreview(true);
  // The same shell in a real voice interaction keeps the reply actions usable.
  var demo=new JsonObject{["id"]=AssistantPet,["name"]="Alvis"};
  await VoiceCalled();
  var popup=island??throw new IOException("A faixa de voz não abriu fora do Dashboard.");
  voiceBars!.Hear(.2);await Task.Delay(100);
  Check(Descendants<SoundBars>(popup).Single()==voiceBars,"O volume não chega ao popup de voz.");
  ShowVoiceAnswer(demo,"Alvis","Separei as três tarefas de hoje. A primeira é revisar a apresentação da equipe.",30,
   ("Abrir conversa",()=>Task.CompletedTask),("Falar de novo",VoiceCalled));
  for(int i=0;i<100&&!popup.Resting;i++)await Task.Delay(25);
  Check(popup.Resting&&popup.ShapeSize.Height>150&&Find<Button>(popup,"Abrir conversa").IsVisible,"Faltaram os controles da resposta.");
  await PopupShot("--pet-reply",popup);
  Press(popup,"Falar de novo");
  for(int i=0;i<100&&!popup.Resting;i++)await Task.Delay(25);
  Check(popup.ShapeSize==new Size(288,68)&&voiceBars!=null&&!Descendants<Button>(popup).Any(b=>AutomationProperties.GetName(b)=="Abrir conversa"),"O popup não voltou à escuta compacta.");
  Press(popup,"Encerrar");await Idle();
  Check(!VoiceOpen&&voiceBars==null&&!popup.IsVisible,"O botão Encerrar deixou a escuta aberta.");
  SaveLook(AssistantPet,AssistantLook,false);
  Check(desktopPet==null,"O pet não foi ocultado.");
  await Navigate("Início");await Idle();await Screenshot("--pet-dashboard");
  var dashboard=Descendants<PetView>(page).First(p=>p.ActualWidth>150);
  readingNow=1;for(int i=0;i<8;i++){ShowLoudness(.78);await Task.Delay(40);}
  Check(dashboard.State==PetMood.Speaking&&dashboard.Mouth>.2,"A boca do pet não seguiu o volume.");
  readingNow=0;tuningVoice=true;await Idle();Check(dashboard.State==PetMood.Listening,"Pet não ouviu.");
  tuningVoice=false;opusBusy=true;await Idle();Check(dashboard.State==PetMood.Thinking,"Pet não pensou.");opusBusy=false;
  await Navigate("Agentes");await OpenAgent(Rows(catalog,"bots").Single(v=>S(v,"id")==owner));await Idle();
  var titlePet=barTitle is null?null:Descendants<PetView>(barTitle).FirstOrDefault();
  Check(titlePet?.Look==looks[owner],"O título da conversa não tem o pet escolhido.");
  await OpenAgentSettings();await Idle();
  await Customize(false);behavior=new();LoadBehavior();
  Check(AssistantLook.Coat=="ice"&&LookFor(owner)==new PetLook("sky","phones","lively")
   &&LookFor(second)==looks[second]&&Avatar(created).Child is PetView,"As escolhas de cada agente não ficaram separadas.");
  await Idle();
  Check(agentFace is not null && Descendants<PetView>(agentFace).FirstOrDefault()?.Look==LookFor(owner),
   "O cabeçalho das configurações continuou com o pet anterior.");
  await CloseAgentSettings();await Idle();
  Check(barTitle is not null && Descendants<PetView>(barTitle).FirstOrDefault()?.Look==LookFor(owner),
   "O cabeçalho do chat não retomou o novo pet.");
  // The bubble of what the person said has the colour of that pet, and changes with it.
  var saved=LookFor(owner);var bubble=AskBubble("Minha mensagem",owner,"Sua mensagem");
  foreach(var (coat,label,_) in PetLook.Colors){
   SaveLook(owner,saved with{Coat=coat});var tone=AskTone(owner);
   Check(tone.Color==Tone("Bubble").Color==(coat=="ice"),"A bolha não seguiu o pet: "+label);
   Check(Contrast(Tone("Ink"),tone)>=4.5,$"O texto some na bolha: {label}, {Contrast(Tone("Ink"),tone):0.00}");
  }
  SaveLook(owner,saved);Check(bubble.CornerRadius.TopLeft==12,"A bolha mudou de formato.");
  void Stage(string state)=>PetActivity(new JsonObject{["activities"]=new JsonArray(new JsonObject{
   ["id"]="test",["agent_id"]=owner,["state"]=state,["notify"]=true})});
  Stage("running");Check(CompanionMood(owner)==PetMood.Working,"Sem estado de trabalho.");
  Stage("needs_input");Check(CompanionMood(owner)==PetMood.Waiting,"Sem pedido de atenção.");
  Stage("running");knownActivity["test"]="running";Stage("succeeded");Check(CompanionMood(owner)==PetMood.Done,"Sem conclusão.");
  var mark=NoticeMark(new Notice("notice","questions","Pergunta","",To:new JsonObject{["type"]="chat",["agent"]=owner}),38);
  Check(mark is Border{Child:PetView p}&&p.Look==LookFor(owner),"Aviso sem o pet do agente.");
  var previousSpace=space;
  try{
   space=new JsonObject{["state"]="making",["stage"]="Projetando seu espaço",["provider"]="claude",["model"]="claude-sonnet-5-5"};
   var line=SpaceWorking();
   var preview=new Border{HorizontalAlignment=HorizontalAlignment.Left,MaxWidth=770,Child=line,Padding=new Thickness(25,24,25,10),Background=Tone("Surface")};
   Show(Stack(preview));await Idle();
   var typing=Descendants<PetView>(preview).Single();
   Check(typing.AtLaptop&&typing.State==PetMood.Working&&typing.Look==AssistantLook,"O espaço não mostra o pet do Alvis trabalhando.");
   var frame=typing.LastFrame;
   await Idle();
   Check(!SystemParameters.ClientAreaAnimation||typing.LastFrame>frame,"O pet parou de digitar.");
   var caption=Descendants<TextBlock>(line).First(t=>t.Text=="Projetando seu espaço");
   var stop=Find<Button>(line,"Parar");
   Check(caption.TranslatePoint(new Point(),line).X>=typing.ActualWidth&&
    caption.TranslatePoint(new Point(),line).Y<typing.ActualHeight&&
    stop.TranslatePoint(new Point(stop.ActualWidth,0),line).X<=line.ActualWidth+1,"O indicador de trabalho saiu da linha.");
   await Screenshot("--pet-work",preview);
  }finally{space=previousSpace;}
  var gallery=new UniformGrid{Columns=5,Rows=2,Width=1000,Height=480,Background=Tone("Surface")};
  int index=0;
  // The one-shot greeting is covered on the actual opening screen, outside the agent states.
  foreach(PetMood mode in Enum.GetValues<PetMood>().Where(m=>m!=PetMood.Greeting)){
   var animal=new PetView(new PetLook(PetLook.Colors[index%PetLook.Colors.Length].Id,PetLook.Accessories[index%4].Value),()=>mode,()=>.7);
   animal.Width=animal.Height=200;
   var caption=Label(mode switch{PetMood.Idle=>"Em repouso",PetMood.Listening=>"Ouvindo",PetMood.Thinking=>"Pensando",PetMood.Reading=>"Lendo",PetMood.Searching=>"Pesquisando",PetMood.Speaking=>"Falando",PetMood.Working=>"Trabalhando",PetMood.Done=>"Concluído",PetMood.Waiting=>"Precisa de você",_=>"Dormindo"},14,true);
   caption.HorizontalAlignment=HorizontalAlignment.Center;gallery.Children.Add(Stack(animal,caption));index++;
  }
  var showcase=new Border{Child=gallery,Background=Tone("Surface")};
  Show(showcase);await Idle();await Screenshot("--pet-gallery",showcase);
  int film=Array.IndexOf(args,"--pet-motion");
  if(film>=0&&film+1<args.Length)await PetFilm(args[film+1]);
  await Navigate("Voz");await Idle();
  Check(Descendants<PetView>(page).Any()&&LookFor(second)==looks[second],"O pet principal alterou o do agente.");
  await ExerciseFarewell();
 }
}
