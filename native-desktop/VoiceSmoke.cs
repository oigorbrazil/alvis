using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 // No microphone and no model: what they would deliver is handed over here.
 async Task ExerciseVoice(string owner,string talk)
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  async Task Until(Func<bool> ready,string message,int seconds=10){for(var start=DateTime.UtcNow;!ready();){if(DateTime.UtcNow-start>TimeSpan.FromSeconds(seconds))throw new IOException(message);await Task.Delay(25);}}
  var lodging=project;
  static string Seen(DependencyObject view)=>string.Join(" ",Descendants<TextBlock>(view).Select(b=>b.Text));
  // Files of its own: the choices and the speech model of this computer stay as they are.
  var home=Directory.CreateTempSubdirectory("opus-voz-");var (kept,model)=(voiceFile,VoiceModel.File);voiceFile=Path.Combine(home.FullName,"voice.json");VoiceModel.File=Path.Combine(home.FullName,"model.bin");
  try{await Exercise();}finally{voiceFile=kept;VoiceModel.File=model;voice=new();home.Delete(true);}
  async Task Exercise(){
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Until(()=>operations==0,"A seção não abriu.");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  Check(!VoiceOn&&ears is null&&microphone is null&&island is null,"A voz deveria começar desligada.");

  Check(VoiceWords.Request("Hey, Alvis. Me lembra de pagar a conta.",true)=="Me lembra de pagar a conta."&&VoiceWords.Request("Então tá. Ei, Álvis, abre a lista",true)=="Abre a lista"&&VoiceWords.Request("Rei Alvis",true)=="","O pedido não foi separado do chamado.");
  foreach(var other in new[]{"Ei, pessoal, vamos começar a reunião.","O Alvis adianta abrir os projetos.","Ei, opa, tudo bem com você?","Hey Paul, o office está aberto.","Ei, posso falar com você?"})Check(VoiceWords.Request(other,true) is null,"Isto não é um chamado: "+other);
  Check(VoiceWords.Request("abre a lista",false)=="Abre a lista"&&VoiceWords.Request(" [Música] ",false)=="","O pedido pelo botão mudou.");
  // With another name the call follows it, also when the transcription writes it a little differently.
  foreach(var (said,rest) in new[]{("Hey, Jarvis, abre a lista","Abre a lista"),("Ei, Járvis. Que horas são?","Que horas são?"),("Hey, Jarves, oi","Oi"),("Ei, Jar vis, abre a lista","Abre a lista")})Check(VoiceWords.Request(said,true,"Jarvis")==rest,"O chamado com outro nome não foi entendido: "+said+" -> "+VoiceWords.Request(said,true,"Jarvis"));
  foreach(var said in new[]{"Hey, Alvis, abre a lista","Ei, pessoal, vamos","Oi, tudo bem?","O Jarvis adianta"})Check(VoiceWords.Request(said,true,"Jarvis") is null,"Isto não chama o Jarvis: "+said);
  Check(VoiceWords.Request("Oi, Ana Clara, abre a lista",true,"Ana Clara")=="Abre a lista"&&VoiceWords.Callable("  J.A.R.V.I.S. 2 ")=="J A R"&&VoiceWords.Callable("★")=="Alvis"&&VoiceWords.Callable("Zé")=="Zé","O nome falado saiu errado.");
  List<(string,string,string)> spread=[("a1","Revisor","Casa"),("a2","Revisor","Trabalho"),("a3","Redator","Trabalho")];
  foreach(var (said,keys) in new[]{("O Revisor","a1,a2"),("O revisor do trabalho","a2"),("Alguém do Trabalho","a2,a3"),("Tanto faz","")})Check(string.Join(",",VoiceWords.Narrow(said,spread))==keys,"O perfil falado não foi entendido: "+said);
  (string,string)[] team=[("a1","Revisor"),("a2","Ana Clara")];
  foreach(var (said,key,rest) in new[]{("Pergunta pro Claude qual é a capital da França.","claude","Qual é a capital da França."),("Claude, resume o meu projeto.","claude","Resume o meu projeto."),("Pede pro Codex revisar o código.","codex","Revisar o código."),("Códix, o que falta fazer?","codex","O que falta fazer?"),
   ("Usa o Cloude e me explica esse erro.","claude","Me explica esse erro."),("Fala com a Ana Clara que eu atraso.","a2","Eu atraso."),("Revisor, confere o texto","a1","Confere o texto")})Check(VoiceWords.Addressed(said,team)==(key,rest),"O agente não foi reconhecido em: "+said+" -> "+VoiceWords.Addressed(said,team));
  foreach(var said in new[]{"Qual o clima de hoje?","Abre o Chrome.","Pede uma pizza","Revisor de texto é uma profissão?","Claude é melhor que o Codex?","O que tem na nuvem?"})Check(VoiceWords.Addressed(said,team) is null,"Isto não escolhe um agente: "+said);
  Check(S(LastUsed([new JsonObject{["id"]="velho",["latest_updated"]="2026-12-11T23:26:27+00:00"},new JsonObject{["id"]="novo",["latest_updated"]="2026-12-12T01:59:41+00:00"},new JsonObject{["id"]="vazio"}]),"id")=="novo","O último agente em uso não foi encontrado.");
  Check(PlainWords("## Título\n\n- **um** [site](https://a.b)\n```py\nx\n```").ReplaceLineEndings("\n")=="Título\n\n• um site\n(código na conversa)","A resposta ficou com marcas: "+PlainWords("## Título\n\n- **um** [site](https://a.b)\n```py\nx\n```"));

  foreach(var (said,name) in new[]{("Abre o Chrome.","Chrome"),("Consegue abrir o Chrome?","Chrome"),("Você pode abrir a calculadora pra mim, por favor?","calculadora"),("Abra o aplicativo do Spotify","Spotify"),("Inicia o Visual Studio Code agora.","Visual Studio Code"),("Abre youtube.com","youtube.com"),("Abrir meu WhatsApp","WhatsApp"),("O controle do PC tá ligado. Tu consegue abrir o WhatsApp?","WhatsApp")})Check(VoiceWords.Opens(said)==name,"O que abrir não foi entendido: "+said+" -> "+VoiceWords.Opens(said));
  foreach(var said in new[]{"Abre o Chrome e pesquisa passagem pra Belém.","Qual o clima de hoje?","Abre uma tarefa pra revisar o texto da página inicial","Como eu abro o Chrome?","Cria um lembrete","Abertura do projeto","Pesquisa o dólar. Abre o Chrome.","Que horas são? Abre o Chrome.","Não abre o Chrome. Abre o Edge."})Check(VoiceWords.Opens(said) is null,"Isto não é só abrir: "+said+" -> "+VoiceWords.Opens(said));
  foreach(var (said,where) in new (string,string?)[]{("Abre o Chrome e pesquisa passagem pra Belém.","https://www.google.com/search?q=passagem%20pra%20Bel%C3%A9m"),("Pesquisa jazz & blues no YouTube","https://www.youtube.com/results?search_query=jazz%20%26%20blues"),("Procura no Mercado Livre por fone","https://lista.mercadolivre.com.br/fone"),
   ("Abre o YouTube e procura aula de violão","https://www.youtube.com/results?search_query=aula%20de%20viol%C3%A3o"),("Pesquisa a sensação térmica de Belém",null),("Pesquisa o preço do dólar no Google",null),("Abre o Chrome e pesquisa passagem e compra a mais barata",null),("Abre o Excel e pesquisa vendas",null),("Pesquisa no YouTube",null)})Check(VoiceWords.Searches(said)?.Address==where,"A pesquisa direta saiu errada: "+said+" -> "+VoiceWords.Searches(said)?.Address);
  var start=PcHands.programs;
  try{
   PcHands.programs=[("Google Chrome","chrome"),("Chrome Remote Desktop","remoto"),("Calculator","calc"),("Uninstall Spotify","fora"),("Spotify","spotify"),("Microsoft Word","word"),("Visual Studio Code","code")];
   foreach(var (said,where) in new[]{("Chrome","chrome"),("crome","chrome"),("calculadora","calc"),("spotify","spotify"),("word","word"),("youtube","https://www.youtube.com"),("exemplo.com","https://exemplo.com/"),("WhatsApp","https://web.whatsapp.com"),("lista",""),("projeto",""),("C:\\Windows\\System32\\cmd.exe",""),("file:///C:/a.exe","")}){var found=PcHands.Named(said);var to=found is null?"":found.Value.Site??found.Value.Program.Id;Check(to==where,$"“{said}” abriria outra coisa: {to}");}
   await OpenNamed("lista");Check(opened.Count==0,"Abriu o que não existe.");var opening=VoiceHeard("Abre o Chrome.",false);await Until(()=>opened.SequenceEqual(["chrome"])&&island is {Open:true}&&Seen((DependencyObject)island.Content).Contains("Abrindo Google Chrome."),"O pedido não abriu o programa.");voiceStep++;island!.Leave();await opening;await Until(()=>!island.IsVisible,"A ilha não saiu.");
  }finally{PcHands.programs=start;opened.Clear();}

  // Two seconds of voice and a pause end the request; silence alone gives up.
  static byte[] Block(int loud){var block=new byte[Sound.BlockBytes];for(int i=0;i<block.Length/2;i++)BitConverter.TryWriteBytes(block.AsSpan(i*2),(short)(Math.Sin(i*.2)*loud));return block;}
  string[] heardBy=["",""];(int Length,bool Spoke)? got=null;using(var doubt=new VoiceEars((_,hint)=>Task.FromResult(heardBy[hint==""?0:1]),false)){
   // A call counts only when it is heard with and without the hint that contains it.
   int woke=0;doubt.Called+=()=>woke++;for(int i=0;i<20;i++)doubt.Take(Block(6000));
   foreach(var (one,two,sure,wakes) in new[]{("Hey, Alvis is really good.","Ei, isso é muito bom.",false,0),("Hey, Alvis, abre o Chrome.","",true,0),("O Alvis é bom.","O Alvis é bom.",false,0),("Reia Alvis, que horas são?","Realves, que horas são?",false,1)}){heardBy=[one,two];await doubt.Consider(sure);Check(woke==wakes,$"O chamado foi decidido errado: {one} / {two}");}
   Check(VoiceWords.Names("Hey, Jarviss!","Jarvis")&&!VoiceWords.Names("Ei, Alvis!","Jarvis")&&!VoiceWords.Names("Ei, isso é bom","Jarvis"),"O nome escolhido não é conferido.");
  }
  using(var listener=new VoiceEars((_,_)=>Task.FromResult(""),false)){
   listener.Finished+=(audio,spoke,_)=>got=(audio.Length,spoke);for(int i=0;i<20;i++)listener.Take(Block(60));
   listener.Begin();for(int i=0;i<5;i++)listener.Take(Block(60));for(int i=0;i<20;i++)listener.Take(Block(6000));Check(got is null,"A gravação parou no meio da fala.");
   for(int i=0;i<VoiceEars.QuietBlocks;i++)listener.Take(Block(60));Check(got is {Spoke:true}&&got.Value.Length==(25+VoiceEars.QuietBlocks)*Sound.BlockBytes/2,"A pausa não encerrou o pedido.");
   got=null;listener.Begin();for(int i=0;i<VoiceEars.PatienceBlocks;i++)listener.Take(Block(60));Check(got is {Spoke:false},"O silêncio não encerrou a escuta.");
   got=null;listener.Begin();listener.Deaf=true;for(int i=0;i<80;i++)listener.Take(Block(6000));Check(got is null,"O microfone ouviu durante a leitura.");
   // With the key down a long pause is part of the request; letting it go ends it.
   listener.Deaf=false;listener.Begin();listener.Held=true;for(int i=0;i<10;i++)listener.Take(Block(6000));for(int i=0;i<80;i++)listener.Take(Block(60));Check(got is null,"A pausa encerrou o pedido com a tecla apertada.");
   listener.Release(true);for(int i=0;i<2;i++)listener.Take(Block(60));Check(got is {Spoke:true},"Soltar a tecla não encerrou o pedido.");
   got=null;listener.Begin();listener.Held=true;listener.Release(false);for(int i=0;i<5;i++)listener.Take(Block(6000));Check(got is null,"O toque curto encerrou a escuta.");for(int i=0;i<VoiceEars.QuietBlocks;i++)listener.Take(Block(60));Check(got is {Spoke:true},"Depois do toque curto, a pausa não encerrou o pedido.");
  }

  Check(string.Join("|",Sentences("São 15:30. Já sai? Sim, por 3.5 reais. E dep",false))=="São 15:30.|Já sai?|Sim, por 3.5 reais."&&string.Join("|",Sentences("Entendi.\n\nTAREFA: corrigir. Já.",true))=="Entendi.","As frases foram separadas errado.");
  List<(string,string,string)> crew=[("a1","Revisor","codex"),("a2","Ana Clara","claude"),("a3","Ana","codex")];
  foreach(var (said,key) in new (string,string?)[]{("O Revisor.","a1"),("Passa pra Ana Clara, por favor","a2"),("Ana","a3"),("Revisou","a1"),("O segundo","a2"),("Claude","a2"),("Codex",null),("Tanto faz","a1"),("Não, deixa pra lá","") ,("Nenhum","") ,("Que horas são?",null),("Sim",null),("",null)})Check(VoiceWords.Pick(said,crew)==key,"A escolha falada não foi entendida: "+said+" -> "+(VoiceWords.Pick(said,crew)??"nada"));
  Check(VoiceWords.Pick("Pode sim",[("a1","Revisor","codex")])=="a1"&&VoiceWords.Pick("Agora não",[("a1","Revisor","codex")])=="","O sim e o não não foram entendidos.");

  void Press(DependencyObject where,string name)=>Descendants<Button>(where).Single(b=>AutomationProperties.GetName(b)==name).RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
  await Navigate("Voz");await Idle();Check(Seen(page).Contains("Falta baixar o reconhecimento de fala")&&Seen(page).Contains("Como ele trata você"),"A aba Voz não abriu.");
  await VoicePage("audio");await Idle();Check(Seen(page).Contains("Baixar (190 MB)")&&!Descendants<CheckBox>(page).Any(b=>AutomationProperties.GetName(b)=="Ouvir “Hey, Alvis”"),"Sem o reconhecimento de fala, a aba deveria oferecer o download.");await Screenshot("--voice-setup-screenshot");
  using(var stand=File.Create(VoiceModel.File))stand.SetLength(VoiceModel.Size);
  await VoicePage("audio");await Idle();Check(Descendants<CheckBox>(page).Any(b=>AutomationProperties.GetName(b)=="Ouvir “Hey, Alvis”"&&b.IsChecked==false),"A opção de ouvir não apareceu.");Check(Seen(page).Contains("Baixar (575 MB)")&&!VoiceModel.PreciseReady,"Faltou oferecer o reconhecimento mais preciso.");await Screenshot("--voice-audio-screenshot");
  await ExerciseReading();
  // The assistant of this profile, as the person wants it.
  await VoicePage("assistant");await Idle();TextBox Box(string name)=>Descendants<TextBox>(page).Single(b=>AutomationProperties.GetName(b)==name);
  Check(Descendants<PetView>(page).Count()==1&&!Seen(page).Contains("Dynamic Island"),"Falta o pet de personalização ou sobrou a escolha do popup.");
  async Task Tuned(){await Until(()=>!tuneBusy&&!tuningVoice&&operations==0,"A IA não leu o pedido.",25);await Idle();}
  voiceScript.Enqueue("Deixe o pet azul");Press(page,"Personalizar por voz");await Until(()=>tuneBusy&&Seen(page).Contains("Lendo o pedido…"),"A leitura do pedido não apareceu.");await Tuned();
  Check(AssistantLook.Coat=="sky"&&S(JsonNode.Parse(File.ReadAllText(behaviorFile))?["pets"]?[AssistantPet],"coat")=="sky","A cor falada não foi salva.");
  Press(page,"Testar popup");await Idle();
  await Until(()=>popupPreview is {Open:true,Resting:true},"A prévia do pet não abriu.");
  await Screenshot("--voice-preview-screenshot",(FrameworkElement)popupPreview!.Content);
  ClosePopupPreview();await VoiceCalled();
  await Until(()=>island is {Open:true,Resting:true}&&Seen((DependencyObject)island.Content).Contains("Ouvindo"),"O pet não acompanhou a fala.");
  CancelTalk();await Until(()=>island is {IsVisible:false},"O pet não fechou.");
  await VoicePage("access");await Idle();Check(Seen(page).Contains("Aprovação de ações")&&Seen(page).Contains("Aprovar por mim"),"As permissões não abriram.");
  await VoicePage("assistant");await Idle();
  // Written or spoken, the AI reads the request and the choices change at once; what was being written in another field stays.
  Box("Sua cidade").Text="Olinda";Box("Pedido de personalização").Text="Fale como o Jarvis e leia mais devagar";Press(page,"Aplicar pedido");await Tuned();
  var tuned=(await Workspace("voice"))["assistant"]!;
  Check(S(tuned,"call")=="senhor"&&S(tuned,"tone")=="formal"&&S(tuned,"instructions")=="Fale como o Jarvis."&&S(tuned,"length")=="short"&&S(voice,"rate")=="-2","A IA não configurou o assistente: "+tuned.ToJsonString());
  Check(Box("Outras instruções").Text=="Fale como o Jarvis."&&Box("Sua cidade").Text=="Olinda"&&S(tuned,"city")==""&&voiceDraft!.Dirty,"A tela não acompanhou a mudança.");
  Check(undoBar.IsVisible&&Seen(undoBar).Contains("Chama você de senhor")&&Seen(undoBar).Contains("devagar"),"Faltou dizer o que mudou: "+Seen(undoBar));await Screenshot("--studio-screenshot");
  await InvokeNativeButton(undoButton!);await Idle();tuned=(await Workspace("voice"))["assistant"]!;Check(S(tuned,"call")==""&&S(tuned,"tone")=="friendly"&&S(voice,"rate")=="0","Desfazer não devolveu as escolhas: "+tuned.ToJsonString());
  Box("Pedido de personalização").Text="Pede uma pizza";Press(page,"Aplicar pedido");await Tuned();Check(Seen(page).Contains("fale com ele no Dashboard")&&!undoBar.IsVisible,"Um pedido de outra coisa mudou o assistente.");
  Box("Nome do assistente").Text="Jarvis";Box("Como ele chama você").Text="Capitã";Box("Sua cidade").Text="Recife";Box("Outras instruções").Text="Fale de projetos como se fossem viagens.";
  Check(voiceDraft!.Dirty,"A mudança no assistente não foi percebida.");
  // Who answers is one line, with the panel of the chat.
  Button Who()=>Descendants<Button>(page).Single(b=>AutomationProperties.GetName(b)=="Modelo do assistente");var (hadProvider,hadModel)=(voiceDraft["provider"],voiceDraft["model"]);
  await PickAi(Who,"Claude","Opus 5.5");Check(voiceDraft["provider"]=="claude"&&voiceDraft["model"]=="claude-opus-5-5"&&AutomationProperties.GetHelpText(Who())=="Claude, Opus 5.5","A escolha de quem responde falhou: "+AutomationProperties.GetHelpText(Who()));
  Who().BringIntoView();await Idle();await Screenshot("--voice-model-screenshot");voiceDraft["provider"]=hadProvider;voiceDraft["model"]=hadModel;
  Descendants<ComboBox>(page).Single(b=>AutomationProperties.GetName(b)=="Jeito de falar").SelectedIndex=3;await Screenshot("--voice-screenshot");
  Check(Seen(page).Contains("“Hey, Jarvis”"),"O chamado com o nome novo não apareceu.");Press(page,"Salvar");await Until(()=>operations==0&&voiceDraft?.Dirty==false,"O assistente não foi salvo: "+lastActionError);var saved=(await Workspace("voice"))["assistant"]!;
  Check(S(saved,"name")=="Jarvis"&&S(saved,"call")=="Capitã"&&S(saved,"tone")=="playful"&&S(saved,"city")=="Recife"&&S(saved,"web")=="on"&&Seen(page).Contains("Jarvis"),"O assistente salvo é outro: "+saved.ToJsonString());Check(CallName=="Jarvis","O chamado não seguiu o nome.");
  Check(Rows(await Workspace("projects"),"bots").All(b=>S(b,"id")!=S(saved,"id")),"O assistente apareceu na lista de agentes.");
  await ShowConversation(owner,talk);

  // Its answer, and the name of the agent that the person says next.
  var before=Keyboard();await VoiceCalled();var view=island!;var stage=(Canvas)view.Content;
  bool Compact()=>view.ShapeSize==new Size(IslandWindow.PillWidth,IslandWindow.PillHeight)&&view.Resting;
  bool CanEnd()=>Descendants<Button>(stage).Any(b=>AutomationProperties.GetName(b)=="Encerrar"&&!b.Focusable);
  await Until(()=>Compact()&&CanEnd()&&Seen(stage).Contains("Ouvindo…"),"A faixa de escuta não apareceu.");
  Press(stage,"Encerrar");await Until(()=>!view.IsVisible,"Encerrar não fechou a escuta.");Check(voiceBars==null&&!VoiceOpen,"A escuta ficou pendente.");
  await VoiceCalled();
  voiceBars!.Hear(.2);await Task.Delay(120);await Screenshot("--voice-pill-screenshot",stage);Check(Keyboard()==before&&!view.IsActive,"A ilha tirou o foco do teclado.");
  string home=S(saved,"project_id"),me=S(saved,"id");async Task<List<JsonNode>> Talks()=>Rows(await Workspace("voice"),"chats").Select(c=>c.DeepClone()).ToList();async Task<List<JsonNode>> Tasks()=>Rows(await Workspace("voice"),"tasks").Select(c=>c.DeepClone()).ToList();
  var asked=VoiceHeard("Hey, Jarvis, resume as novidades do meu projeto em três frases.",true);await Until(()=>Compact()&&Seen(stage).Contains("Pensando…")&&CanEnd(),"A espera não ficou compacta.");
  try{await Until(()=>Seen(stage).Contains("Resposta de teste"),"",25);}catch(IOException){throw new IOException("A resposta não chegou à ilha: "+Seen(stage)+" "+voiceStep+" ## "+(await Workspace("chat",new{project=home,chat=S((await Talks()).FirstOrDefault(),"id")})).ToJsonString());}await asked;await Until(()=>view.Resting,"A ilha não parou.");Check(Seen(stage).Contains("Jarvis"),"A resposta não veio do assistente.");await Screenshot("--voice-answer-screenshot",stage);
  var spoken=voiceTalk.Chat;var turn=Rows(await Workspace("chat",new{project=home,chat=spoken}),"turns").Single();Check(S(turn,"mode")=="read-only"&&S(turn,"prompt").StartsWith("Resume as novidades"),"O pedido por voz não saiu em somente leitura.");

  // A task: the island asks who does it, and nothing is sent before the answer.
  await Workspace("add-agent",new{name="Escritor",provider="claude",request=Guid.NewGuid().ToString(),path=""});catalog=await Workspace("projects");var writer=Rows(catalog,"bots").Single(b=>S(b,"name")=="Escritor").DeepClone();
  await VoiceCalled();var order=VoiceHeard("Hey, Jarvis, arruma o título :voice-task: da página inicial",true);await Until(()=>Compact()&&Seen(stage).Contains("Pensando…"),"O pedido expandiu antes da resposta.");await Screenshot("--voice-request-screenshot",stage);await Until(()=>Seen(stage).Contains("Qual agente deve fazer?"),"A ilha não perguntou quem faz a tarefa.",25);await Until(()=>view.Resting,"A pergunta não parou na tela.");
  Check(Seen(stage).Contains("Corrija o título da página inicial.")&&!Seen(stage).Contains("TAREFA")&&Seen(stage).Contains("Escritor")&&(await Tasks()).Count==0,"A pergunta saiu errada: "+Seen(stage));await Screenshot("--voice-choice-screenshot",stage);
  voiceScript.Enqueue("Hum, quem mesmo?");await Until(()=>Seen(stage).Contains("Não entendi"),"A resposta sem nome não foi avisada.");
  voiceScript.Enqueue("O escritor");await Until(()=>Seen(stage).Contains("Enviando para Escritor"),"O nome falado não escolheu o agente.");await Until(()=>view.Resting,"A ilha não parou.");await Screenshot("--voice-named-screenshot",stage);
  await order;await Until(()=>Seen(stage).Contains("Enviado para Escritor")||Seen(stage).Contains("Escritor terminou"),"O envio não apareceu: "+Seen(stage));Check(Seen(stage).Contains("Aviso quando terminar")||Seen(stage).Contains("terminou"),"Faltou dizer o que acontece depois.");
  await Until(()=>!Seen(stage).Contains("Enviado para")||view.IsMouseOver,"O aviso de envio não saiu.",12);await Until(()=>Seen(stage).Contains("Escritor terminou"),$"O fim da tarefa não foi contado na ilha: {Seen(stage)} (ponteiro em cima: {view.IsMouseOver}, aberta: {view.IsVisible})",20);await Until(()=>view.Resting,"A ilha não parou.");await Screenshot("--voice-done-screenshot",stage);
  var sent=(await Tasks()).Single();Check(S(sent,"agent")==S(writer,"id")&&S(sent,"prompt")=="Corrija o título da página inicial."&&S(sent,"state")=="succeeded","A tarefa registrada é outra: "+sent.ToJsonString());voiceStep++;view.Leave();await Until(()=>!view.IsVisible,"A ilha não saiu.");
  await Navigate("Voz");await VoicePage("activity");await Idle();Check(Seen(page).Contains("Escritor · "+S(CurrentProfile(),"name")+" · "+StateName("succeeded")),"A tarefa não apareceu na aba.");await Screenshot("--voice-activity-screenshot");

  // Not answered on the island, the choice waits in the conversation.
  voiceTalk=default;await VoiceCalled();order=VoiceHeard("Hey, Jarvis, revisa :voice-task: o texto",true);await Until(()=>Seen(stage).Contains("Qual agente deve fazer?"),"A segunda pergunta não apareceu.",25);var waiting=voiceTalk.Chat;voiceScript.Enqueue("Não, deixa");await Until(()=>Seen(stage).Contains("não enviei para ninguém"),"O não foi ignorado.");voiceStep++;view.Leave();await order;await Until(()=>!view.IsVisible,"A ilha não saiu depois do não.");Check((await Tasks()).Count==1,"Uma tarefa recusada foi enviada.");
  await OpenFoundChat(new JsonObject{["workspace"]=workspace,["project"]=home,["agent"]=me,["id"]=waiting});await Idle();Check(VoiceChat&&Seen(messages!).Contains("Qual agente deve fazer?")&&!Seen(messages!).Contains("TAREFA"),"A tarefa não ficou na conversa.");await Screenshot("--voice-chat-screenshot");
  Press(messages!,"Passar para Escritor");await Until(()=>operations==0&&Seen(messages!).Contains("Tarefa enviada para Escritor"),"A tarefa não foi passada pela conversa: "+lastActionError);Check((await Tasks()).Count==2,"A tarefa da conversa não foi registrada.");
  await ExerciseHome(S(saved,"id"),writer);await OpenConversation(lodging,owner,talk);

  // Each sentence is read when it is whole, once; the key stops the answer and the same conversation goes on.
  voice["speak"]=true;voiceTalk=default;await VoiceCalled();var slow=VoiceHeard("Hey, Jarvis, como eu começo :voice-slow: hoje?",true);await Until(()=>Seen(stage).Contains("Primeiro, abra o projeto."),"A primeira frase não apareceu antes do fim.");
  await Until(()=>readAloud.Count>0,"Nada foi lido.");Check(readAloud.SequenceEqual(["Primeiro, abra o projeto."])&&CanEnd()&&!Seen(stage).Contains("conf"),"A leitura não começou pela primeira frase: "+string.Join("|",readAloud));await Until(()=>view.Resting,"A ilha não parou.");await Screenshot("--voice-writing-screenshot",stage);
  await Until(()=>Seen(stage).Contains("confira o título."),"A resposta completa não chegou.",15);await slow;await Until(()=>readingNow==0,"A leitura não terminou.");Check(readAloud.SequenceEqual(["Primeiro, abra o projeto.","Depois, confira o título."]),"Uma frase foi lida duas vezes ou faltou: "+string.Join("|",readAloud));
  var held=true;var following=voiceTalk.Chat;slow=VoiceHeard("E depois :voice-slow: disso?",false);await Until(()=>Seen(stage).Contains("Pensando…")&&!Seen(stage).Contains("confira o título."),"O segundo pedido não apareceu.");await Until(()=>Seen(stage).Contains("Primeiro, abra o projeto."),"A segunda resposta não começou.");
  var pressing=TalkWithKey(()=>held);await Until(()=>Seen(stage).Contains("Ouvindo…"),"A tecla não interrompeu a resposta.");held=false;await pressing;await slow;
  await VoiceHeard("Resume isso em uma frase",false);Check(Seen(stage).Contains("Resposta de teste"),"O pedido depois da interrupção não foi respondido: "+Seen(stage));
  var states=Rows(await Workspace("chat",new{project=home,chat=following}),"turns").Select(t=>S(t,"state")+" "+S(t,"prompt")).ToList();var talks=string.Join(" | ",(await Talks()).Select(t=>S(t,"title")));Check(states.Select(s=>s.Split(' ')[0]).SequenceEqual(["succeeded","stopped","succeeded"]),"A interrupção não ficou na mesma conversa: "+string.Join(",",states)+" / "+talks);
  voice=new(){["name"]="Jarvis"};voiceStep++;view.Leave();await Until(()=>!view.IsVisible,"A ilha não saiu.");

  await VoiceCalled();var interrupted=VoiceHeard("Continua :voice-slow: por favor",false);
  await Until(()=>Seen(stage).Contains("Primeiro, abra o projeto.")&&view.ShapeSize.Height>IslandWindow.PillHeight,"A resposta parcial não expandiu.");
  Press(stage,"Encerrar");await interrupted;await voiceSettled;await Until(()=>!view.IsVisible,"O botão não interrompeu a resposta.");
  Check(!VoiceOpen&&voiceStop==null&&S(Rows(await Workspace("chat",new{project=home,chat=following}),"turns").Last(),"state")=="stopped","Encerrar não parou o pedido ativo.");
  // The buttons of an answer stay whole inside the card, however the lines break.
  await VoiceCalled();
  foreach(var words in new[]{"Não consigo ver a sensação térmica de Santa Maria do Pará agora. Dá uma olhada no app de clima do seu celular.","Uma.",string.Join(" ",Enumerable.Repeat("Uma resposta comprida que passa da altura do cartão.",14))}){
   ShowVoiceAnswer(saved,"Jarvis",words,30,("Abrir conversa",()=>Task.CompletedTask),("Falar de novo",()=>Task.CompletedTask));await Until(()=>view.Resting,"O cartão não parou.");view.UpdateLayout();
   var last=Descendants<Button>(stage).Single(b=>AutomationProperties.GetName(b)=="Falar de novo");double foot=last.TranslatePoint(new Point(0,last.ActualHeight),stage).Y,edge=IslandWindow.Under+view.ShapeSize.Height;
   Check(last.ActualHeight>=30&&foot<=edge-18,$"O cartão corta os botões: {foot} de {edge}.");
  }
  await Screenshot("--voice-buttons-screenshot",stage);voiceStep++;view.Leave();await Until(()=>!view.IsVisible,"A ilha não saiu.");
  // What needs the computer offers to turn its control on, and asks again only after the click.
  voiceTalk=default;await VoiceCalled();var needy=VoiceHeard("Hey, Jarvis, clica em salvar :voice-pc:",true);await Until(()=>Seen(stage).Contains("Ligar e continuar"),"Faltou oferecer o Controle do PC: "+Seen(stage),25);await needy;
  Check(pcControl is null&&!Seen(stage).Contains("PRECISA")&&Seen(stage).Contains("Você aprova uma vez por pedido"),"O controle ligou sozinho ou faltou explicar.");await Until(()=>view.Resting,"O cartão não parou.");await Screenshot("--voice-pc-screenshot",stage);Press(stage,"Agora não");await Until(()=>!view.IsVisible,"A ilha não saiu.");voiceTalk=default;

  // A mistaken call leaves by itself; silence after the button is not transcribed, which here would fail without the model.
  await VoiceCalled();var silent=VoiceFinished(new float[Sound.Rate],false,false);await Until(()=>Seen(stage).Contains("Não ouvi um pedido"),"O silêncio virou um pedido.");voiceStep++;view.Leave();await silent;await Until(()=>!view.IsVisible,"A ilha não saiu depois do silêncio.");
  // Whoever says a name is not asked again, and can still stop it.
  await VoiceCalled();var called=VoiceHeard("Hey, Jarvis, pergunta pro Claude quanto falta",true);await Until(()=>Seen(stage).Contains("Enviando para Escritor")&&Seen(stage).Contains("Quanto falta"),"O provedor falado não escolheu o agente: "+Seen(stage));
  Press(stage,"Encerrar");await called;await Until(()=>!view.IsVisible,"A ilha não saiu depois de cancelar.");Check((await Tasks()).Count==3,"Um pedido cancelado foi enviado.");
  // An agent that changes files waits for a yes.
  await Workspace("permissions",new{agent=S(writer,"id"),mode="write"});await VoiceCalled();called=VoiceHeard("Hey, Jarvis, pede pro Escritor apagar tudo",true);await Until(()=>Seen(stage).Contains("pode alterar arquivos")&&Seen(stage).Contains("Posso passar para Escritor?"),"Faltou confirmar com quem altera arquivos: "+Seen(stage));voiceScript.Enqueue("Não");await Until(()=>Seen(stage).Contains("não enviei"),"O não foi ignorado.");voiceStep++;view.Leave();await called;await Until(()=>!view.IsVisible,"A ilha não saiu.");
  await VoiceCalled();await VoiceHeard("Ei, pessoal, vamos começar",true);await Until(()=>!view.IsVisible,"A ilha ficou na tela sem chamado.");

  voiceTalk=default;voiceTab="assistant";foreach(var item in await Talks()){await Workspace("trash-chat",new{project=home,chat=S(item,"id")});await Workspace("purge",new{project=home,id=S(item,"id")});}
  for(int i=0;i<60&&(await Tasks()).Any(x=>Underway(S(x,"state")));i++)await Task.Delay(200);
  await Workspace("trash-agent",new{project=S(writer,"project_id"),agent=S(writer,"id")});await Workspace("purge",new{project=S(writer,"project_id"),id=S(writer,"id")});catalog=await Workspace("projects");
  await OpenConversation(lodging,owner,talk);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  }
  static object? Keyboard()=>System.Windows.Input.Keyboard.FocusedElement;
 }
}
