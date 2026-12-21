using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Alvis.Native;
// How full the conversation is: a small meter under the message, a panel over it and a section beside the messages, all with the same numbers.
public partial class MainWindow
{
 static readonly CultureInfo brazil=CultureInfo.GetCultureInfo("pt-BR");
 sealed record ContextPiece(string Name,double Count,string Tone,string Tip="",string Kind="used",bool Guess=false);
 JsonNode? contextData,contextLast;string contextKey="",contextChat="",contextUsed="";double contextShare;bool contextWorking;int contextAsk;Action? contextFill;

 // Each answer is measured by its provider. Claude also tells what fills it, read from the saved session without sending anything.
 void UpdateContextUsage(List<JsonNode> turns)
 {
  if(contextChat!=chat){contextChat=chat;contextData=null;contextKey="";}
  var last=turns.LastOrDefault();contextLast=turns.LastOrDefault(t=>Number(t["contextUsage"],"windowTokens")>0)?["contextUsage"]?.DeepClone();contextWorking=activeRequest!="";
  bool summing=S(last?["contextUsage"],"compaction")=="running";PaintContext(summing);
  var key=S(last,"id")+S(last,"state");if(key==contextKey||contextWorking)return;contextKey=key;if(last is not null)_=RefreshContext();
 }
 void PaintContext(bool summing=false)
 {
  var usage=contextData?["usage"];double used=usage is null?Number(contextLast,"usedTokens"):Number(usage,"used"),window=usage is null?Number(contextLast,"windowTokens"):Number(usage,"window");
  var before=(contextUsed,contextShare);contextShare=window<=0?0:Math.Min(1,used/window);
  contextUsed=summing?"resumindo…":window<=0||used<=0?"":(usage is null&&True(contextLast,"estimated")?"≈ ":"")+Math.Round(contextShare*100)+"%";
  if(before!=(contextUsed,contextShare))paintComposer?.Invoke();
 }
 async Task RefreshContext(int? compact=null)
 {
  int ask=++contextAsk;var epoch=generation;var selected=chat;var body=new JsonObject{["action"]="context",["project"]=project,["chat"]=selected,["provider"]=ChatProvider,["detail"]=true};if(compact is {} size)body["compact"]=size;
  try{
   var data=await api.Call("/api/agent-workspace",body,retryRead:compact is null);if(ask!=contextAsk||epoch!=generation||chat!=selected)return;
   contextData=data;if(panelData is not null)panelData["context"]=data["context"]?.DeepClone();PaintContext();contextFill?.Invoke();if(panelData is not null)PaintPanel();
  }catch(Exception e)when(e is IOException or InvalidOperationException or System.Net.Http.HttpRequestException or TaskCanceledException){if(compact is not null)throw;} // the measure of the answer itself is still there
 }

