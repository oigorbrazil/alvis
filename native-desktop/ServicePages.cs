using System.Text.Json.Nodes;

namespace OpusAgent.Native;
public partial class MainWindow
{
 async Task<JsonNode> Library(object data) => (await api.Call("/api/library",data))["value"] ?? new JsonObject();
 Task AutomationForm(JsonNode? item)=>Form(item is null?"Criar automação":"Editar automação",[
  new("name","Nome",S(item,"name")),new("prompt","Pedido",S(item,"prompt"),null,false,true),
  new("agent","Agente",item is null?"codex":S(item,"agent"),["codex","claude"]),
  new("project","Pasta principal",S(item,"project"),null,true),
  new("additional","Outras pastas (uma por linha)",string.Join("\n",Rows(item,"projects").Select(x=>x.ToString()).Skip(1)),null,false,true),
  new("mode","Permissão",item is null?"read-only":S(item,"mode"),["read-only","write"]),
  new("model","Modelo opcional",S(item,"model")),new("cron","Agenda cron (minuto hora dia mês semana)",item is null?"0 9 * * *":S(item,"cron")),
  new("isolate","Criar worktree por execução",S(item,"isolate") is "true" or "1"?"Sim":"Não",["Não","Sim"]),
  new("reuse_session","Reutilizar sessão",S(item,"reuse_session") is "true" or "1"?"Sim":"Não",["Não","Sim"]),
  new("check_mode","Antes de chamar a IA",S(item,"check_mode")==""?"none":S(item,"check_mode"),["none","git_changes","script"]),
  new("check_script","Script local .py ou .ps1 (caminho relativo à pasta)",S(item,"check_script")),
  new("precheck","Comando avançado opcional (use somente sem checagem local)",S(item,"precheck")),
  new("precheck_timeout","Tempo máximo de pré-checagem em segundos",item is null?"30":S(item,"precheck_timeout")),
  new("grace_minutes","Tolerância de atraso em minutos",item is null?"60":S(item,"grace_minutes"))
 ],async v=>{
  v["preset"]="cron";v["projects"]=((string)v["additional"]).Split('\n',StringSplitOptions.RemoveEmptyEntries).Prepend((string)v["project"]).Select(x=>x.Trim()).ToArray();v.Remove("additional");
  foreach(var key in new[]{"isolate","reuse_session"})v[key]=(string)v[key]=="Sim";
  foreach(var key in new[]{"precheck_timeout","grace_minutes"})v[key]=int.Parse((string)v[key]);
  await api.Call("/api/automations",new{action=item is null?"create":"edit",id=S(item,"id"),data=v});await Automations();
 });
}
