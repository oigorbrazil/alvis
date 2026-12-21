using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ToggleOption(string name)
 {
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);var box=Descendants<CheckBox>(root).Single(b=>AutomationProperties.GetName(b)==name);
  ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(box)!.GetPattern(PatternInterface.Toggle)!).Toggle();
  await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);while(operations>0)await Task.Delay(20);if(lastActionError is not null)throw new IOException(lastActionError);
 }
 async Task ExerciseLimits(Action<bool,string> check)
 {
  async Task Pick(string name,string value)
  {
   await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);var box=Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)==name);
   box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==value);while(operations>0)await Task.Delay(20);if(lastActionError is not null)throw new IOException(lastActionError);
  }
  await OpenAppSettings("behavior");
  check(S(await Workspace("limits"),"pratiques")=="smart","Alvis Pratiques deve começar em Inteligente.");
  foreach(var mode in new[]{"fast","rigorous","smart"}){
   await Pick("Modo de trabalho",mode);
   check(S(await Workspace("limits"),"pratiques")==mode,"Modo do Alvis Pratiques não foi salvo.");
  }
  await ExerciseUsage(check);
  await OpenAppSettings("limits","Cota restante");while(quotaBusy)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  check(Descendants<ProgressBar>(root).Count()>=2,"A cota dos dois provedores não apareceu.");await Screenshot("--limits-screenshot");
  var initial=await Workspace("limits");check(S(initial,"parallel_reads")=="3"&&S(initial,"on_limit")=="ask"&&QuotaAlert=="10","Os limites devem começar como antes.");
  await Pick("Leituras ao mesmo tempo","2");await Pick("Quando a cota acabar","switch");await Pick("Avisar sobre a cota","20");
  var saved=await Workspace("limits");check(S(saved,"parallel_reads")=="2"&&S(saved,"on_limit")=="switch"&&QuotaAlert=="20","As opções de limite não foram guardadas.");
  await Pick("Leituras ao mesmo tempo","3");await Pick("Quando a cota acabar","ask");
  JsonObject Quota(double session,double week)=>new(){["providers"]=new JsonObject{["claude"]=new JsonObject{["windows"]=new JsonArray(
   new JsonObject{["id"]="5h",["label"]="5 horas",["remainingPercent"]=session,["resetsAt"]="2026-12-12T20:00:00Z"},new JsonObject{["id"]="week",["label"]="Semanal",["remainingPercent"]=week},new JsonObject{["id"]="opus",["label"]="Claude Opus",["remainingPercent"]=1})}}};
  check(LowQuota(Quota(60,50)).Count==0,"A cota folgada não precisa de aviso.");
  var low=LowQuota(Quota(18,50));check(low.Count==1&&low[0].Title=="Cota do Claude acabando"&&low[0].Text.StartsWith("5 horas: restam 18%. Renova em"),"O aviso de cota não confere.");
  check(LowQuota(Quota(9,50)).Count==0,"O mesmo período não pode avisar duas vezes.");
  check(LowQuota(Quota(95,12)).Count==1&&LowQuota(Quota(15,12)).Count==1,"Um período renovado deve poder avisar de novo.");
  SaveNotification("quotaAlert","");check(LowQuota(Quota(1,1)).Count==0,"Quem desligou o aviso de cota não deve recebê-lo.");
 }
 async Task ExerciseNotifications(string originalAgent,string originalChat)
 {
  // Never the preferences of the person running the tests, and no balloon on their screen.
  var file=notificationFile;notificationFile=Path.Combine(Path.GetTempPath(),"alvis-notifications-"+Guid.NewGuid().ToString("N"),"notifications.json");
  string[] kinds=["questions","finished","failures","automations"];
  static void Check(bool good,string message){if(!good)throw new IOException(message);}
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(notificationFile)!);File.WriteAllText(notificationFile,"{\"enabled\":false}");
   Check(!kinds.Any(Notifies),"Quem tinha desligado os avisos deve continuar sem eles.");SaveNotification("questions",true);
   Check(Notifies("questions")&&!Notifies("finished"),"Ligar um tipo de aviso não deve ligar os outros.");File.Delete(notificationFile);
   Check(kinds.All(Notifies)&&NoticeSound&&NoticePreview&&!Silenced,"Os avisos devem começar ligados.");
   await OpenAppSettings("notifications");await Screenshot("--notifications-screenshot");
   await ToggleOption("Conclusões");await ToggleOption("Som");Check(!Notifies("finished")&&Notifies("failures")&&!NoticeSound,"As opções de aviso não foram guardadas.");
   ComboBox Silence()=>Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)=="Silenciar avisos");
   async Task Pick(string value){var box=Silence();box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(i=>i.Tag?.ToString()==value);while(operations>0)await Task.Delay(20);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);}
   await Pick("1");Check(SilencedUntil is DateTime until&&until>DateTime.Now.AddMinutes(59)&&until<=DateTime.Now.AddHours(1)&&((ComboBoxItem)Silence().SelectedItem).Tag?.ToString()=="current","Silenciar por 1 hora não foi guardado.");
   await Pick("");Check(SilencedUntil is null,"Os avisos não voltaram.");
   SaveNotification("silencedUntil",DateTimeOffset.Now.AddMinutes(-1).ToString("O"));Check(SilencedUntil is null,"O silêncio deve acabar no horário.");
   Check(InsideHours(23,22,7)&&InsideHours(6,22,7)&&!InsideHours(7,22,7)&&InsideHours(13,12,14)&&!InsideHours(14,12,14)&&!InsideHours(9,9,9),"O horário de silêncio não confere.");
   await ToggleOption("Silenciar todos os dias");Check(Descendants<ComboBox>(root).Single(b=>AutomationProperties.GetName(b)=="Início do silêncio").IsVisible&&QuietHours()==(true,22,7),"O horário de silêncio não abriu.");Descendants<Button>(root).Single(b=>AutomationProperties.GetName(b)=="Enviar aviso de teste").BringIntoView();await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Screenshot("--notifications-quiet-screenshot");
   int hour=DateTime.Now.Hour;SaveNotification("quietFrom",hour.ToString());SaveNotification("quietTo",((hour+2)%24).ToString());Check(Silenced&&Silent("finished")&&Silent("questions"),"O horário de silêncio não valeu.");
   await ToggleOption("Perguntas passam pelo silêncio");Check(Silent("finished")&&!Silent("questions"),"A pergunta deveria passar pelo silêncio.");await ToggleOption("Perguntas passam pelo silêncio");await ToggleOption("Silenciar todos os dias");Check(!Silenced,"O silêncio diário não desligou.");
   await ToggleOption("Conclusões");

   string now=DateTimeOffset.Now.AddSeconds(1).ToString("O"),before=DateTimeOffset.Now.AddHours(-2).ToString("O");
   JsonObject Turn(string id,string state,string created,string limit="",bool notify=true)=>new(){["id"]=id,["state"]=state,["created"]=created,["limit"]=limit,["notify"]=notify,["agent_name"]="Revisora",["workspace"]=workspace,["project_id"]=project,["agent_id"]=originalAgent,["chat"]=originalChat,["title"]="Frete de novembro",["text"]=state=="needs_input"?"Uso a **tabela nova** ou a antiga?":""};
   JsonObject Ran(string id,string state,string created)=>new(){["id"]=id,["name"]="Resumo diário",["status"]=state,["created"]=created};
   List<Notice> Look(JsonObject[] turns,params JsonObject[] runs)=>NewNotices(new JsonObject{["activities"]=new JsonArray(turns)},new JsonObject{["runs"]=new JsonArray(runs)},out _);
   Check(Look([Turn("a","running",before),Turn("b","succeeded",before)],Ran("c","skipped_missed",before)).Count==0,"O que já tinha terminado não é novidade.");
   var found=Look([Turn("a","needs_input",before),Turn("b","succeeded",before),Turn("d","failed",now,"Codex"),Turn("e","succeeded",now,notify:false),Turn("f","succeeded",now)],Ran("f","completed",now),Ran("g","skipped_missed",now),Ran("h","skipped_no_changes",now));
   Check(string.Join(",",found.Select(n=>n.Kind))=="questions,failures,automations,automations","Os avisos não foram separados por tipo: "+string.Join(",",found.Select(n=>n.Kind)));
   Check(found[0].Title=="Revisora tem uma pergunta"&&found[0].Detail=="Frete de novembro"&&found[0].Text=="Uso a tabela nova ou a antiga?"&&found[1].Title=="Revisora parou: a cota do Codex acabou"&&found[2].Title=="Resumo diário terminou"&&found[2].Detail=="Revisora"&&found[3].Text=="Horário perdido","O texto dos avisos não confere.");
   Check(Look([Turn("a","needs_input",before),Turn("f","succeeded",now)],Ran("g","skipped_missed",now)).Count==0,"O mesmo aviso não pode se repetir.");
   await ExerciseNoticeCenter(found,originalAgent,originalChat,Check);
   var activity=await api.Call("/api/agent-workspace",new{action="activity"});Check(Rows(activity,"activities").Any(a=>S(a,"workspace")==workspace),"O serviço não informou o perfil da conversa.");
   await ExerciseLimits(Check);
   await OpenAppSettings("notifications");await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  }finally{
   RemoveTray();knownActivity.Clear();CloseNotices();HideUndo();notices.Clear();heldCards.Clear();lastCards=[];atWindowInTest=null;var folder=Path.GetDirectoryName(notificationFile)!;if(Directory.Exists(folder))Directory.Delete(folder,true);notificationFile=file;PaintBell();
  }
 }
 async Task ExerciseNoticeCenter(List<Notice> found,string originalAgent,string originalChat,Action<bool,string> check)
 {
  async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
  Button Named(string name)=>Descendants<Button>(noticeLayer).Single(b=>AutomationProperties.GetName(b)==name);
  List<Button> Listed()=>Descendants<Button>(noticeLayer).Where(b=>b.Tag is Notice).ToList();
  static string Words(System.Windows.DependencyObject view)=>string.Join(" ",Descendants<TextBlock>(view).Select(b=>b.Text));
  Notice Made(string id,string kind,string title,string text,string chat,int minutes=0,string detail="")=>new(id,kind,title,text,kind=="failures",detail,new JsonObject{["type"]="chat",["workspace"]=workspace,["project"]=project,["agent"]=originalAgent,["id"]=chat}){When=DateTimeOffset.Now.AddMinutes(-minutes)};
  await OpenAppSettings("notifications");notices.Clear();OpenNotices();await Settle();check(Words(noticeLayer).Contains("Nenhum aviso"),"A lista vazia não se explica.");await Screenshot("--notices-empty-screenshot");CloseNotices();
  // Out of the window, everything calls. In it, only what stops the work does, and the rest waits in the bell.
  atWindowInTest=false;Tell(found);check(UnreadNotices==2&&lastCards.Count==2,"Cada conversa deve ter um aviso só: "+notices.Count);
  Tell(found);check(notices.Count==2,"O mesmo aviso entrou duas vezes.");
  atWindowInTest=true;lastCards=[];Tell([Made("u1","finished","Pesquisador terminou","Encontrei três lojas.","chat-u1")]);check(lastCards.Count==0&&UnreadNotices==3,"Com a janela em uso, a conclusão vai só para o sino.");
  Tell([Made("u2","questions","Pesquisador tem uma pergunta","Qual das três?","chat-u2")]);check(lastCards.Count==1,"A pergunta deve chamar mesmo com a janela em uso.");
  atWindowInTest=false;lastCards=[];SilenceUntil(DateTime.Now.AddHours(1));Tell([Made("u3","finished","Escritor terminou","O texto está pronto.","chat-u3")]);check(lastCards.Count==0&&UnreadNotices==5,"O que acontece em silêncio deve ficar no sino.");
  check(AutomationProperties.GetHelpText(barBell!)=="5 novos, em silêncio"&&TrayText=="Alvis · 5 avisos · em silêncio","O sino não conta os avisos: "+AutomationProperties.GetHelpText(barBell!));SilenceUntil(null);
  Tell(Enumerable.Range(0,5).Select(i=>Made("m"+i,"finished","Agente "+i+" terminou","Pronto.","chat-m"+i)).ToList());check(lastCards.Single().Title=="5 avisos novos","Muitos avisos juntos devem virar um só.");
  lastCards=[];Tell([Made("late","finished","Escritor terminou","Terminou com o aplicativo fechado.","chat-late")],true);check(lastCards.Count==0&&notices[0].Id=="late","O que terminou com o aplicativo fechado deve ir para o sino.");
  // What was kept comes back, with the place each notice leads to.
  var before=notices.Select(n=>n.Id).ToList();LoadNotices();check(notices.Select(n=>n.Id).SequenceEqual(before)&&notices.Any(n=>S(n.To,"id")==originalChat),"Os avisos não foram guardados.");
  // A question answered elsewhere stops waiting, and a conversation in the trash takes its notice along.
  var activity=new JsonObject{["activities"]=new JsonArray(),["workflows"]=new JsonArray(),["trash"]=new JsonArray("chat-m0")};SettleQuestions(activity);ForgetTrashed(activity);check(notices.First(n=>n.Id=="u2").Read&&notices.All(n=>n.Id!="m0"),"A pergunta respondida continuou à espera.");
  // The list, as a person would see it.
  notices.Clear();Tell([Made("p4","finished","Escritor terminou","O texto da página de entrega está pronto, com o prazo novo e o telefone da loja.","chat-p4",1500,"Página de entrega"),Made("p3","failures","Programador não concluiu","O teste do carrinho falhou: o total não considera o cupom.","chat-p3",95,"Carrinho com cupom"),
   new("p2","automations","Resumo da manhã","Três pedidos novos e nenhuma entrega atrasada.",false,"Workflow",new(){["type"]="workflow",["id"]="w"}){When=DateTimeOffset.Now.AddMinutes(-40)},Made("p1","questions","Pesquisador tem uma pergunta","Encontrei duas tabelas de frete. Uso a nova, que vale a partir de segunda, ou a antiga?","chat-p1",2,"Frete de novembro")]);
  notices.Last().Read=true;NoticesChanged();OpenNotices();await Settle();await Task.Delay(50);check(Listed().Count==4&&Words(noticeLayer).Contains(notices[0].When.LocalDateTime.Date==DateTime.Today?"Hoje":"Ontem")&&AutomationProperties.GetName(Listed()[0])=="Novo: Pesquisador tem uma pergunta. Frete de novembro","A lista de avisos não confere: "+string.Join(" | ",Listed().Select(AutomationProperties.GetName)));await Screenshot("--notices-screenshot");
  await Silence(DateTime.Now.AddHours(1));OpenNotices();await Settle();check(Words(noticeLayer).Contains("Em silêncio até"),"A lista não mostra o silêncio.");await Screenshot("--notices-silent-screenshot");await InvokeNativeButton(Named("Voltar a avisar"));await Settle();while(operations>0)await Task.Delay(20);check(!Silenced,"Voltar a avisar não funcionou.");
  if(!NoticesOpen)OpenNotices();await Settle();await InvokeNativeButton(Named("Marcar todos como lidos"));check(UnreadNotices==0&&Listed().All(b=>!AutomationProperties.GetName(b).StartsWith("Novo")),"Os avisos continuaram como novos.");
  // The cards, drawn here and never on the screen of who runs the test.
  var pile=new StackPanel{Width=404,Background=Tone("Backdrop")};System.Windows.Documents.TextElement.SetFontFamily(pile,FontFamily);
  foreach(var notice in new[]{notices[2],notices[1],notices[0]}){var card=NoticeCard(notice);card.Margin=new System.Windows.Thickness(12,6,12,6);pile.Children.Add(card);}
  void Lay(){pile.Measure(new System.Windows.Size(404,2000));pile.Arrange(new System.Windows.Rect(pile.DesiredSize));pile.UpdateLayout();}
  Lay();check(Words(pile).Contains("Encontrei duas tabelas")&&Words(pile).Contains("Responder"),"O aviso não mostra a pergunta.");await Screenshot("--notice-cards-screenshot",pile);
  SaveNotification("preview",false);var plain=NoticeCard(notices[0]);plain.Margin=new System.Windows.Thickness(12,6,12,6);pile.Children.Clear();pile.Children.Add(plain);Lay();check(!Words(pile).Contains("tabelas")&&!Words(pile).Contains("Frete")&&Words(pile).Contains("tem uma pergunta"),"O trecho deveria ficar escondido.");await Screenshot("--notice-plain-screenshot",pile);SaveNotification("preview",true);
  // The window itself, far from any screen: three at a time, without taking the keyboard, gone when nothing is left.
  var corner=new NoticeWindow{Away=true};var active=IsActive;
  try{
   foreach(var notice in notices)corner.Add(notice.Id,NoticeCard(notice),8,notice.Title);await Settle();check(corner.Shown==3&&corner.IsVisible&&!corner.IsActive&&IsActive==active,"A janela de avisos não empilhou três cartões ou tirou o foco.");
   corner.Add("short",NoticeCard(notices[0]),0,"Curto");corner.Drop(notices[^1].Id);foreach(var id in notices.Select(n=>n.Id).Append("short"))corner.Drop(id);
   for(int i=0;i<100&&corner.IsVisible;i++)await Task.Delay(25);check(corner.Shown==0&&!corner.IsVisible,"A janela de avisos não fechou.");
  }finally{corner.Close();}
  check(Attention.Now() is "free" or "away" or "busy"&&Attention.Seconds()>=1,"O Windows não informou se pode avisar.");
  // Clearing can be undone, and each notice opens its own place.
  ClearNotices();check(notices.Count==0&&!NoticesOpen,"A lista não foi limpa.");await InvokeNativeButton(undoButton!);check(notices.Count==4,"Desfazer não trouxe os avisos de volta.");
  var stayed=route;await OpenNotice(found[3]);check(route==stayed&&NoticeAction(found[3])=="","O aviso de um pedido agendado não tem página para abrir.");
  atWindowInTest=true;found[0].Read=false;notices.Insert(0,found[0]);await OpenNotice(found[0]);check(route=="Agentes"&&agent==originalAgent&&chat==originalChat&&found[0].Read,"O aviso não abriu a conversa.");
  lastCards=[];Tell([Made("here","questions","Revisora tem uma pergunta","Posso seguir?",originalChat)]);check(lastCards.Count==0&&notices[0].Read,"O que já está na tela não precisa de aviso.");atWindowInTest=null;
 }
}
