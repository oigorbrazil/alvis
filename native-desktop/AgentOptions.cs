using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Alvis.Native;

public partial class MainWindow
{
 Border? agentFace;
 TextBlock? agentHeader;
 string todayCount="";
 JsonNode AgentBot()=>Rows(catalog,"bots").First(b=>S(b,"id")==agent);
 JsonNode SavedAgent=>agentDraft!.Original;
 JsonObject AgentOptions()=>JsonNode.Parse(S(SavedAgent,"preferences") is {Length:>0} json?json:"{}")!.AsObject();
 string AgentProvider=>S(AgentOptions(),"provider") is {Length:>0} key?key:S(SavedAgent,"provider");
 Task ChangeOptions(Action<JsonObject> change)=>SaveAgent("preferences",new JsonObject(),change);
 Task SetOption(string key,JsonNode val)=>ChangeOptions(o=>o[key]=val);
 static bool ContainsId(JsonNode? list,string id)=>list is JsonArray a&&a.Any(x=>x?.ToString()==id);
 static void SetId(JsonObject prefs,string key,string id,bool on)
 {
  var list=prefs[key] as JsonArray;
  if(list==null)prefs[key]=list=new JsonArray();
  if(on&&!ContainsId(list,id))list.Add(id);
  if(!on)for(int i=list.Count-1;i>=0;i--)if(list[i]?.ToString()==id)list.RemoveAt(i);
 }
 Border AgentToggle(string title,string description,bool enabled,Func<bool,Task> save)
 {
  var toggle=new CheckBox{Style=SwitchStyle,IsChecked=enabled};AutomationProperties.SetName(toggle,title);
  bool busy=false;
  async void Changed(object sender,RoutedEventArgs args){
   if(busy)return;busy=true;toggle.IsEnabled=false;
   try{await Run(async()=>{try{await save(toggle.IsChecked==true);}catch{toggle.IsChecked=!toggle.IsChecked;throw;}});}
   finally{busy=false;toggle.IsEnabled=true;}
  }
  toggle.Checked+=Changed;toggle.Unchecked+=Changed;
  return SettingLine(title,description,toggle);
 }
 Border OptionToggle(string key,string title,string detail,bool fallback=false)
 {
  var p=AgentOptions();
  return AgentToggle(title,detail,p[key]==null?fallback:True(p,key),on=>SetOption(key,on));
 }
 Border OptionChoice(string key,string title,(string Value,string Label)[] choices,string detail="")
  =>SettingLine(title,detail,SavedChoice(title,choices,S(AgentOptions(),key),v=>SetOption(key,v),210));
 FrameworkElement OptionField(string key,string title,string hint,int max=120)
 {
  var input=new TextBox{Text=S(AgentOptions(),key),MaxLength=max,Width=max>120?340:245,AcceptsReturn=max>120,
    TextWrapping=max>120?TextWrapping.Wrap:TextWrapping.NoWrap,MaxHeight=115,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  AutomationProperties.SetName(input,title);var draft=agentDraft;
  async Task Save(){
   string v=input.Text.Trim();if(agentDraft!=draft||draft==null||v==S(AgentOptions(),key))return;
   await Run(async()=>{try{await SetOption(key,v);}catch{if(agentDraft==draft)input.Text=S(AgentOptions(),key);throw;}});
  }
  input.LostKeyboardFocus+=async(_,_)=>await Save();
  input.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter&&!input.AcceptsReturn){e.Handled=true;await Save();}};
  return SettingLine(title,hint,input);
 }
 FrameworkElement DailyLimit()
 {
  var value=S(AgentOptions(),"daily");
  var box=new TextBox{Text=value==""?"0":value,Width=92,MaxLength=5};
  AutomationProperties.SetName(box,"Limite diário");var draft=agentDraft;
  async Task Save(){
   if(agentDraft!=draft||draft==null)return;
   if(!int.TryParse(box.Text,out int n)||n<0||n>10000){box.Text=value==""?"0":value;Warn("Escolha entre 0 e 10.000 pedidos.");return;}
   if(box.Text!=value)await Run(async()=>{await SetOption("daily",n);value=n.ToString();});
  }
  box.LostKeyboardFocus+=async(_,_)=>await Save();box.PreviewKeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Save();}};
  return SettingLine("Limite diário de pedidos",todayCount+" pedidos nas conversas de hoje. Use 0 para não limitar.",box);
 }
 FrameworkElement KnowledgeLinks()=>Stack(
  LinkRow("library","Arquivos","Abrir a biblioteca deste agente.",()=>{filesPlace="agent:"+agent;return Navigate("Biblioteca");}),
  LinkRow("file","Adicionar uma nota","Importar uma cópia de uma nota de texto para a memória do agente.",async()=>{
   var choose=new OpenFileDialog{Filter="Notas|*.md;*.txt",Title="Escolher uma nota"};
   if(choose.ShowDialog(this)!=true)return;
   if(new FileInfo(choose.FileName).Length>512000){Warn("Selecione uma nota menor ou copie o trecho em Memória.");return;}
   var text=await File.ReadAllTextAsync(choose.FileName);
   await Form("Adicionar à memória",[new("text","Revise o trecho antes de salvar (até 1.800 caracteres)",text[..Math.Min(1800,text.Length)],null,false,true)],async values=>{
    await Workspace("memory",new{agent,operation="save",text=values["text"].ToString(),inclusion="searchable"});
    await OpenAgentSettings("knowledge");
   });
  }),
  LinkRow("brain","Cérebro","Consultar as notas do seu perfil.",()=>Navigate("Second Brain")),
  LinkRow("folder","Pastas","Consultar ou alterar as pastas compartilhadas pelo projeto.",()=>OpenAgentSettings("access")));
 async Task AgentOptionsPage(string section)
 {
  var original=agentDraft;bool Here()=>agentSettingsOpen&&agentDraft==original&&settingsSection==section;
  var provider=AgentProvider;var prefs=AgentOptions();
  var tab=agentSettingsSections.First(t=>t.Id==section);
  var body=Stack();
  void Add(UIElement row)=>body.Children.Add(row);
  switch(section){
   case "intelligence":
    Add(SettingLine("Provedor","Padrão para a conversa deste agente.",SavedChoice("Provedor do agente",[..ShownProviders.Select(k=>(k,ProviderName(k)))],provider,async v=>{
     await ChangeOptions(p=>{p["provider"]=v;p.Remove("alternative");});
     await SaveAgent("model","");ChooseExecutor(ExecutorFor(v));ChooseModel("");RememberComposer();if(Here())await AgentOptionsPage(section);
    },210)));
    Button model=null!;
    async Task SelectModel(string v){await SaveAgent("model",v);ChooseExecutor(ExecutorFor(provider));ChooseModel(v);RememberComposer();if(Here())await AgentOptionsPage(section);}
    model=Button(ModelName(provider,S(SavedAgent,"model")),()=>{
     OpenAiPicker(new AiPick("do agente",false,()=>new(){["provider"]=provider,["model"]=S(SavedAgent,"model")},null,v=>_=Run(()=>SelectModel(v)),Types:true),model);return Task.CompletedTask;});
    Add(SettingLine("Modelo","Usado nos próximos pedidos.",model));
    Add(SettingLine("Esforço de raciocínio","Depende do modelo escolhido.",SavedChoice("Esforço",effortChoices,S(SavedAgent,"effort"),async v=>{await SaveAgent("effort",v);chatEffort=v;},210)));
    Add(OptionField("alternative","Modelo alternativo","ID do modelo do "+ProviderName(provider=="claude"?"codex":"claude")+" ao continuar após o fim da cota. Em branco usa o padrão."));
    break;
   case "skills":
    Add(OptionField("specialty","Especialidade","Ex. Auditoria de acessibilidade"));
    var rootDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".agents","skills");
    var names=Directory.Exists(rootDir)?Directory.EnumerateDirectories(rootDir).Where(path=>File.Exists(Path.Combine(path,"SKILL.md"))).Select(path=>Path.GetFileName(path)).Order().ToArray():[];
    Add(FieldNote("As skills selecionadas são recomendadas ao agente quando o pedido for compatível. A disponibilidade depende do provedor.",8));
    foreach(var skill in names)Add(AgentToggle(skill,"",ContainsId(prefs["skills"],skill),on=>ChangeOptions(p=>SetId(p,"skills",skill,on))));
    if(names.Length==0)Add(Muted("Nenhuma skill instalada neste perfil do Windows."));
    break;
   case "rules":
    Add(ApprovalSettings());
    Add(OptionChoice("web","Pesquisa na internet",[("","Padrão do provedor"),("live","Permitir pesquisa"),("off","Desligada")],"Pesquisa integrada do provedor. Não bloqueia a rede do sistema."));
    Add(OptionToggle("allowPc","Controle do computador","Também exige o acesso geral ao PC no Alvis.",true));
    Add(LinkRow("folder","Pastas","Gerenciar as pastas deste projeto.",()=>OpenAgentSettings("access")));
    break;
   case "alerts":
    Add(AgentToggle("Avisos do agente","Respeita o silêncio e as notificações gerais.",True(SavedAgent,"notify"),on=>SaveAgent("notify",on)));
    foreach(var (id,name) in new[]{("succeeded","Conclusões"),("needs_input","Perguntas"),("failed","Erros")})
     Add(AgentToggle(name,"",!ContainsId(prefs["muted"],id),on=>ChangeOptions(p=>SetId(p,"muted",id,!on))));
    break;
   case "voice":
    Add(OptionChoice("localVoice","Voz da leitura",[("","Padrão do Alvis"),..LocalVoice.Voices]));
    Add(OptionChoice("rate","Velocidade",[("","Padrão do Alvis"),("slow","Mais lenta"),("normal","Normal"),("fast","Rápida"),("faster","Muito rápida")]));
    Add(OptionChoice("language","Idioma das respostas",[("","Automático"),("Português do Brasil","Português"),("English","Inglês"),("Español","Espanhol"),("Français","Francês")]));
    if(CanRead)Add(SettingLine("Prévia","Ouça a voz escolhida.",Button("Ouvir",()=>{Speak("Olá, eu sou "+S(SavedAgent,"name")+". Como posso ajudar?",false,agent);return Task.CompletedTask;})));
    else Add(LinkRow("speaker","Configurar voz local","Baixe o modelo de voz na área do Alvis.",()=>Navigate("Voz")));
    break;
   case "connect":
    var services=await Workspace("connectors");if(!Here())return;
    foreach(var service in Rows(services,"connected")){
     var id=S(service,"id");
     bool allowed=S(service,"state")=="connected" && (service["agents"] is not JsonArray ids||ids.Count==0||ContainsId(ids,agent));
     if(!allowed){Add(SettingLine(S(service,"name"),"Indisponível para este agente.",Muted("Restrito")));continue;}
     Add(AgentToggle(S(service,"name"),"Respeita as permissões gerais do serviço.",!ContainsId(prefs["blocked"],id),on=>ChangeOptions(p=>SetId(p,"blocked",id,!on))));
    }
    if(body.Children.Count==0)Add(Muted("Nenhum serviço conectado."));
    Add(LinkRow("plug","Gerenciar conexões","Abrir as configurações gerais do Alvis.",()=>OpenAppSettings("connectors")));break;
   case "evolve":
    var data=await Workspace("memory",new{agent,query=""});if(!Here())return;
    var learned=Rows(data,"memories").Where(m=>S(m,"origin")=="automatic").ToList();
    Add(SettingLine("Decisões aprendidas","Revise informações que o agente guardou automaticamente.",Label(learned.Count.ToString(),15,true)));
    foreach(var entry in learned)Add(SettingLine(S(entry,"text"),DateLabel(S(entry,"updated"),true),Button("Corrigir",()=>MemoryForm(entry,""))));
    Add(LinkRow("book","Revisar memórias","Fixar, corrigir ou excluir informações.",()=>OpenAgentSettings("knowledge")));
    Add(LinkRow("sparkles","Evoluir","Explorar os próximos passos deste agente.",OpenGrowth));break;
   case "partners":
    Add(Muted("Escolha os agentes para quem você pode preparar uma tarefa aqui. Revise o conteúdo antes de enviar no chat de destino."));
    var others=Rows(catalog,"bots").Where(b=>S(b,"id")!=agent).ToList();
    if(others.Count==0)Add(Muted("Crie outro agente neste perfil para colaborar."));
    foreach(var bot in others){
     string id=S(bot,"id");
     Add(AgentToggle(S(bot,"name"),S(bot,"project_name"),ContainsId(prefs["partners"],id),async on=>{
      await ChangeOptions(p=>SetId(p,"partners",id,on));if(Here())await AgentOptionsPage(section);
     }));
     if(ContainsId(prefs["partners"],id))Add(Button("Delegar a "+S(bot,"name"),()=>DelegateDraft(bot)));
    }
    break;
   case "advanced":Add(AdvancedAgent());break;
  }
  if(Here())ShowSettingsContent(tab.Name,"",body,null);
 }

 async Task DelegateDraft(JsonNode target)
 {
  var name=S(SavedAgent,"name");
  await Form("Delegar a "+S(target,"name"),[new("task","Pedido ou informação a compartilhar","",null,false,true)],async input=>{
   string task=input["task"].ToString()!.Trim();if(task=="")return;
   if(!LeaveAgentSettings())return;
   await OpenAgent(target);
   if(agent!=S(target,"id")||prompt==null)return;
   prompt.Text+=(prompt.Text==""?"":"\n\n")+"Encaminhado por "+name+"\n"+task;
   prompt.CaretIndex=prompt.Text.Length;prompt.Focus();
  },"Preparar no chat","Só o texto escolhido vai para o rascunho. As conversas e memórias ficam privadas.");
 }

 FrameworkElement AdvancedAgent()
 {
  var copy=new CheckBox{Style=SwitchStyle};AutomationProperties.SetName(copy,"Copiar memórias");
  return Stack(SettingLine("Copiar memórias","Inclui as memórias salvas ao duplicar. As conversas ficam no original.",copy),
   SettingLine("Duplicar agente","Cria uma cópia neste projeto com o mesmo pet e preferências.",Button("Duplicar",()=>DuplicateAgent(AgentBot(),copy.IsChecked==true))),
   SettingLine("Exportar configurações","Inclui instruções e preferências. Revise antes de compartilhar.",Button("Exportar JSON",async()=>{
    var save=new SaveFileDialog{Filter="JSON|*.json",FileName="agente.json"};
    if(save.ShowDialog(this)!=true)return;
    var publicOptions=AgentOptions();publicOptions.Remove("approval");publicOptions.Remove("partners");publicOptions.Remove("blocked");
    var output=new JsonObject{["preferences"]=publicOptions,["pet"]=PetSettings(LookFor(agent))};
    foreach(var key in new[]{"name","provider","instructions","model","default_mode","effort","notify"})output[key]=SavedAgent[key]?.DeepClone();
    await File.WriteAllTextAsync(save.FileName,output.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
   })),
   SettingLine("Restaurar padrões","Limpa as instruções e as preferências do agente. Preserva nome, pet, conversas e memórias.",Button("Restaurar",async()=>{
    if(InApp.Show(this,"Restaurar as configurações? Voltam a valer os acessos gerais do Alvis e o modo somente leitura.","Restaurar padrões",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    var done=await Workspace("edit-agent",new{agent,revision=int.Parse(S(SavedAgent,"revision")),name=S(SavedAgent,"name"),default_mode="read-only",notify=true,model="",effort="",instructions="",preferences=new JsonObject()});
    agentDraft=new(done["profile"]!.DeepClone());projectData=await Workspace("project");catalog=await Workspace("projects");
    if(write!=null)write.IsChecked=false;ChooseExecutor(agent);chatEffort="";RememberComposer();await OpenAgentSettings();
   })),
   SettingLine("Excluir agente","Move o agente para a Lixeira. Os arquivos do projeto são preservados.",Button("Excluir",async()=>{
    if(InApp.Show(this,"Mover este agente para a Lixeira?","Excluir agente",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
    var bot=AgentBot();if(LeaveAgentSettings())await DeleteAgent(bot);
   })));
 }

 Action? cancelAgentPreview;
 void EndAgentPreview(){var cancel=cancelAgentPreview;cancelAgentPreview=null;cancel?.Invoke();}
 FrameworkElement PreviewControls()
 {
  var question=new TextBox{MaxLength=3000,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=56,MaxHeight=125,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  AutomationProperties.SetName(question,"Mensagem de teste");
  var answer=ReadableText("");answer.Visibility=Visibility.Collapsed;
  Button go=null!;var stop=Button("Parar",()=>{EndAgentPreview();return Task.CompletedTask;});stop.Visibility=Visibility.Collapsed;
  go=Button("Testar agente",()=>{
   if(question.Text.Trim()==""||cancelAgentPreview!=null){question.Focus();return Task.CompletedTask;}
   var owner=agent;var folder=project;var space=workspace;var request=Guid.NewGuid().ToString("N");
   string text=question.Text,instructions=agentDraft!.Instructions;bool cancelled=false;
   Task<JsonNode> Send(string op)=>Workspace("test-agent",new{agent=owner,project=folder,workspace=space,op,request,prompt=text,instructions});
   async Task Stop(){try{await Send("stop");}catch(Exception e)when(Expected(e)){}}
   cancelAgentPreview=()=>{cancelled=true;_=Stop();};
   go.IsEnabled=false;stop.Visibility=answer.Visibility=Visibility.Visible;answer.Text="Preparando resposta…";
   async Task Follow(){
    try{
     var result=await Send("start");
     if(cancelled){await Stop();return;}
     while(!cancelled&&S(result,"state")=="running"){await Task.Delay(850);if(!cancelled)result=await Send("read");}
     answer.Text=S(result,"text") is {Length:>0} words?words:"O teste terminou sem resposta.";
    }catch(Exception e)when(Expected(e)){answer.Text=e.Message;}
    finally{
     if(cancelled)answer.Text="Teste interrompido.";else cancelAgentPreview=null;
     go.IsEnabled=true;stop.Visibility=Visibility.Collapsed;
    }
   }
   _=Follow();return Task.CompletedTask;
  });
  return Section("Testar agente","Usa a cota do provedor em modo de leitura, sem alterar a conversa ou as memórias.",Stack(question,Row(go,stop),answer));
 }
}
