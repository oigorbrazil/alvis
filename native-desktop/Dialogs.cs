using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Alvis.Native;
public partial class MainWindow
{
 void ReadDocument(string title,string text,string path="")
 {
  var window=new Sheet{Title=title,Width=860,Height=740,Background=Tone("Pane")};
  var pane=new DockPanel{Margin=new Thickness(20)};var actions=Row(IconButton("close","Fechar",()=>{window.Close();return Task.CompletedTask;}),IconButton("copy","Copiar conteúdo",()=>{Clipboard.SetText(text);return Task.CompletedTask;}),ActionButton("Salvar .md","file",async()=>{var dialog=new SaveFileDialog{Filter="Markdown|*.md",FileName="alvis.md"};if(dialog.ShowDialog(this)==true)await File.WriteAllTextAsync(dialog.FileName,text);}));
  var header=PageHeading(title,path,actions);DockPanel.SetDock(header,Dock.Top);pane.Children.Add(header);
  FrameworkElement document=title.Contains("Revisão")?ReadableText(text):MarkdownView.Render(text);if(title.Contains("Revisão"))document.SetValue(FontFamilyProperty,NativeTheme.Code);pane.Children.Add(Card(new ScrollViewer{Content=document},"Surface",22));window.Content=pane;Open(window);
 }
 record Field(string Key,string Label,string Value="",string[]? Options=null,bool Folder=false,bool Multiline=false,bool Editable=false,Func<string,string>? Name=null,Func<Func<string,string>,bool>? When=null,string Hint="");
 Action<Sheet>? formOpened;
 static string OptionLabel(string value)=>value switch{"codex"=>"Codex","claude"=>"Claude","agy"=>"Antigravity","read-only"=>"Somente leitura","write"=>"Permitir alterações","nota"=>"Nota","meeting"=>"Reunião","decisao"=>"Decisão","estudo"=>"Estudo","ideia"=>"Ideia","daily"=>"Diário","none"=>"Sempre executar","git_changes"=>"Executar quando o Git mudar","script"=>"Consultar um script local","essential"=>"Essencial: sempre disponível","searchable"=>"Consultar quando necessário",_=>value};
 async Task Form(string title,Field[] fields,Func<Dictionary<string,object>,Task> save,string submit="Salvar",string note="",double height=720,string icon="",UIElement? extra=null)
 {
  var window=DialogWindow(title,fields.Any(f=>f.Multiline)?600:520);
  var error=Muted("",13);var saveButton=DialogButton(submit,main:true);var cancel=DialogButton("Cancelar",cancel:true);cancel.Click+=(_,_)=>window.Close();
  var body=new StackPanel();if(extra is not null)body.Children.Add(extra);var controls=new Dictionary<string,Control>();var areas=new Dictionary<string,StackPanel>();
  static string Read(Control control)=>control is TextBox input?input.Text:control is ComboBox{IsEditable:true} editable?editable.Text:((control as ComboBox)?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??"";
  void Arrange(){foreach(var field in fields)if(field.When is not null)areas[field.Key].Visibility=field.When(key=>Read(controls[key]))?Visibility.Visible:Visibility.Collapsed;}
  foreach(var field in fields) {
   var area=Stack(FieldHead(field.Label,field.Hint));area.Margin=new Thickness(0,0,0,16);areas[field.Key]=area;body.Children.Add(area);
   if(field.Options is not null){var combo=new ComboBox{IsEditable=field.Editable,MinHeight=38,Margin=new Thickness(0)};foreach(var option in field.Options)combo.Items.Add(new ComboBoxItem{Content=(field.Name??OptionLabel)(option),Tag=option});combo.SelectedItem=combo.Items.Cast<ComboBoxItem>().FirstOrDefault(i=>i.Tag.ToString()==field.Value);if(combo.SelectedIndex<0&&!field.Editable)combo.SelectedIndex=0;controls[field.Key]=combo;combo.SelectionChanged+=(_,_)=>{if(controls.Count==fields.Length)Arrange();};area.Children.Add(combo);}
   else {var input=new TextBox{Text=field.Value,AcceptsReturn=field.Multiline,TextWrapping=TextWrapping.Wrap,MinHeight=field.Multiline?145:38,MaxHeight=field.Multiline?260:double.PositiveInfinity,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};controls[field.Key]=input;area.Children.Add(input);
    if(field.Folder){var browse=new Button{Content=WithIcon("folder","Escolher pasta"),HorizontalAlignment=HorizontalAlignment.Left,Height=32,Margin=new Thickness(0,8,0,0),Padding=new Thickness(12,0,12,0)};browse.Click+=(_,_)=>{var picker=new OpenFolderDialog();if(picker.ShowDialog(this)==true)input.Text=picker.FolderName;};area.Children.Add(browse);}}
   System.Windows.Automation.AutomationProperties.SetName(controls[field.Key],field.Label);
  }
  if(body.Children.Count>0&&body.Children[^1] is FrameworkElement last)last.Margin=new Thickness(0);
  saveButton.Click+=async(_,_)=>{saveButton.IsEnabled=false;error.Text="";try{var values=controls.ToDictionary(c=>c.Key,c=>(object)Read(c.Value));await save(values);window.Close();}catch(Exception exception){error.Text=exception.Message;}finally{saveButton.IsEnabled=true;}};
  // What the tests do with the open form comes back here, so a failure there never leaves the form waiting.
  Exception? hook=null;
  window.Shown+=(_,_)=>{if(controls.Values.FirstOrDefault() is TextBox first){first.Focus();first.SelectAll();}try{formOpened?.Invoke(window);}catch(Exception e){hook=e;window.Close();}};
  window.Content=DialogLayout(icon==""?FormIcon(title):icon,title,note,body,error,DialogActions(cancel,saveButton));Open(window);Arrange();
  await window.Answer;if(hook is not null)throw new IOException("O teste do formulário "+title+" falhou: "+hook.Message,hook);
 }
}
