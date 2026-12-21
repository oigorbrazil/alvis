using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 static void GhostSelect(ComboBox box){box.Background=Brushes.Transparent;box.BorderThickness=new Thickness(0);box.MinHeight=32;box.MinWidth=0;box.FontSize=12.5;box.Margin=new Thickness(0);box.Padding=new Thickness(8,5,4,5);}
 static Border ComposerCard(UIElement content)=>new(){Child=content,Background=Tone("Composer"),BorderBrush=Tone("Selection"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(13),Padding=new Thickness(9,6,8,6)};
 static Grid PromptField(TextBox field,string placeholder,double fontSize=14)
 {
  field.Margin=new Thickness(0,0,0,6);field.Padding=new Thickness(6,5,6,5);field.Background=Brushes.Transparent;field.BorderThickness=new Thickness(0);
  var hint=Muted(placeholder,fontSize);hint.Margin=new Thickness(9,6,0,0);hint.VerticalAlignment=VerticalAlignment.Top;hint.IsHitTestVisible=false;
  void Toggle()=>hint.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Collapsed;field.TextChanged+=(_,_)=>Toggle();Toggle();
  var host=new Grid();host.Children.Add(field);host.Children.Add(hint);return host;
 }
 Button SendButton(string title,Func<Task> action)
 {
  var button=IconButton("send",title,action,28);button.Content=Symbol("send",16,Tone("PrimaryText"));button.Background=Tone("Primary");Corner.SetRadius(button,new CornerRadius(8));return button;
 }
 // The message alone in the card. A short one shares the line with the buttons; with more lines, files or in a new conversation it goes above them.
 Border ChatComposer()
 {
  var field=prompt!;field.MinHeight=32;field.MaxHeight=180;field.FontSize=14;field.VerticalAlignment=VerticalAlignment.Center;
  var owner=Rows(projectData,"profiles").FirstOrDefault(x=>S(x,"id")==agent);var input=PromptField(field,"Mensagem para "+S(owner,"name"),14);
  stopButton!.Content=new Border{Width=12,Height=12,CornerRadius=new CornerRadius(3),Background=Tone("Ink")};stopButton.Background=Brushes.Transparent;stopButton.BorderThickness=new Thickness(0);stopButton.Width=stopButton.Height=32;stopButton.Padding=new Thickness(0);stopButton.HorizontalContentAlignment=HorizontalAlignment.Center;stopButton.Margin=new Thickness(0);stopButton.ToolTip="Interromper execução";System.Windows.Automation.AutomationProperties.SetName(stopButton,"Interromper");Corner.SetRadius(stopButton,new CornerRadius(8));
  var more=IconButton("plus","Anexar arquivos",AttachFiles,32);more.ToolTip="Até 5 arquivos de 8 MB. Também dá para colar ou arrastar.";
  more.Content=Symbol("plus",17);more.VerticalAlignment=VerticalAlignment.Bottom;more.HorizontalAlignment=HorizontalAlignment.Left;
  field.Margin=new Thickness(0);field.Padding=new Thickness(4,6,4,4);
  var (talk,bars)=DictateButton(field,"Ditar a mensagem");send!.Margin=new Thickness(4,2,2,2);
  var submit=Across(bars,talk,stopButton,send);submit.VerticalAlignment=VerticalAlignment.Bottom;submit.HorizontalAlignment=HorizontalAlignment.Right;
  var entry=new Grid();foreach(var wide in new[]{false,true,false})entry.ColumnDefinitions.Add(new ColumnDefinition{Width=wide?new GridLength(1,GridUnitType.Star):GridLength.Auto});entry.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});entry.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
  Grid.SetColumn(submit,2);entry.Children.Add(more);entry.Children.Add(submit);entry.Children.Add(input);
  bool? tall=null;void Arrange()
  {
   // It only comes back to one line when the field is empty, so it does not jump while the person writes.
   bool above=chat==""||selectedAttachments.Count>0||field.Text!=""&&(tall==true||field.LineCount>1||field.Text.Contains('\n'));
   send.Visibility=activeRequest!=""&&field.Text.Trim()==""&&selectedAttachments.Count==0?Visibility.Collapsed:Visibility.Visible;if(above==tall)return;tall=above;
   Grid.SetColumn(input,above?0:1);Grid.SetColumnSpan(input,above?3:1);Grid.SetRow(more,above?1:0);Grid.SetRow(submit,above?1:0);field.MinHeight=above?chat==""?64:44:32;field.VerticalAlignment=above?VerticalAlignment.Top:VerticalAlignment.Center;field.Padding=above?new Thickness(6,6,6,4):new Thickness(4,6,4,4);((FrameworkElement)input.Children[1]).Margin=above?new Thickness(11,7,0,0):new Thickness(9,6,0,0);
  }
  arrangeComposer=Arrange;field.TextChanged+=(_,_)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,Arrange);
  queuePanel=new StackPanel();lastQueue="";
  attachmentChips=new WrapPanel{Margin=new Thickness(5,0,0,0)};UpdateAttachmentChips();Arrange();
  var card=ComposerCard(Stack(attachmentChips,entry));card.Padding=new Thickness(6);
  var footer=new Border{Child=Stack(queuePanel,card,ComposerBar()),MaxWidth=768,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(24,8,24,10)};
  footer.SizeChanged+=(_,_)=>{bool compact=footer.ActualWidth<520;FitComposer(composerBar is null?footer.ActualWidth:composerBar.ActualWidth);field.MaxHeight=compact?110:180;if(queueScroll is not null)queueScroll.MaxHeight=compact?100:180;};return footer;
 }
 Action? arrangeComposer;
 // Speech goes to the field. While it listens, the bars show that the voice arrives and the same button stops.
 (Button Talk,ContentControl Bars) DictateButton(TextBox input,string name)
 {
  var bars=new ContentControl{Focusable=false,VerticalAlignment=VerticalAlignment.Center};Button talk=null!;bool hears=VoiceModel.Ready||Smoke;
  void Hearing(bool on){bars.Content=on?voiceBars=new(Tone("Accent"),false):null;talk.Content=Symbol(on?"stop":"mic",on?14:17);var title=on?"Parar de ouvir":name;talk.ToolTip=title;System.Windows.Automation.AutomationProperties.SetName(talk,title);}
  async Task Talk(){if(hears){_=Dictate(input,Hearing);return;}voiceTab="audio";await Navigate("Voz");}
  talk=IconButton("mic",hears?name:"Preparar a voz",Talk,32);return(talk,bars);
 }
 // What the person said, in the colour of the pet of who answers. It follows the pet when the person changes it, and the theme.
 Border AskBubble(string text,string owner,string name)
 {
  var request=ReadableText(text);request.FontSize=14;request.SetResourceReference(TextBox.FontFamilyProperty,"ChatFont");string key=PetKey(owner);
  var bubble=new Border{Child=Emoji.Selectable(request),Background=AskTone(owner),Padding=new Thickness(16,10,16,10),CornerRadius=new CornerRadius(12),HorizontalAlignment=HorizontalAlignment.Right};
  void Changed(string who,PetLook look){if(who==key)bubble.Background=AskTone(owner);}
  bubble.Loaded+=(_,_)=>{bubble.Background=AskTone(owner);agentLookChanged+=Changed;};bubble.Unloaded+=(_,_)=>agentLookChanged-=Changed;
  AutomationProperties.SetName(bubble,name);return bubble;
 }
 // An ice white pet has no colour to give: the bubble stays grey.
 SolidColorBrush AskTone(string owner)
 {
  var look=LookFor(owner);if(owner==""||look.Coat=="ice"||SystemParameters.HighContrast)return Tone("Bubble");
  return NativeTheme.Follow(new(Mix(Tone("Bubble").Color,look.Tint,NativeTheme.Dark?.3:.42)),()=>AskTone(owner));
 }
 UIElement ChatTurn(JsonNode turn)
 {
  var userBubble=AskBubble(S(turn,"prompt"),agent,"Sua mensagem");userBubble.MaxWidth=600;
  bool continued=S(turn,"continued")!="";
  var user=continued?Stack(Muted("Continuando com "+ProviderName(S(turn,"provider")),12)):Stack(userBubble);user.Margin=new Thickness(0,10,0,continued?12:18);
  if(True(turn,"hello"))user=new StackPanel();else if(!continued)foreach(var file in Rows(turn,"attachments")){var name=Muted("Anexo · "+S(file,"name"),12);name.HorizontalAlignment=HorizontalAlignment.Right;name.Margin=new Thickness(0,6,0,0);user.Children.Add(name);}
  if(!continued&&!True(turn,"hello")){user.Background=Brushes.Transparent;user.Margin=new Thickness(0,10,0,4);user.Children.Add(RequestTools(turn,user));}
  var response=AnswerOf(turn);var error=S(turn,"error");var state=S(turn,"state");bool working=state is "starting" or "running" or "stopping" or "needs_input";
  var body=new StackPanel();
  AddFlow(body,turn);
  // While the agent writes, the answer comes out word by word.
  if(response!=""){var typed=Typed(turn,response,working);var text=MarkdownView.Render(typed,chat:true);body.Children.Add(text);if(typed.Length<response.Length)KeepTyping(S(turn,"id"),body,text,response);}
  AddActivity(body,turn,agent,"");
  if(error!=""){var failure=ReadableText(error);failure.Foreground=Tone("Ink");body.Children.Add(Card(Stack(Label("Não foi possível concluir",13,true),failure),"Pane",14,12));}
  bool limited=turn["limit"] is not null;if(limited)body.Children.Add(LimitCard(turn));
  if(response==""&&error==""&&!working&&!limited&&S(turn,"task")=="")body.Children.Add(Muted(state=="cancelled"||state=="stopped"?"Execução interrompida.":"Execução encerrada.",13));
  if(response!=""&&error==""&&!limited&&state is "cancelled" or "stopped" or "failed")body.Children.Add(Muted(state=="failed"?"Execução falhou.":"Execução interrompida.",12));
  body.Children.Add(QuestionCards(turn));if(S(turn,"task")!="")body.Children.Add(TaskCard(turn));
  if(S(turn,"id")==lastTurnId&&!working)body.Children.Add(FirstRequests(turn));
  var reply=Stack(body);reply.Background=Brushes.Transparent;if(!working)reply.Children.Add(AnswerTools(turn,reply));
  reply.Margin=new Thickness(0,0,0,6);return Stack(user,reply);
 }
}