 static string Share(double part,double whole,string form)=>whole<=0?"":(part/whole).ToString(form,brazil).Replace("\u00A0","").Replace(" ","");
 List<ContextPiece> ContextPieces(JsonNode? context,double used,double window,bool guess)
 {
  string[] tones=["Part1","Part2","Part3","Part4"];var found=new List<ContextPiece>();
  if(contextData?["usage"] is {} usage&&Rows(usage,"rows").Any()){
   foreach(var row in Rows(usage,"rows")){var kind=S(row,"kind");found.Add(new(S(row,"name"),Number(row,"tokens"),kind=="used"?found.Count<tones.Length?tones[found.Count]:"Muted":kind=="free"?"Edge":"Muted","",kind));}return found;
  }
  if(context?["parts"] is not {} parts)found.Add(new("Usado",used,"Part1","","used",guess));
  else{
   var provided=ProviderName(S(context,"provider"));
   found.AddRange(new ContextPiece[]{
    new("Sistema e ferramentas do "+provided,Number(parts,"provider"),"Part1","Instruções do próprio provedor, ferramentas e o que ele leu. É o total medido menos o que o Alvis enviou.","used",true),
    new("Instruções do agente",Number(parts,"instructions"),"Part2","O que este agente sempre segue.","used",true),
    new("Memórias e histórico",Number(parts,"shared"),"Part3","Memórias, resumo da conversa e orientações que o Alvis acrescenta ao pedido.","used",true),
    new("Mensagens",Number(parts,"asked")+Number(parts,"answered"),"Part4","Seus pedidos e as respostas.","used",true)}.Where(p=>p.Count>0).OrderByDescending(p=>p.Count));
  }
  found.Add(new("Espaço livre",Math.Max(0,window-used),"Edge","","free",guess));return found;
 }
 static double Dim(ContextPiece piece)=>piece.Kind is "reserve" or "later"?.5:1;
 // "Full" is the panel over the message: it also has the size of the automatic summary, the shares and the lists.
 string ContextBody(StackPanel content,JsonNode? context,bool full)
 {
  double side=full?16:8;var usage=contextData?["usage"];double window=usage is null?Number(context,"window"):Number(usage,"window"),used=usage is null?Number(context,"used"):Number(usage,"used");bool working=True(context,"working"),guess=usage is null&&True(context,"estimated");
  if(window<=0){
   var empty=Muted(chat==""?"Envie uma mensagem para ver o uso do contexto.":working?"A medição chega quando esta resposta terminar.":"O provedor ainda não mediu esta conversa.",full?13:12);empty.Margin=new Thickness(side,2,side,8);content.Children.Add(empty);
   if(full)content.Children.Add(CompactChooser(context,window));return chat==""?"Sem mensagens":"Sem medição";
  }
  var about=guess?"≈ ":"";double share=Math.Min(1,used/window);var percent=about+Share(share,1,"P0");
  var total=Label(percent+" usado",full?14:13,true);if(share>=.8)total.Foreground=Tone(share>=.95?"Danger":"Warn");var sizes=Muted($"{about}{Tokens(used)} / {Tokens(window)}",full?13:12);sizes.ToolTip=$"{used.ToString("N0",brazil)} de {window.ToString("N0",brazil)} tokens";
  var top=new DockPanel{Margin=new Thickness(side,2,side,8)};DockPanel.SetDock(sizes,Dock.Right);top.Children.Add(sizes);top.Children.Add(total);content.Children.Add(top);
  var pieces=ContextPieces(context,used,window,guess);
  var bar=new Grid{Height=full?4:6,Margin=new Thickness(side,0,side,full?10:8)};AutomationProperties.SetName(bar,"Uso do contexto: "+percent);
  var strips=pieces.Where(p=>p.Kind!="later"&&p.Count>0).OrderBy(p=>p.Kind=="used"?0:p.Kind=="reserve"?2:1).ToList();
  foreach(var piece in strips){
   bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(piece.Count,GridUnitType.Star),MinWidth=3});
   var strip=new Border{Background=Tone(piece.Tone),Opacity=Dim(piece),CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,piece==strips[^1]?0:1.5,0),ToolTip=$"{piece.Name} · {Tokens(piece.Count)}"};Grid.SetColumn(strip,bar.ColumnDefinitions.Count-1);bar.Children.Add(strip);
  }
  content.Children.Add(bar);if(full)content.Children.Add(CompactChooser(context,window));
  string before="used";
  foreach(var piece in pieces.Where(p=>full||p.Kind!="later")){
   var dot=new Border{Width=full?10:8,Height=full?10:8,CornerRadius=new CornerRadius(2),Background=Tone(piece.Tone),Opacity=Dim(piece),Margin=new Thickness(0,0,full?13:9,0),VerticalAlignment=VerticalAlignment.Center};
   var line=new DockPanel{Background=Brushes.Transparent};DockPanel.SetDock(dot,Dock.Left);line.Children.Add(dot);
   if(full){var part=Label(piece.Kind=="later"?"—":Share(piece.Count,window,"P1"),13);part.Width=52;part.TextAlignment=TextAlignment.Right;DockPanel.SetDock(part,Dock.Right);line.Children.Add(part);}
   var value=Muted((piece.Guess?"≈ ":"")+Tokens(piece.Count),full?13:12);DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);var name=OneLine(Label(piece.Name,full?13:12.5));if(full)name.Foreground=Tone("Muted");name.Margin=new Thickness(0,0,8,0);line.Children.Add(name);
   double space=before!=piece.Kind&&full&&(before=="used"||piece.Kind=="later")?16:full?4:3;before=piece.Kind;
   content.Children.Add(new Border{Child=line,Background=Brushes.Transparent,Padding=new Thickness(side,space,side,full?4:3),ToolTip=piece.Tip==""?piece.Name:piece.Tip});
  }
  if(full)foreach(var group in Rows(usage,"groups"))content.Children.Add(ContextGroup(group));
  var notes=new List<string>();double compacts=Number(context,"compacts");
  if(True(context,"stale")&&usage is null)notes.Add(working?"Medição anterior. Atualiza quando esta resposta terminar.":"Medição de "+DateLabel(S(context,"measured"),true)+". A próxima resposta atualiza.");
  else if(compacts>0&&usage is null)notes.Add(used>=compacts?$"O {ProviderName(S(context,"provider"))} resume a conversa ao terminar esta resposta.":$"Faltam {Tokens(compacts-used)} para o {ProviderName(S(context,"provider"))} resumir a conversa sozinho.");
  if(S(context,"compacted")!="")notes.Add("Último resumo: "+DateLabel(S(context,"compacted"),true)+".");
  if(full&&!True(context,"stale"))notes.Add("Medido na resposta de "+DateLabel(S(context,"measured"),true)+". Atualiza quando a próxima terminar.");
  if(notes.Count>0){var note=Muted(string.Join("\n",notes),12);note.Margin=new Thickness(side,full?12:7,side,6);content.Children.Add(note);}
  if(chat!=""&&!VoiceChat&&reset is not null){
   bool asked=reset.IsChecked==true;var renew=ActionButton(asked?"Manter o contexto atual":"Começar com contexto novo",asked?"undo":"refresh",()=>{reset!.IsChecked=!asked;contextFill?.Invoke();return Task.CompletedTask;});
   renew.ToolTip="No próximo pedido, inicia uma sessão nova no provedor com o resumo desta conversa. As mensagens continuam aqui.";renew.Margin=new Thickness(side,full?6:4,side,6);renew.FontSize=12.5;content.Children.Add(renew);
  }
  return percent;
 }
 UIElement CompactChooser(JsonNode? context,double window)
 {
  var provider=ChatProvider;int now=Whole(contextData,"compact");var usage=contextData?["usage"];double size=now>0?0:provider=="codex"?window*.8:usage is null?0:window;
  var steps=Rows(contextData,"steps").Select(s=>(int)(double)s).ToList();if(now>0&&!steps.Contains(now)){steps.Add(now);steps.Sort();}
  var choices=new List<(string,string)>{("0",size>0?$"Automático ({Tokens(size)})":"Automático")};choices.AddRange(steps.Select(s=>(s.ToString(),Tokens(s))));
  var box=SavedChoice("Compactar automaticamente",[..choices],now.ToString(),value=>RefreshContext(int.Parse(value)));CompactChoice(box);box.FontSize=13;box.IsEnabled=contextData is not null;box.Margin=new Thickness(0,0,-6,0);
  var title=OneLine(Label("Compactar automaticamente",13,true));title.Margin=new Thickness(0,0,8,0);title.ToolTip=title.Text;
  var line=new DockPanel();DockPanel.SetDock(box,Dock.Right);line.Children.Add(box);line.Children.Add(title);
  var note=Muted($"Um valor menor consome menos do seu limite. O {ProviderName(provider)} resume as mensagens mais antigas mais cedo. Vale para todas as conversas com ele.",12.5);note.Margin=new Thickness(0,3,0,8);
  var both=Stack(line,note);both.Margin=new Thickness(16,0,16,2);return both;
 }
 readonly HashSet<string> contextOpened=[];
 UIElement ContextGroup(JsonNode group)
 {
  string name=S(group,"name");bool open=contextOpened.Contains(name);var arrow=Symbol(open?"chevron-down":"chevron",11,Tone("Muted"));arrow.Margin=new Thickness(0,0,12,0);
  var line=new DockPanel();DockPanel.SetDock(arrow,Dock.Left);var count=Label(S(group,"count"),13);DockPanel.SetDock(count,Dock.Right);line.Children.Add(arrow);line.Children.Add(count);line.Children.Add(OneLine(Muted(name,13)));
  var head=Plain(line,"Lista de "+name,()=>{if(!contextOpened.Remove(name))contextOpened.Add(name);contextFill?.Invoke();return Task.CompletedTask;});head.Padding=new Thickness(7,5,7,5);head.Margin=new Thickness(9,0,9,0);head.HorizontalContentAlignment=HorizontalAlignment.Stretch;AutomationProperties.SetHelpText(head,(open?"Aberta, ":"Recolhida, ")+S(group,"count"));
  var all=Stack(head);if(!open)return all;
  foreach(var item in Rows(group,"items").OrderByDescending(i=>Number(i,"tokens"))){
   var row=new DockPanel{Margin=new Thickness(39,2,16,2)};var size=Muted(Tokens(Number(item,"tokens")),12);DockPanel.SetDock(size,Dock.Right);row.Children.Add(size);var text=OneLine(Muted(S(item,"name"),12));text.ToolTip=S(item,"name");text.Margin=new Thickness(0,0,8,0);row.Children.Add(text);all.Children.Add(row);
  }
  return all;
 }
 void OpenContext(FrameworkElement from)
 {
  var body=new StackPanel{Margin=new Thickness(0,12,0,10)};var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Max(240,Math.Min(640,ActualHeight-150)),Focusable=false};
  void Fill()
  {
   var at=scroll.VerticalOffset;body.Children.Clear();var title=Label("Contexto",14,true);title.Margin=new Thickness(16,0,16,12);body.Children.Add(title);
   ContextBody(body,contextData?["context"]??panelData?["context"],true);scroll.ScrollToVerticalOffset(at);
  }
  contextFill=Fill;Fill();OpenFlyout(from,"Contexto da conversa",scroll,360,above:true,right:true);var shown=flyout;if(shown is null){contextFill=null;return;}
  shown.Closed+=(_,_)=>{if(contextFill==Fill)contextFill=null;};_=RefreshContext();
 }
 static Border ContextMeter(double share,Brush tone)
 {
  var fill=new Border{Width=share<=0?0:Math.Max(6,Math.Min(1,share)*24),HorizontalAlignment=HorizontalAlignment.Left,Background=tone,CornerRadius=new CornerRadius(4),Margin=new Thickness(2)};
  return new(){Width=28,Height=12,CornerRadius=new CornerRadius(6),Background=Tone("Edge"),Child=fill,VerticalAlignment=VerticalAlignment.Center};
 }
}
