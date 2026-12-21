using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 static (string Value,string Label)[] permissionChoices=>approvalLevels.Select(a=>(a.Id,a.Name)).ToArray();
 static readonly (string Value,string Label)[] effortChoices={("","Automático"),("low","Baixo"),("medium","Médio"),("high","Alto"),("xhigh","Muito alto"),("max","Máximo")};
 static ComboBox Choice(string name,(string Value,string Label)[] choices,string selected,Action<string> changed)
 {
  var box=new ComboBox{MinWidth=0,Margin=new Thickness(0,6,0,6)};foreach(var (value,label) in choices)box.Items.Add(new ComboBoxItem{Content=label,Tag=value});
  box.SelectedIndex=Math.Max(0,Array.FindIndex(choices,c=>c.Value==selected));AutomationProperties.SetName(box,name);
  box.SelectionChanged+=(_,_)=>{if((box.SelectedItem as ComboBoxItem)?.Tag is string value)changed(value);};return box;
 }
 // For settings saved on the spot: a refused change goes back to what is really saved.
 ComboBox SavedChoice(string name,(string Value,string Label)[] choices,string selected,Func<string,Task> save,double width=340)
 {
  ComboBox box=null!;bool undoing=false;var current=selected;
  box=Choice(name,choices,selected,async value=>{
   if(undoing)return;
   await Run(async()=>{try{await save(value);current=value;Told(name+": "+choices.First(c=>c.Value==value).Label+".");}catch(Exception error){undoing=true;box.SelectedIndex=Math.Max(0,Array.FindIndex(choices,c=>c.Value==current));undoing=false;if(error is not OperationCanceledException)throw;}});
  });
  box.Width=width;box.HorizontalAlignment=HorizontalAlignment.Left;return box;
 }
 static TextBlock ChoiceNote(string text){var note=Muted(text,13);note.Margin=new Thickness(0,2,0,16);return note;}
 bool EditsByDefault()=>S(ChatRights(),"approval") switch{"auto" or "full"=>true,"ask"=>false,_=>S(ProfileOf(agent),"default_mode")=="write"&&S(ChatRights(),"autonomy")!="suggest"};
 async Task DuplicateAgent(JsonNode bot,bool memories=false)
 {
  if(!LeaveAgentSettings())return;
  var copy=await Workspace("duplicate-agent",new{project=S(bot,"project_id"),agent=S(bot,"id"),memories});
  SaveLook(S(copy,"id"),LookFor(S(bot,"id")));
  catalog=await Workspace("projects");await OpenAgent(Rows(catalog,"bots").Single(b=>S(b,"id")==S(copy,"id")));await OpenAgentSettings("agent");
  status.Text=$"“{S(copy,"name")}” criado. Ajuste o que precisar.";
 }
}
