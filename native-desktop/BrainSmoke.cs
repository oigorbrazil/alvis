using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ExerciseBrain()
 {
  void Check(bool right,string wrong){if(!right)throw new IOException(wrong);}
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  async Task Until(Func<bool> ready,string wrong){for(int i=0;i<200;i++){if(ready())return;await Task.Delay(25);}throw new IOException(wrong);}
  const string atlas="30-Projetos/decisoes-atlas.md",work="10-Trabalho/entregas.md";
  await Until(()=>brain?.IsLoaded==true&&brain.Drawn>0,"O cérebro não apareceu na página.");var view=brain!;
  Check(view.Notes.Count==Rows(brainMap,"notes").Count()&&view.Notes.Count>30&&view.Links>30,"O cérebro não trouxe todas as notas e ligações.");
  Check(view.Notes.All(n=>double.IsFinite(n.X+n.Y+n.Z)&&Math.Abs(n.X)<1.05&&Math.Abs(n.Y)<.9&&Math.Abs(n.Z)<.75),"Há uma nota fora do cérebro.");
  await Task.Delay(BrainView.Animated?1900:50);int drawn=view.Drawn;await Task.Delay(400);Check(!BrainView.Animated||view.Drawn>drawn,"O cérebro está parado.");await Screenshot("--brain-screenshot");
  // The point of a note is where it is drawn, and the list points at it.
  var place=view.PlaceOf(atlas)!.Value;Check(new Rect(view.RenderSize).Contains(place)&&view.Near(place)>=0,"A nota não pode ser alcançada com o mouse.");view.Point(atlas);Check(view.Hovered==atlas,"A lista não aponta para a nota no cérebro.");view.Point("");Check(view.Hovered=="","A nota continuou destacada.");
  Check(brainTopics.Count>=4,"Os assuntos não apareceram.");await InvokeNativeButton(brainTopics[1]);Check(brainTopic==1,"O assunto não filtrou o cérebro.");await Settle();await Screenshot("--brain-topic-screenshot");await InvokeNativeButton(brainTopics[1]);Check(brainTopic==-1,"O assunto continuou selecionado.");
  await InvokeNativeButton(brainNear!);Check(view.Zoom>1.3,"O cérebro não aproximou.");await InvokeNativeButton(brainFar!);double turned=view.Turned;view.Push(80,0);Check(view.Turned>turned,"O cérebro não girou.");await InvokeNativeButton(brainRest!);Check(view.Zoom==1&&Math.Abs(view.Turned-turned)<.001,"O cérebro não voltou à posição inicial.");
  var (wide,least)=(Width,MinWidth);MinWidth=600;Width=700;await Settle();await Task.Delay(120);Check(view.ActualWidth>200,"O cérebro não cabe na janela estreita.");await Screenshot("--brain-narrow-screenshot");Width=wide;MinWidth=least;await Until(()=>Math.Abs(ActualWidth-wide)<2,"A janela não voltou ao tamanho.");await Settle();
  view.Opened!(work);await Until(()=>S(currentNote,"id")==work,"O clique no cérebro não abriu a nota.");await Settle();var linked=Descendants<Button>(noteReader!).FirstOrDefault(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Abrir Decisões do projeto Atlas");Check(linked is not null,"As notas ligadas não apareceram.");
  await Screenshot("--brain-note-screenshot");await InvokeNativeButton(linked!);Check(S(currentNote,"id")==atlas,"A nota ligada não abriu.");await InvokeNativeButton(brainBack!);Check(currentNote is null&&view.IsVisible,"O cérebro não voltou.");
  // Both providers wear their own mark in the rail.
  Check(quotaRail!.Children.Count==3&&Descendants<System.Windows.Shapes.Path>(quotaRail).Count(p=>marks.ContainsValue(p.Data))==3,"A barra não mostra as marcas dos provedores.");
 }
}
