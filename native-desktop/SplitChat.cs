using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;

public partial class MainWindow
{
 sealed class SplitChat(string space,string project,string agent,int number)
 {
  public readonly string Space=space, Project=project, Owner=agent, Token=Guid.NewGuid().ToString("N");
  public readonly int Number=number;
  public readonly StackPanel Thread=new(){MaxWidth=732,Margin=new Thickness(22,18,22,8)};
  public readonly ScrollViewer Scroll=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  public readonly TextBox Draft=new(){AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=32,MaxHeight=156,MaxLength=16000,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  public readonly Border Surface=new();
  public readonly TextBlock Info=Muted("",12),Title=OneLine(Label("Nova conversa",14,true));
  public Action? PaintApproval;
  public readonly List<JsonNode> Files=[];
  public readonly Dictionary<string,ImageSource> Pictures=[];
  public readonly WrapPanel Chips=new();
  public readonly List<SplitRequest> Pending=[];
  public readonly StackPanel Queue=new();
  public Button Send=null!,Stop=null!;
  public Task Work=Task.CompletedTask;
  public bool Cancel,Closing,Started;
  public string Reply="",Hint="",Provider="",Model="",Effort="",Speed="";
  public JsonObject Call(string op)=>new(){["op"]=op,["workspace"]=Space,["project"]=Project,
   ["agent"]=Owner,["token"]=Token,["request"]=Guid.NewGuid().ToString("N"),["pid"]=Environment.ProcessId};
 }
 sealed record SplitRequest(JsonObject Command,List<JsonNode> Files);

 void RefreshSplitChips(SplitChat side)=>FillAttachmentChips(side.Chips,side.Files,side.Pictures,()=>RefreshSplitChips(side));
 async Task AttachSplit(SplitChat side,IReadOnlyList<string> paths)
 {
  CheckFiles(paths,side.Files.Count);
  try{
   foreach(var path in paths){
    var call=side.Call("attach");call["path"]=path;
    var picture=Thumbnail(path);
    var file=(await Workspace("split",call))["attachment"]!.DeepClone();
    if(picture!=null)side.Pictures[S(file,"id")]=picture;
    side.Files.Add(file);
   }
  }finally{RefreshSplitChips(side);side.Draft.Focus();}
 }
 void BuildSplit(SplitChat side)
 {
  var head=new DockPanel{Margin=new Thickness(16,9,10,9)};
  var close=IconButton("close","Fechar chat temporário",async()=>{await CloseSplit(side);},28);
  close.ToolTip="Encerrar esta divisão e remover as mensagens temporárias";
  DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
  var more=IconButton("split-chat","Repartir novamente",()=>{AddSplit();return Task.CompletedTask;},28);
  DockPanel.SetDock(more,Dock.Right);head.Children.Add(more);
  var face=Avatar(AgentBot(),34);face.Margin=new Thickness(0,0,10,0);head.Children.Add(face);
  head.Children.Add(Stack(side.Title,OneLine(Muted($"{S(ProfileOf(agent),"name")} · Temporário {side.Number}",12))));
  var header=new Border{BorderThickness=new Thickness(0,0,0,1),BorderBrush=Tone("Edge"),Child=head};
  var layout=new DockPanel();DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);

  var options=S(ProfileOf(agent),"preferences") is {Length:>0} json?JsonNode.Parse(json):null;
  side.Hint=options?["learn"]?.ToString()=="false"?"Aprendizado desativado. Ao fechar, o chat será descartado.":"Ao fechar, só o resumo fica na memória do agente.";
  var mode=Plain(new TextBlock(),"Permissões desta divisão",()=>OpenAgentSettings("rules"));
  mode.Padding=new Thickness(4);mode.VerticalAlignment=VerticalAlignment.Center;
  side.PaintApproval=()=>{
   string label=ApprovalName(side.Provider);var words=OneLine(Muted(label,12));words.Margin=new Thickness(6,0,0,0);
   mode.Content=Across(Symbol("shield",14,Tone("Muted")),words);mode.ToolTip=label+" · Permissões do agente";
  };
  mode.SizeChanged+=(_,_)=>{if(mode.Content is StackPanel r&&r.Children.Count>1)r.Children[1].Visibility=side.Surface.ActualWidth<375?Visibility.Collapsed:Visibility.Visible;};
  var policyBar=new DockPanel{Margin=new Thickness(0,5,4,0)};
  DockPanel.SetDock(mode,Dock.Right);policyBar.Children.Add(mode);
  side.Provider=OtherAgent is null?ChatProvider:S(ProfileOf(agent),"provider");
  side.Model=OtherAgent is null?chatModel:S(ProfileOf(agent),"model");
  side.Effort=chatEffort;side.Speed=chatSpeed;
  AiView? picker=null;
  void Paint(){picker?.Paint();side.PaintApproval();}
  side.PaintApproval();
  picker=AiPicker(new("desta divisão",true,()=>new(){["provider"]=side.Provider,["model"]=side.Model,["effort"]=side.Effort,["speed"]=side.Speed},
   provider=>{if(provider!=side.Provider){side.Provider=provider;side.Model=side.Effort=side.Speed="";Paint();}},
   model=>{side.Model=model;Paint();},effort=>{side.Effort=effort;Paint();},speed=>{side.Speed=speed;Paint();}));
  policyBar.Children.Add(picker.View);

