using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace OpusAgent.Native;
public partial class MainWindow
{
 void ReadDocument(string title,string text,string path="")
 {
  var window=new Window{Owner=this,Title=title,Width=840,Height=740,MinWidth=560,MinHeight=450,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Tone("Pane")};window.SourceInitialized+=(_,_)=>DesktopIntegration.Caption(window);
  var pane=new DockPanel{Margin=new Thickness(24)};var actions=Row(IconButton("copy","Copiar conteúdo",()=>{Clipboard.SetText(text);return Task.CompletedTask;}),ActionButton("Salvar .md","file",async()=>{var dialog=new SaveFileDialog{Filter="Markdown|*.md",FileName="opus-agent.md"};if(dialog.ShowDialog(window)==true)await File.WriteAllTextAsync(dialog.FileName,text);}));
  var header=PageHeading(title,path,actions);DockPanel.SetDock(header,Dock.Top);pane.Children.Add(header);
  FrameworkElement document=title.Contains("Revisão")?ReadableText(text):MarkdownView.Render(text);if(title.Contains("Revisão"))document.SetValue(FontFamilyProperty,new FontFamily("Consolas"));pane.Children.Add(Card(new ScrollViewer{Content=document},"Surface",22));window.Content=pane;window.ShowDialog();
 }
 record Field(string Key,string Label,string Value="",string[]? Options=null,bool Folder=false,bool Multiline=false,bool Editable=false);
 static string OptionLabel(string value)=>value switch{"codex"=>"Codex","claude"=>"Claude","read-only"=>"Somente leitura","write"=>"Permitir alterações","nota"=>"Nota","meeting"=>"Reunião","decisao"=>"Decisão","estudo"=>"Estudo","ideia"=>"Ideia","daily"=>"Diário","none"=>"Sempre executar","git_changes"=>"Executar quando o Git mudar","script"=>"Consultar um script local","essential"=>"Essencial: sempre disponível","searchable"=>"Consultar quando necessário",_=>value};
 async Task Form(string title,Field[] fields,Func<Dictionary<string,object>,Task> save)
 {
  var window=new Window{Owner=this,Title=title,Width=600,Height=720,MinWidth=450,MinHeight=440,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Tone("Pane")};window.SourceInitialized+=(_,_)=>DesktopIntegration.Caption(window);
  var layout=new DockPanel{Margin=new Thickness(24)};var heading=Label(title,27,true);heading.Margin=new Thickness(0,0,0,22);DockPanel.SetDock(heading,Dock.Top);layout.Children.Add(heading);
  var footer=new DockPanel{Margin=new Thickness(0,18,0,0)};var error=Muted("");error.Foreground=Tone("Danger");var saveButton=new Button{Content="Salvar",IsDefault=true,Background=Tone("Primary"),Foreground=Tone("PrimaryText"),BorderThickness=new Thickness(0),Padding=new Thickness(18,9,18,9)};var cancel=new Button{Content="Cancelar",IsCancel=true};cancel.Click+=(_,_)=>window.Close();var buttons=Row(cancel,saveButton);buttons.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(buttons,Dock.Right);footer.Children.Add(buttons);footer.Children.Add(error);DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
  var body=new StackPanel();var controls=new Dictionary<string,Control>();
  foreach(var field in fields) {
   var label=Label(field.Label,13,true);label.Margin=new Thickness(0,0,0,6);body.Children.Add(label);
   if(field.Options is not null){var combo=new ComboBox{IsEditable=field.Editable,Margin=new Thickness(0,0,0,18)};foreach(var option in field.Options)combo.Items.Add(new ComboBoxItem{Content=OptionLabel(option),Tag=option});combo.SelectedItem=combo.Items.Cast<ComboBoxItem>().FirstOrDefault(i=>i.Tag.ToString()==field.Value);if(combo.SelectedIndex<0&&!field.Editable)combo.SelectedIndex=0;controls[field.Key]=combo;body.Children.Add(combo);}
   else {var input=new TextBox{Text=field.Value,AcceptsReturn=field.Multiline,TextWrapping=TextWrapping.Wrap,MinHeight=field.Multiline?145:38,MaxHeight=field.Multiline?220:double.PositiveInfinity,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,field.Folder?6:18)};controls[field.Key]=input;body.Children.Add(input);
    if(field.Folder){var browse=new Button{Content=WithIcon("folder","Escolher pasta"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,18)};browse.Click+=(_,_)=>{var picker=new OpenFolderDialog();if(picker.ShowDialog(window)==true)input.Text=picker.FolderName;};body.Children.Add(browse);}}
   System.Windows.Automation.AutomationProperties.SetName(controls[field.Key],field.Label);
  }
  saveButton.Click+=async(_,_)=>{saveButton.IsEnabled=false;error.Text="";try{var values=controls.ToDictionary(c=>c.Key,c=>(object)(c.Value is TextBox input?input.Text:c.Value is ComboBox{IsEditable:true} editable?editable.Text:(((ComboBox)c.Value).SelectedItem as ComboBoxItem)?.Tag?.ToString()??""));await save(values);window.Close();}catch(Exception exception){error.Text=exception.Message;}finally{saveButton.IsEnabled=true;}};
  layout.Children.Add(new ScrollViewer{Content=body});window.Content=layout;window.ShowDialog();await Task.CompletedTask;
 }
}
