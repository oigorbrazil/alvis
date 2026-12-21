using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alvis.Native;
// Deleting hides an agent, profile or conversation at once; the service keeps it for the time chosen in Dados.
public partial class MainWindow
{
 Border undoBar=new(); // the card on view, when something can still be undone
 readonly DispatcherTimer undoTimer=new(){Interval=TimeSpan.FromSeconds(12)};
 Button? undoButton;
 int TrashDays=>int.TryParse(S(catalog,"trashDays"),out var days)?days:30;
 string TrashTime=>TrashDays==0?"até você apagar":$"por {TrashDays} dias";
 void OfferUndo(string text,Func<Task> undo)
 {
  HideUndo();told="";
  undoButton=Button("Desfazer",async()=>{HideUndo();await undo();});undoButton.Margin=new Thickness(12,0,0,0);undoButton.Padding=new Thickness(12,5,12,5);undoButton.VerticalAlignment=VerticalAlignment.Center;
  AddToast(undoBar=ToastCard(text,"check","Good",undoButton),TimeSpan.Zero);
  undoTimer.Tick-=UndoExpired;undoTimer.Tick+=UndoExpired;undoTimer.Start();
 }
 void UndoExpired(object? sender,EventArgs e){if(!undoBar.IsMouseOver&&!undoBar.IsKeyboardFocusWithin)HideUndo();}
 void HideUndo(){undoTimer.Stop();DropToast(undoBar);undoButton=null;}
 // Back and forward must not lead to something in the trash.
 void ForgetPlaces(Predicate<Place> gone){for(int i=places.Count-1;i>=0;i--)if(gone(places[i])){places.RemoveAt(i);if(i<=placeIndex)placeIndex--;}}
 async Task ReloadAgents()
 {
  if(route!="Agentes")return;
  if(messages is null)await Agents();else{catalog=await Workspace("projects");updateRoster?.Invoke();}
 }
 async Task DeleteAgent(JsonNode bot)
 {
  var id=S(bot,"id");bool open=messages is not null&&agent==id;
  if(!await CloseAgentSplits(id))return;
  await Workspace("trash-agent",new{agent=id});
  ForgetPlaces(p=>p.Agent==id);
  if(open){RememberComposer();agentDraft=null;await Agents();}else await ReloadAgents();
  OfferUndo(S(bot,"name")+" foi para a Lixeira.",async()=>{await Workspace("restore",new{id});await ReloadAgents();});
 }
 async Task DeleteProfile()
 {
  var others=Rows(catalog,"workspaces").Where(w=>S(w,"id")!=workspace).ToList();
  int agents=Rows(catalog,"bots").Count(),projects=Rows(catalog,"projects").Count(p=>!True(p,"personal"));
  if(agents+projects==0){await TrashProfile("");return;}
  string Amount(int count,string one,string many)=>count+" "+(count==1?one:many);
  var contents=string.Join(" e ",new[]{agents>0?Amount(agents,"agente","agentes"):"",projects>0?Amount(projects,"projeto","projetos"):""}.Where(x=>x!=""));
  var choices=others.Select(w=>"Mover para "+S(w,"name")).Append("Mandar tudo para a Lixeira").ToArray();
  await Form("Excluir perfil",[new("choice","O que fazer com "+contents,choices[0],choices)],async values=>{
   int choice=Array.IndexOf(choices,values["choice"].ToString());await TrashProfile(choice<others.Count?S(others[choice],"id"):"");
  },"Excluir perfil",$"O perfil {S(CurrentProfile(),"name")} fica na Lixeira {TrashTime}. As pastas dos seus projetos não mudam.",360);
 }
 async Task TrashProfile(string destination)
 {
  if(!LeaveAgentSettings())return;
  var id=workspace;var name=S(CurrentProfile(),"name");var next=destination!=""?destination:S(Rows(catalog,"workspaces").FirstOrDefault(w=>S(w,"id")!=id),"id");
  var result=await Workspace("trash-workspace",new{destination});
  HidePhoto(id);ForgetPlaces(p=>p.Workspace==id);await SelectProfile(next);
  OfferUndo($"O perfil {name} foi para a Lixeira.",async()=>{
   await Workspace("restore",new{id,moved=Rows(result,"moved").Select(p=>p.ToString()).ToArray()});ShowPhoto(id);
   if(route!="Agentes")await Navigate("Agentes");if(route=="Agentes")await SelectProfile(id);
  });
 }
 async Task TrashPage()
 {
  var data=await Workspace("trash");if(catalog is JsonObject known)known["trashDays"]=data["days"]?.DeepClone();var items=Rows(data,"items").ToList();var body=new StackPanel();
  if(items.Count==0)body.Children.Add(EmptyPanel("trash","A Lixeira está vazia",$"Agentes, perfis e conversas excluídos ficam aqui {TrashTime}. Para excluir, clique no item com o botão direito."));
  foreach(var item in items)body.Children.Add(TrashRow(item));
  ShowSettingsContent("Lixeira","Restaure o que foi excluído. "+(TrashDays>0?$"Depois de {TrashDays} dias, o item é apagado de vez.":"Nada é apagado sozinho."),body,null);
 }
 FrameworkElement TrashRow(JsonNode item)
 {
  bool profile=S(item,"kind")=="workspace",talk=S(item,"kind")=="chat";var id=S(item,"id");var name=S(item,"name");
  string Amount(string key,string one,string many){var count=S(item,key);return count+" "+(count=="1"?one:many);}
  var left=S(item,"daysLeft")==""?"":Amount("daysLeft","dia restante","dias restantes");
  var details=talk?new[]{"Conversa",S(item,"agent_name"),"perfil "+S(item,"workspace_name"),Amount("requests","pedido","pedidos"),left}:new[]{profile?"Perfil":"Agente · "+OptionLabel(S(item,"provider")),profile?Amount("agents","agente","agentes"):"perfil "+S(item,"workspace_name"),Amount("chats","conversa","conversas"),left};
  var line=new Grid();line.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});line.ColumnDefinitions.Add(new ColumnDefinition());line.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
  line.Children.Add(profile?ProfileFace(item,36):Avatar(talk?new JsonObject{["id"]=S(item,"agent_id")}:item,36));
  var labels=Stack(OneLine(Label(name,14,true)),Muted(string.Join(" · ",details.Where(x=>x!="")),12.5));labels.Margin=new Thickness(10,0,12,0);labels.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(labels,1);line.Children.Add(labels);
  var restore=Button("Restaurar",async()=>{HideUndo();
   var restored=await Workspace("restore",new{id});if(profile)ShowPhoto(id);
   catalog=await Workspace("projects");await TrashPage();status.Text=name+(talk?$" voltou às conversas de {S(item,"agent_name")}.":profile?" voltou aos seus perfis.":S(restored,"workspace")==workspace?" voltou à lista de agentes.":$" voltou ao perfil {S(item,"workspace_name")}.");
  });restore.Margin=new Thickness(0);AutomationProperties.SetName(restore,"Restaurar "+name);
  var purge=IconButton("trash","Excluir definitivamente "+name,async()=>{
   if(InApp.Show(this,talk?"Os pedidos, as respostas e os anexos desta conversa serão apagados deste computador. Não é possível desfazer.\n\nMemórias que o agente já guardou e o histórico do Codex e do Claude não mudam.":(profile?"O perfil, os agentes dele, as conversas, as memórias e os anexos":"O agente, as conversas, as memórias e os anexos")+" serão apagados deste computador, com os arquivos da pasta particular que o Alvis criou. Não é possível desfazer.\n\nAs pastas dos seus projetos e o histórico guardado pelo Codex e pelo Claude não mudam.",$"Excluir {name} definitivamente?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   await Purge(id);
  },32);
  purge.Margin=new Thickness(6,0,0,0);var actions=Across(restore,purge);actions.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(actions,2);line.Children.Add(actions);return ItemDivider(line);
 }
 async Task Purge(string id){HideUndo();await Workspace("purge",new{id});try{File.Delete(TrashedPhoto(id));}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}await TrashPage();}
 // The photo waits with its profile. Its date marks the deletion, so old ones can go without asking the service.
 string TrashedPhoto(string identity)=>Path.Combine(profilePhotos,identity+".trash.png");
 void HidePhoto(string identity){MovePhoto(PhotoPath(identity),TrashedPhoto(identity));}
 void ShowPhoto(string identity){MovePhoto(TrashedPhoto(identity),PhotoPath(identity));if(identity==workspace)PaintProfile();}
 static void MovePhoto(string from,string to)
 {
  try{if(File.Exists(from)){File.Move(from,to,true);File.SetLastWriteTimeUtc(to,DateTime.UtcNow);}}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
 // Never before the profile itself, which the service removes when it starts.
 void RemoveExpiredPhotos()
 {
  if(TrashDays==0)return;
  try{if(Directory.Exists(profilePhotos))foreach(var photo in Directory.GetFiles(profilePhotos,"*.trash.png"))if(File.GetLastWriteTimeUtc(photo)<DateTime.UtcNow.AddDays(-Math.Max(30,TrashDays)-1))File.Delete(photo);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
 }
}
