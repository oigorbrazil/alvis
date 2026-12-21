using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms=System.Windows.Forms;

namespace Alvis.Native;
// What is worth telling, when to stay quiet and the options of both. NoticeCenter.cs keeps and shows it.
public partial class MainWindow
{
 static readonly string ownNotificationFile=Path.Combine(AppFolder.Home,"notifications.json");
 readonly Dictionary<string,string> knownActivity=new();
 DateTime nextActivityPoll=DateTime.MinValue;
 bool activityBaseline;
 Forms.NotifyIcon? notificationIcon;
 System.Drawing.Icon? notificationImage;
 string notificationFile=ownNotificationFile;
 JsonObject NotificationPreferences(){try{return JsonNode.Parse(File.ReadAllText(notificationFile)) as JsonObject??new();}catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){return new();}}
 // "enabled" is the single switch of earlier versions: it answers for every option not chosen since. The quota has an option of its own.
 bool Notifies(string kind){if(kind=="quota")return true;var saved=NotificationPreferences();return (saved[kind]??saved["enabled"])?.ToString()!="false";}
 bool NoticeSound=>NotificationPreferences()["sound"]?.ToString()!="false";
 bool NoticePreview=>NotificationPreferences()["preview"]?.ToString()!="false";
 DateTime? SilencedUntil=>DateTimeOffset.TryParse(S(NotificationPreferences(),"silencedUntil"),CultureInfo.InvariantCulture,out var until)&&until>DateTimeOffset.Now?until.LocalDateTime:null;
 static bool InsideHours(int hour,int from,int to)=>from<to?hour>=from&&hour<to:from>to&&(hour>=from||hour<to);
 (bool On,int From,int To) QuietHours()
 {
  var saved=NotificationPreferences();int Hour(string key,int usual)=>int.TryParse(S(saved,key),out var hour)&&hour is >=0 and <24?hour:usual;
  return(True(saved,"quiet"),Hour("quietFrom",22),Hour("quietTo",7));
 }
 bool Silenced=>SilencedUntil is not null||QuietHours() is (true,var from,var to)&&InsideHours(DateTime.Now.Hour,from,to);
 bool Silent(string kind)=>Silenced&&!(kind=="questions"&&True(NotificationPreferences(),"questionsAlways"));
 void SaveNotification(string key,JsonNode? value)
 {
  var saved=NotificationPreferences();saved[key]=value;Directory.CreateDirectory(Path.GetDirectoryName(notificationFile)!);File.WriteAllText(notificationFile,saved.ToJsonString());
 }
 void SilenceUntil(DateTime? end)
 {
  SaveNotification("silencedUntil",end is null?null:new DateTimeOffset(end.Value).ToString("O",CultureInfo.InvariantCulture));PaintBell();
 }
 static DateTime? SilenceEnd(string value)=>value switch{"1"=>DateTime.Now.AddHours(1),"4"=>DateTime.Now.AddHours(4),"tomorrow"=>DateTime.Today.AddDays(1).AddHours(8),_=>null};
 static string Clock(DateTime moment)=>moment.Date==DateTime.Today?$"{moment:HH:mm}":moment.Date==DateTime.Today.AddDays(1)?$"amanhã às {moment:HH:mm}":$"{moment:dd/MM} às {moment:HH:mm}";
 UIElement NotificationOptions()
 {
  Func<bool,Task> Keep(string key)=>on=>{SaveNotification(key,on);PaintBell();return Task.CompletedTask;};
  var needed=SettingGroup("Quando precisam de você",
   Option("Perguntas","Um agente fez uma pergunta ou um workflow espera sua aprovação.",Notifies("questions"),Keep("questions")));
  var news=SettingGroup("Novidades",Stack(
   Option("Conclusões","O agente terminou um pedido.",Notifies("finished"),Keep("finished")),
   Option("Falhas","Um pedido falhou ou a cota do provedor acabou.",Notifies("failures"),Keep("failures")),
   Option("Workflows","Um workflow ou um pedido agendado terminou, falhou ou perdeu o horário.",Notifies("automations"),Keep("automations"))));
  List<(string Value,string Label)> times=[("","Não silenciar"),("1","Por 1 hora"),("4","Por 4 horas"),("tomorrow","Até amanhã às 8h")];
  if(SilencedUntil is DateTime until)times.Insert(0,("current","Até "+Clock(until)));
  var silence=Choice("Silenciar avisos",times.ToArray(),SilencedUntil is null?"":"current",async value=>await Run(async()=>{SilenceUntil(SilenceEnd(value));await OpenAppSettings("notifications");}));
  var (quietOn,from,to)=QuietHours();var hours=Enumerable.Range(0,24).Select(h=>(h.ToString(),$"{h:00}:00")).ToArray();
  ComboBox Hour(string name,string key,int value){var box=SavedChoice(name,hours,value.ToString(),chosen=>{SaveNotification(key,chosen);PaintBell();return Task.CompletedTask;},100);box.Margin=new Thickness(8,0,12,0);return box;}
  var span=Across(Muted("Das"),Hour("Início do silêncio","quietFrom",from),Muted("às"),Hour("Fim do silêncio","quietTo",to));span.Margin=new Thickness(0,12,0,0);span.HorizontalAlignment=HorizontalAlignment.Right;span.Visibility=quietOn?Visibility.Visible:Visibility.Collapsed;
  var daily=Option("Silenciar todos os dias","Um horário fixo, por exemplo durante a noite.",quietOn,async on=>{await Keep("quiet")(on);span.Visibility=on?Visibility.Visible:Visibility.Collapsed;});
  var card=SettingGroup("O aviso na tela",Stack(
   Option("Mostrar um trecho da mensagem","O começo da resposta ou da pergunta aparece no aviso. Desligue se outras pessoas veem sua tela.",NoticePreview,Keep("preview")),
   Option("Som","Toca o som de notificação do Windows.",NoticeSound,Keep("sound"))));
  var quiet=SettingGroup("Silêncio",Stack(
   SettingLine("Silenciar agora","Os avisos continuam disponíveis no sino.",silence),daily,span,
   Option("Perguntas passam pelo silêncio","O aviso aparece mesmo em silêncio quando um agente espera sua resposta.",True(NotificationPreferences(),"questionsAlways"),Keep("questionsAlways"))));
  var test=ActionButton("Enviar aviso de teste","bell",()=>{
   var blocked=Smoke?"":Attention.Now();
   ShowCards([new("test","","Os avisos estão funcionando",blocked=="busy"?"Agora o Não incomodar ou a tela cheia do Windows está ligado. Enquanto estiver, os avisos ficam só no sino.":"É assim que o Alvis chama você quando a janela não está em uso.")]);return Task.CompletedTask;});
  return Stack(needed,news,card,quiet,SettingLine("Testar","O Windows pode ocultar o aviso no modo Não incomodar ou em tela cheia.",test));
 }

 // Only what changed since the last look, and what ended while the app was closed.
 List<Notice> NewNotices(JsonNode activity,JsonNode automations,out bool changed)
 {
  var found=new List<Notice>();var scheduled=Rows(automations,"runs").ToDictionary(run=>S(run,"turn")==""?S(run,"id"):S(run,"turn"));bool moved=false;
  bool News(JsonNode item,string state)
  {
   bool known=knownActivity.TryGetValue(S(item,"id"),out var previous);knownActivity[S(item,"id")]=state;if(previous==state)return false;
   moved=true;var when=S(item,"ended")==""?S(item,"created"):S(item,"ended");
   return known||DateTimeOffset.TryParse(when,CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var moment)&&moment>=noticesSince.AddSeconds(-1);
  }
  Notice Told(JsonNode item,string state,string kind,string title,string text,bool warning,string detail,JsonObject to)=>new(S(item,"id")+":"+state,kind,title,text,warning,detail,to){
   When=DateTimeOffset.TryParse(S(item,"ended"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var ended)?ended:DateTimeOffset.Now};
  foreach(var item in Rows(activity,"activities")){
   var state=S(item,"state");scheduled.Remove(S(item,"id"),out var run);
   if(!News(item,state)||!True(item,"notify")||state is not("succeeded" or "failed" or "needs_input"))continue;
   if(voiceTurns.Contains(S(item,"id")))continue; // already told on the island
   // Inside a workflow only a question stops everything; the end is told by its outputs.
   if(S(item,"workflow")!=""&&state!="needs_input")continue;
   string name=run is null?S(item,"agent_name"):S(run,"name"),limit=S(item,"limit");
   var title=limit!=""?$"{name} parou: a cota do {limit} acabou":state=="needs_input"?name+" tem uma pergunta":state=="failed"?name+" não concluiu":name+" terminou";
   var text=limit!=""?"Abra a conversa para continuar com outro provedor.":PlainWords(S(item,"text"));
   var target=new JsonObject{["type"]="chat",["workspace"]=S(item,"workspace"),["project"]=S(item,"project_id"),["agent"]=S(item,"agent_id"),["id"]=S(item,"chat")};
   found.Add(Told(item,state,state=="needs_input"?"questions":run is not null?"automations":state=="failed"?"failures":"finished",title,text,state=="failed",run is null?S(item,"title"):S(item,"agent_name"),target));
  }
  foreach(var item in Rows(activity,"workflows")){
   var state=S(item,"state");if(!News(item,state))continue;var name=S(item,"name");
   var title=state switch{"approval"=>name+" espera sua aprovação","failed"=>name+" não concluiu","missed"=>name+" perdeu o horário",_=>name};
   found.Add(Told(item,state,state=="approval"?"questions":"automations",title,S(item,"text"),state is "failed" or "missed","Workflow",new(){["type"]="workflow",["id"]=S(item,"workflow")}));
  }
  // These never reached a conversation: they have no agent, or could not start.
  foreach(var run in scheduled.Values){
   var state=S(run,"status");if(!News(run,state)||state is not("completed" or "failed" or "needs_input" or "dispatch_failed" or "skipped_missed" or "skipped_unavailable" or "skipped_busy" or "skipped_agent"))continue;
   found.Add(Told(run,state,state=="needs_input"?"questions":"automations",S(run,"name"),StateName(state),state is not("completed" or "needs_input"),"Pedido agendado",new()));
  }
  changed=moved;return found;
 }
 async Task PollAgentNotifications()
 {
  ReadNotices(OnScreen);if(Smoke||DateTime.UtcNow<nextActivityPoll)return;
  nextActivityPoll=DateTime.UtcNow.AddSeconds(8);
  var data=await api.Call("/api/agent-workspace",new{action="activity"});
  PetActivity(data);
  var found=NewNotices(data,await api.Call("/api/automations",new{action="notices"}),out bool changed);
  ForgetTrashed(data);SettleQuestions(data);Tell(found,!activityBaseline);ShowHeld();PaintBell();
  if(changed&&activityBaseline)await RefreshRoster();
  activityBaseline=true;NoticesLooked();
 }
 // Previews and the "Trabalhando…" state follow the agents. Typing in the side list is never interrupted.
 async Task RefreshRoster()
 {
  if(route!="Agentes"||operations>0||Keyboard.FocusedElement is TextBox field&&field!=prompt)return;
  var epoch=generation;var profile=workspace;var latest=await Workspace("projects");
  if(epoch!=generation||profile!=workspace||route!="Agentes")return;
  rosterStale=false;catalog=latest;updateRoster?.Invoke();
 }
}
