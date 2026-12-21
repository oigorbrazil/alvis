using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Alvis.Native;
// Files reach a request from the picker, from the clipboard or dropped on the conversation. The service keeps its own copy.
public partial class MainWindow
{
 const int AttachmentLimit=5;
 const long AttachmentBytes=8*1024*1024;
 static readonly string[] attachmentTypes=["txt","md","csv","json","yaml","yml","toml","xml","html","css","js","ts","tsx","jsx","py","cs","sql","log","png","jpg","jpeg","webp","pdf"];
 static readonly string[] pictureTypes=["png","jpg","jpeg","webp"];
 readonly Dictionary<string,List<JsonNode>> attachmentDrafts=new();
 readonly Dictionary<string,ImageSource> attachmentPictures=new();
 List<JsonNode> selectedAttachments=new();
 WrapPanel? attachmentChips;
 string DraftKey=>project+":"+agent+":"+chat;
 async Task AttachFiles()=>await AttachPaths(PickFiles());
 IReadOnlyList<string> PickFiles(string? folder=null, Window? owner=null)
 {
  var picker=new OpenFileDialog{Multiselect=true,Title="Anexar arquivos ao pedido",Filter="Documentos, imagens e código|"+string.Join(";",attachmentTypes.Select(t=>"*."+t))};
  if(folder!=null)picker.InitialDirectory=folder;
  return picker.ShowDialog(owner??this)==true?picker.FileNames:[];
 }
 static string FileType(string path)=>Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
 // Everything is checked before the first copy, so a refused file neither starts a conversation nor leaves half of the set.
 async Task AttachPaths(IReadOnlyList<string> paths)
 {
  if(paths.Count==0)return;CheckFiles(paths,selectedAttachments.Count);
  if(chat==""){await StartChat();projectData=await Workspace("project");UpdateChatTabs();}
  try{
   foreach(var path in paths){
    var picture=Thumbnail(path);var added=(await Workspace("attach",new{chat,path}))["attachment"]!.DeepClone();
    added["localSource"]=path;
    if(picture is not null)attachmentPictures[S(added,"id")]=picture;selectedAttachments.Add(added);
   }
  }finally{UpdateAttachmentChips();}
 }
 static void CheckFiles(IReadOnlyList<string> paths,int chosen)
 {
  if(chosen+paths.Count>AttachmentLimit)throw new IOException($"Escolha até {AttachmentLimit} anexos por pedido.");
  foreach(var path in paths){
   var name=Path.GetFileName(path.TrimEnd('\\','/'));
   if(Directory.Exists(path))throw new IOException($"“{name}” é uma pasta. Anexe os arquivos dela, ou vincule a pasta em Pastas do projeto.");
   if(!attachmentTypes.Contains(FileType(path)))throw new IOException($"“{name}” não pode ser anexado. Use documentos de texto, PDF, imagens ou código.");
   if(new FileInfo(path).Length>AttachmentBytes)throw new IOException($"“{name}” passa de 8 MB.");
  }
 }
 bool directComposer;
 async Task StartChat()
 {
  var before=DraftKey;
  var created=await Workspace("new-chat",new{agent,direct=directComposer,request=newChatRequest,folder=(folderPicker?.SelectedItem as ComboBoxItem)?.Tag?.ToString()??""});
  chat=S(created,"id");if(folderPicker is not null)folderPicker.IsEnabled=false;
  drafts.Remove(before);attachmentDrafts.Remove(before);drafts[DraftKey]=prompt?.Text??"";attachmentDrafts[DraftKey]=selectedAttachments;
 }
 static ImageSource? Thumbnail(string path)
 {
  if(!pictureTypes.Contains(FileType(path)))return null;
  try{
   var image=new BitmapImage();using var file=File.OpenRead(path);
   image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelHeight=96;image.StreamSource=file;image.EndInit();image.Freeze();return image;
  }catch(Exception e)when(e is IOException or NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException){return null;}
 }
 void UpdateAttachmentChips()
 {
  if(attachmentChips is null)return;
  FillAttachmentChips(attachmentChips,selectedAttachments,attachmentPictures,UpdateAttachmentChips);
  arrangeComposer?.Invoke();
 }
 void FillAttachmentChips(WrapPanel attachmentChips,List<JsonNode> selectedAttachments,Dictionary<string,ImageSource> attachmentPictures,Action refresh)
 {
  attachmentChips.Children.Clear();
  foreach(var file in selectedAttachments.ToArray()){
   bool pictured=attachmentPictures.TryGetValue(S(file,"id"),out var picture);
   var name=OneLine(Muted(S(file,"name"),11.5));name.Margin=new Thickness(0,8,0,0);var mark=Symbol("file",16,Tone("Muted"));mark.HorizontalAlignment=HorizontalAlignment.Left;
   var tile=new Border{Width=112,Height=64,CornerRadius=new CornerRadius(9),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),Background=pictured?new ImageBrush(picture){Stretch=Stretch.UniformToFill}:Tone(OneGrey?"Surface":"InputSurface"),Child=pictured?null:Stack(mark,name),Padding=new Thickness(pictured?0:9),ToolTip=S(file,"name")};
   var remove=IconButton("close","Remover anexo "+S(file,"name"),()=>{selectedAttachments.Remove(file);refresh();return Task.CompletedTask;},20);remove.Content=Symbol("close",9);remove.Background=Tone("Popup");remove.BorderThickness=new Thickness(1);Corner.SetRadius(remove,new CornerRadius(10));remove.HorizontalAlignment=HorizontalAlignment.Right;remove.VerticalAlignment=VerticalAlignment.Top;remove.Margin=new Thickness(0,-5,-5,0);
   var one=new Grid{Margin=new Thickness(0,6,10,6)};one.Children.Add(tile);one.Children.Add(remove);attachmentChips.Children.Add(one);
  }
 }

 // Copied cells and formatted text also carry a picture of themselves: text always wins.
 static string[] OfferedFiles(IDataObject? data)=>data?.GetDataPresent(DataFormats.FileDrop)==true?data.GetData(DataFormats.FileDrop) as string[]??[]:[];
 static bool OffersPicture(IDataObject? data)=>data is not null&&!data.GetDataPresent(DataFormats.UnicodeText)&&(data.GetDataPresent("PNG")||data.GetDataPresent(DataFormats.Bitmap));
 static bool OffersAttachment(IDataObject? data)=>data?.GetDataPresent(DataFormats.FileDrop)==true||OffersPicture(data);
 Func<IDataObject?> readClipboard=()=>{try{return Clipboard.GetDataObject();}catch(System.Runtime.InteropServices.ExternalException){return null;}};
 Task AttachData(IDataObject data)=>AttachDataTo(data,AttachPaths);
 static async Task AttachDataTo(IDataObject data,Func<IReadOnlyList<string>,Task> attach)
 {
  var files=OfferedFiles(data);if(files.Length>0){await attach(files);return;}
  if(!OffersPicture(data))return;
  var folder=Directory.CreateTempSubdirectory("alvis-");
  try{var path=Path.Combine(folder.FullName,$"imagem-colada-{DateTime.Now:HHmmss}.png");SavePicture(data,path);await attach([path]);}
  finally{try{folder.Delete(true);}catch(IOException){}}
 }
 static void SavePicture(IDataObject data,string path)
 {
  using var file=File.Create(path);
  if(data.GetData("PNG") is Stream png){png.Position=0;png.CopyTo(file);return;}
  if(data.GetData(DataFormats.Bitmap) is not BitmapSource picture)throw new IOException("Não foi possível ler a imagem copiada.");
  // Some programs copy pictures with an empty alpha channel, which would be saved as transparent.
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(picture,PixelFormats.Bgr24,null,0)));encoder.Save(file);
 }
 void AcceptPaste(TextBox field,Func<IDataObject,Task> attach)
 {
  CommandManager.AddPreviewCanExecuteHandler(field,(_,e)=>{if(e.Command==ApplicationCommands.Paste&&OffersAttachment(readClipboard())){e.CanExecute=true;e.Handled=true;}});
  CommandManager.AddPreviewExecutedHandler(field,async(_,e)=>{if(e.Command!=ApplicationCommands.Paste||readClipboard() is not IDataObject data||!OffersAttachment(data))return;e.Handled=true;await Run(()=>attach(data));field.Focus();});
 }
 // Returns the surface to place over the target; it only shows while something that can be attached is over it.
 Border AcceptDrop(FrameworkElement target,Func<IDataObject,Task> attach,TextBox? focus=null)
 {
  var label=WithIcon("file","Solte para anexar ao pedido",Tone("Ink"),15);
  var hint=new Border{Child=new Border{Child=label,Background=Tone("Popup"),BorderBrush=Tone("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(20,14,20,14),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},
   Background=new SolidColorBrush(Tone("Surface").Color){Opacity=.82},BorderBrush=Tone("Accent"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Margin=new Thickness(10),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
  target.AllowDrop=true;
  void Over(object _,DragEventArgs e){if(!OffersAttachment(e.Data))return;e.Effects=e.AllowedEffects.HasFlag(DragDropEffects.Copy)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;hint.Visibility=Visibility.Visible;}
  target.PreviewDragEnter+=Over;target.PreviewDragOver+=Over;target.PreviewDragLeave+=(_,_)=>hint.Visibility=Visibility.Collapsed;
  target.PreviewDrop+=async(_,e)=>{hint.Visibility=Visibility.Collapsed;if(!OffersAttachment(e.Data))return;e.Handled=true;var data=e.Data;Activate();await Run(()=>attach(data));(focus??prompt)?.Focus();};
  return hint;
 }

}
