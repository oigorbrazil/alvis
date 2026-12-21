using COMException=System.Runtime.InteropServices.COMException;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path=System.IO.Path;

namespace Alvis.Native;
// The profile sits at the foot of the side list. Its photo is a small copy kept on this computer.
public partial class MainWindow
{
 string profilePhotos=Path.Combine(AppFolder.Home,"profile-photos");
 readonly ContentControl profileFooter=new(){Focusable=false};
 Button? profileButton;
 string PhotoPath(string identity)=>Path.Combine(profilePhotos,identity+".png");
 JsonNode? CurrentProfile()=>Rows(catalog,"workspaces").FirstOrDefault(w=>S(w,"id")==workspace);
 UIElement ProfileFooter()
 {
  if(profileFooter.Parent is Border previous)previous.Child=null;
  PaintProfile();
  // Runs to both edges of the list, so the line meets the column border.
  return new Border{Child=profileFooter,BorderBrush=Tone("Edge"),BorderThickness=new Thickness(0,1,0,0),Margin=new Thickness(-12,0,-12,0),Padding=new Thickness(8,6,8,6)};
 }
 void PaintProfile()
 {
  var current=CurrentProfile();int agents=Rows(catalog,"bots").Count();
  var line=new Grid();foreach(var width in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto})line.ColumnDefinitions.Add(new ColumnDefinition{Width=width});
  line.Children.Add(ProfileFace(current,22));
  var text=new TextBlock{FontSize=13,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(8,0,8,0)};
  text.Inlines.Add(new System.Windows.Documents.Run(S(current,"name")){FontWeight=FontWeights.SemiBold});text.Inlines.Add(new System.Windows.Documents.Run($" · {agents} {(agents==1?"agente":"agentes")}"){Foreground=Tone("Muted"),FontSize=12.5});
  Grid.SetColumn(text,1);line.Children.Add(text);var arrow=Symbol("chevron-down",14);Grid.SetColumn(arrow,2);line.Children.Add(arrow);
  var button=profileButton=Plain(line,"Perfil · "+S(current,"name"),()=>Task.CompletedTask);button.Padding=new Thickness(8,6,8,6);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.ToolTip="Trocar de perfil e editar a foto";
  button.Click+=(_,_)=>{var menu=ProfileMenu();menu.PlacementTarget=button;menu.Placement=PlacementMode.Top;menu.VerticalOffset=-4;menu.MinWidth=button.ActualWidth;menu.IsOpen=true;};
  profileFooter.Content=button;
 }
 ContextMenu ProfileMenu()
 {
  var menu=new ContextMenu();var current=CurrentProfile();
  void Add(object title,string name,Func<Task> action,bool selected=false){var item=new MenuItem{Header=title,IsChecked=selected};AutomationProperties.SetName(item,name);item.Click+=async(_,_)=>await Run(action);menu.Items.Add(item);}
  foreach(var profile in Rows(catalog,"workspaces")){
   var name=OneLine(Label(S(profile,"name"),13));name.Margin=new Thickness(9,0,0,0);name.MaxWidth=220;
   Add(Across(ProfileFace(profile,22),name),S(profile,"name"),()=>S(profile,"id")==workspace?Task.CompletedTask:SelectProfile(S(profile,"id")),S(profile,"id")==workspace);
  }
  menu.Items.Add(new Separator());
  bool photo=File.Exists(PhotoPath(workspace));
  Add(photo?"Trocar foto":"Adicionar foto",photo?"Trocar foto":"Adicionar foto",ChoosePhoto);
  if(photo)Add("Remover foto","Remover foto",()=>{File.Delete(PhotoPath(workspace));PaintProfile();return Task.CompletedTask;});
  Add("Renomear perfil","Renomear perfil",()=>Form("Renomear perfil",[new("name","Nome",S(current,"name"),Hint:"Aparece no seletor de perfis e no Dashboard.")],async v=>{await Workspace("rename-workspace",v);if(LeaveAgentSettings()){RememberComposer();await Agents();}}));
  Add("Excluir perfil","Excluir perfil",DeleteProfile);
  if(Rows(catalog,"workspaces").Count()<2&&menu.Items[^1] is MenuItem only){only.IsEnabled=false;only.ToolTip="Crie outro perfil antes de excluir este.";ToolTipService.SetShowOnDisabled(only,true);}
  menu.Items.Add(new Separator());
  Add("Novo perfil","Novo perfil",()=>Form("Novo perfil",[new("name","Nome",Hint:"Por exemplo, Trabalho ou Pessoal.")],async v=>{var result=await Workspace("add-workspace",v);await SelectProfile(S(result,"id"));},note:"Cada perfil tem seus próprios projetos, agentes e conversas. A conta e a cota dos provedores são as mesmas."));
  return menu;
 }
 async Task SelectProfile(string identity)
 {
  if(!LeaveAgentSettings())return;RememberComposer();workspace=identity;
  if(!args.Contains("--smoke")){Directory.CreateDirectory(Path.GetDirectoryName(preferences)!);await File.WriteAllTextAsync(preferences,new JsonObject{["workspace"]=workspace}.ToJsonString());}
  await Agents();
 }
 Task ChoosePhoto()
 {
  var picker=new OpenFileDialog{Title="Escolher foto do perfil",Filter="Imagens|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.heic;*.tif;*.tiff"};
  if(picker.ShowDialog(this)==true)SavePhoto(picker.FileName);return Task.CompletedTask;
 }
 void SavePhoto(string source)
 {
  byte[] picture;
  try{picture=SquarePhoto(source);}
  catch(Exception e)when(e is NotSupportedException or FileFormatException or ArgumentException or OverflowException or COMException or InvalidOperationException){throw new IOException("Não foi possível ler esta imagem. Escolha um arquivo PNG ou JPG.",e);}
  Directory.CreateDirectory(profilePhotos);var target=PhotoPath(workspace);File.WriteAllBytes(target+".new",picture);File.Move(target+".new",target,true);PaintProfile();
 }
 // Centre square, upright and reduced: enough for every size on screen, and the original stays untouched.
 static byte[] SquarePhoto(string source)
 {
  using var file=File.OpenRead(source);var frame=BitmapDecoder.Create(file,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
  int side=Math.Min(frame.PixelWidth,frame.PixelHeight);double turn=0;
  try{turn=(frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") is ushort way?way switch{3=>180,6=>90,8=>270,_=>0}:0;}catch(Exception e)when(e is NotSupportedException or COMException or InvalidOperationException){}
  var square=new CroppedBitmap(frame,new Int32Rect((frame.PixelWidth-side)/2,(frame.PixelHeight-side)/2,side,side));
  double scale=Math.Min(1,256d/side);var picture=new TransformedBitmap(square,new TransformGroup{Children={new ScaleTransform(scale,scale),new RotateTransform(turn)}});
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(picture));using var output=new MemoryStream();encoder.Save(output);return output.ToArray();
 }
 static BitmapSource? ReadPhoto(string path)
 {
  if(!File.Exists(path))return null;
  try{using var file=File.OpenRead(path);return BitmapFrame.Create(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);}
  catch(Exception e)when(e is IOException or UnauthorizedAccessException or NotSupportedException or COMException){return null;}
 }
 FrameworkElement ProfileFace(JsonNode? profile,double size)
 {
  var photo=ReadPhoto(PhotoPath(S(profile,"id")));
  if(photo is not null){var brush=new ImageBrush(photo){Stretch=Stretch.UniformToFill};RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);return new Ellipse{Width=size,Height=size,Fill=brush,VerticalAlignment=VerticalAlignment.Center};}
  var name=S(profile,"name").Trim();var letter=Label(name==""?"?":System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant(),size*.46,true);letter.HorizontalAlignment=HorizontalAlignment.Center;letter.Foreground=Tone("Surface");
  return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size/2),Background=Tone("Muted"),Child=letter,VerticalAlignment=VerticalAlignment.Center};
 }
}
