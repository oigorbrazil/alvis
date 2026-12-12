using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace OpusAgent.Native;
public partial class MainWindow
{
 readonly Dictionary<string,List<JsonNode>> attachmentDrafts=new();
 List<JsonNode> selectedAttachments=new();
 StackPanel? attachmentChips;
 string DraftKey=>project+":"+agent+":"+chat;
 async Task AttachFiles()
 {
  var picker=new OpenFileDialog{Multiselect=true,Title="Anexar arquivos ao pedido",Filter="Documentos, imagens e código|*.txt;*.md;*.csv;*.json;*.yaml;*.yml;*.toml;*.xml;*.html;*.css;*.js;*.ts;*.tsx;*.jsx;*.py;*.cs;*.sql;*.log;*.png;*.jpg;*.jpeg;*.webp;*.pdf"};
  if(picker.ShowDialog(this)!=true)return;
  if(selectedAttachments.Count+picker.FileNames.Length>5)throw new System.IO.IOException("Escolha até cinco anexos por pedido.");
  if(chat==""){var files=selectedAttachments;var created=await Workspace("new-chat",new{agent,request=newChatRequest,folder=(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??""});chat=S(created,"id");attachmentDrafts[DraftKey]=files;drafts[DraftKey]=prompt?.Text??"";if(folderPicker is not null)folderPicker.IsEnabled=false;projectData=await Workspace("project");UpdateChatTabs();}
  foreach(var path in picker.FileNames){var added=await Workspace("attach",new{chat,path});selectedAttachments.Add(added["attachment"]!.DeepClone());}
  UpdateAttachmentChips();
 }
 void UpdateAttachmentChips()
 {
  if(attachmentChips is null)return;attachmentChips.Children.Clear();
  foreach(var file in selectedAttachments.ToArray())attachmentChips.Children.Add(Row(WithIcon("file",S(file,"name"),Tone("Muted"),12),IconButton("close","Remover anexo "+S(file,"name"),()=>{selectedAttachments.Remove(file);UpdateAttachmentChips();return Task.CompletedTask;},26)));
 }
}
