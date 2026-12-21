using System.Text.Json.Nodes;
using System.Windows.Controls.Primitives;

namespace Alvis.Native;
// Which AI makes the site. AiPicker.cs draws the choice.
public partial class MainWindow
{
 // What was chosen and not sent yet. Empty is the page that creates one.
 readonly Dictionary<string,JsonObject> spaceAis=[];
 JsonObject SpaceAi(string key)
 {
  var from=spaceAis.GetValueOrDefault(key)??(key==""?spacesData["ai"]:space);
  return new(){["provider"]=S(from,"provider"),["model"]=S(from,"model"),["effort"]=S(from,"effort")};
 }
 string SpaceAiName(JsonNode chosen)=>S(chosen,"model")==""?ProviderName(S(chosen,"provider")):ModelName(S(chosen,"provider"),S(chosen,"model"));
 AiPick SpacePick(string key,Action changed)
 {
  void Choose(Action<JsonObject> change){var ai=SpaceAi(key);change(ai);spaceAis[key]=ai;changed();}
  return new("do espaço",key!="",()=>SpaceAi(key),
   provider=>Choose(ai=>{if(S(ai,"provider")==provider)return;ai["provider"]=provider;ai["model"]=UsualModel(provider);}),
   model=>Choose(ai=>ai["model"]=model),effort=>Choose(ai=>ai["effort"]=effort));
 }
 AiView SpaceAiPicker(string key){AiView view=null!;view=AiPicker(SpacePick(key,()=>view.Paint()));return view;}
}