  var box=side.Draft;
  box.SetResourceReference(TextBox.FontFamilyProperty,"ChatFont");
  AutomationProperties.SetName(box,"Mensagem temporária");
  box.PreviewKeyDown+=(_,e)=>{if(!SendsMessage(e))return;e.Handled=true;if(!e.IsRepeat)SendSplit(side);};
  Task Attach(IDataObject data)=>AttachDataTo(data,paths=>AttachSplit(side,paths));
  AcceptPaste(box,Attach);
  side.Send=SendButton("Enviar no chat temporário",()=>{SendSplit(side);return Task.CompletedTask;});PaintSend(side.Send,agent);
  side.Stop=IconButton("stop","Parar pedido temporário",()=>{side.Cancel=true;side.Stop.IsEnabled=false;return Task.CompletedTask;},28);
  side.Stop.Visibility=Visibility.Collapsed;
  var attach=IconButton("plus","Anexar nesta divisão",()=>AttachSplit(side,PickFiles()),28);
  var (talk,bars)=DictateButton(box,"Ditar nesta divisão");
  box.Unloaded+=(_,_)=>{if(dictating&&bars.Content is not null)voiceStep++;};
  var actions=Across(bars,talk,side.Stop,side.Send);actions.VerticalAlignment=VerticalAlignment.Bottom;
  var input=PromptField(box,"Mensagem para "+S(ProfileOf(agent),"name"));
  var entry=new Grid();
  foreach(bool flexible in new[]{false,true,false})entry.ColumnDefinitions.Add(new(){Width=flexible?new GridLength(1,GridUnitType.Star):GridLength.Auto});
  entry.RowDefinitions.Add(new(){Height=GridLength.Auto});entry.RowDefinitions.Add(new(){Height=GridLength.Auto});
  Grid.SetColumn(actions,2);entry.Children.Add(actions);entry.Children.Add(attach);entry.Children.Add(input);
  bool expanded=false;
  void Fit(){
   bool above=side.Files.Count>0||box.Text!=""&&(expanded||box.LineCount>1||box.Text.Contains('\n'));
   expanded=above;Grid.SetColumn(input,above?0:1);Grid.SetColumnSpan(input,above?3:1);
   Grid.SetRow(attach,above?1:0);Grid.SetRow(actions,above?1:0);box.MinHeight=above?44:32;
   box.Margin=new Thickness(0);
  }
  Fit();box.TextChanged+=(_,_)=>Dispatcher.InvokeAsync(Fit,System.Windows.Threading.DispatcherPriority.Loaded);
  side.Chips.SizeChanged+=(_,_)=>Fit();
  var composer=ComposerCard(Stack(side.Chips,entry));composer.Padding=new Thickness(6);
  side.Info.Margin=new Thickness(6,3,4,0);side.Info.Text=side.Hint;
  var queued=new ScrollViewer{Content=side.Queue,MaxHeight=92,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  var footer=Stack(queued,composer,policyBar,side.Info);footer.MaxWidth=732;footer.Margin=new Thickness(14,8,14,12);
  DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
  var intro=Label("Em que vamos trabalhar?",19,true);intro.HorizontalAlignment=HorizontalAlignment.Center;
  var help=Muted(options?["shared"]?.ToString()=="false"?"O resumo automático está desligado nas configurações do agente.":"Esta conversa compartilha o contexto do agente.");
  help.TextAlignment=TextAlignment.Center;help.Margin=new Thickness(12,8,12,0);
  var welcome=Stack(intro,help);welcome.Margin=new Thickness(0,92,0,0);
  side.Thread.Children.Add(welcome);
  side.Scroll.Content=side.Thread;layout.Children.Add(side.Scroll);
  var surface=new Grid();surface.Children.Add(layout);surface.Children.Add(AcceptDrop(layout,Attach,side.Draft));
  side.Surface.Child=surface;side.Surface.Background=Tone("Surface");
  side.Surface.BorderThickness=new Thickness(1,0,0,0);side.Surface.BorderBrush=Tone("Edge");
 }

