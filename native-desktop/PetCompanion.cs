using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;
public partial class MainWindow
{
 const string AssistantPet="@alvis";
 PetDesktop? desktopPet;
 double petLevel;
 long petLevelAt;
 double VoiceLevel=>Environment.TickCount64-petLevelAt<125?petLevel:0;
 string PetKey(string id)=>id==mainAgent&&id!=""?AssistantPet:id;
 static PetLook InitialPet(string id,int offset=0)
 {
  var seed=AgentSeed(id);
  int count=PetLook.Colors.Length*PetLook.Accessories.Length;
  int slot=((int)(seed%count)+offset)%count;
  return new(PetLook.Colors[slot%PetLook.Colors.Length].Id,
   PetLook.Accessories[slot/PetLook.Colors.Length].Value,PetLook.Natures[(int)(seed/count%PetLook.Natures.Length)].Value);
 }
 PetLook LookFor(string id)
 {
  string key=PetKey(id);
  var row=(behavior["pets"] as JsonObject)?[key] as JsonObject;
  bool assistant=key==AssistantPet;
  var defaults=assistant?new PetLook():InitialPet(key);
  if(row is null&&!assistant)return defaults;
  return new(
    PetLook.Colors.FirstOrDefault(c=>c.Id==S(row,"coat")).Id??defaults.Coat,
    PetLook.Accessories.FirstOrDefault(c=>c.Value==S(row,"wear")).Value??defaults.Wear,
    PetLook.Natures.FirstOrDefault(c=>c.Value==S(row,"nature")).Value??defaults.Nature);
 }
 static JsonObject PetSettings(PetLook look)=>new(){["mode"]="pet",["coat"]=look.Coat,["wear"]=look.Wear,["nature"]=look.Nature};
 void EnsureAgentPets(string[] ids)
 {
  var known=behavior["pets"] as JsonObject;
  if(ids.All(id=>S(known?[id] as JsonObject,"mode")=="pet"))return;
  var pets=known?.DeepClone() as JsonObject??new();
  var used=new HashSet<(string Coat,string Wear)>();
  var colors=new HashSet<string>();
  var changed=new List<(string Id,PetLook Look)>();
  void Reserve(PetLook look){used.Add((look.Coat,look.Wear));colors.Add(look.Coat);}
  foreach(var id in ids){
   if(known?[id] is not JsonObject row)continue;
   var look=LookFor(id);Reserve(look);
   if(S(row,"mode")!="pet")pets[id]=PetSettings(look);
  }
  // Assign once per profile, preferring unused colors, then unused combinations.
  // Never renumber an existing agent when the roster changes.
  foreach(var id in ids){
   if(known?[id] is JsonObject)continue;
   var imported=Rows(catalog,"bots").FirstOrDefault(b=>S(b,"id")==id)?["importedPet"];
   if(imported is JsonObject obj&&S(obj,"mode")=="pet"){pets[id]=obj.DeepClone();continue;}
   var look=InitialPet(id);
   int count=PetLook.Colors.Length*PetLook.Accessories.Length;
   for(int n=1;n<count;n++){
    bool available=colors.Count<PetLook.Colors.Length
     ?!colors.Contains(look.Coat)
     :!used.Contains((look.Coat,look.Wear));
    if(available)break;
    look=InitialPet(id,n);
   }
   pets[id]=PetSettings(look);Reserve(look);changed.Add((id,look));
  }
  try{SaveBehavior("pets",pets);}
  catch(Exception e)when(e is IOException or UnauthorizedAccessException){behavior["pets"]=pets;}
  foreach(var (id,look) in changed)agentLookChanged?.Invoke(id,look);
 }
 PetLook AssistantLook=>LookFor(AssistantPet);
 bool PetFloats=>True(behavior["pets"],"floating");
 readonly HashSet<string> busyPets=new(),askingPets=new();
 readonly Dictionary<string,long> happyPets=new();
 bool waitingForApproval;
 void PetActivity(JsonNode data)
 {
  // Read notification preferences once per poll. Rendering never touches disk.
  busyPets.Clear();askingPets.Clear();
  bool questions=Notifies("questions")&&!Silent("questions"),finished=Notifies("finished")&&!Silent("finished");
  waitingForApproval=questions&&Rows(data,"workflows").Any(w=>S(w,"state")=="approval");
  foreach(var row in Rows(data,"activities")){
   string id=PetKey(S(row,"agent_id")),turn=S(row,"id");
   if(id=="")continue;
   string state=S(row,"state");
   if(state is "running" or "starting" or "queued" or "pending")busyPets.Add(id);
   if(!True(row,"notify"))continue;
   if(questions&&state=="needs_input")askingPets.Add(id);
   if(finished&&state=="succeeded"&&knownActivity.TryGetValue(turn,out var was)&&was!="succeeded")
    happyPets[id]=Environment.TickCount64+2450;
  }
  foreach(string key in happyPets.Where(x=>x.Value<Environment.TickCount64).Select(x=>x.Key).ToArray())happyPets.Remove(key);
 }
 PetMood CompanionMood(string owner)
 {
  if(owner==AssistantPet){
   if(tuningVoice||voiceBars is not null)return PetMood.Listening;
   if(readingNow>0)return PetMood.Speaking;
   if(voiceWriting||voiceStop is not null||opusBusy||tuneBusy)return PetMood.Thinking;
  }
  if(askingPets.Contains(owner))return PetMood.Waiting;
  if(busyPets.Contains(owner))return PetMood.Working;
  if(happyPets.GetValueOrDefault(owner)>Environment.TickCount64)return PetMood.Done;
  return PetMood.Idle;
 }
 PetMood DashboardMood()
 {
  var now=CompanionMood(AssistantPet);
  if(now!=PetMood.Idle)return now;
  if(askingPets.Count>0||waitingForApproval)return PetMood.Waiting;
  if(happyPets.Values.Any(until=>until>Environment.TickCount64))return PetMood.Done;
  return busyPets.Count>0?PetMood.Working:PetMood.Idle;
 }
 PetView NewPet(PetLook look,Func<PetMood> mood,bool compact=false)=>new(look,mood,()=>VoiceLevel,compact);
 event Action<string,PetLook>? agentLookChanged;
 Border ActivityPet(string id,int size,Func<PetMood> mood)=>CustomFace(id==""?AssistantPet:id,size,activity:mood);
 Border CustomFace(string id,int size,PetMood? forced=null,Func<PetMood>? activity=null)
 {
  string key=PetKey(id);
  var look=LookFor(key);
  var pet=activity==null?NewPet(look,()=>forced??CompanionMood(key),true)
   :new PetView(look,activity,compact:true){AtLaptop=true};
  {
   // Keep the chat title, cached pages and open notices in sync with the editor.
   void Changed(string owner,PetLook next){if(owner==key)pet.SetLook(next);}
   pet.Loaded+=(_,_)=>{pet.SetLook(LookFor(key));agentLookChanged+=Changed;};
   pet.Unloaded+=(_,_)=>agentLookChanged-=Changed;
  }
  return new Border{Width=size,Height=size,Child=pet,IsHitTestVisible=false};
 }
 void SaveLook(string id,PetLook look,bool? floating=null)
 {
  var pets=behavior["pets"]?.DeepClone() as JsonObject??new();
  string key=PetKey(id);
  pets[key]=PetSettings(look);
  if(key==AssistantPet&&floating.HasValue)pets["floating"]=floating.Value;
  SaveBehavior("pets",pets);
  if(key==AssistantPet){
   ClosePopupPreview();
   shownAreas.Remove("Início");shownAreas.Remove("Voz");
   RefreshDesktopPet();UpdateNavigation();
  }
  else agentTones[key]=CoatTone(look);
  agentLookChanged?.Invoke(key,look);
  updateRoster?.Invoke();
 }
 void RefreshDesktopPet()
 {
  desktopPet?.Close();desktopPet=null;
  if(!PetFloats)return;
  var look=AssistantLook;
  var window=new PetDesktop(NewPet(look,DashboardMood),behavior["petLocation"] as JsonObject,
   (x,y)=>_=Run(()=>{SaveBehavior("petLocation",new JsonObject{["x"]=x,["y"]=y});return Task.CompletedTask;}),
   ()=>Run(async()=>{if(groupCalling||VoiceOpen)return;if(VoiceModel.Ready)ListenNow();else{Reveal();voiceTab="audio";await Navigate("Voz");}}),
   ()=>Run(async()=>{Reveal();voiceTab="assistant";await Navigate("Voz");}),
   ()=>_=Run(()=>{SaveLook(AssistantPet,AssistantLook,false);return Task.CompletedTask;}));
  desktopPet=window;window.Show();
 }
}

