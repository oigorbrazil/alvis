using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Alvis.Native;
public partial class MainWindow
{
 async Task ProjectSettings(JsonNode item)
 {
  if(!agentSettingsDocked){generation++;if(!agentSettingsOpen)chat="";activeRequest="";messages=null;}project=S(item,"id");projectData=await Workspace("project");var p=projectData["project"]!;
  var folders=new StackPanel();foreach(var folder in Rows(projectData,"folders")) {
   bool main=S(p,"primary_folder")==S(folder,"id");var heading=new DockPanel();if(main){var badge=Pill("Principal",true);DockPanel.SetDock(badge,Dock.Right);heading.Children.Add(badge);}heading.Children.Add(Label(S(folder,"label"),15,true));var path=Muted(S(folder,"path"),12);path.Margin=new Thickness(0,6,0,12);
   var primary=Button(main?"Pasta principal":"Usar como principal",async()=>{await Workspace("primary-folder",new{folder=S(folder,"id")});await ProjectSettings(p);});primary.IsEnabled=!main;
   folders.Children.Add(ItemDivider(Stack(heading,path,primary)));
  }
  folders.Children.Add(ActionButton("Adicionar pasta","plus",()=>Form("Adicionar pasta",[new("label","Nome",Hint:"Como os agentes vão chamar esta pasta."),new("path","Pasta","",null,true,Hint:"Os agentes do projeto passam a ler os arquivos daqui.")],async values=>{await Workspace("add-folder",values);await ProjectSettings(p);})));var content=Stack(Section("Pastas do projeto","Escolha a pasta principal em que os agentes trabalham.",folders,"folder"));
  var agents=new StackPanel();foreach(var profile in Rows(projectData,"profiles").Where(a=>!True(a,"execution_only")))agents.Children.Add(ItemDivider(WithIcon(ProviderIcon(S(profile,"provider")),S(profile,"name"))));agents.Children.Add(ActionButton("Criar agente neste projeto","plus",()=>Form("Novo agente",[new("name","Nome"),new("provider","Provedor","codex",["codex","claude",..ShownProviders.Where(p=>p=="agy")]),new("model","Modelo opcional"),new("instructions","Instruções","",null,false,true)],async values=>{await Workspace("add-profile",values);await ProjectSettings(p);})));content.Children.Add(Section("Agentes","As conversas e o contexto pertencem a cada agente.",agents,"bot"));
  var destinations=Rows(catalog,"workspaces").Where(w=>S(w,"id")!=S(p,"workspace_id")).ToList();var select=new ComboBox{ItemsSource=destinations.Select(d=>S(d,"name")).ToArray(),MinWidth=220,SelectedIndex=destinations.Count>0?0:-1};
  var move=ActionButton("Mover projeto","arrow",async()=>{
   var previousDraft=agentDraft;var previousSettingsOpen=agentSettingsOpen;var previousDocked=agentSettingsDocked;var previousPane=contextPane?.Content;
   if(select.SelectedIndex<0||!LeaveAgentSettings())return;
   try{await Workspace("move-project",new{destination=S(destinations[select.SelectedIndex],"id")});}
   catch{agentDraft=previousDraft;agentSettingsOpen=previousSettingsOpen;agentSettingsDocked=previousDocked;if(previousDocked&&contextPane is not null){contextPane.Content=previousPane;contextOpen=true;ArrangeChat();}throw;}
   await Agents();
  });move.IsEnabled=destinations.Count>0;
  content.Children.Add(Section("Perfil do projeto","Os agentes e as conversas acompanham o projeto ao mudar de perfil.",Row(select,move),"user"));
  SettingsPage(S(p,"name"),"Pastas e agentes deste projeto.",content,ActionButton("Alterações Git","file",async()=>{var review=await Workspace("review");ReadDocument("Revisão do projeto",S(review,"status")+"\n"+S(review,"diff"));}));
 }
}
