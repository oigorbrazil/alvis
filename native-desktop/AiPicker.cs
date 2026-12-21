using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
// Who answers: one button with the model and the effort. Its panel has the providers on the left and, on the right, the models of the open one.
public partial class MainWindow
{
 static readonly string[] providerKeys=["claude","codex","agy"];
 // Antigravity only where its CLI is installed: the service lists its models then.
 IEnumerable<string> ShownProviders=>providerKeys.Where(p=>p!="agy"||AiOf(p) is not null);
 // "Now" has provider, model, effort, speed and, for another agent, its name. Without "Provider" only the models of the current one show up.
 sealed record AiPick(string What,bool Above,Func<JsonObject> Now,Action<string>? Provider,Action<string> Model,Action<string>? Effort=null,Action<string>? Speed=null,Func<IEnumerable<(JsonNode Agent,bool On,Action Choose)>>? Agents=null,bool Types=false);
 sealed class AiView{public required FrameworkElement View;public required Action Paint;}

 JsonNode Ais=>projectData["ais"] is JsonArray{Count:>0}?projectData:spacesData;
 JsonNode? AiOf(string provider)=>Rows(Ais,"ais").FirstOrDefault(a=>S(a,"provider")==provider);
 IEnumerable<JsonNode> ModelsOf(string provider)=>Rows(AiOf(provider),"models");
 string UsualModel(string provider)=>S(ModelsOf(provider).FirstOrDefault(),"id");
 string ModelName(string provider,string model)=>model==""?"Padrão":ModelsOf(provider).FirstOrDefault(m=>S(m,"id")==model) is {} known?S(known,"name"):model;
 // Nobody chose: the model that the CLI itself is set to use, when it says which.
 string ShownModel(string provider,string model)=>model!=""?ModelName(provider,model):S(AiOf(provider),"usual") is {Length:>0} usual?ModelName(provider,usual):ProviderName(provider)+" padrão";
 static string EffortName(string effort)=>effortChoices.First(e=>e.Value==effort).Label;
 // Only Codex sells speed inside the plan, and not for every model.
 bool HasSpeed(string provider,string model)=>provider=="codex"&&(ModelsOf(provider).FirstOrDefault(m=>S(m,"id")==(model!=""?model:S(AiOf(provider),"usual"))) is not {} known||True(known,"fast"));

 static ContextMenu? droppedMenu;
 AiView AiPicker(AiPick pick)
 {
  Button button=null!;button=Plain(new TextBlock(),"Modelo "+pick.What,()=>{OpenAiPicker(pick,button);return Task.CompletedTask;});
  button.Padding=new Thickness(8,5,8,5);button.VerticalAlignment=VerticalAlignment.Center;button.HorizontalAlignment=HorizontalAlignment.Left;Corner.SetRadius(button,new CornerRadius(8));
  void Paint()
  {
   var now=pick.Now();string provider=S(now,"provider"),model=S(now,"model"),name=ShownModel(provider,model),effort=S(now,"effort"),who=S(now,"agent") is {Length:>0} agent?agent:ProviderName(provider);bool fast=S(now,"speed")=="fast"&&HasSpeed(provider,model);
   var title=OneLine(Label(name,13));title.MaxWidth=200;var row=Across(title);
   foreach(var word in new[]{effort==""?"":EffortName(effort),fast?"Rápido":""}.Where(w=>w!="")){var more=Muted(word,13);more.Margin=new Thickness(7,0,0,0);row.Children.Add(more);}
   button.Content=row;button.ToolTip=$"Quem responde: {who}\nEscolher o provedor, o modelo e o esforço";AutomationProperties.SetHelpText(button,$"{who}, {name}"+(pick.Effort is null?"":", esforço "+EffortName(effort).ToLowerInvariant())+(fast?", rápido":""));
  }
  Paint();return new AiView{View=button,Paint=Paint};
 }

