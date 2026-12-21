using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Alvis.Native;
public partial class MainWindow
{
 FrameworkElement AssistantStyle(string name,PetView pet)
 {
  var edit=Plain(WithIcon("palette","Personalizar pet",Tone("Ink")),"Personalizar pet",()=>{
   if(EditPet(AssistantPet,name))pet.SetLook(AssistantLook);
   return Task.CompletedTask;
  });
  edit.HorizontalContentAlignment=HorizontalAlignment.Center;edit.Height=32;edit.Margin=new Thickness(0,5,0,0);
  return edit;
 }

 Sheet? petEditor;
 bool EditPet(string id,string name)
 {
  bool assistant=PetKey(id)==AssistantPet;
  var look=LookFor(id);
  var dialog=new Sheet{Title=assistant?"Pet do Alvis":"Pet do agente",Background=Tone("Surface"),Width=478,Height=assistant?683:638};
  var view=new DockPanel{Margin=new Thickness(24,18,24,16)};
  var save=DialogButton("Salvar",main:true);var cancel=DialogButton("Cancelar",cancel:true);
  var buttons=DialogActions(cancel,save);
  var error=Muted("",12);error.Foreground=Tone("Danger");
  var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
  DockPanel.SetDock(buttons,Dock.Right);footer.Children.Add(buttons);footer.Children.Add(error);
  DockPanel.SetDock(footer,Dock.Bottom);view.Children.Add(footer);
  var heading=OneLine(Label(assistant?"Personalizar pet":name,20,true));heading.Margin=new Thickness(0,0,0,12);
  var panel=Stack(heading);
  var preview=new ContentControl{Height=199,Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
  var previewBox=Card(preview,"Pane",0,15);previewBox.Margin=new Thickness(0,0,0,10);
  var options=new StackPanel();
  var colorName=Muted("",12);
  var rings=new Dictionary<string,Border>();
  PetMood mood=PetMood.Idle;
  void Refresh(){
   colorName.Text=look.Description;
   foreach(var (key,ring) in rings)ring.BorderBrush=key==look.Coat?Tone("Ink"):Brushes.Transparent;
   preview.Content=new PetView(look,()=>mood){AtLaptop=true};
  }
  panel.Children.Add(previewBox);panel.Children.Add(options);
  var samples=new UniformGrid{Rows=2,Columns=3,Margin=new Thickness(0,0,0,13)};
  foreach(var (label,action) in new[]{("Ler",PetMood.Reading),("Pesquisar",PetMood.Searching),("Trabalhar",PetMood.Working),("Acenar",PetMood.Waiting),("Comemorar",PetMood.Done),("Descansar",PetMood.Sleep)}){
   samples.Children.Add(BarButton(label,Label(label,12.5),()=>{mood=mood==action&&action!=PetMood.Done?PetMood.Idle:action;Refresh();},double.NaN,28));
  }
  options.Children.Add(samples);
  var line=new DockPanel();DockPanel.SetDock(colorName,Dock.Right);line.Children.Add(colorName);line.Children.Add(Label("Cor do pelo",13,true));options.Children.Add(line);
  var palette=new UniformGrid{Rows=1,Margin=new Thickness(0,6,0,10)};
  foreach(var tone in PetLook.Colors){
   var circle=new Ellipse{Width=22,Height=22,Fill=Brush(tone.Tint),Stroke=Tone("Edge"),StrokeThickness=.6};
   var ring=rings[tone.Id]=new Border{Width=31,Height=31,CornerRadius=new CornerRadius(16),BorderThickness=new Thickness(1.5),Child=circle};
   palette.Children.Add(BarButton(tone.Name,ring,()=>{look=look with{Coat=tone.Id};Refresh();},double.NaN,34));
  }
  options.Children.Add(palette);
  void Field(string label,(string Value,string Label)[] choices,string initial,Action<string> changed){
   var box=Choice(label,choices,initial,value=>{changed(value);Refresh();});box.Width=183;
   var row=new DockPanel();DockPanel.SetDock(box,Dock.Right);row.Children.Add(box);row.Children.Add(Label(label,13,true));options.Children.Add(row);
  }
  Field("Acessório",PetLook.Accessories,look.Wear,value=>look=look with{Wear=value});
  Field("Jeito de se mover",PetLook.Natures,look.Nature,value=>{mood=PetMood.Idle;look=look with{Nature=value};});
  var floating=new CheckBox{Style=SwitchStyle,IsChecked=PetFloats,VerticalAlignment=VerticalAlignment.Center};
  if(assistant){
   AutomationProperties.SetName(floating,"Mostrar na área de trabalho");
   var row=new DockPanel{Margin=new Thickness(0,10,0,0)};
   DockPanel.SetDock(floating,Dock.Right);row.Children.Add(floating);
   row.Children.Add(Stack(Label("Mostrar na área de trabalho",13,true),Muted("Arraste para mover. Clique para falar.",12)));
   options.Children.Add(row);
  }
  var help=Muted(assistant?"Vale para o Dashboard e as conversas de voz neste PC.":"Esta escolha vale só para este agente neste PC.",12);
  help.Margin=new Thickness(0,12,0,0);panel.Children.Add(help);
  view.Children.Add(new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
  save.Click+=(_,_)=>{
   try{SaveLook(id,look,assistant?floating.IsChecked==true:null);dialog.DialogResult=true;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){error.Text=e.Message;}
  };
  Refresh();dialog.Content=view;Open(dialog);petEditor=dialog;
  try{return dialog.ShowDialog()==true;}finally{petEditor=null;}
 }
}
