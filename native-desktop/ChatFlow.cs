using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Alvis.Native;
// An answer as it happened: what the agent said, one line for what it did, and what it said next.
public partial class MainWindow
{
 readonly HashSet<string> toggledChatActivities=new(); // lines opened or closed by hand, against the preference
 Action? workingClock; // the time of the line of the moment follows the reading of the chat

 static string AnswerOf(JsonNode turn)=>turn["tail"] is {} tail?tail.ToString():S(turn,"result") is {Length:>0} result?result:S(turn,"partial");
 // The whole answer, as it is copied.
 static string SaidIn(JsonNode turn)=>string.Join("\n\n",Rows(turn,"flow").Select(item=>S(item,"text")).Append(AnswerOf(turn)).Where(text=>text!=""));
 void AddFlow(StackPanel body,JsonNode turn,string where="")
 {
  var steps=Rows(turn,"steps").DistinctBy(s=>S(s,"id")).ToDictionary(s=>S(s,"id"));int place=0;
  foreach(var item in Rows(turn,"flow")){
   place++;
   if(S(item,"text")!=""){var said=MarkdownView.Render(S(item,"text"),chat:true);said.Margin=new Thickness(said.Margin.Left,said.Margin.Top,said.Margin.Right,8);body.Children.Add(said);}
   else if(S(item,"steer")!=""){var asked=AskBubble(S(item,"steer"),agent,"Sua mensagem durante o trabalho");asked.MaxWidth=600;asked.Margin=new Thickness(0,4,0,16);body.Children.Add(asked);}
   else if(item["compacted"] is not null){double before=Number(item,"compacted");var note=Muted("Conversa resumida"+(before>0?$" · de {Tokens(before)} tokens":""),14);note.Margin=new Thickness(0,0,0,14);body.Children.Add(note);}
   else if(S(item,"group")!=""&&!True(item,"live")){
    var done=(item["steps"] as JsonArray)?.Select(id=>steps.GetValueOrDefault(id?.ToString()??"")).OfType<JsonNode>().ToList()??[];
    var line=StepGroup(item,S(turn,"id")+":"+place,done);body.Children.Add(line);CloseActivity(body,turn,where,done,line is Expander{IsExpanded:true});
   }
  }
  if(Rows(turn,"plan").ToList() is {Count:>0} plan)body.Children.Add(PlanCard(plan));
 }
 FrameworkElement StepGroup(JsonNode item,string key,List<JsonNode> steps)
 {
  int problems=Whole(item,"problems"),added=Whole(item,"added"),removed=Whole(item,"removed");var caption=S(item,"group")+(problems==0?"":problems==1?" · 1 não concluído":$" · {problems} não concluídos");
  var head=new StackPanel{Orientation=Orientation.Horizontal};var title=OneLine(Muted(caption,14));title.MaxWidth=520;head.Children.Add(title);
  void Count(int lines,string sign,string tone){if(lines==0)return;var mark=Label(sign+lines,13);mark.Foreground=Tone(tone);mark.Margin=new Thickness(8,0,0,0);mark.VerticalAlignment=VerticalAlignment.Center;head.Children.Add(mark);}
  Count(added,"+","Good");Count(removed,"−","Danger");
  if(steps.Count==0){head.Margin=new Thickness(0,0,0,14);return head;}
  var list=new StackPanel{Margin=new Thickness(0,4,0,0)};foreach(var step in steps)list.Children.Add(StepRow(step));
  bool open=Prefers("openSteps");var detail=new Expander{Header=head,Content=list,Margin=new Thickness(0,-5,0,9),IsExpanded=open!=toggledChatActivities.Contains(key)};
  void Remember(object _,RoutedEventArgs __){if(detail.IsExpanded==open)toggledChatActivities.Remove(key);else toggledChatActivities.Add(key);}
  detail.Expanded+=Remember;detail.Collapsed+=Remember;AutomationProperties.SetName(detail,"Passos do agente: "+caption);return detail;
 }
 static UIElement StepRow(JsonNode step)
 {
  var kind=S(step,"kind");var ink=S(step,"state") is "failed" or "denied"?Tone("Ink"):Tone("Muted");
  var icon=Symbol(kind switch{"read"=>"file","list"=>"folder","search"=>"search","edit" or "write"=>"pencil","delete"=>"trash","run"=>"terminal","web"=>"globe","agent"=>"bot","ask"=>"chat","memory"=>"book",_=>"plug"},14,ink);
  icon.VerticalAlignment=VerticalAlignment.Top;icon.Margin=new Thickness(0,2,10,0);DockPanel.SetDock(icon,Dock.Left);
  var text=new TextBlock{FontSize=13.5,LineHeight=20,TextWrapping=TextWrapping.Wrap,Foreground=ink};text.Inlines.Add(new System.Windows.Documents.Run(S(step,"text")));
  var subject=S(step,"detail");if(subject!=""){text.Inlines.Add(new System.Windows.Documents.Run(" "));var named=new System.Windows.Documents.Run(subject){Foreground=Tone("Ink")};if(kind=="run"){named.FontFamily=NativeTheme.Code;named.FontSize=12.5;}text.Inlines.Add(named);}
  var row=new DockPanel{Margin=new Thickness(0,0,0,6)};row.Children.Add(icon);row.Children.Add(text);return row;
 }
 // The list that the agent keeps of its own work: done, being done and what is left.
 Border PlanCard(List<JsonNode> plan)
 {
  var list=new StackPanel();
  foreach(var task in plan){
   string state=S(task,"state");var mark=PlanMark(state);mark.Margin=new Thickness(0,0,11,0);DockPanel.SetDock(mark,Dock.Left);
   var name=state=="doing"?Label(S(task,"text"),14):Muted(S(task,"text"),14);name.TextWrapping=TextWrapping.Wrap;name.VerticalAlignment=VerticalAlignment.Center;
   var row=new DockPanel{Margin=new Thickness(0,4,0,4)};row.Children.Add(mark);row.Children.Add(name);AutomationProperties.SetName(name,S(task,"text")+(state=="done"?", concluída":state=="doing"?", em andamento":", pendente"));list.Children.Add(row);
  }
  int done=plan.Count(t=>S(t,"state")=="done");var card=new Border{Child=list,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(14,9,14,9),Margin=new Thickness(0,0,0,14)};
  AutomationProperties.SetName(card,$"Tarefas do agente: {done} de {plan.Count}");return card;
 }
 FrameworkElement PlanMark(string state)
 {
  var mark=new Grid{Width=15,Height=15,VerticalAlignment=VerticalAlignment.Center};
  if(state=="done"){mark.Children.Add(new Ellipse{Fill=Tone("Muted")});mark.Children.Add(new Path{Data=Geometry.Parse("M4.3,7.8 L6.6,10.1 L10.8,5.4"),Stroke=Tone("Surface"),StrokeThickness=1.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});return mark;}
  if(state!="doing"){mark.Children.Add(new Ellipse{Stroke=Tone("Muted"),StrokeThickness=1.3,StrokeDashArray=[2.2,2]});return mark;}
  var arc=new Path{Data=Geometry.Parse("M7.5,1 A6.5,6.5 0 1 1 1,7.5"),Stroke=Tone("Ink"),StrokeThickness=1.4,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,RenderTransformOrigin=new Point(.5,.5),Width=15,Height=15};
  var turn=new RotateTransform();arc.RenderTransform=turn;mark.Children.Add(arc);
  if(SystemParameters.ClientAreaAnimation&&!Smoke)turn.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(1.4)){RepeatBehavior=RepeatBehavior.Forever});return mark;
 }
}