 void SendSplit(SplitChat side)
 {
  string text=side.Draft.Text.Trim();
  if(side.Closing||side.Owner!=agent||text=="")return;
  var command=side.Call("send");
  command["chat"]=chat;command["prompt"]=text;command["mode"]=EditsByDefault()?"write":"read-only";
  if(!PrepareApproval(command,side.Provider))return;
  command["folder"]=(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"";
  command["provider"]=side.Provider;command["model"]=side.Model;command["effort"]=side.Effort;
  command["speed"]=HasSpeed(side.Provider,side.Model)?side.Speed:"";
  command["attachments"]=new JsonArray(side.Files.Select(a=>(JsonNode?)JsonValue.Create(S(a,"id"))).ToArray());
  side.Pending.Add(new(command,[..side.Files]));side.Files.Clear();RefreshSplitChips(side);side.Draft.Clear();
  if(!side.Started){
   side.Thread.Children.Clear();side.Started=true;
   side.Title.Text=string.Join(" ",text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
   if(side.Title.Text.Length>50)side.Title.Text=side.Title.Text[..49]+"…";
  }
  PaintSplitQueue(side);
  if(side.Work.IsCompleted)side.Work=RunSplitQueue(side);
  side.Draft.Focus();
 }

 void PaintSplitQueue(SplitChat side)
 {
  side.Queue.Children.Clear();
  foreach(var next in side.Pending){
   var row=new DockPanel{Margin=new Thickness(6,1,4,3)};
   void Remove(){side.Pending.Remove(next);PaintSplitQueue(side);}
   var remove=MessageTool("close","Remover da fila",()=>{Remove();return Task.CompletedTask;});
   var now=MessageTool("send","Enviar agora",()=>{
    if(side.Pending.Remove(next)){side.Pending.Insert(0,next);side.Cancel=true;PaintSplitQueue(side);}return Task.CompletedTask;});
   foreach(var button in new[]{remove,now}){DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);}
   row.Children.Add(OneLine(Muted("Na fila · "+S(next.Command,"prompt"),12)));side.Queue.Children.Add(row);
  }
 }
 async Task RunSplitQueue(SplitChat side)
 {
  try{
   while(!side.Closing&&side.Pending.Count>0){
    var request=side.Pending[0];side.Pending.RemoveAt(0);PaintSplitQueue(side);
    side.Cancel=false;side.Stop.Visibility=Visibility.Visible;side.Stop.IsEnabled=true;
    await AskSplit(side,request);
   }
  }catch(Exception e){side.Info.Text=e.Message;}
  finally{side.Stop.Visibility=Visibility.Collapsed;}
 }

 async Task AskSplit(SplitChat side,SplitRequest request)
 {
  var command=request.Command;var text=S(command,"prompt");var key=S(command,"request");
  var sent=AskBubble(text,side.Owner,"Sua mensagem temporária");
  var mine=Stack(sent);mine.Margin=new Thickness(0,12,0,2);mine.Background=Brushes.Transparent;
  foreach(var file in request.Files){
   var label=OneLine(Muted("Anexo · "+S(file,"name"),12));label.HorizontalAlignment=HorizontalAlignment.Right;
   label.Margin=new Thickness(0,6,0,0);mine.Children.Add(label);
  }
  var stamp=new JsonObject{["created"]=DateTimeOffset.UtcNow.ToString("o")};
  Button Copy(string value,string name)=>MessageTool("copy",name,()=>{Clipboard.SetText(value);return Task.CompletedTask;});
  var edit=MessageTool("pencil","Editar e reenviar",()=>{
   if(side.Draft.Text.Length>0||side.Files.Count>0){side.Info.Text="Envie ou limpe o rascunho antes de editar.";return Task.CompletedTask;}
   side.Draft.Text=text;side.Draft.CaretIndex=text.Length;side.Files.AddRange(request.Files);
   RefreshSplitChips(side);side.Draft.Focus();return Task.CompletedTask;});
  mine.Children.Add(ToolRow(stamp,mine,true,"",edit,Copy(text,"Copiar mensagem")));
  var body=new StackPanel{Background=Brushes.Transparent};
  side.Thread.Children.Add(mine);side.Thread.Children.Add(body);body.Children.Add(Muted("Enviando…"));
  side.Scroll.ScrollToEnd();
  side.Info.Text=S(command,"mode")=="write"?"Pedido com edição permitida.":"Pedido em modo de leitura.";
  bool started=false;string last="";
  try{
   while(!side.Closing){
    if(side.Cancel&&!started){body.Children.Clear();body.Children.Add(Muted("Pedido cancelado."));break;}
    command["op"]=!started?"send":side.Cancel?"stop":"read";
    var result=await Workspace("split",command);
    if(side.Closing)return;
    var state=S(result,"state");
    var running=state is "running" or "stopping";
    bool waiting=state=="waiting";
    if(!waiting)started=true;
    var snapshot=result.ToJsonString();
    if(snapshot!=last){
     last=snapshot;
     bool follow=side.Scroll.ScrollableHeight-side.Scroll.VerticalOffset<60;
     body.Children.Clear();
     if(waiting)body.Children.Add(Muted(S(result,"reason")=="quota"?"Aguardando a renovação da cota…":"Aguardando a liberação da pasta…"));
     else{
      result["id"]=key;result["created"]=S(stamp,"created");
      AddFlow(body,result,"split:");
      string response=AnswerOf(result);
      if(response!="")body.Children.Add(MarkdownView.Render(response,chat:true));
      AddActivity(body,result,side.Owner,"split:");
      if(Rows(result,"questions").Any())body.Children.Add(QuestionCards(result,side.Call("answer")));
      if(!running){
       side.Reply=SaidIn(result);
       if(S(result,"error") is {Length:>0} error)body.Children.Add(ReadableText(error));
       else if(state!="succeeded")body.Children.Add(Muted("Pedido interrompido."));
       if(side.Reply!="")body.Children.Add(ToolRow(stamp,body,false,ProviderName(S(command,"provider")),Copy(side.Reply,"Copiar resposta")));
      }
     }
     if(follow)side.Scroll.ScrollToEnd();
    }
    if(!running&&!waiting)break;
    await Task.Delay(running?500:S(result,"reason")=="quota"?2200:950);
   }
  }catch(Exception ex){
   body.Children.Clear();body.Children.Add(ReadableText(ex.Message));
   if(!started&&side.Draft.Text==""&&side.Files.Count==0){
    side.Draft.Text=text;side.Files.AddRange(request.Files);RefreshSplitChips(side);
   }
  }finally{
   liveActivities.Remove("split:"+key);side.Info.Text=side.Hint;
  }
 }

 async Task<bool> CloseSplit(SplitChat side)
 {
  if(side.Closing||!splits.TryGetValue(side.Owner,out var group))return false;
  side.Closing=true;side.Surface.IsEnabled=false;
  try{
   await side.Work;
   side.Info.Text="Fechando chat temporário…";
   for(int attempt=0;attempt<40;attempt++){
    var result=await Workspace("split",side.Call("close"));
    if(S(result,"state")=="closed"){
     group.Items.Remove(side);
     bool visible=contextPane?.Content==group.Columns;
     if(group.Items.Count==0){
      splits.Remove(side.Owner);group.Columns.Children.Clear();
      if(visible){HideChatPanel();RestoreChatPanel();prompt?.Focus();}
     }else if(visible)ArrangeChat();
     else group.Columns.Children.Remove(side.Surface);
     PaintSplit();
     if(visible&&True(result,"saved"))Told("Resumo salvo nas memórias do agente.");
     return true;
    }
    await Task.Delay(350);
   }
   side.Info.Text="Ainda interrompendo o pedido. Tente fechar novamente.";
  }catch(Exception e){side.Info.Text=e.Message;}
  side.Closing=false;side.Surface.IsEnabled=true;return false;
 }
}
