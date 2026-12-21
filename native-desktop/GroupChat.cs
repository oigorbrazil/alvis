using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Alvis.Native;
public partial class MainWindow
{
 string openTeam="";
 Action<string>? renameOpenTeam;
 bool groupCalling;
 Action? leaveTeam,endTeamCall;
 readonly Dictionary<string,string> groupDrafts=new();

 async Task OpenTeam(string id)
 {
  if(!LeaveAgentSettings())return;
  RememberComposer();leaveTeam?.Invoke();
  var profile=workspace;
  var latest=await Workspace("projects");
  var team=Rows(latest,"groups").First(t=>S(t,"id")==id);
  Task<JsonNode> Read()=>Workspace("group",new{workspace=profile,op="read",id});
  var initial=await Read();
  if(profile!=workspace)return;
  generation++;catalog=latest;rosterProjects=false;contextOpen=false;settingsDetail=null;
  chat=agent=project=activeRequest="";messages=null;prompt=null;historyScroll=null;
  var members=TeamMembers(team);
  // As in OpenBot: a group is a conversation like any other. Its faces and name are on top, the voice call is in the message box.
  var body=new DockPanel{Margin=new Thickness(24,8,24,16),MaxWidth=820};
  Button options=null!;
  options=BarButton("Mais ações do grupo",Symbol("more",16),()=>DropEnd(TeamMenu(team),options));
  options.ContextMenu=TeamMenu(team);
  var call=IconButton("wave","Chamada de voz",()=>Task.CompletedTask,32);
  var mute=IconButton("mic","Silenciar",()=>Task.CompletedTask,32);
  var talking=new ContentControl{Focusable=false,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(4,0,0,6)};
  var names=string.Join(", ",members.Select(m=>S(m,"name")));

  var feed=new StackPanel();
  var scroll=new ScrollViewer{Content=feed,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  var input=new TextBox{Text=groupDrafts.GetValueOrDefault(id,""),AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MaxLength=10000,MinHeight=24,MaxHeight=180,FontSize=14,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  input.SetResourceReference(TextBox.FontFamilyProperty,"ChatFont");
  var target=new ComboBox{MaxWidth=220,Height=30,FontSize=12.5,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,ToolTip="Quem responde"};
  System.Windows.Automation.AutomationProperties.SetName(target,"Quem responde");
  System.Windows.Automation.AutomationProperties.SetName(input,"Mensagem ao grupo");
  target.Items.Add(new ComboBoxItem{Content="Todos em sequência",Tag=""});
  foreach(var b in members)target.Items.Add(new ComboBoxItem{Content=S(b,"name")+(S(b,"id")==S(team,"leader")?" · líder":""),Tag=S(b,"id")});
  target.SelectedIndex=0;
  bool closed=false,muted=false,working=false,cancelled=false;
  int callNumber=0;string currentTurn="";PetMood groupPose=PetMood.Working;
  var hint=Muted("",12.5);hint.Margin=new Thickness(6,0,6,8);
  var sendGroup=SendButton("Enviar ao grupo",()=>Task.CompletedTask);
  var stop=IconButton("stop","Parar",()=>Task.CompletedTask,32);
  var bar=new DockPanel{Margin=new Thickness(0,6,0,0)};
  foreach(var button in new FrameworkElement[]{sendGroup,stop,call,mute}){button.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(button,Dock.Right);bar.Children.Add(button);}
  bar.Children.Add(target);
  var field=PromptField(input,"Mensagem para "+S(team,"name"),14);
  TextBlock? emptyTitle=null;
  var footer=Stack(talking,hint,ComposerCard(Stack(field,bar)));
  DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);body.Children.Add(scroll);
  void Controls(string message=""){
   if(closed)return;
   var available=members.Count>0;
   string calling=groupCalling?"Encerrar":!Smoke&&!(VoiceModel.Ready&&LocalVoiceModel.Ready)?"Configurar voz":"Chamada de voz";
   call.IsEnabled=groupCalling||available&&!working;call.ToolTip=calling;
   call.Content=Symbol(groupCalling?"close":"wave",17,groupCalling?Tone("PrimaryText"):Tone("Ink"));call.Background=groupCalling?Tone("Danger"):Brushes.Transparent;
   System.Windows.Automation.AutomationProperties.SetName(call,calling);
   mute.Visibility=groupCalling?Visibility.Visible:Visibility.Collapsed;var hearing=muted?"Ativar microfone":"Silenciar";
   mute.ToolTip=hearing;mute.Content=Symbol("mic",17,muted?Tone("Danger"):Tone("Ink"));System.Windows.Automation.AutomationProperties.SetName(mute,hearing);
   options.IsEnabled=!working&&!groupCalling;
   input.IsEnabled=available&&!groupCalling&&!working;target.IsEnabled=available&&!working;
   stop.Visibility=working&&!groupCalling?Visibility.Visible:Visibility.Collapsed;
   sendGroup.Visibility=working||groupCalling?Visibility.Collapsed:Visibility.Visible;
   sendGroup.IsEnabled=input.IsEnabled&&!string.IsNullOrWhiteSpace(input.Text);
   hint.Text=message!=""?message:groupCalling?(muted?"Microfone desligado":"Ouvindo…"):"";hint.Visibility=hint.Text==""?Visibility.Collapsed:Visibility.Visible;
  }
  void Paint(JsonNode data,bool prepend=false){
   var height=scroll.ExtentHeight;var offset=scroll.VerticalOffset;
   if(!prepend)feed.Children.Clear();
   else if(feed.Children.Count>0&&feed.Children[0] is Button)feed.Children.RemoveAt(0);
   int position=0;
   if(True(data,"older")){
    var before=Rows(data,"messages").First()["rowid"]!.GetValue<long>();
    var earlier=Button("Mostrar mensagens anteriores",async()=>{
     var older=await Workspace("group",new{workspace=profile,op="read",id,before});
     if(!closed&&feed.Children.Count>0&&feed.Children[0] is Button first&&Equals(first.Tag,before))Paint(older,true);
    });
    earlier.Tag=before;earlier.HorizontalAlignment=HorizontalAlignment.Center;feed.Children.Insert(position++,earlier);
   }
   foreach(var row in Rows(data,"messages")){
    var mine=S(row,"member")=="";
    // What the person writes sits on the right in a bubble; each agent answers on the left with its face and name, as in a chat.
    if(mine){
     var said=Label(S(row,"text"),14);said.SetResourceReference(TextBlock.FontFamilyProperty,"ChatFont");said.LineHeight=21;
     feed.Children.Insert(position++,new Border{Child=said,Margin=new Thickness(80,8,4,12),Padding=new Thickness(14,9,14,9),CornerRadius=new CornerRadius(16),Background=Tone("Bubble"),HorizontalAlignment=HorizontalAlignment.Right});
     continue;
    }
    var member=members.FirstOrDefault(m=>S(m,"id")==S(row,"member"));
    var speaker=Label(S(row,"name"),13.5,true);speaker.VerticalAlignment=VerticalAlignment.Center;speaker.Margin=new Thickness(9,0,0,0);
    FrameworkElement face=S(row,"task")!=""?ActivityPet(S(row,"member"),26,()=>groupPose):member is null?Symbol("user",20):Avatar(member,26);
    FrameworkElement text=S(row,"task")!=""?Muted("Respondendo…",14):True(row,"failed")?new TextBlock{Text=S(row,"text"),FontSize=14,TextWrapping=TextWrapping.Wrap,Foreground=Tone("Danger")}:MarkdownView.Render(S(row,"text"),chat:true);
    text.Margin=new Thickness(35,6,0,0);
    feed.Children.Insert(position++,new StackPanel{Margin=new Thickness(4,6,8,14),Children={Across(face,speaker),text}});
   }
   if(feed.Children.Count==0){
    var big=new Viewbox{Width=64,Height=64,Child=TeamFace(members)};
    emptyTitle=Label(S(team,"name"),17,true);
    var empty=Stack(big,emptyTitle,Muted(names==""?"Edite o grupo para adicionar agentes.":names,13));
    empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=new Thickness(0,150,0,12);
    foreach(FrameworkElement child in empty.Children){child.HorizontalAlignment=HorizontalAlignment.Center;child.Margin=new Thickness(0,0,0,6);}
    feed.Children.Add(empty);
   }
   if(prepend){scroll.UpdateLayout();scroll.ScrollToVerticalOffset(offset+scroll.ExtentHeight-height);}else scroll.ScrollToEnd();
  }
  async Task CancelReply(){
   cancelled=true;
   if(currentTurn=="")return;
   try{await Workspace("group",new{workspace=profile,op="stop",id,turn=currentTurn});}
   catch(Exception e){if(!closed)hint.Text=e.Message;}
  }
  async Task<JsonNode> Finish(JsonNode data){
   bool wasBusy=True(data,"busy");
   while(!closed&&True(data,"busy")){
    groupPose=StepMood(S(Rows(data,"messages").LastOrDefault(),"stepKind"));
    await Task.Delay(350);if(closed)break;
    data=await Read();
   }
   groupPose=PetMood.Working;
   if(!closed){
    Paint(data);
    var last=Rows(data,"messages").LastOrDefault();
    if(wasBusy&&!cancelled&&True(last,"finished")&&!True(last,"failed")&&S(last,"member")!=""){
     Celebrate(feed,S(last,"member"));scroll.ScrollToEnd();
    }
   }
   return data;
  }
  async Task Round(string question,bool audio){
   working=true;cancelled=false;Controls("Enviando…");
   var recipient=(target.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"";
   try{
    var data=await Workspace("group",new{workspace=profile,op="post",id,text=question});
    currentTurn=S(data,"turn");
    if(!audio)input.Clear();
    if(closed||cancelled)return;
    Paint(data);
    foreach(var bot in members.Where(m=>recipient==""||S(m,"id")==recipient)){
     if(closed||cancelled||workspace!=profile)break;
     var member=S(bot,"id");var name=S(bot,"name");
     var style=LookFor(member);
     talking.Content=new Border{Width=44,Height=44,
      Child=new PetView(style,()=>readingNow>0?PetMood.Speaking:groupPose,()=>VoiceLevel,true){AtLaptop=true}};
     Controls(name+" está respondendo…");
     data=await Workspace("group",new{workspace=profile,op="reply",id,turn=currentTurn,member});
     if(cancelled||closed)await CancelReply();
     if(closed)break;
     Paint(data);data=await Finish(data);
     if(audio&&!closed&&!cancelled&&groupCalling){
      var reply=Rows(data,"messages").Last();
      if(True(reply,"failed")||S(reply,"member")!=member)continue;
      Controls(name+" está falando…");Speak(name+". "+S(reply,"text"),false,member);
      while(readingNow>0&&groupCalling&&!cancelled)await Task.Delay(80);
     }
    }
   }finally{talking.Content=null;working=false;currentTurn="";Controls();}
  }
  async Task SendText(){
   if(working||closed||groupCalling||!input.IsEnabled||input.Text.Trim()=="")return;
   try{await Round(input.Text.Trim(),false);}
   catch(Exception e){Controls(e.Message);}
   if(!closed)input.Focus();
  }
  void Switched(object sender,SessionSwitchEventArgs e){
   if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.SessionLogoff)
    Dispatcher.BeginInvoke(()=>{if(!closed)EndCall();});
  }
  void EndCall(){
   if(!groupCalling||endTeamCall!=EndCall)return;
   callNumber++;SystemEvents.SessionSwitch-=Switched;groupCalling=false;endTeamCall=null;voiceStep++;voiceReply=null;
   talking.Content=null;StopListening();Hush();if(working)_=CancelReply();muted=false;Controls("Chamada encerrada.");
   if(IsVisible)KeepListening();
  }
  async Task Talk(){
   if(groupCalling||working||closed)return;
   if(!Smoke&&(!VoiceModel.Ready||!LocalVoiceModel.Ready)){voiceTab="audio";await Run(()=>Navigate("Voz"));return;}
   if(VoiceOpen||voiceHeld||voiceWriting||voiceReply!=null){Controls("Termine a interação de voz em andamento antes de ligar.");return;}
   string error="";
   int session=++callNumber;groupCalling=true;endTeamCall=EndCall;muted=false;
   try{
    SystemEvents.SessionSwitch+=Switched;Hush();StopListening();voiceStep++;
    while(!closed&&groupCalling&&session==callNumber){
     if(talking.Content==null)talking.Content=new Border{Width=44,Height=44,
      Child=NewPet(AssistantLook,()=>muted?PetMood.Idle:PetMood.Listening,true)};
     if(muted){await Task.Delay(100);continue;}
     if(!Smoke&&ears==null)StartListening(false);
     Controls();var step=voiceStep;var heard=await HearReply(step,names);
     if(closed||!groupCalling||session!=callNumber)break;
     if(step!=voiceStep||muted)continue;
     if(heard==null)throw new IOException(voiceProblem!=""?voiceProblem:"Não foi possível ouvir. Confira o microfone.");
     if(string.IsNullOrWhiteSpace(heard))continue;
     StopListening();await Round(heard,true);
    }
   }catch(Exception e){error=e.Message;}
   finally{if(session==callNumber){EndCall();if(error!="")Controls(error);}}
  }
  input.TextChanged+=(_,_)=>{groupDrafts[id]=input.Text;sendGroup.IsEnabled=input.IsEnabled&&!string.IsNullOrWhiteSpace(input.Text);};
  input.PreviewKeyDown+=(_,e)=>{if(SendsMessage(e)){e.Handled=true;if(!e.IsRepeat)_=SendText();}};
  sendGroup.Click+=(_,_)=>_=SendText();
  stop.Click+=(_,_)=>_=CancelReply();
  call.Click+=(_,_)=>{if(groupCalling)EndCall();else _=Talk();};
  mute.Click+=(_,_)=>{muted=!muted;voiceStep++;voiceReply=null;StopListening();if(!working)Controls();};
  Show(SplitPage(Roster(id),body));openTeam=id;RememberTalk(id,"");
  leaveTeam=()=>{closed=true;EndCall();leaveTeam=null;renameOpenTeam=null;openTeam="";};
  var title=OneLine(Label(S(team,"name"),14,true));title.Margin=new Thickness(9,0,0,0);title.ToolTip=names;
  renameOpenTeam=name=>{
   team["name"]=name;title.Text=name;
   if(emptyTitle!=null)emptyTitle.Text=name;
   field.Children.OfType<TextBlock>().Single().Text="Mensagem para "+name;
   options.ContextMenu=TeamMenu(team);
  };
  SetTitle(Across(new Viewbox{Width=24,Height=24,Child=TeamFace(members)},title,options));
  Paint(initial);Controls();input.Focus();
  async Task Recover(){
   working=true;currentTurn=S(Rows(initial,"messages").Last(),"turn");Controls("Aguardando resposta…");
   try{await Finish(initial);}
   catch(Exception e){if(!closed)Warn(e.Message);}
   finally{working=false;currentTurn="";Controls();}
  }
  if(True(initial,"busy"))_=Recover();
 }
}
