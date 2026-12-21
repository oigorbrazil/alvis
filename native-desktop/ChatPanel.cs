using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Alvis.Native;
// Beside the messages: where the conversation works, how full its context is and what it produced.
public partial class MainWindow
{
 const double PanelWidth=304,PanelRoom=984;
 const int PanelShort=3,PanelFiles=5;
 StackPanel? panelBody;Button? panelButton;JsonNode? panelData;
 string panelKey="";bool panelBusy,panelAgain,panelFailed,panelAllFiles,panelAllChanges;DateTime nextPanel;
 void Remember(string key,JsonNode? value)
 {
  if(Smoke){behavior[key]=value;return;}
  try{SaveBehavior(key,value);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
 HashSet<string> PanelClosed()=>[..(behavior["panelClosed"] is null?"Ferramentas":S(behavior,"panelClosed")).Split(',',StringSplitOptions.RemoveEmptyEntries)];

 async Task ToggleChatPanel()
 {
  if(panelBody is not null){Remember("chatPanel",false);HideChatPanel();if(Deck is {Hidden:false} group)ShowSplit(group);return;}
  if(agentSettingsOpen){if(!LeaveAgentSettings())return;settingsDetail=null;}
  Remember("chatPanel",true);ShowChatPanel();await RefreshPanel();
 }
 void ShowChatPanel(bool evolve=false)
 {
  growthOpen=evolve;growthData=null;growthSaved=false;growthGroup=0;
  panelBody=new(){Margin=new Thickness(10,8,10,18)};
  var scroll=new ScrollViewer{Content=panelBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};AutomationProperties.SetName(scroll,"Painel da conversa");
  var surface=new DockPanel();
  if(!VoiceChat){var tabs=ChatPanelTabs();DockPanel.SetDock(tabs,Dock.Top);surface.Children.Add(tabs);}
  surface.Children.Add(scroll);
  chatGrid!.ColumnDefinitions[3].Width=new GridLength(0);contextPane!.Content=new Border{Child=surface,Background=Tone("Pane"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1,0,0,0)};
  contextOpen=true;ArrangeChat();PaintPanelButton();if(!growthOpen)PaintPanel();
 }
 void HideChatPanel(){growthOpen=false;growthData=null;panelBody=null;contextPane!.Content=null;contextOpen=false;ArrangeChat();PaintPanelButton();}
 // A choice made before comes back by itself only where the list and the conversation still fit.
 void RestoreChatPanel(){if(!Prefers("chatPanel")||page.ActualWidth<PanelRoom)return;ShowChatPanel();_=RefreshPanel();}
 void PaintPanelButton()
 {
  PaintSplit();if(panelButton is null)return;bool on=panelBody is not null;
  panelButton.Background=on?Tone("Selection"):Brushes.Transparent;panelButton.Content=Symbol("list",18,Tone(on?"Ink":"Muted"));AutomationProperties.SetItemStatus(panelButton,on?"Aberto":"");
 }

 // The measure, the files and Git change with each answer. Between answers the panel looks again from time to time.
 void FollowPanel(List<JsonNode> turns)
 {
  var last=turns.LastOrDefault();var source=chat+S(last,"id")+S(last,"state");
  bool changed=growthKey!=source;growthKey=source;
  if(panelBody is null)return;
  if(growthOpen){if(changed)_=RefreshGrowth();return;}
  var key=source+last?["contextUsage"]?.ToJsonString();
  if(key==panelKey&&!(Watching&&DateTime.UtcNow>=nextPanel))return;panelKey=key;_=RefreshPanel();
 }
 async Task RefreshPanel()
 {
  if(panelBody is null||growthOpen)return;if(panelBusy){panelAgain=true;return;}
  panelBusy=true;var epoch=generation;var selected=chat;
  try{
   var data=await api.Call("/api/agent-workspace",new{action="panel",project,agent,chat=selected,folder=selected==""?(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"":""},retryRead:true);
   if(epoch==generation&&chat==selected){bool same=!panelFailed&&panelData?.ToJsonString()==data.ToJsonString();panelFailed=false;panelData=data;if(contextData is not null)contextData["context"]=data["context"]?.DeepClone();if(!same)PaintPanel();}
  }catch(Exception e)when(e is IOException or InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException){if(epoch==generation&&panelData is null){panelFailed=true;PaintPanel();}}
  finally{panelBusy=false;nextPanel=DateTime.UtcNow.AddSeconds(activeRequest==""?45:10);}
  if(panelAgain){panelAgain=false;await RefreshPanel();}
 }

 void PaintPanel()
 {
  paintComposer?.Invoke();if(panelBody is null||growthOpen)return;var body=panelBody;
  var focused=body.IsKeyboardFocusWithin&&Keyboard.FocusedElement is Button from?AutomationProperties.GetName(from):"";
  body.Children.Clear();
  if(panelData is null){
   var note=PanelNote(panelFailed?"Não foi possível ler esta conversa agora.":"Lendo a conversa…");note.Margin=new Thickness(8,8,8,10);body.Children.Add(note);
   if(panelFailed){var again=ActionButton("Tentar de novo","refresh",RefreshPanel);again.Margin=new Thickness(8,0,0,0);body.Children.Add(again);}return;
  }
  PanelPlace();PanelContext();PanelQuota();PanelTools();PanelMade();PanelChanges();
  if(focused!="")_=Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{if(panelBody==body)Descendants<Button>(body).FirstOrDefault(b=>AutomationProperties.GetName(b)==focused)?.Focus();});
 }
 // A title opens and closes its section. Closed, it still tells the essential. Alt does the same to all of them.
 void PanelSection(string name,string summary,StackPanel content)
 {
  var closed=PanelClosed();bool open=!closed.Contains(name);
  var title=Label(name,13,true);var arrow=Symbol(open?"chevron-down":"chevron",11);arrow.Margin=new Thickness(6,1,0,0);var brief=OneLine(Muted(open?"":summary,12));brief.Margin=new Thickness(12,0,0,0);brief.HorizontalAlignment=HorizontalAlignment.Right;
  var line=new DockPanel();DockPanel.SetDock(title,Dock.Left);DockPanel.SetDock(arrow,Dock.Left);line.Children.Add(title);line.Children.Add(arrow);line.Children.Add(brief);
  var head=new Button{Content=line,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(8,7,8,7),Margin=new Thickness(0),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip=open?"Recolher · Alt para todas":"Mostrar · Alt para todas"};
  AutomationProperties.SetName(head,"Seção "+name);AutomationProperties.SetHelpText(head,open?"Aberta":"Recolhida. "+summary);
  void Reveal()=>arrow.Opacity=!open||head.IsMouseOver||head.IsKeyboardFocused?1:0;head.MouseEnter+=(_,_)=>Reveal();head.MouseLeave+=(_,_)=>Reveal();head.IsKeyboardFocusedChanged+=(_,_)=>Reveal();Reveal();
  head.Click+=(_,_)=>{
   string[] names=Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)?[..Descendants<Button>(panelBody!).Select(AutomationProperties.GetName).Where(n=>n.StartsWith("Seção ")).Select(n=>n[6..])]:[name];
   foreach(var one in names)if(open)closed.Add(one);else closed.Remove(one);
   Remember("panelClosed",string.Join(",",closed));PaintPanel();
  };
  var section=Stack(head);if(open){content.Margin=new Thickness(0,0,0,6);section.Children.Add(content);}section.Margin=new Thickness(0,0,0,6);panelBody!.Children.Add(section);
 }
 static TextBlock PanelNote(string text){var note=Muted(text,12);note.Margin=new Thickness(8,2,8,6);return note;}
 FrameworkElement PanelRow(UIElement mark,string text,string state,string tip="",Func<Task>? open=null,string name="")
 {
  var line=new DockPanel();((FrameworkElement)mark).Margin=new Thickness(0,0,9,0);DockPanel.SetDock(mark,Dock.Left);line.Children.Add(mark);
  var about=OneLine(Muted(state,12));about.Margin=new Thickness(10,0,0,0);about.MaxWidth=130;DockPanel.SetDock(about,Dock.Right);line.Children.Add(about);line.Children.Add(OneLine(Label(text,13)));
  FrameworkElement row;
  if(open is null)row=new Border{Child=line,Background=Brushes.Transparent,Padding=new Thickness(8,6,8,6)};
  else{var button=Plain(line,name==""?text:name,open);button.Padding=new Thickness(8,6,8,6);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;AutomationProperties.SetHelpText(button,state);row=button;}
  if(tip!="")row.ToolTip=tip;return row;
 }
 Button PanelMore(int hidden,string what,Action open)
 {
  var more=Plain(Muted($"Mostrar mais {hidden}",12),$"Mostrar mais {hidden} {what}",()=>{open();PaintPanel();return Task.CompletedTask;});more.Padding=new Thickness(8,5,8,5);more.HorizontalContentAlignment=HorizontalAlignment.Left;return more;
 }

 void PanelPlace()
 {
  var content=new StackPanel();var name=SelectedQuotaProvider();var folder=panelData!["folder"];var branch=S(panelData["changes"],"branch");bool own=True(panelData,"personal");
  content.Children.Add(PanelRow(Symbol(ProviderIcon(name),18),ProviderName(name),chatModel==""?"Modelo padrão":ModelName(name,chatModel),"Quem responde ao próximo pedido. Troque abaixo do campo de mensagem."));
  content.Children.Add(PanelRow(Symbol("folder",18),own?"Pasta do agente":S(folder,"label"),"",S(folder,"path"),()=>{
   var path=S(folder,"path");if(!Directory.Exists(path))throw new IOException("A pasta não está mais neste computador.");System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true})?.Dispose();return Task.CompletedTask;},"Abrir a pasta da conversa"));
  if(branch!="")content.Children.Add(PanelRow(Symbol("branch",18),branch,"Branch",branch));
  if(!VoiceChat)content.Children.Add(PanelRow(Symbol("shield",18),ApprovalName(ChatProvider),"","Permissões do agente",()=>OpenAgentSettings("rules"),"Ajustar aprovações"));
  if(!VoiceChat){
   content.Children.Add(PanelRow(Symbol("bot",18),"Instruções",True(panelData,"instructions")?"Definidas":"Nenhuma","Como este agente deve trabalhar",()=>OpenAgentSettings("instructions"),"Instruções do agente"));
   int kept=Whole(panelData,"memories");content.Children.Add(PanelRow(Symbol("book",18),"Memórias",kept==0?"Nenhuma":kept.ToString(),"O que este agente guarda entre conversas",()=>OpenAgentSettings("knowledge"),"Memórias do agente"));
  }
  PanelSection("Ambiente",own?"Pasta do agente":S(folder,"label"),content);
 }

 static string Tokens(double count)
 {
  var local=CultureInfo.GetCultureInfo("pt-BR");return count<1000?count.ToString("0",local):count<999_950?(count/1000).ToString("0.#",local)+" mil":(count/1_000_000).ToString("0.##",local)+" mi";
 }
 void PanelContext(){var content=new StackPanel();var summary=ContextBody(content,panelData!["context"],false);PanelSection("Contexto",summary,content);}

 void PanelQuota()
 {
  var name=SelectedQuotaProvider();var entry=agentQuota?["providers"]?[name];var windows=Rows(entry,"windows").Where(w=>w["remainingPercent"] is not null).ToList();if(windows.Count==0)return;
  var content=new StackPanel();
  foreach(var window in windows){
   double left=Number(window,"remainingPercent");var value=Muted(Percent(window["remainingPercent"])+" restante",12);var line=new DockPanel();DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);line.Children.Add(Label(S(window,"label"),13));
   var meter=new ProgressBar{Maximum=100,Value=left,Height=4,Margin=new Thickness(0,7,0,2),Foreground=Tone(left<=5?"Danger":left<=20?"Warn":"Primary"),Background=Tone("Edge"),Focusable=false};
   var row=Plain(Stack(line,meter),"Cota de "+S(window,"label"),()=>OpenAgentSettings("usage",quotaProvider:name));row.Padding=new Thickness(8,6,8,6);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;AutomationProperties.SetHelpText(row,value.Text);
   if(S(window,"resetsAt")!="")row.ToolTip="Renova em "+DateLabel(S(window,"resetsAt"),true);content.Children.Add(row);
  }
  PanelSection("Uso do "+ProviderName(name),Percent(entry!["remainingPercent"])+" restante",content);
 }
 void PanelTools()
 {
  var content=new StackPanel();
  foreach(var (icon,text,tip) in new[]{("clock","Histórico","O agente pesquisa e lê as conversas anteriores dele."),("book","Memória","O agente busca e guarda decisões. O que você fixou só muda por você."),("chat","Perguntas no chat","O agente pergunta e espera a sua resposta aqui.")})content.Children.Add(PanelRow(Symbol(icon,18),text,"Disponível",tip));
  content.Children.Add(PanelRow(Symbol("plug",18),"Conectores","","Abre em Configurações",()=>OpenAppSettings("connectors")));
  PanelSection("Ferramentas","3",content);
 }
 void PanelMade()
 {
  var content=new StackPanel();var files=Rows(panelData,"files").ToList();var shown=panelAllFiles?files:files.Take(PanelShort).ToList();
  foreach(var file in shown){
   var one=new JsonObject{["full"]=S(file,"path"),["name"]=S(file,"name"),["kind"]=S(file,"kind"),["size"]=file["size"]?.DeepClone(),["modified"]=file["modified"]?.DeepClone()};
   content.Children.Add(PanelRow(FileMark(file,24),S(file,"name"),ChangedText(file),S(file,"path"),()=>{OpenFile(one);return Task.CompletedTask;},"Abrir "+S(file,"name")));
  }
  if(files.Count==0)content.Children.Add(PanelNote("Os arquivos criados nesta conversa aparecem aqui."));else if(shown.Count<files.Count)content.Children.Add(PanelMore(files.Count-shown.Count,"arquivos",()=>panelAllFiles=true));
  PanelSection("Saídas",files.Count==0?"Nenhuma":files.Count.ToString(),content);
 }
 // Git tells about the whole folder: other conversations and programs also work there.
 void PanelChanges()
 {
  var changes=panelData!["changes"];if(changes is null)return;
  var content=new StackPanel();var files=Rows(changes,"files").ToList();int total=Whole(changes,"total");var shown=panelAllChanges?files:files.Take(PanelFiles).ToList();var root=S(panelData["folder"],"path");
  foreach(var file in shown){
   string path=S(file,"path"),name=path.TrimEnd('/').Split('/')[^1],state=S(file,"state");bool counted=file["added"] is not null;
   var line=new DockPanel();var marks=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(10,0,0,0)};DockPanel.SetDock(marks,Dock.Right);line.Children.Add(marks);
   void Mark(string text,string tone){var mark=Label(text,12);mark.Foreground=Tone(tone);mark.Margin=new Thickness(marks.Children.Count==0?0:6,0,0,0);marks.Children.Add(mark);}
   if(state is "new" or "removed")Mark(state=="new"?"Novo":"Excluído","Muted");if(counted&&Whole(file,"added")>0)Mark("+"+Whole(file,"added"),"Good");if(counted&&Whole(file,"removed")>0)Mark("−"+Whole(file,"removed"),"Danger");
   line.Children.Add(OneLine(Label(name,13)));
   var row=Plain(line,"Ver "+path,()=>state=="new"?OpenChanged(file,root):ReviewChanges(path));row.Padding=new Thickness(8,6,8,6);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.ToolTip=path;AutomationProperties.SetHelpText(row,string.Join(" ",marks.Children.OfType<TextBlock>().Select(t=>t.Text)));content.Children.Add(row);
  }
  if(shown.Count<files.Count)content.Children.Add(PanelMore(files.Count-shown.Count,"alterações",()=>panelAllChanges=true));
  else if(total>files.Count)content.Children.Add(PanelNote($"E mais {total-files.Count} na pasta."));
  if(total==0)content.Children.Add(PanelNote("Nenhum arquivo alterado na pasta."));
  else{var all=ActionButton("Ver as diferenças","file",()=>ReviewChanges());all.Margin=new Thickness(8,4,8,6);all.FontSize=12.5;content.Children.Add(all);}
  PanelSection("Alterações",total==0?"Nenhuma":total.ToString(),content);
 }
 Task OpenChanged(JsonNode file,string root)
 {
  var full=new FileInfo(Path.Combine(root,S(file,"path").Replace('/',Path.DirectorySeparatorChar)));if(!full.Exists)throw new IOException("O arquivo não está mais nesta pasta.");
  OpenFile(new JsonObject{["full"]=full.FullName,["name"]=full.Name,["kind"]=S(file,"kind"),["size"]=full.Length,["modified"]=new DateTimeOffset(full.LastWriteTimeUtc).ToUnixTimeMilliseconds()/1000.0});return Task.CompletedTask;
 }
}
