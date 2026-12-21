using System.Text.Json.Nodes;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 sealed partial class TransferPage
 {
  public async Task Exercise(string root)
  {
   if(!app.Smoke)throw new IOException("A transferência de teste requer uma sessão isolada.");
   var a=Directory.CreateDirectory(Path.Combine(root,"Projetos")).FullName;
   var b=Directory.CreateDirectory(Path.Combine(root,"Compartilhados")).FullName;
   Directory.CreateDirectory(Path.Combine(a,"Imagens"));
   Directory.CreateDirectory(Path.Combine(a,"Relatórios"));
   Directory.CreateDirectory(Path.Combine(b,"Documentos"));
   Directory.CreateDirectory(Path.Combine(b,"Fotos"));
   File.WriteAllText(Path.Combine(a,"Roteiro.txt"),"Alvis");
   File.WriteAllText(Path.Combine(a,"Custos.csv"),"total,42");
   File.WriteAllBytes(Path.Combine(a,"Dados.bin"),new byte[500000]);
   File.WriteAllText(Path.Combine(b,"Lista.txt"),"outro");
   File.WriteAllText(Path.Combine(b,"Anotações.md"),"itens");
   var test=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
   test.Start();string address=test.LocalEndpoint.ToString()!;test.Stop();
   string key=Guid.NewGuid().ToString("N");
   using var host=new PcLink();
   await host.Transfer(true,b,address,key);
   if(S(System.Text.Json.Nodes.JsonNode.Parse((await host.Receive().WaitAsync(TimeSpan.FromSeconds(10)))!),"tipo")!="listening")
    throw new IOException("A origem de teste não abriu.");
   void Select(ListBox box,string name)=>box.SelectedItems.Add(box.Items.Cast<Entry>().Single(i=>i.Name==name));
   async Task Ready(){
    for(int i=0;i<300 && (!connected||busy||loading) && link!=null;i++)await Task.Delay(30);
    if(!connected||busy||loading)throw new IOException("Transferência indisponível. "+status.Text);
    await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
   }
   LoadLocal(a);
   computers.Items.Clear();computers.Items.Add(new ComboBoxItem{Content="Notebook de teste  ·  Online"});computers.SelectedIndex=0;
   Start(new PcLink(),address,key);await Ready();
   Navigate(false,"Fotos");await Ready();
   if(remote!="Fotos"||local!=a)throw new IOException("As pastas não navegaram de modo independente.");
   Navigate(false,null);await Ready();
   Select(left.List,"Roteiro.txt");Select(left.List,"Custos.csv");Select(right.List,"Anotações.md");
   if(!send.IsEnabled||!receive.IsEnabled)throw new IOException("A transferência não foi habilitada.");
   await app.Screenshot("--pc-transfer-screenshot",(FrameworkElement)window.Content);
   await app.InvokeNativeButton(send);await Ready();
   if(!File.Exists(Path.Combine(b,"Roteiro.txt"))||!File.Exists(Path.Combine(b,"Custos.csv"))||File.Exists(Path.Combine(b,"Dados.bin")))
    throw new IOException("Falha no envio seletivo.");
   Select(right.List,"Anotações.md");await app.InvokeNativeButton(receive);await Ready();
   if(File.ReadAllText(Path.Combine(a,"Anotações.md"))!="itens"||File.Exists(Path.Combine(a,"Lista.txt")))throw new IOException("Falha ao receber o item.");
   var bundle=Directory.CreateDirectory(Path.Combine(a,"Pacote")).FullName;
   var large=Path.Combine(bundle,"grande.bin");
   using(var stream=File.Create(large)){stream.Position=40*1024*1024;stream.WriteByte(73);}
   Directory.CreateDirectory(Path.Combine(bundle,"Vazia"));
   var paths=DropLocation.LocalSelection([bundle,Path.Combine(a,"Dados.bin")]);
   if(paths.Parent!=a || DropLocation.Relative(b,Path.Combine(b,"Fotos"))!="Fotos")throw new IOException("Destino incorreto.");
   try{DropLocation.Relative(b,a);throw new IOException("Aceitou pasta externa.");}catch(UnauthorizedAccessException){}
   BeginDrop(new(true,paths.Parent,"Fotos",paths.Names));await Ready();
   var saved=Path.Combine(b,"Fotos","Pacote","grande.bin");
   if(!File.Exists(saved)||!File.Exists(Path.Combine(b,"Fotos","Dados.bin")))throw new IOException("Arrastar para a tela falhou.");
   var back=Directory.CreateDirectory(Path.Combine(a,"Volta")).FullName;
   BeginDrop(new(false,back,"Fotos",["Pacote"]));await Ready();
   using(var stream=File.OpenRead(Path.Combine(back,"Pacote","grande.bin"))){
    stream.Position=40*1024*1024;
    if(stream.ReadByte()!=73||!Directory.Exists(Path.Combine(back,"Pacote","Vazia")))throw new IOException("Arrastar da tela falhou.");
   }
   Stop();
   Directory.Delete(a,true);Directory.Delete(b,true);
  }
 }
 sealed partial class SharePage
 {
  internal void PreviewRemote(RemoteRights rights)
  {
   if(!app.Smoke || link?.Internet!=false)throw new IOException("A prévia requer uma conexão local de teste.");
   Offer(rights);
  }
 }
 // The panel of a conversation from its first message to a measured context, files made and changes of the folder.
 string? simulatedFrame;
 JsonNode SimulatedPhone(string op)
 {
  if(op=="read" && simulatedFrame!=null){
   var jpeg=simulatedFrame;simulatedFrame=null;
   return new JsonObject{["state"]="live",["jpeg"]=jpeg};
  }
  return new JsonObject{["state"]=op=="stop"?"ended":"waiting"};
 }

 async Task ExerciseChatPanel()
 {
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  string Seen()=>panelBody is null?"":string.Join(" ",Descendants<TextBlock>(panelBody).Select(b=>b.Text));
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0||panelBusy||filesLoading>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
  async Task Until(string words){for(int i=0;i<300&&!Seen().Contains(words);i++)await Task.Delay(25);Check(Seen().Contains(words),$"O painel não mostrou “{words}”: "+Seen());await Idle();}
  Button? Named(string name)=>Descendants<Button>(root).FirstOrDefault(b=>b.IsVisible&&AutomationProperties.GetName(b)==name);
  async Task Press(string name){Check(Named(name) is not null,"Falta o botão "+name);await InvokeNativeButton(Named(name)!);await Idle();}
  var folder=Path.Combine(Path.GetTempPath(),"alvis-panel-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
  try{
   var made=await Workspace("add-agent",new{name="Planejador",provider="codex",instructions="Responda em português e explique cada decisão de projeto em poucas linhas.",request=Guid.NewGuid().ToString(),path=folder});
   await Navigate("Tarefas");Check(barTitle!.Content is TextBlock{Text:"Tarefas"},"O alto da janela não diz em que área a pessoa está.");
   await Navigate("Agentes");await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(made,"id")));await NewAgentChat();await Idle();
   Check(chatTitle!.Text=="Planejador","O alto da janela não mostra a conversa nova: "+chatTitle.Text+chatAgentTitle!.Text);
   await Press("Abrir dispositivos");
   Check(route=="Computadores","O atalho não abriu Computadores.");
   var pcShare=this;
   async Task ShareClick(string name){
    var b=Descendants<Button>(page).Single(x=>x.IsVisible&&AutomationProperties.GetName(x)==name);
    await InvokeNativeButton(b);await Idle();
   }
   var previousAccount=opusData;
   opusData=JsonNode.Parse("""{"signedIn":true,"user":{"id":"user-test"},"devices":[{"here":true,"name":"Meu notebook"}]}""");
   await ComputersPage();await Idle();
   Check(Descendants<TextBlock>(page).Any(b=>b.Text=="Ver a tela do Android"),"Falta a orientação para o celular.");
   await Screenshot("--devices-empty-screenshot");
   UpdatePhones([new JsonObject{["name"]="Galaxy de teste",["id"]="phone-01",["ready"]=true}]);
   await Idle();await ShareClick("Ver tela");
   Check(activePc?.Mode=="phone" && Descendants<TextBlock>(page).Any(b=>b.Text.Contains("Meu notebook")),"Falta confirmar no celular.");
   await Screenshot("--devices-phone-screenshot");
   using(var screen=new System.Drawing.Bitmap(360,800))
   using(var jpeg=new MemoryStream()){
    screen.Save(jpeg,System.Drawing.Imaging.ImageFormat.Jpeg);
    simulatedFrame=Convert.ToBase64String(jpeg.ToArray());
   }
   var phoneImage=Descendants<Image>(activePc!.Body).Single(i=>i.Stretch==System.Windows.Media.Stretch.Uniform && i.Source==null);
   for(int i=0;i<120&&phoneImage.Source==null;i++)await Task.Delay(25);
   Check(phoneImage.Source is System.Windows.Media.Imaging.BitmapSource{IsFrozen:true,PixelHeight:800,PixelWidth:360},"O quadro do celular não apareceu em pé.");
   await ShareClick("Parar");
   Check(phoneImage.Source==null,"A imagem do celular ficou visível após parar.");
   Check(activePc==null&&!pcTabs.Any(t=>t.Mode=="phone"),"A tela continuou aberta.");
   await ShareClick("Ver tela");UpdatePhones([]);await Idle();
   Check(activePc==null,"O aparelho removido continuou visível.");
   UpdatePhones([new JsonObject{["name"]="Galaxy de teste",["id"]="phone-01",["ready"]=true}]);
   computers=[new System.Text.Json.Nodes.JsonObject{["name"]="Notebook de teste",["id"]="5183eafb-123",["peer"]="P0123456789abcdef",["online"]=true},
    new System.Text.Json.Nodes.JsonObject{["name"]="PC do escritório",["id"]="deadbeef-321",["peer"]="P0123456789abcdeg",["online"]=false},
    new System.Text.Json.Nodes.JsonObject{["name"]="Desktop",["id"]="cbefadea-789",["peer"]="P0123456789abcdeh",["online"]=true}];
   await ComputersPage();await Idle();
   Check(Descendants<TextBlock>(page).Any(b=>b.Text=="Notebook de teste"),"Falta o computador da conta.");
   Check(!Descendants<TextBlock>(page).Any(b=>b.Text.Contains("equipe")),"Computadores ainda fala de equipe.");
   await ShareClick("Favoritar Notebook de teste");
   Check(IsFavorite(computers[0]),"Favorito não foi salvo.");
   await Screenshot("--pc-share-screenshot");await Screenshot("--devices-list-screenshot");
   UpdatePhones([]);await Idle();
   await ShareClick("Histórico");await Screenshot("--pc-folder-screenshot");
   var smokePC=computers[0];
   var agentTest=OpenPcTab(computers[2],"agent");await Idle();
   Check(Descendants<Button>(page).Any(b=>AutomationProperties.GetName(b)=="Enviar tarefa"),"A aba do agente não abriu.");
   ClosePcTab(agentTest);
   using(var synthetic=new System.Drawing.Bitmap(1920,1080))
   using(var source=new PcLink()){
    const string address="127.0.0.1:47801";
    string key=Guid.NewGuid().ToString("N");
    async Task Expect(string kind){
     var line=await source.Receive().WaitAsync(TimeSpan.FromSeconds(8));
     Check(line!=null&&S(System.Text.Json.Nodes.JsonNode.Parse(line),"tipo")==kind,"Evento esperado: "+kind+"; recebido: "+line);
    }
    await source.Configure(true,true,address,key,"");await Expect("listening");
    var preview=OpenPcTab(smokePC,"screen");
    preview.Viewer!.Connect(smokePC,address,key);await Expect("approval");
    var stream=new ScreenStream(false);
    using(var paint=System.Drawing.Graphics.FromImage(synthetic)){
     paint.Clear(System.Drawing.Color.MidnightBlue);
     paint.FillRectangle(System.Drawing.Brushes.CornflowerBlue,100,100,600,300);
    }
    await source.Send("allow");await Expect("ready");await source.Send(stream.Encode(synthetic,1));await Expect("ready");
    bool Shown()=>Descendants<Image>(pcShare).Any(b=>b.Source is System.Windows.Media.Imaging.BitmapSource {PixelWidth:1600,PixelHeight:900});
    for(int wait=0;wait<160&&!Shown();wait++)await Task.Delay(50); // "ready" may come before the window draws the picture
    Check(Shown(),"Quadro da tela inválido.");
    string keyframe=stream.Encode(synthetic,146);
    var raw=Convert.FromBase64String(keyframe);
    Check(!ScreenUpdate.Decode(Convert.ToBase64String(raw[..^4])).Enhanced,"Quadro antigo não reconhecido.");
    await source.Send(keyframe);await Expect("ready");
    var still=stream.Encode(synthetic,130);
    Check(still=="QUxWMg==","A tela parada repetiu a imagem.");
    await source.Send(still);await Expect("ready");
    using(var paint=System.Drawing.Graphics.FromImage(synthetic))paint.FillRectangle(System.Drawing.Brushes.Red,300,300,80,80);
    string delta=stream.Encode(synthetic,130);
    Check(delta.Length<keyframe.Length/4 && ScreenUpdate.Decode(delta).Patch,"A alteração não foi localizada.");
    await source.Send(delta);await Expect("ready");
    var live=(System.Windows.Media.Imaging.WriteableBitmap)Descendants<Image>(pcShare).Single(b=>b.Source is System.Windows.Media.Imaging.WriteableBitmap).Source;
    byte[] pixel=new byte[4];
    live.CopyPixels(new Int32Rect(277,277,1,1),pixel,4,0);
    Check(pixel[2]>210 && pixel[0]<40,"A região modificada não apareceu.");
    preview.Viewer!.PreviewRemote(RemoteRights.Mouse|RemoteRights.Keyboard|RemoteRights.Audio|RemoteRights.Clipboard|RemoteRights.Drag);
    CheckBox Permission(string name)=>Descendants<CheckBox>(pcShare).Single(b=>AutomationProperties.GetName(b)==name);
    Check(Permission("Mouse").IsChecked==false&&Permission("Teclado").IsChecked==false&&Permission("Áudio").IsChecked==false&&Permission("Área de transferência").IsChecked==false&&Permission("Arrastar da tela").IsChecked==false,"O controle deve iniciar desligado.");
    Permission("Mouse").IsChecked=true;Permission("Teclado").IsChecked=true;
    await Screenshot("--pc-live-screenshot",(FrameworkElement)pcShare.Content);
    Permission("Arrastar da tela").IsChecked=true;
    preview.Viewer!.PreviewRemote(RemoteRights.Keyboard);
    Check(!Permission("Mouse").IsVisible && !Permission("Áudio").IsVisible && !Permission("Área de transferência").IsVisible && !Permission("Arrastar da tela").IsVisible && Permission("Teclado").IsChecked==true,"As opções do visualizador não acompanharam as permissões.");
    preview.Viewer!.PreviewRemote(0);
    var scale=Descendants<ComboBox>(pcShare).Single(b=>AutomationProperties.GetName(b)=="Escala da tela");
    scale.SelectedIndex=2;await Idle();scale.SelectedIndex=0;
    await ShareClick("Tela cheia");
    var full=pcShare.OwnedWindows.Cast<Window>().Single(w=>w.IsVisible);
    Check(full.WindowState==WindowState.Maximized,"Falha ao ampliar.");
    full.Close();await Idle();
    await ShareClick("Atualizar imagem");
    await source.Send(stream.Encode(synthetic,130));
    Check(Whole(System.Text.Json.Nodes.JsonNode.Parse((await source.Receive())!),"prefs")==144,"Faltou pedir a atualização.");
    await source.Send(stream.Encode(synthetic,144,"A",1,2));await Expect("ready");
    await ShareClick("Próximo monitor");
    await source.Send(stream.Encode(synthetic,128,"A",1,2));
    Check(Whole(System.Text.Json.Nodes.JsonNode.Parse((await source.Receive())!),"prefs")==160,"Faltou pedir o próximo monitor.");
    Check(!ScreenUpdate.Decode(stream.Encode(synthetic,160,"B",2,2)).Patch,"Mudança de monitor sem imagem completa.");
    await ClipboardSmoke();
    var rights=RemoteRights.Mouse|RemoteRights.Keyboard|RemoteRights.Audio|RemoteRights.Clipboard|RemoteRights.Drag;
    var advertised=ScreenUpdate.Decode(stream.Encode(synthetic,128,"B",2,2,rights));
    Check(!advertised.Patch && advertised.Rights==rights && advertised.Monitor==2,"Permissões do monitor inválidas.");
    Check(ScreenUpdate.Decode(stream.Encode(synthetic,128,"B",2,2)).Rights==0,"A tela manteve acesso depois de revogado.");
    var events=new List<(int op,int x,int y,int delta)>();
    var bounds=new System.Drawing.Rectangle(-1920,0,1920,1080);
    var input=new RemoteInput(RemoteRights.Mouse,(op,x,y,d)=>events.Add((op,x,y,d)));
    input.Accept([9,65],bounds);input.Accept([2],bounds);
    Check(events.Count==0,"Entrada inválida ou sem permissão.");
    Check(SharePage.MapPointer(1,new Point(50,5),new Size(100,100),1920,1080,0)==null,"Clique fora da imagem.");
    input.Accept(SharePage.MapPointer(2,new Point(50,50),new Size(100,100),1920,1080,0)!,bounds);
    input.Release();
    Check(events.SequenceEqual(new[]{(1,-960,540,0),(2,0,0,0),(3,0,0,0)}),"Posição ou liberação incorreta.");
    events.Clear();
    input=new RemoteInput(RemoteRights.Keyboard,(op,x,y,d)=>events.Add((op,x,y,d)));
    input.Accept([2,0,0,0,0],bounds);input.Accept([9,65],bounds);input.Accept([0],bounds);input.Release();
    Check(events.SequenceEqual(new[]{(9,65,0,0),(10,65,0,0)}),"Falha ao soltar a tecla.");
    var pcm=new AudioPackets(NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000,2));
    var samples=new float[19200];Array.Fill(samples,.25f);
    var tone=new byte[samples.Length*4];Buffer.BlockCopy(samples,0,tone,0,tone.Length);
    var packets=new List<byte[]>();pcm.Feed(tone,tone.Length,packets.Add);
    Check(packets.Count>=3 && packets.All(p=>p.Length==AudioPackets.Size) && BitConverter.ToInt16(packets[1],200) is >8000 and <8500,"Conversão de áudio inválida.");
    await ShareClick("Encerrar");
   }
   var transferTab=OpenPcTab(smokePC,"transfer");
   Check(pcTabs.Count==2,"As sessões não ficaram separadas.");
   await transferTab.Files!.Exercise(folder);
   ClosePcTabs();computers=[];opusData=previousAccount;
   await Navigate("Agentes");await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(made,"id")));await Idle();
   var shared=Directory.CreateDirectory(Path.Combine(folder,"pasta-pc")).FullName;
   Directory.CreateDirectory(Path.Combine(shared,".systemshare"));
   var sampleFile=Path.Combine(folder,"amostra.txt");
   await File.WriteAllTextAsync(sampleFile,"teste");
   await StageFile(shared,sampleFile,CancellationToken.None);
   await File.WriteAllTextAsync(sampleFile,"outra versão");
   bool duplicate=false;
   try{await StageFile(shared,sampleFile,CancellationToken.None);}catch(IOException){duplicate=true;}
   Check(duplicate && File.ReadAllText(Path.Combine(shared,"amostra.txt"))=="teste","O envio sobrescreveu o arquivo.");
   File.Delete(sampleFile);
   Directory.Delete(shared,true);
   if(args.Contains("--exercise-pc")){await ExerciseGroup();return;}
   Check(panelBody is null,"O painel abriu sem ser pedido.");await Press("Painel da conversa");Check(AutomationProperties.GetItemStatus(panelButton!)=="Aberto","O botão não mostra que o painel está aberto.");
   await Until("Envie uma mensagem para ver o uso do contexto.");Check(Seen().Contains("Pedir aprovação")&&Seen().Contains("Definidas")&&!Seen().Contains("Alterações"),"O ambiente da conversa nova está errado: "+Seen());
   await Press("Aba Evoluir");await Until("Descobrir por onde começar");await Press("Aprender");await Until("Aprender com um exemplo");
   await Screenshot("--growth-start-screenshot");
   await Press("Aba Conversa");await Until("Envie uma mensagem para ver o uso do contexto.");
   await api.Call("/api/native-test/panel",new{git=folder});
   prompt!.Text="Monte um plano de frete para a loja e prepare um guia de entrega.";await Send();await WaitForFakeTurn();await api.Call("/api/native-test/panel",new{chat,used=61440,window=258400});await RefreshChat();
   Check(chatTitle.Text=="Planejador","O nome da conversa não chegou ao alto da janela: "+chatTitle.Text);
   await Until("24% usado");await Until("guia-do-frete.md");await Until("principal");
   foreach(var part in new[]{"Sistema e ferramentas do Codex","Instruções do agente","Mensagens","Espaço livre","para o Codex resumir a conversa sozinho","precos.csv","Ver as diferenças"})Check(Seen().Contains(part),"Falta no painel: "+part+" -> "+Seen());
   await Screenshot("--chat-panel-screenshot");
   // The meter under the message opens the same numbers with their shares, and the size of the automatic summary is kept by the service.
   Button Meter()=>Descendants<Button>(root).Single(b=>AutomationProperties.GetName(b)=="Contexto da conversa");
   string Popup()=>flyout?.Child is {} open?string.Join(" ",Descendants<TextBlock>(open).Select(b=>b.Text)):"";
   async Task Meant(string part){for(int i=0;i<200&&!Popup().Contains(part);i++)await Task.Delay(25);Check(Popup().Contains(part),"Falta no contexto: "+part+" -> "+Popup());}
   Check(AutomationProperties.GetHelpText(Meter())=="24% usado","O medidor não mostra o uso: "+AutomationProperties.GetHelpText(Meter()));
   for(int i=0;i<5&&flyout?.IsOpen!=true;i++){Activate();await InvokeNativeButton(Meter());await Idle();if(flyout?.IsOpen!=true)await Task.Delay(200);}
   foreach(var part in new[]{"Compactar automaticamente","24% usado","61,4 mil / 258,4 mil","Espaço livre","76,2%","Começar com contexto novo"})await Meant(part);
   for(int i=0;i<200&&contextData is null;i++)await Task.Delay(25);var limit=Descendants<ComboBox>((FrameworkElement)flyout!.Child!).Single();Check(((ComboBoxItem)limit.SelectedItem).Content.ToString()=="Automático (206,7 mil)","O tamanho automático está errado: "+((ComboBoxItem)limit.SelectedItem).Content);
   limit.SelectedItem=limit.Items.OfType<ComboBoxItem>().Single(i=>i.Content.ToString()=="100 mil");for(int i=0;i<200&&Whole(contextData,"compact")!=100000;i++)await Task.Delay(25);await Idle();
   Check(Whole(await Workspace("context",new{chat,provider="codex"}),"compact")==100000,"O tamanho do resumo automático não foi guardado.");await Meant("Faltam 38,6 mil");await Screenshot("--context-codex-screenshot",(FrameworkElement)flyout!.Child!);
   limit=Descendants<ComboBox>((FrameworkElement)flyout!.Child!).Single();limit.SelectedIndex=0;for(int i=0;i<200&&Whole(contextData,"compact")!=0;i++)await Task.Delay(25);await Idle();
   // What Claude tells about a conversation has more parts.
   JsonObject Part(string name,int tokens,string kind="used")=>new(){["name"]=name,["tokens"]=tokens,["kind"]=kind};
   contextData!["usage"]=new JsonObject{["used"]=186600,["window"]=400000,["rows"]=new JsonArray(Part("Mensagens",116900),Part("Ferramentas MCP",23800),Part("Ferramentas do sistema",19600),Part("Instruções ao sistema",19500),Part("Instruções do servidor MCP",5200),Part("Arquivos de memória",1700),Part("Agentes personalizados",243),Part("Reserva para o resumo automático",33000,"reserve"),Part("Espaço livre",180100,"free"),Part("Ferramentas MCP (só quando usadas)",260500,"later")),
    ["groups"]=new JsonArray(new JsonObject{["name"]="Arquivos de memória",["count"]=1,["items"]=new JsonArray(new JsonObject{["name"]="CLAUDE.md",["tokens"]=1700})})};
   PaintContext();contextFill!();await Idle();foreach(var part in new[]{"47% usado","186,6 mil / 400 mil","29,2%","Reserva para o resumo automático","8,3%","—"})await Meant(part);
   await InvokeNativeButton(Descendants<Button>(flyout!.Child!).Single(b=>AutomationProperties.GetName(b)=="Lista de Arquivos de memória"));await Meant("CLAUDE.md");await Screenshot("--context-claude-screenshot",(FrameworkElement)flyout!.Child!);await Screenshot("--context-line-screenshot");
   CloseFlyout();await Idle();Check(contextFill is null&&AutomationProperties.GetHelpText(Meter())=="47% usado","O contexto não fechou: "+AutomationProperties.GetHelpText(Meter()));contextData["usage"]=null;PaintContext();PaintPanel();
   await Press("Aba Evoluir");await Until("Simular entregas por região");
   Check(!Seen().Contains("opus-checkpoint")&&Named("Aba Evoluir")!=null,"Aba de sugestões ausente.");
   await Screenshot("--growth-screenshot");
   await Press("Revisar");await Until("Procurar pontos cegos");
   await Press("Salvar Simular entregas por região");await Press("Sugestões salvas");await Until("Simular entregas por região");
   await Screenshot("--growth-saved-screenshot");
   prompt.Text="Meu rascunho";var originalMode=write!.IsChecked;
   await Press("Usar Simular entregas por região");
   Check(prompt.Text.StartsWith("Meu rascunho")&&prompt.Text.Contains("Sul e o Nordeste")&&write.IsChecked==originalMode&&
    Rows(await Workspace("chat",new{chat}),"turns").Count()==1,"Usar sugestão enviou, perdeu o rascunho ou alterou permissões.");
   prompt.Clear();
   if(panelBody is null)await Press("Painel da conversa");
   await Press("Aba Evoluir");await Until("Simular entregas por região");await Press("Sugestões salvas");
   await Press("Remover dos salvos Simular entregas por região");await Until("Nenhuma sugestão salva");
   await Press("Aba Conversa");await Until("guia-do-frete.md");
   // The same file viewer of the Library, in front of the conversation.
   await Press("Abrir guia-do-frete.md");Check(closeFile is not null&&Named("Fechar o arquivo") is not null,"O arquivo não abriu sobre a conversa.");await Press("Fechar o arquivo");
   await Press("Começar com contexto novo");Check(reset!.IsChecked==true&&Named("Manter o contexto atual") is not null,"A renovação do contexto não foi marcada.");await Press("Manter o contexto atual");Check(reset.IsChecked==false,"A renovação do contexto não foi desfeita.");
   // Closed sections keep the essential, also after another conversation opens.
   foreach(var name in new[]{"Ambiente","Contexto","Saídas","Alterações"})await Press("Seção "+name);
   Check(Seen().Contains("24%")&&!Seen().Contains("Espaço livre")&&!Seen().Contains("guia-do-frete.md"),"As seções não recolheram: "+Seen());await Screenshot("--chat-panel-closed-screenshot");
   var first=chat;await NewAgentChat();await Idle();if(panelBody is null){Check(page.ActualWidth<PanelRoom,"O painel não voltou na conversa nova.");await Press("Painel da conversa");}
   await Until("Sem mensagens");Check(!Seen().Contains("Envie uma mensagem"),"A seção recolhida abriu sozinha.");
   await SelectAgentChat(first);await Idle();if(panelBody is null)await Press("Painel da conversa");foreach(var name in new[]{"Ambiente","Contexto","Saídas","Alterações"})await Press("Seção "+name);await Until("24% usado");
   // The settings sheet leaves the panel intact behind it.
   await Press("Instruções do agente");Check(agentSettingsOpen&&page.Content==settingsScene&&Named("Fechar configurações do agente") is not null,"As configurações não tomaram o lugar do painel.");
   await Press("Fechar configurações do agente");Check(!agentSettingsOpen&&(panelBody is not null||page.ActualWidth<PanelRoom),"O painel não voltou depois das configurações.");
   if(panelBody is not null)await Press("Painel da conversa");Check(panelBody is null&&!contextOpen,"O painel não fechou.");
  }finally{behavior.Remove("chatPanel");behavior.Remove("panelClosed");try{foreach(var file in Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories))File.SetAttributes(file,FileAttributes.Normal);Directory.Delete(folder,true);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}}
 }
}