 JsonNode? aiVersions;
 static readonly Dictionary<string,string> cliNames=new(){["claude"]="Claude Code",["codex"]="Codex CLI",["agy"]="Antigravity CLI"};
 void OpenAiPicker(AiPick pick,FrameworkElement from)
 {
  string open=S(pick.Now(),"provider");bool older=false;var search=new TextBox{FontSize=13,MaxLength=120};
  var side=new StackPanel{Margin=new Thickness(7,9,7,9)};var name=Label("",14,true);var version=Muted("",12);version.Margin=new Thickness(0,2,0,0);var list=new StackPanel{Margin=new Thickness(6,2,6,6)};var foot=new StackPanel{Margin=new Thickness(14,8,8,8)};
  AutomationProperties.SetName(search,"Buscar modelos");var field=PromptField(search,"Buscar modelos",13);search.Margin=new Thickness(0);search.Padding=new Thickness(9,7,9,7);((FrameworkElement)field.Children[1]).Margin=new Thickness(12,8,0,0);
  var heading=Stack(name,version);heading.Margin=new Thickness(14,12,14,10);
  var box=new Border{Child=field,Background=Tone("InputSurface"),CornerRadius=new CornerRadius(8),Margin=new Thickness(8,0,8,4)};
  var edge=new Border{BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Child=foot};
  var right=new DockPanel();foreach(var top in new FrameworkElement[]{heading,box}){DockPanel.SetDock(top,Dock.Top);right.Children.Add(top);}DockPanel.SetDock(edge,Dock.Bottom);right.Children.Add(edge);
  right.Children.Add(new ScrollViewer{Content=list,MaxHeight=330,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false});
  var body=new DockPanel();if(pick.Provider is not null){var rail=new Border{Child=side,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,0,1,0)};DockPanel.SetDock(rail,Dock.Left);body.Children.Add(rail);}body.Children.Add(right);

