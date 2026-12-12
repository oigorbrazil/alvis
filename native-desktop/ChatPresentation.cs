using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpusAgent.Native;
public partial class MainWindow
{
 readonly HashSet<string> expandedChatActivities=new();
 static void GhostSelect(ComboBox box){box.Background=Brushes.Transparent;box.BorderThickness=new Thickness(0);box.MinHeight=32;box.MinWidth=0;box.FontSize=12.5;box.Margin=new Thickness(0);box.Padding=new Thickness(8,5,4,5);}
 static Border ComposerCard(UIElement content)=>new(){Child=content,Background=Tone("InputSurface"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(20),Padding=new Thickness(12,10,10,10)};
 static Grid PromptField(TextBox field,string placeholder)
 {
  field.Margin=new Thickness(0,0,0,6);field.Padding=new Thickness(6,5,6,5);field.Background=Brushes.Transparent;field.BorderThickness=new Thickness(0);
  var hint=Muted(placeholder,15);hint.Margin=new Thickness(9,6,0,0);hint.VerticalAlignment=VerticalAlignment.Top;hint.IsHitTestVisible=false;
  void Toggle()=>hint.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Collapsed;field.TextChanged+=(_,_)=>Toggle();Toggle();
  var host=new Grid();host.Children.Add(field);host.Children.Add(hint);return host;
 }
 Button SendButton(string title,Func<Task> action)
 {
  var button=IconButton("send",title,action,34);button.Content=Symbol("send",17,Tone("PrimaryText"));button.Background=Tone("Primary");Corner.SetRadius(button,new CornerRadius(17));return button;
 }
 Border ChatComposer()
 {
  var field=prompt!;field.MinHeight=44;field.MaxHeight=180;field.FontSize=15;
  var owner=Rows(projectData,"profiles").FirstOrDefault(x=>S(x,"id")==agent);var input=PromptField(field,"Mensagem para "+S(owner,"name"));
  stopButton!.Content=Symbol("stop",14,Tone("Ink"));stopButton.Width=stopButton.Height=34;stopButton.Padding=new Thickness(0);stopButton.HorizontalContentAlignment=HorizontalAlignment.Center;stopButton.Margin=new Thickness(0,0,6,0);stopButton.ToolTip="Interromper execução";Corner.SetRadius(stopButton,new CornerRadius(17));
  var attach=IconButton("plus","Anexar arquivos · até 5 arquivos de 8 MB",AttachFiles,32);
  GhostSelect(provider!);GhostSelect(model!);provider!.Width=model!.Width=double.NaN;provider.MaxWidth=210;model.MaxWidth=190;provider.ToolTip="Agente do próximo pedido";model.ToolTip="Modelo do próximo pedido";
  var options=ComposerOptions();
  var choices=new Grid{HorizontalAlignment=HorizontalAlignment.Left};for(int i=0;i<4;i++)choices.ColumnDefinitions.Add(new ColumnDefinition{Width=i<2?GridLength.Auto:new GridLength(1,GridUnitType.Star)});
  foreach(var (control,column) in new (UIElement,int)[]{(attach,0),(options,1),(provider,2),(model,3)}){Grid.SetColumn(control,column);choices.Children.Add(control);}
  var submit=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};submit.Children.Add(stopButton);submit.Children.Add(send!);
  var actions=new DockPanel();DockPanel.SetDock(submit,Dock.Right);actions.Children.Add(submit);actions.Children.Add(choices);
  queuePanel=new StackPanel();lastQueue="";
  attachmentChips=new StackPanel{Margin=new Thickness(6,0,0,0)};UpdateAttachmentChips();
  contextUsageLabel=OneLine(Muted("Contexto · medição indisponível",11.5));contextUsageLabel.HorizontalAlignment=HorizontalAlignment.Right;
  agentQuotaButton=Plain(Muted("Consultando cota…",11.5),"Uso restante do provedor",()=>OpenAgentSettings("usage",quotaProvider:SelectedQuotaProvider()));agentQuotaButton.Padding=new Thickness(6,3,6,3);UpdateQuotaButton();
  var details=new DockPanel{Margin=new Thickness(8,5,14,0)};DockPanel.SetDock(agentQuotaButton,Dock.Left);details.Children.Add(agentQuotaButton);details.Children.Add(contextUsageLabel);
  var footer=new Border{Child=Stack(queuePanel,ComposerCard(Stack(input,attachmentChips,actions)),details),MaxWidth=780,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(24,8,24,10)};
  footer.SizeChanged+=(_,_)=>{bool compact=footer.ActualWidth<520;field.MaxHeight=compact?110:180;provider.MaxWidth=compact?118:210;model.MaxWidth=compact?110:190;if(queueScroll is not null)queueScroll.MaxHeight=compact?100:180;};return footer;
 }
 // The current permission is always readable on the button; folder and context renewal sit behind it.
 Button ComposerOptions()
 {
  var text=OneLine(Label("Somente leitura",12.5));var icon=new ContentControl{Focusable=false,VerticalAlignment=VerticalAlignment.Center};
  var line=new StackPanel{Orientation=Orientation.Horizontal};line.Children.Add(icon);text.Margin=new Thickness(6,0,5,0);line.Children.Add(text);line.Children.Add(Symbol("chevron-down",11));
  var button=Plain(line,"Permissão do próximo pedido",()=>Task.CompletedTask);button.Padding=new Thickness(8,6,8,6);button.ToolTip="Permissão, pasta e renovação do contexto";
  folderPicker!.Margin=new Thickness(0,6,0,0);folderPicker.FontSize=13;
  var folder=Stack(Muted("Pasta deste chat",12),folderPicker);folder.Margin=new Thickness(0,0,0,10);
  var writeNote=Muted("O agente pode criar e editar arquivos na pasta.",12);writeNote.Margin=new Thickness(27,-4,0,6);var resetNote=Muted("Inicia uma sessão nova no provedor com o resumo do agente.",12);resetNote.Margin=new Thickness(27,-4,0,2);
  var body=Stack(folder,write!,writeNote,reset!,resetNote);body.Width=282;
  var popup=new System.Windows.Controls.Primitives.Popup{PlacementTarget=button,Placement=System.Windows.Controls.Primitives.PlacementMode.Top,VerticalOffset=-6,StaysOpen=false,AllowsTransparency=true,Child=new Border{Child=body,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(16,14,16,12)}};
  composerOptionsPopup=popup;TextBlock.SetForeground(body,Tone("Ink"));
  popup.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;popup.IsOpen=false;button.Focus();}};popup.Opened+=(_,_)=>write!.Focus();
  var closed=DateTime.MinValue;popup.Closed+=(_,_)=>closed=DateTime.UtcNow;button.Click+=(_,_)=>{if((DateTime.UtcNow-closed).TotalMilliseconds>250)popup.IsOpen=true;};
  void Update(){bool edits=write!.IsChecked==true;text.Text=(edits?"Pode alterar arquivos":"Somente leitura")+(reset!.IsChecked==true?" · novo contexto":"");text.Foreground=edits?Tone("Accent"):Tone("Ink");icon.Content=Symbol(edits?"pencil":"shield",14,edits?Tone("Accent"):Tone("Muted"));System.Windows.Automation.AutomationProperties.SetHelpText(button,text.Text);}
  foreach(var box in new[]{write!,reset!}){box.Checked+=(_,_)=>Update();box.Unchecked+=(_,_)=>Update();}Update();return button;
 }
 System.Windows.Controls.Primitives.Popup? composerOptionsPopup;
 UIElement ChatTurn(JsonNode turn)
 {
  var request=ReadableText(S(turn,"prompt"));request.FontSize=15;var userBubble=new Border{Child=request,Background=Tone("Bubble"),Padding=new Thickness(15,10,15,10),CornerRadius=new CornerRadius(18),MaxWidth=600,HorizontalAlignment=HorizontalAlignment.Right};
  System.Windows.Automation.AutomationProperties.SetName(userBubble,"Sua mensagem");
  var user=Stack(userBubble);user.Margin=new Thickness(0,12,0,26);
  foreach(var file in Rows(turn,"attachments")){var name=Muted("Anexo · "+S(file,"name"),12);name.HorizontalAlignment=HorizontalAlignment.Right;name.Margin=new Thickness(0,6,0,0);user.Children.Add(name);}
  var response=S(turn,"result");if(response=="")response=S(turn,"partial");var error=S(turn,"error");var activity=S(turn,"activity");var state=S(turn,"state");bool working=state is "starting" or "running" or "stopping" or "needs_input";
  var body=new StackPanel();
  if(activity!=""){var turnId=S(turn,"id");var detail=new Expander{Header=Muted("Atividade do agente",12.5),Content=ReadableText(activity),Margin=new Thickness(0,0,0,12),IsExpanded=expandedChatActivities.Contains(turnId)};detail.Expanded+=(_,_)=>expandedChatActivities.Add(turnId);detail.Collapsed+=(_,_)=>expandedChatActivities.Remove(turnId);System.Windows.Automation.AutomationProperties.SetName(detail,"Atividade do agente");body.Children.Add(detail);}
  if(working)body.Children.Add(WorkingLine(StateName(state)));
  if(response!="")body.Children.Add(MarkdownView.Render(response));
  if(error!=""){var failure=ReadableText(error);failure.Foreground=Tone("Ink");body.Children.Add(Card(Stack(Label("Não foi possível concluir",13,true),failure),"Pane",14,12));}
  if(response==""&&error==""&&!working)body.Children.Add(Muted(state=="cancelled"||state=="stopped"?"Execução interrompida.":"Execução encerrada.",13));
  if(response!=""&&error==""&&state is "cancelled" or "stopped" or "failed")body.Children.Add(Muted(state=="failed"?"Execução falhou.":"Execução interrompida.",12));
  body.Children.Add(QuestionCards(turn));
  var tools=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};var text=response;
  if(text!=""){var copy=IconButton("copy","Copiar resposta",()=>{Clipboard.SetText(text);status.Text="Resposta copiada.";return Task.CompletedTask;},28);copy.Background=Brushes.Transparent;copy.BorderThickness=new Thickness(0);copy.Margin=new Thickness(-6,0,2,0);tools.Children.Add(copy);}
  var identity=(S(turn,"profile")==""?(S(turn,"provider")=="claude"?"Claude":"Codex"):S(turn,"profile"))+(S(turn,"model")==""?"":" · "+S(turn,"model"));var meta=Muted(identity,11);meta.Margin=new Thickness(5,0,8,0);meta.VerticalAlignment=VerticalAlignment.Center;tools.Children.Add(meta);var stamp=Muted(DateLabel(S(turn,"created"),true),11);stamp.VerticalAlignment=VerticalAlignment.Center;tools.Children.Add(stamp);
  var reply=Stack(body,tools);reply.Margin=new Thickness(0,0,0,26);return Stack(user,reply);
 }
 UIElement WorkingLine(string text)
 {
  var face=Avatar(Rows(projectData,"profiles").FirstOrDefault(x=>S(x,"id")==agent),24);
  if(SystemParameters.ClientAreaAnimation&&!args.Contains("--smoke"))face.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(1,.45,TimeSpan.FromMilliseconds(900)){AutoReverse=true,RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever,EasingFunction=new System.Windows.Media.Animation.SineEase()});
  var label=Muted(text+"…",13);label.Margin=new Thickness(10,0,0,0);var line=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,2,0,12)};line.Children.Add(face);line.Children.Add(label);return line;
 }
}
