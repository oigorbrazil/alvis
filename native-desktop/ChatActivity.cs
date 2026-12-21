using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Alvis.Native;
// What the agent is doing now: a title with a passing light, the time, and the steps of this stretch of work, which slide up
// as new ones arrive. When the stretch ends, the list closes into the grey line that sums it up.
public partial class MainWindow
{
 readonly Dictionary<string,LiveActivity> liveActivities=new(); // by turn: the chat is drawn again at each reading, and the motion goes on
 bool showMotion;bool Lively=>SystemParameters.ClientAreaAnimation&&(!Smoke||showMotion);
 void AddActivity(StackPanel body,JsonNode turn,string who,string place)
 {
  string id=place+S(turn,"id"),state=S(turn,"state");
  if(!Working(state)){
   if(liveActivities.Remove(id,out var previous)&&previous.Generation==generation&&state=="succeeded"&&turn["limit"] is null&&S(turn,"error")=="")
    Celebrate(body,who);
   return;
  }
  var steps=LiveSteps(turn);
  if(!liveActivities.TryGetValue(id,out var view)||view.Ink!=Tone("Ink").Color)view=liveActivities[id]=new(this,who,S(turn,"created"),Lively);
  view.Generation=generation;
  var current=steps.LastOrDefault(s=>S(s,"state")=="running")??steps.LastOrDefault();
  view.Pose=state switch{
   "needs_input"=>PetMood.Waiting,"starting"=>PetMood.Thinking,"stopping"=>PetMood.Idle,
   _=>current==null&&AnswerOf(turn)==""?PetMood.Thinking:StepMood(S(current,"kind"))};
  view.Show(state!="running"?StateName(state):steps.Count==0&&AnswerOf(turn)!=""?"Escrevendo":ActivityTitle(steps),steps);
  workingClock=view.Tick;Detach(view.Body);body.Children.Add(view.Body);
 }
 static PetMood StepMood(string kind)=>kind switch{
  "read" or "list" or "memory"=>PetMood.Reading,
  "search" or "web"=>PetMood.Searching,
  "ask"=>PetMood.Waiting,
  _=>PetMood.Working};
 void Celebrate(Panel body,string who)
 {
  if(!Lively)return;
  var face=ActivityPet(who,52,()=>PetMood.Done);
  var label=Muted("Concluído",13);label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(8,0,0,0);
  var line=Across(face,label);line.IsHitTestVisible=false;body.Children.Add(line);
  var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(260)){BeginTime=TimeSpan.FromMilliseconds(2050)};
  fade.Completed+=(_,_)=>body.Children.Remove(line);
  line.BeginAnimation(OpacityProperty,fade);
 }
 static void Detach(FrameworkElement part){if(part.Parent is Panel old)old.Children.Remove(part);}
 // The steps that are not summed up yet: the group still open, and what runs now.
 static List<JsonNode> LiveSteps(JsonNode turn)
 {
  var told=Rows(turn,"flow").Where(item=>!True(item,"live")).SelectMany(item=>(item["steps"] as JsonArray)?.Select(id=>id?.ToString()??"")??[]).ToHashSet();
  var open=Rows(turn,"flow").Where(item=>True(item,"live")).SelectMany(item=>(item["steps"] as JsonArray)?.Select(id=>id?.ToString()??"")??[]).ToHashSet();
  return Rows(turn,"steps").DistinctBy(s=>S(s,"id")).Where(s=>open.Contains(S(s,"id"))||S(s,"state")=="running"&&!told.Contains(S(s,"id"))).ToList();
 }
 static string ActivityTitle(List<JsonNode> steps)
 {
  if(steps.Count==0)return "Pensando";
  var kinds=steps.Select(s=>S(s,"kind") switch{"read" or "list"=>"Lendo os arquivos","search"=>"Pesquisando nos arquivos","edit" or "write" or "delete"=>"Alterando os arquivos","run"=>"Executando comandos","web"=>"Pesquisando na internet","tool"=>"Usando ferramentas","agent"=>"Consultando um subagente","ask"=>"Perguntando a você","memory"=>"Consultando a memória",_=>""}).Distinct().ToList();
  return kinds.Count==1&&kinds[0]!=""?kinds[0]:"Trabalhando";
 }
 // The list of a stretch that just ended closes under its summary, instead of vanishing.
 void CloseActivity(StackPanel body,JsonNode turn,string place,List<JsonNode> steps,bool open)
 {
  string id=place+S(turn,"id");
  if(steps.Count==0||!liveActivities.TryGetValue(id,out var view)||!view.Holds(S(steps[0],"id")))return;
  // Keep the final transition until AddActivity consumes it, even if the last steps just collapsed.
  if(Working(S(turn,"state")))liveActivities.Remove(id);
  if(open||!Lively||view.List.Parent!=view.Body)return;
  Detach(view.List);body.Children.Add(view.List);view.Leave();
 }
 // One step: how it stands, what it was and, when it changed files, how many lines.
 static FrameworkElement ActivityRow(JsonNode step,string who,bool moves)
 {
  string state=S(step,"state"),kind=S(step,"kind");bool wrong=state is "failed" or "denied" or "stopped",running=state=="running";
  FrameworkElement mark=running?Spinner(AgentMark(who),moves):Symbol(wrong?"close":"check",13,Tone(wrong?"Danger":"Muted"));
  var hold=new Border{Width=16,Height=20,Child=mark,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-2,9,0)};mark.HorizontalAlignment=HorizontalAlignment.Center;mark.VerticalAlignment=VerticalAlignment.Center;
  var row=new DockPanel{Margin=new Thickness(0,0,0,6)};DockPanel.SetDock(hold,Dock.Left);row.Children.Add(hold);
  foreach(var (lines,sign,tone) in new[]{(Whole(step,"removed"),"−","Danger"),(Whole(step,"added"),"+","Good")}){
   if(lines==0)continue;var count=Label(sign+lines,13);count.Foreground=Tone(tone);count.Margin=new Thickness(8,0,0,0);count.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(count,Dock.Right);row.Children.Add(count);
  }
  var text=new TextBlock{FontSize=13.5,LineHeight=20,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Tone("Muted")};text.Inlines.Add(new Run(S(step,"text")));
  if(S(step,"detail") is {Length:>0} subject){text.Inlines.Add(new Run(" "));var named=new Run(subject);if(running||wrong)named.Foreground=Tone("Ink");if(kind=="run"){named.FontFamily=NativeTheme.Code;named.FontSize=12.5;}text.Inlines.Add(named);}
  AutomationProperties.SetName(text,S(step,"text")+" "+S(step,"detail")+(running?", em andamento":wrong?", não concluído":", concluído"));row.Children.Add(text);return row;
 }
 static FrameworkElement Spinner(Brush ink,bool moves)
 {
  var turn=new RotateTransform();var arc=new Path{Data=Geometry.Parse("M7,1 A6,6 0 1 1 1,7"),Stroke=ink,StrokeThickness=1.6,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,RenderTransformOrigin=new Point(.5,.5),Width=14,Height=14,RenderTransform=turn};
  if(moves)turn.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(1.1)){RepeatBehavior=RepeatBehavior.Forever});return arc;
 }
 sealed class LiveActivity
 {
  const double Tall=208,Fade=14;
  internal readonly StackPanel Body=new(){Margin=new Thickness(0,2,0,14)};
  internal readonly Canvas List=new(){ClipToBounds=true};
  internal readonly Color Ink=Tone("Ink").Color;
  readonly StackPanel rows=new(){Margin=new Thickness(0,8,0,0)};
  readonly TranslateTransform slide=new(),light=new();
  readonly TextBlock title,clock;
  readonly Dictionary<string,(FrameworkElement Row,string Said)> shown=new();
  readonly string who;readonly bool moves;readonly DateTimeOffset? start;
  internal int Generation;
  internal PetMood Pose;
  internal LiveActivity(MainWindow owner,string who,string since,bool moves)
  {
   this.who=who;this.moves=moves;start=Moment(since);
   title=new TextBlock{FontSize=14,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Foreground=Tone("Muted")};
   if(moves){
    Color dim=Tone("Muted").Color;
    title.Foreground=new LinearGradientBrush([new(dim,0),new(dim,.35),new(Ink,.5),new(dim,.65),new(dim,1)],new Point(0,.5),new Point(1,.5)){RelativeTransform=light};
    light.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(-.65,.65,TimeSpan.FromSeconds(1.8)){RepeatBehavior=RepeatBehavior.Forever});
   }
   clock=new TextBlock{FontSize=13,Foreground=Tone("Muted"),Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
   var head=new DockPanel{LastChildFill=false};
   var pet=owner.ActivityPet(who,40,()=>Pose);pet.Margin=new Thickness(0,0,8,0);
   DockPanel.SetDock(pet,Dock.Left);head.Children.Add(pet);
   foreach(var part in new[]{title,clock}){DockPanel.SetDock(part,Dock.Left);head.Children.Add(part);}
   rows.RenderTransform=slide;List.Children.Add(rows);Body.Children.Add(head);Body.Children.Add(List);
   List.SizeChanged+=(_,e)=>{if(e.WidthChanged)rows.Width=e.NewSize.Width;};rows.SizeChanged+=(_,_)=>Fit();
  }
  internal bool Holds(string step)=>shown.ContainsKey(step);
  internal void Tick()
  {
   if(start is not {} from)return;var spent=DateTimeOffset.UtcNow-from;
   clock.Text=spent<TimeSpan.FromSeconds(2)||spent>TimeSpan.FromDays(1)?"":spent.TotalMinutes<1?$"{(int)spent.TotalSeconds} s":spent.TotalHours<1?$"{spent.Minutes} min {spent.Seconds} s":$"{(int)spent.TotalHours} h {spent.Minutes} min";
  }
  internal void Show(string doing,List<JsonNode> steps)
  {
   title.Text=doing+"…";Tick();
   var ids=steps.Select(s=>S(s,"id")).ToHashSet();
   foreach(var gone in shown.Keys.Where(id=>!ids.Contains(id)).ToArray()){rows.Children.Remove(shown[gone].Row);shown.Remove(gone);}
   for(int place=0;place<steps.Count;place++){
    string id=S(steps[place],"id"),said=steps[place].ToJsonString();bool known=shown.TryGetValue(id,out var old);
    if(known&&old.Said==said)continue;
    var row=ActivityRow(steps[place],who,moves);if(known)rows.Children.Remove(old.Row);
    rows.Children.Insert(Math.Min(place,rows.Children.Count),row);shown[id]=(row,said);if(!known)Enter(row);
   }
   List.Visibility=steps.Count==0?Visibility.Collapsed:Visibility.Visible;
  }
  void Enter(FrameworkElement row)
  {
   if(!moves)return;
   var rise=new TranslateTransform();row.RenderTransform=rise;
   rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(6,0,TimeSpan.FromMilliseconds(220)){EasingFunction=Ease});
   row.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)){FillBehavior=FillBehavior.Stop});
  }
  static readonly CubicEase Ease=new(){EasingMode=EasingMode.EaseOut};
  // The newest step stays in view: past the limit, the older ones leave under the top edge.
  void Fit()
  {
   double all=rows.ActualHeight+rows.Margin.Top,tall=Math.Min(all,Tall),to=tall-all;List.Height=tall;
   List.OpacityMask=all>Tall?new LinearGradientBrush(Colors.Transparent,Colors.Black,new Point(0,0),new Point(0,Fade)){MappingMode=BrushMappingMode.Absolute}:null;
   if(moves&&List.IsVisible)slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(to,TimeSpan.FromMilliseconds(260)){EasingFunction=Ease});
   else{slide.BeginAnimation(TranslateTransform.YProperty,null);slide.Y=to;}
  }
  internal void Leave()
  {
   List.IsHitTestVisible=false;var close=new DoubleAnimation(List.ActualHeight,0,TimeSpan.FromMilliseconds(220)){EasingFunction=Ease};
   close.Completed+=(_,_)=>{if(List.Parent is Panel old)old.Children.Remove(List);};List.BeginAnimation(FrameworkElement.HeightProperty,close);
  }
 }
}