  Button Face(UIElement mark,string title,bool on,Func<Task> action)
  {
   var button=IconButton("plus",title,action,38);button.Content=mark;button.Margin=new Thickness(0,0,0,4);button.Background=on?Tone("Selection"):Brushes.Transparent;AutomationProperties.SetItemStatus(button,on?"Aberto":"");return button;
  }
  void Side()
  {
   side.Children.Clear();var now=pick.Now();bool other=S(now,"agent")!="";
   foreach(var provider in ShownProviders)side.Children.Add(Face(Symbol(ProviderIcon(provider),20),ProviderName(provider),provider==open&&!other,()=>{open=provider;older=false;search.Clear();Fill();return Task.CompletedTask;}));
   foreach(var (agent,on,choose) in pick.Agents?.Invoke()??[])side.Children.Add(Face(Avatar(Rows(catalog,"bots").FirstOrDefault(b=>S(b,"id")==S(agent,"id"))??agent,24),"Responder como "+S(agent,"name"),on,()=>{choose();CloseFlyout();return Task.CompletedTask;}));
   side.Children.Add(Face(Symbol("plus",16,Tone("Muted")),"Conectar contas",false,()=>{CloseFlyout();return OpenAppSettings("accounts");}));
  }
  Button Line(string title,bool on,Action choose,string badge="",string spoken="")
  {
   var mark=new Border{Width=16,Height=16,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1.2),BorderBrush=Tone(on?"Ink":"Muted"),Background=on?Tone("Ink"):Brushes.Transparent,VerticalAlignment=VerticalAlignment.Center,Child=on?Symbol("check",10,Tone("Popup")):null,Opacity=on?1:.6};
   var text=OneLine(Label(title,13.5,true));text.Margin=new Thickness(9,0,0,0);text.MaxWidth=210;var row=Across(mark,text);
   if(badge!=""){var tag=new Border{Child=Muted(badge,11),Background=Tone("InputSurface"),CornerRadius=new CornerRadius(8),Padding=new Thickness(6,1,6,1),Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center};row.Children.Add(tag);}
   var button=Plain(row,spoken==""?title:spoken,()=>{choose();Fill();return Task.CompletedTask;});button.Padding=new Thickness(9,6,9,6);button.HorizontalContentAlignment=HorizontalAlignment.Left;AutomationProperties.SetItemStatus(button,on?"Escolhido":"");return button;
  }
  void Choose(string model){if(pick.Provider is not null&&(S(pick.Now(),"provider")!=open||S(pick.Now(),"agent")!=""))pick.Provider(open);pick.Model(model);}
  void Models()
  {
   list.Children.Clear();var now=pick.Now();bool here=S(now,"provider")==open&&S(now,"agent")=="";string model=S(now,"model"),usual=S(AiOf(open),"usual"),chosen=here?model==""?usual:model:" ",words=search.Text.Trim();
   var models=ModelsOf(open).ToList();var found=models.Where(m=>words==""||S(m,"name").Contains(words,StringComparison.CurrentCultureIgnoreCase)||S(m,"id").Contains(words,StringComparison.OrdinalIgnoreCase)).ToList();
   if(usual==""&&words=="")list.Children.Add(Line("Padrão do "+ProviderName(open),here&&model=="",()=>Choose("")));
   if(here&&model!=""&&models.All(m=>S(m,"id")!=model)&&(words==""||model.Contains(words,StringComparison.OrdinalIgnoreCase)))list.Children.Add(Line(model,true,()=>Choose(model)));
   Button Of(JsonNode m)=>Line(S(m,"name"),S(m,"id")==chosen,()=>Choose(S(m,"id")),S(m,"id")==usual?"padrão":"");
   foreach(var one in found.Where(m=>words!=""||True(m,"main")))list.Children.Add(Of(one));
   var old=found.Where(m=>words==""&&!True(m,"main")).ToList();
   if(old.Count>0){
    var text=Label("Modelos anteriores",13.5,true);text.Margin=new Thickness(25,0,0,0);var number=new Border{Child=Muted(old.Count.ToString(),11),Background=Tone("InputSurface"),CornerRadius=new CornerRadius(8),Padding=new Thickness(6,1,6,1),Margin=new Thickness(8,0,0,0)};
    var line=new DockPanel();var arrow=Symbol(older?"chevron-up":"chevron-down",12,Tone("Muted"));DockPanel.SetDock(arrow,Dock.Right);line.Children.Add(arrow);line.Children.Add(Across(text,number));
    var more=Plain(line,"Modelos anteriores",()=>{older=!older;Models();return Task.CompletedTask;});more.Padding=new Thickness(9,6,9,6);more.HorizontalContentAlignment=HorizontalAlignment.Stretch;AutomationProperties.SetHelpText(more,older?"Aberto":old.Count+" modelos");list.Children.Add(more);
    if(older||old.Any(m=>S(m,"id")==chosen))foreach(var one in old.Where(m=>older||S(m,"id")==chosen))list.Children.Add(Of(one));
   }
   if(words!=""&&pick.Types&&models.All(m=>!S(m,"id").Equals(words,StringComparison.OrdinalIgnoreCase)))list.Children.Add(Line("Usar “"+words+"”",false,()=>{Choose(words);search.Clear();},"",words));
   else if(list.Children.Count==0){var none=Muted("Nenhum modelo com esse nome.",13);none.Margin=new Thickness(9,8,9,8);list.Children.Add(none);}
  }
  void Foot()
  {
   foot.Children.Clear();var now=pick.Now();
   void Row(string title,(string,string)[] choices,string key,Action<string> change)
   {
    var line=new DockPanel{MinHeight=34};var choice=Choice(title,choices,S(now,key),change);choice.Margin=new Thickness(0);choice.MinWidth=138;choice.MinHeight=30;choice.FontSize=13;choice.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(choice,Dock.Right);line.Children.Add(choice);line.Children.Add(Muted(title,13));foot.Children.Add(line);
   }
   if(pick.Effort is not null)Row("Esforço",effortChoices,"effort",pick.Effort);
   if(pick.Speed is not null&&S(now,"provider")==open&&HasSpeed(open,S(now,"model"))){Row("Velocidade",[("","Padrão"),("fast","Rápida")],"speed",pick.Speed);((FrameworkElement)foot.Children[^1]).ToolTip="A rápida responde antes e gasta mais da sua cota.";}
   edge.Visibility=foot.Children.Count==0?Visibility.Collapsed:Visibility.Visible;
  }
  void About(){name.Text=ProviderName(open);var number=S(aiVersions?["versions"],open);version.Text=number==""?cliNames[open]:$"{number} ({cliNames[open]})";}
  void Fill(){About();if(pick.Provider is not null)Side();Models();Foot();}
  search.TextChanged+=(_,_)=>Models();
  search.PreviewKeyDown+=(_,e)=>{if(e.Key is not(Key.Enter or Key.Down))return;e.Handled=true;var first=list.Children.OfType<Button>().FirstOrDefault();if(e.Key==Key.Down)first?.Focus();else if(search.Text.Trim()!="")first?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));};
  Fill();OpenFlyout(from,"Escolher o modelo",body,pick.Provider is null?300:352,pick.Above,pick.Above);
  if(aiVersions is null)_=Versions();async Task Versions(){try{aiVersions=await api.Call("/api/agent-workspace",new{action="ai-versions"},retryRead:true);About();}catch(Exception e)when(e is System.IO.IOException or InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException){}}
 }
}
