using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ExerciseRoster()
 {
  var keep=notices.ToList();var chosenTabs=behavior["rosterTabs"]?.DeepClone();var chosenOrder=behavior["rosterOrder"]?.DeepClone();string team="",folder="";
  void Check(bool ok,string message){if(!ok)throw new IOException("Lista de agentes: "+message+" "+string.Join(" | ",Names()));}
  async Task Idle()=>await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
  List<Button> Lines()=>Descendants<Button>(page).Where(b=>b.IsVisible&&b.Height==62).ToList();
  List<string> Names()=>Lines().Select(b=>AutomationProperties.GetName(b)).ToList();
  string Says(string name)=>string.Join(" ",Descendants<TextBlock>(Lines().First(b=>AutomationProperties.GetName(b)==name)).Select(t=>t.Text));
  Button Named(string name)=>Descendants<Button>(page).First(b=>b.IsVisible&&AutomationProperties.GetName(b)==name&&b.Height!=62);
  static MenuItem Entry(ItemsControl menu,string name)=>menu.Items.OfType<MenuItem>().First(i=>i.Header?.ToString()==name);
  void Pick(ItemsControl menu,string name)=>Entry(menu,name).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
  try{
   notices.Clear();behavior.Remove("rosterTabs");behavior.Remove("rosterOrder");rosterTab="all";ClearRosterFilter();
   await Agents();await Idle();
   var bots=Rows(catalog,"bots").ToList();var first=bots.First(b=>S(b,"latest_preview")!="");string known=S(first,"name");
   team=S(await Workspace("group",new{op="save",name="Planejamento",members=bots.Take(2).Select(b=>S(b,"id")).ToArray(),leader=S(bots[0],"id")}),"id");
   folder=S(await Workspace("group",new{op="folder",name="Produto"}),"id");await Organize(new{op="move",id=team,folder});
   await Idle();
   var background=rosterScroll!.ContextMenu!;
   Check(Entry(background,"Ordenar conversas").Items.Count==3&&!Entry(background,"Marcar todas como lidas").IsEnabled&&Entry(background,"Grupos excluídos").HasItems,"menu da área vazia incompleto.");
   foreach(var (label,kind) in new[]{(known,"agente"),("Planejamento","grupo")}){
    var rowMenu=Lines().First(b=>AutomationProperties.GetName(b)==label).ContextMenu!;
    Check(Named("Ações de "+label).ContextMenu==rowMenu,"menus diferentes para "+kind);
    foreach(var command in new[]{"Renomear "+kind,"Duplicar "+kind,"Mover para pasta","Excluir "+kind})
     Check(Entry(rowMenu,command).IsEnabled,"ação indisponível para "+kind);
    Check(Entry(Entry(rowMenu,"Mover para pasta"),"Produto").IsEnabled==(kind=="agente"),"destino atual incorreto.");
   }
   var folderMenu=Named("Produto").ContextMenu!;
   Check(Named("Ações de Produto").ContextMenu==folderMenu&&folderMenu.Items.OfType<MenuItem>().Select(i=>i.Header).SequenceEqual(new[]{"Renomear pasta","Nova subpasta","Duplicar pasta","Mover para","Mover para cima","Mover para baixo","Excluir pasta"}),"menu da pasta incompleto.");
   var child=S(await Workspace("group",new{op="folder",name="Pesquisa",parent=folder}),"id");
   await Organize(new{op="fold",id=folder});await Idle();Check(!rosterBlocks.ContainsKey(child),"a subpasta ficou aberta.");
   await Organize(new{op="fold",id=folder});await Idle();Check(rosterBlocks.ContainsKey(child),"a subpasta não voltou.");
   await Organize(new{op="unfolder",id=child});
   catalog["bots"]!.AsArray().Add(new JsonObject{["id"]="sem-conversa",["name"]="Apoio",["project_name"]="Apoio",["provider"]="codex"});updateRoster!();await Idle();
   Check(Says("Apoio").Contains("Iniciar conversa")&&Says("Planejamento").Contains("Iniciar conversa"),"quem não tem mensagens deve convidar para a primeira.");
   Check(!Lines().Any(b=>Descendants<TextBlock>(b).Any(t=>t.Text is "Codex" or "Claude")),"o provedor voltou para a linha.");
   Check(Says(known).Contains(S(first,"latest_preview")[..Math.Min(20,S(first,"latest_preview").Length)]),"a última mensagem não aparece.");
   await Screenshot("--roster-screenshot");
   // Dragging: an agent into a folder and out to "Sem pasta", and a folder before another.
   var second=S(await Workspace("group",new{op="folder",name="Pessoal"}),"id");catalog=await Workspace("projects");updateRoster!();await Idle();
   string moving=S(first,"id");await DropInto(moving,second);await Idle();Check(SectionOf(moving)==second,"o agente arrastado não entrou na pasta.");
   await PlaceFolder(second,folder);await Idle();var order=Rows(catalog,"sections").Select(s=>S(s,"id")).ToList();Check(order.IndexOf(second)==order.IndexOf(folder)-1,"a pasta arrastada não mudou de lugar.");
   Check(Descendants<TextBlock>(page).Any(t=>t.IsVisible&&t.Text=="Sem pasta")&&rosterSpots.Count(s=>s.Kind=="head")>=2&&rosterDraggable,"a lista não aceita o que é arrastado.");
   await Screenshot("--roster-folders-screenshot");
   // The drag itself, as in OpenBot: the row leaves its place, a copy follows the pointer and the list opens where it lands, here on top, outside the folders.
   var dragged=rosterSpots.First(s=>s.Kind=="item"&&s.Id==moving).Element;
   Check(StartRosterDrag(dragged,DragItem,moving,dragged.TranslatePoint(new Point(0,10),rosterRows).Y),"o arraste não começou.");
   MoveRosterDrag(1);updateRoster!();await Idle();
   Check(dragged.Opacity==0&&rosterWaiting&&rosterLayer!.Children.Count==1&&this.moving is {Section:""}&&rosterSpots.Any(s=>s.Kind=="item"&&s.Section==""&&s.Element.RenderTransform is System.Windows.Media.TranslateTransform{Y:>0}),"a lista não abriu espaço para o agente arrastado.");
   await Screenshot("--roster-drag-screenshot");
   await DropRosterDrag();await Idle();
   Check(SectionOf(moving)==""&&RosterIdsIn("").First()==moving&&this.moving is null&&rosterLayer.Children.Count==0,"o agente arrastado não foi para o topo da lista.");
   var head=rosterSpots.First(s=>s.Kind=="head"&&s.Id==second).Element;
   Check(StartRosterDrag(head,DragFolder,second,head.TranslatePoint(new Point(0,8),rosterRows).Y),"a pasta não começou a ser arrastada.");
   MoveRosterDrag(rosterRows!.ActualHeight+40);await DropRosterDrag();await Idle();
   Check(Rows(catalog,"sections").Select(s=>S(s,"id")).Last()==second,"a pasta arrastada não foi para o fim.");
   await Organize(new{op="unfolder",id=second});await Idle();

   notices.Insert(0,new("roster-1","finished",known+" terminou","Pronto.",false,"",new JsonObject{["type"]="chat",["workspace"]=workspace,["project"]=S(first,"project_id"),["agent"]=S(first,"id"),["id"]=S(first,"latest_chat")}));
   NoticesChanged();await Idle();Check(AutomationProperties.GetHelpText(Named("Não lidas")).Contains("1 conversa"),"a aba não conta as novidades.");
   await InvokeNativeButton(Named("Não lidas"));await Idle();Check(Names().SequenceEqual([known]),"a aba Não lidas mostra outras conversas.");await Screenshot("--roster-unread-screenshot");
   ReadNotices(_=>true);await Idle();Check(Lines().Count==0&&Descendants<TextBlock>(page).Any(t=>t.IsVisible&&t.Text=="Nenhuma mensagem não lida."),"a aba vazia não se explica.");
   await InvokeNativeButton(Named("Todos"));await Idle();

   // The menus as they open: with the look of the app, the icons and the counts, under the button and with the same right edge.
   foreach(var (name,flag) in new[]{("Filtrar conversas","--roster-filter-screenshot"),("Criar agente, grupo ou pasta","--roster-add-screenshot"),("Ações de "+known,"--roster-row-screenshot")}){
    var from=Named(name);droppedMenu=null;for(int i=0;i<5&&droppedMenu?.IsOpen!=true;i++){Activate();await InvokeNativeButton(from);await Task.Delay(150);}
    var open=droppedMenu;Check(open?.IsOpen==true,"o menu não abriu: "+name);var face=Descendants<Border>(open!).First();
    Check(face.CornerRadius.TopLeft==14&&((System.Windows.Media.SolidColorBrush)face.Background).Color==Tone("Popup").Color,"o menu perdeu o estilo do app: "+name);
    Check(open!.Items.OfType<MenuItem>().All(i=>i.Icon is FrameworkElement{IsVisible:true,ActualWidth:>5}),"um ícone não apareceu: "+name);
    double gap=from.PointToScreen(new Point(from.ActualWidth,0)).X-face.PointToScreen(new Point(face.ActualWidth,0)).X;Check(Math.Abs(gap)<3,$"o menu não acompanha a borda do botão: {name} {gap}");
    if(name.StartsWith("Ações"))Check(from.Opacity==1&&from.ToolTip is null,"os três pontos sumiram com o menu aberto.");
    await Screenshot(flag,open);open.IsOpen=false;await Task.Delay(200);await Idle();
   }
   Check(Entry(RosterFilterMenu(),"Agentes").InputGestureText==Rows(catalog,"bots").Count().ToString()&&Entry(RosterFilterMenu(),"Grupos").InputGestureText=="1","a contagem do filtro está errada.");
   var filters=RosterFilterMenu();Pick(filters,"Grupos");await Idle();Check(Names().SequenceEqual(["Planejamento"])&&Entry(filters,"Grupos").IsChecked&&!Entry(filters,"Todas as conversas").IsChecked,"o filtro de grupos falhou.");
   Pick(filters,"Trabalhando");await Idle();Check(Lines().Count==0,"os filtros não se somam.");Pick(filters,"Todas as conversas");await Idle();Check(!RosterFiltered&&Entry(filters,"Todas as conversas").IsChecked,"Todas as conversas não tirou os filtros.");Check(Lines().Count==Rows(catalog,"bots").Count()+1,"limpar os filtros não trouxe todos de volta.");
   Pick(Entry(RosterFilterMenu(),"Ordenar conversas"),"Atividade recente");await Idle();
   var dates=Rows(catalog,"bots").Select(b=>(Name:S(b,"name"),When:Moment(S(b,"latest_updated"))??DateTimeOffset.MinValue)).OrderByDescending(b=>b.When).Select(b=>b.Name).ToList();
   Check(Names().Where(n=>n!="Planejamento").SequenceEqual(dates),"a ordem por atividade não foi seguida.");
   Pick(RosterTabsMenu(),"Produto");await Idle();await InvokeNativeButton(Named("Produto"));await Idle();Check(Names().SequenceEqual(["Planejamento"]),"a aba da pasta mostra outras conversas.");
   Pick(RosterTabsMenu(),"Produto");await Idle();Check(rosterTab=="all"&&Lines().Count==Rows(catalog,"bots").Count()+1,"tirar a aba aberta não voltou para Todos.");
  }finally{
   if(team!="")await Workspace("group",new{op="delete",id=team});if(folder!="")await Workspace("group",new{op="unfolder",id=folder});
   notices.Clear();notices.AddRange(keep);NoticesChanged();rosterTab="all";ClearRosterFilter();
   if(chosenTabs is null)behavior.Remove("rosterTabs");else behavior["rosterTabs"]=chosenTabs;if(chosenOrder is null)behavior.Remove("rosterOrder");else behavior["rosterOrder"]=chosenOrder;
   await Agents();
  }
 }
}
