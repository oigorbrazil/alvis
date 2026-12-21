using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task AgentKnowledge(string query="")
 {
  if(!agentSettingsOpen||settingsSection!="knowledge"){await OpenAgentSettings("knowledge",query);return;}

  var data=await Workspace("memory",new{agent,query});
  if(!agentSettingsOpen||settingsSection!="knowledge")return;
  var content=Stack(OptionToggle("learn","Aprendizado automático","Guardar novas decisões como memórias pesquisáveis.",true),
    OptionToggle("shared","Resumo automático","Incluir memórias e trechos recentes nos próximos pedidos.",true));var (search,input)=SearchBox("Buscar memórias ou histórico...");input.Text=query;
  content.Children.Add(Row(search,ActionButton("Buscar","search",()=>AgentKnowledge(input.Text))));
  search.Width=300;search.Margin=new Thickness(0,14,8,10);
  var budget=Muted($"Essencial: {S(data,"usedBytes")} de {S(data,"budgetBytes")} bytes. O restante é consultado quando necessário.",12);budget.Margin=new Thickness(0,0,0,16);content.Children.Add(budget);
  var list=new StackPanel();
  foreach(var memory in Rows(data,"memories")){
   var id=S(memory,"id");var revision=int.Parse(S(memory,"revision"));var essential=S(memory,"inclusion")=="essential";
   var row=Stack(ReadableText(S(memory,"text")),Muted(essential?"Essencial · sempre disponível":"Pesquisável · carregada quando relevante",11));
   row.Children.Add(Row(Button(essential?"Desafixar":"Fixar",async()=>{await Workspace("memory",new{agent,chat,operation="save",id,revision,text=S(memory,"text"),inclusion=essential?"searchable":"essential"});await AgentKnowledge(query);}),
    Button("Editar",()=>MemoryForm(memory,query)),Button("Excluir",async()=>{if(InApp.Show(this,"Excluir esta memória? O histórico será preservado.","Excluir memória",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;await Workspace("memory",new{agent,operation="delete",id,revision});await AgentKnowledge(query);})));
   list.Children.Add(ItemDivider(row));
  }
  if(!list.Children.Cast<UIElement>().Any())list.Children.Add(Muted("Nenhuma memória encontrada. Fixe uma decisão importante ou pesquise no histórico."));
  content.Children.Add(Section("Memórias","Memórias fixadas por você são protegidas contra alterações automáticas.",list));
  if(query!=""){
   var history=await Workspace("history",new{agent,query});var results=new StackPanel();
   foreach(var hit in Rows(history,"results")){var turn=S(hit,"id");results.Children.Add(ItemDivider(Stack(Muted(OptionLabel(S(hit,"provider"))+" · "+DateLabel(S(hit,"created")),11),ReadableText(S(hit,"text")),Button("Ler mensagem",async()=>{var page=await Workspace("history",new{agent,operation="read",turn});ReadDocument("Histórico do agente",S(page,"text")+(page["nextOffset"] is not null?"\n\nTrecho limitado. Abra a conversa para consultar as demais mensagens.":""));}))));}
   if(results.Children.Count==0)results.Children.Add(Muted("Nenhuma mensagem encontrada."));content.Children.Add(Section("Histórico pesquisável","A busca usa somente as conversas deste agente e exclui mensagens privadas.",results,"search"));
  }
  SettingsPage("Memórias","O que ele guarda entre conversas.",content,ActionButton("Nova memória","plus",()=>MemoryForm(null,query)));
 }
 Task MemoryForm(JsonNode? item,string query)=>Form(item is null?"Nova memória":"Editar memória",[
  new("text","Decisão ou informação",S(item,"text"),null,false,true),new("inclusion","Usar no contexto",item is null?"searchable":S(item,"inclusion"),["searchable","essential"])
 ],async values=>{var body=new JsonObject{["agent"]=agent,["chat"]=chat,["operation"]="save",["text"]=values["text"].ToString(),["inclusion"]=values["inclusion"].ToString()};if(item is not null){body["id"]=S(item,"id");body["revision"]=int.Parse(S(item,"revision"));}await Workspace("memory",body);await AgentKnowledge(query);});
}
