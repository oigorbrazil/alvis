using System.Text.Json.Nodes;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Alvis.Native;
// Who answers the next message of a chat. Another provider answers with the instructions and the memory of the same agent.
public partial class MainWindow
{
 string chatExecutor="",chatModel="",chatEffort="",chatSpeed="";AiPick? chatPick;
 JsonNode? ProfileOf(string id)=>Rows(projectData,"profiles").FirstOrDefault(p=>S(p,"id")==id);
 // A provider that was never used here has no profile yet: its name goes in the request and the service makes one.
 string ExecutorFor(string provider)=>S(ProfileOf(agent),"provider")==provider?agent:S(Rows(projectData,"profiles").FirstOrDefault(p=>True(p,"execution_only")&&S(p,"provider")==provider),"id") is {Length:>0} plain?plain:provider;
 string ChatProvider=>ProfileOf(chatExecutor) is {} profile?S(profile,"provider"):providerKeys.Contains(chatExecutor)?chatExecutor:S(ProfileOf(agent),"provider");
 string ChatExecutor()=>ProfileOf(chatExecutor) is null?ExecutorFor(ChatProvider):chatExecutor;
 JsonNode? OtherAgent=>chatExecutor!=agent&&ProfileOf(chatExecutor) is {} profile&&!True(profile,"execution_only")?profile:null;
 void ChooseExecutor(string id){
   chatExecutor=id;var choice=S(ProfileOf(id),"model");
   if(!VoiceChat && OtherAgent==null && S(ProfileOf(agent),"preferences") is {Length:>0} raw &&
      S(JsonNode.Parse(raw),"provider") is "codex" or "claude" or "agy"){
    var prefs=JsonNode.Parse(raw);
    choice=S(prefs,"provider")==ChatProvider?S(ProfileOf(agent),"model"):S(prefs,"alternative");
   }
   ChooseModel(choice);UpdateQuotaButton();
  }
 void ChooseModel(string id){chatModel=id.Trim();PaintPanel();}
 void ChatChoices()
 {
  chatPick=new("do próximo pedido",true,()=>new(){["provider"]=ChatProvider,["model"]=chatModel,["agent"]=S(OtherAgent,"name"),["effort"]=chatEffort,["speed"]=chatSpeed},
   provider=>{if(ChatProvider!=provider||OtherAgent is not null)ChooseExecutor(ExecutorFor(provider));},ChooseModel,effort=>{chatEffort=effort;paintComposer?.Invoke();},speed=>{chatSpeed=speed;paintComposer?.Invoke();},
   ()=>Rows(projectData,"profiles").Where(p=>!True(p,"execution_only")&&!True(p,"voice")&&S(p,"id")!=agent).Select(p=>(p,S(p,"id")==chatExecutor,(Action)(()=>ChooseExecutor(S(p,"id"))))),true);
 }
 // Under the message: the folder, this computer, the branch and the permission on the left; the model and the context on the right.
 Action? paintComposer;int composerCompact;DockPanel? composerBar; // 1 leaves the permission as an icon, 2 also the folder, the computer and the branch
 double composerWidth=double.PositiveInfinity;void FitComposer(double width){if(composerWidth==width)return;composerWidth=width;paintComposer?.Invoke();}
 // Measured from what was just painted: the buttons themselves are only measured again on the next layout.
 static double LineWidth(Panel line)=>line.Children.OfType<Button>().Where(b=>b.Visibility==Visibility.Visible).Sum(b=>{
  var inside=(FrameworkElement)b.Content;if(inside is Panel parts)foreach(UIElement part in parts.Children)part.InvalidateMeasure();inside.InvalidateMeasure();inside.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
  return inside.DesiredSize.Width+b.Padding.Left+b.Padding.Right+b.BorderThickness.Left+b.BorderThickness.Right+b.Margin.Left+b.Margin.Right;});
 UIElement ComposerBar()
 {
  Button Chip(string name,Action<Button> open)
  {
   Button chip=null!;chip=Plain(new TextBlock(),name,()=>{open(chip);return Task.CompletedTask;});
   chip.Padding=new Thickness(8,5,8,5);chip.VerticalAlignment=VerticalAlignment.Center;chip.HorizontalAlignment=HorizontalAlignment.Left;Corner.SetRadius(chip,new CornerRadius(8));return chip;
  }
  void Paint(Button chip,string icon,string words,string tip)
  {
   var row=Across(Symbol(icon,14));if(composerCompact<2){var text=OneLine(Label(words,13));text.Margin=new Thickness(7,0,0,0);text.MaxWidth=150;row.Children.Add(text);}
   chip.Content=row;chip.ToolTip=tip;AutomationProperties.SetHelpText(chip,words);
  }
  var bar=new DockPanel{LastChildFill=false,Margin=new Thickness(4,6,2,0),MinHeight=28};
  void Put(UIElement part,Dock side){DockPanel.SetDock(part,side);bar.Children.Add(part);}
  var parts=new List<Action>();var arrow=send!;parts.Add(()=>PaintSend(arrow,agent)); // an agent may change colour when another one arrives
  var context=Chip("Contexto da conversa",OpenContext);Put(context,Dock.Right);
  parts.Add(()=>{
   bool fresh=reset!.IsChecked==true;var meter=ContextMeter(fresh?0:contextShare,contextShare>=.95?Tone("Danger"):contextShare>=.8?Tone("Warn"):AgentMark(agent));var note=OneLine(Label("Contexto novo",13));note.Foreground=Tone("Accent");note.Margin=new Thickness(0,0,7,0);
   context.Content=fresh&&composerCompact<2?Across(note,meter):meter;var said=fresh?"Contexto novo":contextUsed==""?"Sem medição":contextUsed=="resumindo…"?contextUsed:contextUsed+" usado";
   context.ToolTip=fresh?"O próximo pedido começa uma sessão nova, com o resumo da conversa.":"Contexto: "+said.ToLowerInvariant();AutomationProperties.SetHelpText(context,said);});
  if(!VoiceChat){
   ChatChoices();var ai=AiPicker(chatPick!);Put(ai.View,Dock.Right);parts.Add(ai.Paint);
   var folder=Chip("Pasta da conversa",b=>DropMenu(FolderMenu(),b,PlacementMode.Top));Put(folder,Dock.Left);parts.Add(()=>Paint(folder,"folder",S(ChatFolder,"label"),"Pasta: "+S(ChatFolder,"path")));
   var here=Chip("Onde a conversa roda",b=>DropMenu(PlaceMenu(),b,PlacementMode.Top));Put(here,Dock.Left);parts.Add(()=>Paint(here,"laptop","Local","Roda neste computador"));
   var branch=Chip("Branch da pasta",b=>DropMenu(BranchMenu(),b,PlacementMode.Top));Put(branch,Dock.Left);parts.Add(()=>{var git=GitOf(S(ChatFolder,"path"));branch.Visibility=git is null?Visibility.Collapsed:Visibility.Visible;if(git is not null)Paint(branch,"branch",git.Branch,"Branch: "+git.Branch);});
   var edits=Chip("Permissões do agente",button=>{_=Run(()=>OpenAgentSettings("rules"));});Put(edits,Dock.Left);
   parts.Add(()=>{
    var label=ApprovalName(OtherAgent is null?ChatProvider:"");
    Paint(edits,"shield",label,label+" · Abrir permissões do agente");
    if(composerCompact>0&&edits.Content is StackPanel row&&row.Children.Count>1)row.Children[1].Visibility=Visibility.Collapsed;
   });
  }
  // Words give way to icons only when they do not fit.
  paintComposer=()=>{for(composerCompact=0;;composerCompact++){foreach(var part in parts)part();if(composerCompact==2||LineWidth(bar)<=composerWidth)break;}bar.InvalidateMeasure();};paintComposer();composerBar=bar;return bar;
 }
 MenuItem AddItem(ItemsControl into,string name,string icon,Func<Task>? action=null)
 {
  var item=new MenuItem{Header=icon==""?name:Across(Symbol(icon,15),new TextBlock{Text=name,Margin=new Thickness(10,0,0,0)})};AutomationProperties.SetName(item,name);
  if(action is not null)item.Click+=async(_,e)=>{if(ReferenceEquals(e.OriginalSource,item))await Run(action);};into.Items.Add(item);return item;
 }
 JsonNode? ChatFolder=>Rows(projectData,"folders").FirstOrDefault(f=>S(f,"id")==(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString());
 static Task Start(string file,string words="",string place=""){System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file,words){UseShellExecute=true,WorkingDirectory=place})?.Dispose();return Task.CompletedTask;}
 string FolderHere(){string path=S(ChatFolder,"path");return Directory.Exists(path)?path:throw new IOException("A pasta não está mais neste computador.");}
 ContextMenu FolderMenu()
 {
  var menu=new ContextMenu{MinWidth=212};
  AddItem(menu,"Mostrar no Explorer","",()=>Start(FolderHere()));
  if(GitOf(S(ChatFolder,"path"))?.GitHub is {Length:>0} address)AddItem(menu,"Abrir repositório no GitHub","",()=>Start(address));
  menu.Items.Add(new Separator());
  AddItem(menu,"Copiar caminho","",()=>{Clipboard.SetText(FolderHere());Told("Caminho copiado.");return Task.CompletedTask;});
  AddItem(menu,"Alterar pasta…","",async()=>{if(PickFolder("Escolher a pasta da conversa") is {} path)await TalkIn(await KnownFolder(path));}).ToolTip=chat==""?"Escolher onde esta conversa vai trabalhar.":"A pasta de uma conversa não muda: abre uma conversa nova na pasta escolhida.";
  AddItem(menu,"Adicionar pasta…","",async()=>{if(PickFolder("Adicionar uma pasta ao agente") is not {} path)return;await KnownFolder(path);Told("Pasta adicionada. Ela aparece em Nova conversa em.");if(chat==""){var now=S(ChatFolder,"id");RememberComposer();await ChatScreen();SelectFolder(now);}});
  menu.Items.Add(new Separator());
  AddItem(menu,"Abrir no terminal","",()=>{try{return Start("wt.exe",$"-d \"{FolderHere()}\"");}catch(System.ComponentModel.Win32Exception){return Start("powershell.exe","-NoLogo",FolderHere());}});
  return menu;
 }
 ContextMenu PlaceMenu()
 {
  var menu=new ContextMenu{MinWidth=200};
  AddItem(menu,"Dispositivos","devices",()=>Navigate("Computadores")).ToolTip="Veja a tela do celular ou acesse outro computador.";
  AddItem(menu,"Nova conversa","plus",async()=>{await NewAgentChat();prompt?.Focus();});
  var other=AddItem(menu,"Nova conversa em","box");
  foreach(var folder in Rows(projectData,"folders")){string id=S(folder,"id");AddItem(other,S(folder,"label"),"folder",()=>TalkIn(id)).ToolTip=S(folder,"path");}
  other.Items.Add(new Separator());AddItem(other,"Outra pasta…","plus",async()=>{if(PickFolder("Escolher a pasta da conversa") is {} path)await TalkIn(await KnownFolder(path));});
  return menu;
 }
 ContextMenu BranchMenu()
 {
  var menu=new ContextMenu{MinWidth=200};var git=GitOf(S(ChatFolder,"path"));if(git is null)return menu;
  AddItem(menu,"Ver as diferenças","file",()=>ReviewChanges());AddItem(menu,"Copiar nome da branch","copy",()=>{Clipboard.SetText(git.Branch);Told("Nome da branch copiado.");return Task.CompletedTask;});
  if(git.GitHub!="")AddItem(menu,"Abrir repositório no GitHub","branch",()=>Start(git.GitHub));return menu;
 }
 string? PickFolder(string title)
 {
  var path=S(ChatFolder,"path");var picker=new Microsoft.Win32.OpenFolderDialog{Title=title};if(Directory.Exists(path))picker.InitialDirectory=path;return picker.ShowDialog(this)==true?picker.FolderName:null;
 }
 // The folder among the ones of this agent, added first when it is new.
 async Task<string> KnownFolder(string path)
 {
  static string Plain(string one)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(one));
  string Found()=>S(Rows(projectData,"folders").FirstOrDefault(f=>string.Equals(Plain(S(f,"path")),Plain(path),StringComparison.OrdinalIgnoreCase)),"id");
  if(Found()==""){await Workspace("add-folder",new{path});projectData=await Workspace("project");}return Found();
 }
 void SelectFolder(string id)=>folderPicker!.SelectedItem=folderPicker.Items.Cast<ComboBoxItem>().FirstOrDefault(f=>f.Tag?.ToString()==id)??folderPicker.SelectedItem;
 // A conversation keeps its folder, because the session of the provider lives in it: another folder is another conversation.
 async Task TalkIn(string folder)
 {
  if(chat!="")await NewAgentChat();else if(folderPicker!.Items.Cast<ComboBoxItem>().All(f=>f.Tag?.ToString()!=folder)){RememberComposer();await ChatScreen();}
  SelectFolder(folder);prompt?.Focus();
 }

 sealed record GitPlace(string Branch,string GitHub);
 // Read from the files of Git, without waiting for a program each time the line is painted.
 static GitPlace? GitOf(string path)
 {
  try{
   for(var folder=path==""?null:new DirectoryInfo(path);folder is not null;folder=folder.Parent){
    var git=Path.Combine(folder.FullName,".git");if(File.Exists(git))git=Path.GetFullPath(File.ReadAllText(git).Replace("gitdir:","").Trim(),folder.FullName);else if(!Directory.Exists(git))continue;
    var head=File.ReadAllText(Path.Combine(git,"HEAD")).Trim();var branch=head.StartsWith("ref: refs/heads/")?head[16..]:head[..Math.Min(7,head.Length)];
    var shared=Path.Combine(git,"commondir");var home=File.Exists(shared)?Path.GetFullPath(File.ReadAllText(shared).Trim(),git):git;var config=Path.Combine(home,"config");
    var origin=File.Exists(config)?Regex.Match(File.ReadAllText(config),@"\[remote ""origin""\][^\[]*?url\s*=\s*(?:https://(?:[^@/\s]+@)?|(?:ssh://)?git@)github\.com[:/]([\w.-]+/[\w.-]+?)(?:\.git)?/?\s*(?:\n|$)"):Match.Empty;
    return new(branch,origin.Success?"https://github.com/"+origin.Groups[1].Value:"");
   }
  }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){}
  return null;
 }
}
