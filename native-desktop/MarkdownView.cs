using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Diagnostics;
using System.IO;

namespace OpusAgent.Native;
internal static class MarkdownView
{
 internal static FrameworkElement Render(string source)
 {
  var document=new FlowDocument{PagePadding=new Thickness(0),FontSize=15,LineHeight=25,FontFamily=Application.Current.MainWindow?.FontFamily??new FontFamily("Segoe UI")};
  bool code=false;
  var lines=source.Replace("\r\n","\n").Split('\n');
  for(var lineIndex=0;lineIndex<lines.Length;lineIndex++) {
   var line=lines[lineIndex];
   if(line.StartsWith("```")){
    var language=line[3..].Trim();var codeLines=new List<string>();while(++lineIndex<lines.Length&&!lines[lineIndex].StartsWith("```"))codeLines.Add(lines[lineIndex]);
    var codeText=string.Join("\n",codeLines);var codeTools=new DockPanel{LastChildFill=true};
    var copy=new Button{Content="Copiar código",FontSize=11,Padding=new Thickness(8,4,8,4),HorizontalAlignment=HorizontalAlignment.Right};copy.SetValue(TextBlock.LineHeightProperty,double.NaN);copy.Margin=new Thickness(0);System.Windows.Automation.AutomationProperties.SetName(copy,"Copiar código");copy.Click+=(_,_)=>{Clipboard.SetText(codeText);copy.Content="Copiado";};DockPanel.SetDock(copy,Dock.Right);codeTools.Children.Add(copy);
    var codeLabel=new TextBlock{Text=language==""?"Código":language,FontSize=11,VerticalAlignment=VerticalAlignment.Center};codeLabel.SetResourceReference(TextBlock.ForegroundProperty,"Muted");codeTools.Children.Add(codeLabel);
    var codeParagraph=new Paragraph(new Run(string.Join("\n",codeLines))){FontFamily=new FontFamily("Consolas"),FontSize=13,LineHeight=21,Margin=new Thickness(0)};
    var section=new Section(){Background=(Brush)Application.Current.Resources["Pane"],BorderBrush=(Brush)Application.Current.Resources["Edge"],BorderThickness=new Thickness(1),Padding=new Thickness(13),Margin=new Thickness(0,8,0,16)};section.Blocks.Add(new BlockUIContainer(codeTools){Margin=new Thickness(0,0,0,8)});section.Blocks.Add(codeParagraph);document.Blocks.Add(section);continue;
   }
   if(string.IsNullOrWhiteSpace(line))continue;
   if(!code&&line.Contains('|')&&lineIndex+1<lines.Length&&Regex.IsMatch(lines[lineIndex+1],@"^\s*\|?\s*:?-{3,}:?\s*\|")) {
    var table=new Table{CellSpacing=0,Margin=new Thickness(0,4,0,16)};var group=new TableRowGroup();table.RowGroups.Add(group);
    void AddRow(string text,bool header){var row=new TableRow();foreach(var cell in text.Trim().Trim('|').Split('|')){var paragraph=new Paragraph(new Run(cell.Trim())){Margin=new Thickness(0)};if(header)paragraph.FontWeight=FontWeights.SemiBold;row.Cells.Add(new TableCell(paragraph){Padding=new Thickness(8),BorderThickness=new Thickness(0,0,0,1),BorderBrush=(Brush)Application.Current.Resources["Edge"]});}group.Rows.Add(row);}
    AddRow(line,true);lineIndex++;while(lineIndex+1<lines.Length&&lines[lineIndex+1].Contains('|')&&!string.IsNullOrWhiteSpace(lines[lineIndex+1]))AddRow(lines[++lineIndex],false);document.Blocks.Add(table);continue;
   }
   var image=Regex.Match(line,@"^\s*!\[([^\]]*)\]\((?:<([^>]+)>|([^)]+))\)\s*$");
   if(!code&&image.Success){var target=image.Groups[2].Success?image.Groups[2].Value:image.Groups[3].Value;var imageButton=new Button{Content="Abrir imagem · "+image.Groups[1].Value,ToolTip=target};imageButton.Click+=(_,_)=>OpenImage(target);document.Blocks.Add(new BlockUIContainer(imageButton){Margin=new Thickness(0,4,0,12)});continue;}
   var paragraph=new Paragraph{Margin=new Thickness(0,0,0,code?0:8)};
   var heading=Regex.Match(line,@"^(#{1,4})\s+(.*)$");
   if(code){paragraph.FontFamily=new FontFamily("Consolas");paragraph.Inlines.Add(new Run(line));}
   else if(heading.Success){paragraph.FontSize=heading.Groups[1].Length switch{1=>28,2=>22,3=>18,_=>16};paragraph.FontWeight=FontWeights.SemiBold;paragraph.Margin=new Thickness(0,16,0,10);paragraph.Inlines.Add(heading.Groups[2].Value);}
   else {
    var text=Regex.Replace(line,@"^\s*[-*+]\s+","• ");
    foreach(var part in Regex.Split(text,@"(\[[^\]]+\]\((?:<[^>]+>|[^)]+)\)|\*\*[^*]+\*\*|`[^`]+`)")) {
     var link=Regex.Match(part,@"^\[([^\]]+)\]\((?:<([^>]+)>|([^)]+))\)$");
     if(link.Success){var target=link.Groups[2].Success?link.Groups[2].Value:link.Groups[3].Value;var hyperlink=new Hyperlink(new Run(link.Groups[1].Value)){Foreground=(Brush)Application.Current.Resources["Accent"],ToolTip=target};hyperlink.Click+=(_,_)=>OpenLink(target);paragraph.Inlines.Add(hyperlink);}
     else if(part.StartsWith("**")&&part.EndsWith("**")&&part.Length>4)paragraph.Inlines.Add(new Bold(new Run(part[2..^2])));
     else if(part.StartsWith('`')&&part.EndsWith('`')&&part.Length>2)paragraph.Inlines.Add(new Run(part[1..^1]){FontFamily=new FontFamily("Consolas")});
     else paragraph.Inlines.Add(part);
    }
   }
   document.Blocks.Add(paragraph);
  }
  var view=new RichTextBox{Document=document,IsReadOnly=true,IsDocumentEnabled=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),Margin=new Thickness(-5,0,-5,18),VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
  view.SetResourceReference(Control.ForegroundProperty,"Ink");return view;
 }
 internal static void OpenLink(string target)
 {
  try {
   if(Uri.TryCreate(target,UriKind.Absolute,out var uri)&&uri.Scheme is "https" or "http") {Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});return;}
   var local=target.Replace('/',Path.DirectorySeparatorChar);if(local.Length>3&&local[0]=='\\'&&char.IsLetter(local[1])&&local[2]==':')local=local[1..];
   local=Regex.Replace(local,@":\d+(?::\d+)?$","");
   if(Path.IsPathFullyQualified(local)&&File.Exists(local)) {var start=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};start.ArgumentList.Add("/select,"+Path.GetFullPath(local));Process.Start(start);return;}
   if(Path.IsPathFullyQualified(local)&&Directory.Exists(local)){Process.Start(new ProcessStartInfo(Path.GetFullPath(local)){UseShellExecute=true});return;}
   MessageBox.Show("Este destino não está disponível. Copie o endereço para consultá-lo.","Abrir referência");
  }catch(Exception e) when(e is IOException or System.ComponentModel.Win32Exception or ArgumentException){MessageBox.Show("Não foi possível abrir esta referência.","Abrir referência");}
 }
 static void OpenImage(string target)
 {
  try {
   if(Uri.TryCreate(target,UriKind.Absolute,out var web)&&web.Scheme is "https" or "http"){OpenLink(target);return;}
   var path=target.Replace('/',Path.DirectorySeparatorChar);if(path.Length>3&&path[0]=='\\'&&char.IsLetter(path[1])&&path[2]==':')path=path[1..];
   if(!Path.IsPathFullyQualified(path)||!File.Exists(path)){MessageBox.Show("A imagem não está disponível neste computador.","Imagem");return;}
   var image=new System.Windows.Media.Imaging.BitmapImage();image.BeginInit();image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;image.UriSource=new Uri(Path.GetFullPath(path));image.DecodePixelWidth=1600;image.EndInit();image.Freeze();
   var window=new Window{Owner=Application.Current.MainWindow,Title=Path.GetFileName(path),Width=850,Height=700,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=new ScrollViewer{Content=new Image{Source=image,Stretch=Stretch.Uniform}}};window.Show();
  }catch(Exception e) when(e is IOException or NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException){MessageBox.Show("Não foi possível exibir a imagem.","Imagem");}
 }
}
