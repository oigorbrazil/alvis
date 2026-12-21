using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Alvis.Native;

public partial class MainWindow
{
 static string HostedLevelName(string id)=>approvalLevels.FirstOrDefault(a=>a.Id==id).Name??"Somente leitura";
 static string HostedChoice(ComboBox box)=>(string)((ComboBoxItem)box.SelectedItem).Tag;
 static ComboBox HostedOptions(string label,string value,params (string Id,string Name)[] values)
 {
  var box=new ComboBox{MinWidth=155,MaxWidth=230,MinHeight=32,Margin=new Thickness(0,4,8,6)};
  AutomationProperties.SetName(box,label);
  foreach(var item in values)box.Items.Add(new ComboBoxItem{Tag=item.Id,Content=item.Name});
  box.SelectedIndex=Math.Max(0,Array.FindIndex(values,v=>v.Id==value));return box;
 }
 static ComboBox HostedProviders(string value)=>HostedOptions("Provedor remoto",value,("codex","Codex"),("claude","Claude"));
 static ComboBox HostedLevels(string label,string value)=>HostedOptions(label,value,("read","Somente leitura"),("ask","Pedir aprovação"),("auto","Aprovar por mim"),("full","Acesso total"));
 string HostedKey=>PcKey("hosted-agents")+"-"+workspace;
 JsonNode HostedMachine(JsonNode entry)
 {
  var pc=computers.FirstOrDefault(p=>S(p,"scope")==""&&S(p,"id")==S(entry,"device")&&S(p,"peer")==S(entry,"peer"));
  if(!OpusIn||S(entry,"owner")!=S(opusData?["user"],"id")||pc==null||!True(pc,"online"))
   throw new IOException("Máquina indisponível. Confira a conta e abra o Alvis nos dois PCs.");
  return pc;
 }
 async Task<JsonNode> HostedRequest(JsonNode entry,object spec,CancellationToken cancel,Action<string>? progress=null)
 {
  using var channel=InternetLink(HostedMachine(entry));
  try{
   await channel.Hosted(spec);
   while(await channel.Receive().WaitAsync(cancel) is string line){
    var result=JsonNode.Parse(line);
    if(S(result,"tipo")=="error")throw new IOException(S(result,"detail"));
    if(!True(result,"done")){if(S(result,"tipo")=="task")progress?.Invoke(S(result,"state"));continue;}
    _=HostedMachine(entry);
    if(S(result,"state")=="Recusado")throw new IOException("O PC de destino recusou o pedido.");
    if(S(result,"state")=="Indisponível")throw new IOException(S(result,"text"));
    if(S(result,"state") is not ("Pronto" or "Concluída"))throw new IOException("Pedido interrompido na máquina de destino.");
    return result!;
   }
   throw new IOException("O outro PC não respondeu. Confira a versão e a permissão de criação de agentes.");
  }catch(Exception e)when(e is not IOException and not OperationCanceledException){
   throw new IOException("Não foi possível conectar ao Alvis da outra máquina.",e);
  }
 }
 async Task<JsonNode> CreateHosted(JsonNode pc,AgentStart draft,JsonNode? data=null)
 {
  var key=Guid.Parse(draft.Request).ToString("N");
  string index=HostedKey;
  var entry=new JsonObject{["id"]=key,["device"]=S(pc,"id"),["peer"]=S(pc,"peer"),["machine"]=S(pc,"name"),["owner"]=S(opusData?["user"],"id")};
  var result=await HostedRequest(entry,new{op="create",key,provider=draft.RemoteProvider,name=draft.Name.Trim(),instructions=draft.Purpose.Trim(),pet=PetSettings(draft.Look),history=S(data,"history"),memories=data?["memories"]??new JsonArray()},CancellationToken.None);
  entry["name"]=S(result,"name");entry["provider"]=draft.RemoteProvider;
  var list=behavior[index]?.DeepClone() as JsonArray??new JsonArray();
  if(!list.Any(x=>S(x,"id")==key))list.Add(entry.DeepClone());
  SaveBehavior(index,list);SaveLook(key,draft.Look);
  LogPc(S(pc,"id"),"Agente criado");
  return entry;
 }
 MenuItem MachineDestinations(string title,Func<JsonNode,Task> choose)
 {
  var menu=new MenuItem{Header=title,Icon=Symbol("laptop",15)};
  foreach(var pc in computers.Where(x=>S(x,"scope")=="")){
   var choice=Choice(S(pc,"name")+(True(pc,"online")?"":" · Offline"),"laptop",()=>choose(pc),Run);
   choice.IsEnabled=True(pc,"online");menu.Items.Add(choice);
  }
  menu.Items.Add(Choice("Gerenciar dispositivos","devices",()=>Navigate("Computadores"),Run));
  return menu;
 }
 async Task FindHosted(JsonNode pc)
 {
  string index=HostedKey;
  var entry=new JsonObject{["device"]=S(pc,"id"),["peer"]=S(pc,"peer"),["machine"]=S(pc,"name"),["owner"]=S(opusData?["user"],"id")};
  var result=await HostedRequest(entry,new{op="list"},CancellationToken.None);
  var all=new JsonArray();
  foreach(var old in Rows(behavior,index))if(S(old,"device")!=S(pc,"id"))all.Add(old.DeepClone());
  int count=0;
  foreach(var item in Rows(result,"agents")){
   string key=S(item,"key");
   if(!Guid.TryParseExact(key,"N",out _))continue;
   var row=entry.DeepClone();row["id"]=key;row["name"]=S(item,"name");row["provider"]=S(item,"provider");all.Add(row);count++;
  }
  SaveBehavior(index,all);updateRoster?.Invoke();
  Told(count==0?"Nenhum agente remoto neste projeto.":$"Agentes de {S(pc,"name")} na lista. Total de {count}.");
 }
 async Task TransferHosted(JsonNode bot,JsonNode pc)
 {
  string id=S(bot,"id"),name=S(bot,"name"),machine=S(pc,"name");
  if(!LeaveAgentSettings())return;
  if(InApp.Show(this,$"Transferir “{name}” para {machine}?\n\nO projeto autorizado receberá o nome, pet, instruções, memórias e histórico de mensagens. Mensagens privadas, divisões temporárias, anexos e permissões ficam neste PC. No destino, o agente começará em leitura. Você poderá escolher Codex ou Claude no chat. Outros PCs autorizados da conta poderão conversar com ele.","Transferir agente",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
  var data=await Workspace("machine-export",new{project=S(bot,"project_id"),agent=id});
  var draft=new AgentStart{Name=S(data,"name"),Purpose=S(data,"instructions"),RemoteProvider=S(data,"provider")=="claude"?"claude":"codex",Look=LookFor(id)};
  status.Text="Transferindo para "+machine+"…";
  var saved=await CreateHosted(pc,draft,data);
  updateRoster?.Invoke();
  if(InApp.Show(this,$"“{name}” foi salvo em {machine}. Mover a versão deste PC para a Lixeira? Se escolher Não, as duas versões serão independentes.","Transferência concluída",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
   await DeleteAgent(bot);
  if(route=="Agentes")ShowHosted(saved);
 }
 void AddHostedRows(StackPanel rows,string selected,string query)
 {
  if(!OpusIn||rosterTab!="all"||RosterFiltered)return;
  foreach(var entry in Rows(behavior,HostedKey)){
   var name=S(entry,"name");var machine=S(entry,"machine");var id=S(entry,"id");
   if(!(name+" "+machine).Contains(query,StringComparison.OrdinalIgnoreCase))continue;
   var face=Avatar(entry,38);face.Margin=new Thickness(0,0,10,0);
   var row=Plain(Across(face,Stack(OneLine(Label(name,14,true)),OneLine(Muted(machine+" · "+ProviderName(S(behavior[HostedKey+"-"+id],"provider") is {Length:>0} chosen?chosen:S(entry,"provider")),12.5)))),name+" em "+machine,()=>{
    if(LeaveAgentSettings())ShowHosted(entry);
    return Task.CompletedTask;
   });
   row.HorizontalContentAlignment=HorizontalAlignment.Left;row.Padding=new Thickness(9,8,9,8);
   if(selected==id)row.Background=Tone("Selection");
   var remove=new ContextMenu();
   remove.Items.Add(Choice("Remover atalho deste PC","trash",async()=>{
    var kept=new JsonArray();
    foreach(var item in Rows(behavior,HostedKey))if(S(item,"id")!=id)kept.Add(item.DeepClone());
    SaveBehavior(HostedKey,kept);
    if(selected==id)await Agents();else updateRoster?.Invoke();
   },Run));
   row.ContextMenu=remove;rows.Children.Add(row);
  }
 }
 void ShowHosted(JsonNode entry)
 {
  RememberComposer();leaveTeam?.Invoke();generation++;settingsDetail=null;
  chat=agent=project=activeRequest="";messages=null;prompt=null;historyScroll=null;contextOpen=false;rosterProjects=false;
  string key=S(entry,"id"),machine=S(entry,"machine");
  var body=new DockPanel{MaxWidth=810,Margin=new Thickness(24,12,24,18)};
  string prefs=HostedKey+"-"+key;
  var provider=HostedProviders(S(behavior[prefs],"provider") is {Length:>0} value?value:S(entry,"provider"));
  var access=HostedLevels("Permissões do agente remoto",S(behavior[prefs],"access"));
  string Summary()=>ProviderName(HostedChoice(provider))+" · "+HostedLevelName(HostedChoice(access))+" · "+machine;
  var info=Muted(Summary(),13);
  void Changed(){
   var level=HostedChoice(access);
   Remember(prefs,new JsonObject{["provider"]=HostedChoice(provider),["access"]=level=="full"?"read":level});
   info.Text=level switch{"full"=>"Acesso a todo o computador. Confirme cada pedido no destino.","ask"=>"Aprove as ações no PC de destino.","auto"=>"O provedor avalia as ações no PC de destino.",_=>Summary()};
   updateRoster?.Invoke();
  }
  provider.SelectionChanged+=(_,_)=>Changed();
  access.SelectionChanged+=(_,_)=>Changed();
  var output=ReadableText("");var scroll=new ScrollViewer{Content=output,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var input=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MaxLength=8000,MinHeight=40,MaxHeight=180};
  AutomationProperties.SetName(input,"Mensagem para "+S(entry,"name"));
  CancellationTokenSource? pending=null;
  Button send=null!,refresh=null!,stop=null!;
  send=Button("Enviar",()=>Request(true),true);
  refresh=Button("Atualizar conversa",()=>Request(false));
  stop=Button("Parar",()=>{pending?.Cancel();return Task.CompletedTask;});
  async Task Request(bool sending){
   string text=input.Text.Trim();
   if(pending!=null||sending&&text=="")return;
   using var cancel=new CancellationTokenSource();pending=cancel;
   info.Text=(sending?"Enviando para ":"Conectando a ")+machine+"…";
   provider.IsEnabled=access.IsEnabled=refresh.IsEnabled=send.IsEnabled=false;input.IsReadOnly=sending;stop.IsEnabled=true;
   try{
    var result=await HostedRequest(entry,new{op=sending?"run":"history",key,provider=HostedChoice(provider),access=HostedChoice(access),prompt=sending?text:""},cancel.Token,state=>info.Text=state+" · "+machine);
    if(sending){
     output.Text+=(output.Text==""?"":"\n\n")+text+"\n\n"+S(result,"text");input.Clear();
    }else output.Text=S(result,"text");
    info.Text=Summary()+" · Histórico recente";
    scroll.ScrollToEnd();
   }catch(OperationCanceledException){info.Text="Parada solicitada.";}
   catch(Exception e){info.Text=e.Message;}
   finally{pending=null;provider.IsEnabled=access.IsEnabled=refresh.IsEnabled=send.IsEnabled=true;input.IsReadOnly=false;stop.IsEnabled=false;}
  }
  body.Unloaded+=(_,_)=>pending?.Cancel();
  input.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;await Request(true);}};
  var archive=Button("Conversas transferidas",async()=>{
   var old=await HostedRequest(entry,new{op="archive",key},CancellationToken.None);
   var text=S(old,"text");
   ReadDocument("Conversas transferidas",text==""?"Este agente não tem conversas transferidas.":text);
  });
  var foot=Stack(info,Row(provider,access),ComposerCard(Stack(PromptField(input,"Mensagem para "+S(entry,"name")),Row(refresh,archive,stop,send))));
  DockPanel.SetDock(foot,Dock.Bottom);body.Children.Add(foot);body.Children.Add(scroll);
  Show(SplitPage(Roster(key),body));SetTitle(Across(Avatar(entry,26),Label("  "+S(entry,"name")+" · "+machine,14,true)));
  input.Focus();_=Request(false);
 }
}