internal sealed class PetDesktop:Window
{
 internal PetDesktop(PetView pet,JsonObject? at,Action<double,double> moved,Func<Task> talk,Func<Task> open,Action hide)
 {
  Style=null;WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;
  ShowInTaskbar=false;Topmost=true;ShowActivated=false;Background=null;Title="Pet do Alvis";
  Width=Height=162;WindowStartupLocation=WindowStartupLocation.Manual;
  var area=SystemParameters.WorkArea;
  Left=area.Right-Width-20;Top=area.Bottom-Height-20;
  double scale=VisualTreeHelper.GetDpi(Application.Current.MainWindow).DpiScaleX;
  if(at?["x"] is JsonValue xv&&xv.TryGetValue<double>(out var x)&&at["y"] is JsonValue yv&&yv.TryGetValue<double>(out var y)&&
     System.Windows.Forms.Screen.AllScreens.Any(s=>s.WorkingArea.Contains((int)((x+Width/2)*scale),(int)((y+Height/2)*scale)))){
   Left=x;Top=y;
  }
  pet.Cursor=Cursors.Hand;Content=pet;
  ToolTip="Clique para falar · Arraste para mover · Botão direito para opções";
  AutomationProperties.SetName(pet,"Pet do Alvis. Clique para falar.");
  var menu=new ContextMenu();
  void Item(string label,Func<Task> action){
   var item=new MenuItem{Header=label};item.Click+=async(_,_)=>await action();menu.Items.Add(item);
  }
  Item("Falar com Alvis",talk);Item("Abrir Seu Alvis",open);
  Item("Ocultar da área de trabalho",()=>{hide();return Task.CompletedTask;});ContextMenu=menu;
  Point? held=null;
  pet.MouseLeftButtonDown+=(_,e)=>{held=e.GetPosition(pet);pet.CaptureMouse();};
  pet.LostMouseCapture+=(_,_)=>held=null;
  pet.MouseMove+=(_,e)=>{
   if(held is not Point start||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(pet)-start).Length<5)return;
   held=null;pet.ReleaseMouseCapture();
   try{DragMove();moved(Left,Top);}catch(InvalidOperationException){}
  };
  pet.MouseLeftButtonUp+=async(_,_)=>{if(held==null)return;held=null;pet.ReleaseMouseCapture();await talk();};
 }
}
