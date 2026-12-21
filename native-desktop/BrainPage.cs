using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alvis.Native;
// The right side of Cérebro while no note is open: every note in the brain, and the notes a note is linked to.
public partial class MainWindow
{
 BrainView? brain;JsonNode? brainMap;string brainError="";int brainTopic=-1,brainRound;readonly List<Button> brainTopics=[];Button? brainBack,brainNear,brainFar,brainRest;
 // The list is ready first; the map arrives over it and does not hold the window.
 async Task LoadBrain()
 {
  int round=++brainRound;
  try{var found=await Library(new{kind="notes",action="map"});if(round!=brainRound)return;brainMap=found;brainError="";}
  catch(Exception e){if(round!=brainRound)return;brainError=e.Message;}
  TakeBrain();if(route=="Second Brain"&&!noteEditing)RenderNote();
 }
 void TakeBrain()
 {
  if(brainMap is null)return;
  brain??=new(()=>new(Tone("Ink").Color,Tone("Muted").Color,Tone("Accent").Color,Tone("Surface").Color,Tone("Edge").Color,NativeTheme.Dark),FontFamily){Opened=id=>_=Run(()=>OpenNote(id)),Zoomed=PaintZoom};
  static int Number(JsonNode? value)=>int.TryParse(value?.ToString(),out var number)?number:-1;
  int topics=Rows(brainMap,"topics").Count();if(brainTopic>=topics)brainTopic=-1;
  brain.Load([..Rows(brainMap,"notes").Select(n=>new BrainView.Note(S(n,"id"),S(n,"title"),Number(n["topic"])))],[..(brainMap["links"] as JsonArray??[]).Select(l=>(Number(l![0]),Number(l[1])))]);brain.Topic(brainTopic);LightBrain();
 }
 // A search or a section in the list leaves only its notes bright.
 void LightBrain()
 {
  if(brain is null)return;
  if(notesQuery.Trim()!=""&&notesCatalog["found"] is JsonArray found)brain.Light(found.Select(id=>id!.ToString()));
  else if(notesGroup!="")brain.Light(Rows(brainMap,"notes").Where(n=>S(n,"group")==notesGroup).Select(n=>S(n,"id")));else brain.Light(null);
 }
 void PaintZoom(){if(brain is null||brainNear is null)return;brainNear.IsEnabled=brain.Zoom<4.99;brainFar!.IsEnabled=brain.Zoom>.61;}
 UIElement BrainPage()
 {
  if(brainMap is null)return brainError==""?new Grid():NoteSurface(EmptyPanel("book","Não foi possível montar o cérebro",brainError+" As notas continuam na lista.",Button("Tentar de novo",LoadBrain)));
  int count=Rows(brainMap,"notes").Count(),links=(brainMap["links"] as JsonArray)?.Count??0,total=int.TryParse(S(brainMap,"total"),out var all)?all:count;
  if(brain!.Parent is Panel before)before.Children.Remove(brain);
  var page=new Grid{ClipToBounds=true};page.Children.Add(brain);brain.Choose("");
  var about=Label(count==0?"Seu cérebro está vazio":$"{Counted(count,"nota")} e {(links==1?"1 ligação":$"{links} ligações")}",15,true);
  var hint=Muted(count==0?"Cada nota vira um ponto aqui, e as ligações entre elas viram linhas.":total>count?$"As {count} mais recentes, de {total} notas.":links==0?"Escreva [[título da nota]] em uma nota para ligá-la a outra.":"Arraste para girar e clique em um ponto para abrir a nota.",12.5);hint.Margin=new Thickness(0,4,0,0);
  var words=Stack(about,hint);if(count==0){var create=ActionButton("Criar nota","plus",NewNote,true);create.HorizontalAlignment=HorizontalAlignment.Left;create.Margin=new Thickness(0,14,0,0);words.Children.Add(create);}
  if(brainError!=""){var old=Muted("Não foi possível atualizar agora. Este é o último mapa lido.",12.5);old.Margin=new Thickness(0,4,0,0);words.Children.Add(old);}
  brainNear=IconButton("plus","Aproximar",()=>{brain.Scale(1.35);return Task.CompletedTask;});brainFar=IconButton("minus","Afastar",()=>{brain.Scale(1/1.35);return Task.CompletedTask;});brainRest=IconButton("refresh","Voltar à posição inicial",()=>{brain.Rest();return Task.CompletedTask;});
  var tools=Row(brainFar,brainNear,brainRest);var top=new DockPanel{Margin=new Thickness(20,16,16,0),VerticalAlignment=VerticalAlignment.Top};if(count>0){tools.VerticalAlignment=VerticalAlignment.Top;DockPanel.SetDock(tools,Dock.Right);top.Children.Add(tools);}top.Children.Add(words);page.Children.Add(top);PaintZoom();
  var legend=new WrapPanel{Margin=new Thickness(16,0,16,12),VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center};brainTopics.Clear();int place=0;
  foreach(var topic in Rows(brainMap,"topics")){
   int one=place++;var name=S(topic,"name");if(name!="")name=char.ToUpper(name[0])+name[1..];var dot=new System.Windows.Shapes.Ellipse{Width=9,Height=9,Fill=Brush(BrainView.ToneOf(one)),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)};var label=OneLine(Label(name,12.5));label.MaxWidth=190;var amount=Muted(S(topic,"count"),12);amount.Margin=new Thickness(6,0,0,0);
   var button=Plain(Beside(dot,label,amount),$"Assunto {name}, {S(topic,"count")} notas",()=>{ChooseTopic(brainTopic==one?-1:one);return Task.CompletedTask;});button.Padding=new Thickness(9,5,10,5);button.Margin=new Thickness(1);Corner.SetRadius(button,new CornerRadius(8));button.ToolTip="Mostrar só este assunto";brainTopics.Add(button);legend.Children.Add(button);
  }
  page.Children.Add(legend);PaintTopics();
  AutomationProperties.SetName(brain,count==0?"Cérebro sem notas":$"Cérebro com {Counted(count,"nota")}. As setas giram, mais e menos aproximam e afastam. A lista ao lado abre as mesmas notas.");
  return page;
 }
 static StackPanel Beside(params UIElement[] parts){var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};foreach(var part in parts)row.Children.Add(part);return row;}
 void ChooseTopic(int one){brainTopic=one;brain?.Topic(one);PaintTopics();}
 void PaintTopics(){for(int i=0;i<brainTopics.Count;i++){bool on=i==brainTopic;brainTopics[i].Background=on?Tone("Selection"):Tone("Surface");brainTopics[i].Opacity=on||brainTopic<0?1:.6;AutomationProperties.SetItemStatus(brainTopics[i],on?"Selecionado":"");}}
 Task ShowBrain(){if(!LeaveNote())return Task.CompletedTask;currentNote=null;noteEditing=false;RenderNote();brain?.Focus();return Task.CompletedTask;}
 // What the open note points to and what points to it.
 UIElement? LinkedNotes(string id)
 {
  var notes=Rows(brainMap,"notes").ToList();int at=notes.FindIndex(n=>S(n,"id")==id);if(at<0)return null;
  var near=(brainMap!["links"] as JsonArray??[]).Select(l=>(A:int.Parse(l![0]!.ToString()),B:int.Parse(l[1]!.ToString()))).Where(l=>l.A==at||l.B==at).Select(l=>l.A==at?l.B:l.A).Distinct().OrderBy(n=>S(notes[n],"title"),StringComparer.CurrentCultureIgnoreCase).ToList();if(near.Count==0)return null;
  var row=new WrapPanel{Margin=new Thickness(-3,0,0,0)};foreach(int one in near){
   var note=notes[one];var tone=BrainView.ToneOf(int.Parse(S(note,"topic")));var dot=new System.Windows.Shapes.Ellipse{Width=8,Height=8,Fill=tone==""?Tone("Muted"):Brush(tone),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)};var name=OneLine(Label(S(note,"title"),12.5));name.MaxWidth=300;
   var button=Plain(Beside(dot,name),"Abrir "+S(note,"title"),()=>OpenNote(S(note,"id")));button.HorizontalAlignment=HorizontalAlignment.Left;button.Background=Tone("Selection");button.Padding=new Thickness(10,6,11,6);button.Margin=new Thickness(3);button.ToolTip=S(note,"title");Corner.SetRadius(button,new CornerRadius(8));row.Children.Add(button);
  }
  var title=Label("Notas ligadas",13,true);title.Margin=new Thickness(0,0,0,8);return new Border{Child=Stack(title,row),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Margin=new Thickness(0,20,0,10),Padding=new Thickness(0,16,0,0)};
 }
}
