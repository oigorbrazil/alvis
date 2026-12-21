using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Diagnostics;
using System.IO;

namespace Alvis.Native;
internal static class MarkdownView
{
 static readonly Regex ListLine=new(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$");
 static int Indent(Match line)=>line.Groups[1].Value.Replace("\t","    ").Length;
 static List NewList(Match line,bool top)
 {
  bool numbered=char.IsDigit(line.Groups[2].Value[0]);
  var list=new List{MarkerStyle=numbered?TextMarkerStyle.Decimal:top?TextMarkerStyle.Disc:TextMarkerStyle.Circle,MarkerOffset=8,Padding=new Thickness(top?20:18,0,0,0),Margin=top?new Thickness(0,0,0,12):new Thickness(0,4,0,0)};
  if(numbered&&int.TryParse(line.Groups[2].Value.TrimEnd('.',')'),out var first)&&first>1)list.StartIndex=first;
  return list;
 }
 internal static FrameworkElement Render(string source,bool chat=false)
 {
  var document=new FlowDocument{PagePadding=new Thickness(0),FontSize=chat?14:14.5,LineHeight=chat?22:22,FontFamily=Application.Current.MainWindow?.FontFamily??new FontFamily("Segoe UI")};
  if(chat)document.SetResourceReference(FlowDocument.FontFamilyProperty,"ChatFont");
  bool code=false;
  // Links, bold and code inside a line of text.
  void Fill(Paragraph paragraph,string text)
  {
   foreach(var part in Regex.Split(text,@"(\[[^\]]+\]\((?:<[^>]+>|[^)]+)\)|\*\*[^*]+\*\*|`[^`]+`)")) {
    var link=Regex.Match(part,@"^\[([^\]]+)\]\((?:<([^>]+)>|([^)]+))\)$");
    if(link.Success){var target=link.Groups[2].Success?link.Groups[2].Value:link.Groups[3].Value;var hyperlink=new Hyperlink(new Run(link.Groups[1].Value)){Foreground=(Brush)Application.Current.Resources["Link"],ToolTip=target};hyperlink.Click+=(_,_)=>OpenLink(target);paragraph.Inlines.Add(hyperlink);}
    else if(part.StartsWith("**")&&part.EndsWith("**")&&part.Length>4)paragraph.Inlines.Add(new Bold(new Run(part[2..^2])));
    else if(part.StartsWith('`')&&part.EndsWith('`')&&part.Length>2)paragraph.Inlines.Add(new Run(part[1..^1]){FontFamily=NativeTheme.Code});
    else paragraph.Inlines.Add(part);
   }
  }
  var lines=source.Replace("\r\n","\n").Split('\n');
  for(var lineIndex=0;lineIndex<lines.Length;lineIndex++) {
   var line=lines[lineIndex];
   if(line.StartsWith("```")){
    var language=line[3..].Trim();var codeLines=new List<string>();while(++lineIndex<lines.Length&&!lines[lineIndex].StartsWith("```"))codeLines.Add(lines[lineIndex]);
    var codeText=string.Join("\n",codeLines);var codeTools=new DockPanel{LastChildFill=true};
    var copy=new Button{Content="Copiar código",FontSize=11,Padding=new Thickness(8,4,8,4),HorizontalAlignment=HorizontalAlignment.Right};copy.SetValue(TextBlock.LineHeightProperty,double.NaN);copy.Margin=new Thickness(0);System.Windows.Automation.AutomationProperties.SetName(copy,"Copiar código");copy.Click+=(_,_)=>{Clipboard.SetText(codeText);copy.Content="Copiado";};DockPanel.SetDock(copy,Dock.Right);codeTools.Children.Add(copy);
    var codeLabel=new TextBlock{Text=language==""?"Código":language,FontSize=11,VerticalAlignment=VerticalAlignment.Center};codeLabel.SetResourceReference(TextBlock.ForegroundProperty,"Muted");codeTools.Children.Add(codeLabel);
    var codeParagraph=new Paragraph(new Run(string.Join("\n",codeLines))){FontFamily=NativeTheme.Code,FontSize=13,LineHeight=21,Margin=new Thickness(0)};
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
   // As in Claude: a list keeps its marks in a margin of their own, and a list inside an item steps in.
   var item=ListLine.Match(line);
   if(!code&&item.Success){
    var levels=new List<(int Indent,List List)>{(Indent(item),NewList(item,true))};
    for(;;lineIndex++){
     var now=ListLine.Match(lines[lineIndex]);int indent=Indent(now);
     while(levels.Count>1&&indent<levels[^1].Indent)levels.RemoveAt(levels.Count-1);
     if(indent>levels[^1].Indent+1&&levels[^1].List.ListItems.LastListItem is {} parent){var inner=NewList(now,false);parent.Blocks.Add(inner);levels.Add((indent,inner));}
     var entry=new Paragraph{Margin=new Thickness(0,0,0,4)};Fill(entry,now.Groups[3].Value);levels[^1].List.ListItems.Add(new ListItem(entry));
     if(lineIndex+1>=lines.Length||!ListLine.IsMatch(lines[lineIndex+1]))break;
    }
    document.Blocks.Add(levels[0].List);continue;
   }
   if(!code&&Regex.IsMatch(line,@"^\s*(-{3,}|\*{3,}|_{3,})\s*$")){
    var rule=new Border{Height=1,Margin=new Thickness(0,6,0,14)};rule.SetResourceReference(Border.BackgroundProperty,"Edge");document.Blocks.Add(new BlockUIContainer(rule));continue;
   }
   var quote=Regex.Match(line,@"^\s*>\s?(.*)$");
   if(!code&&quote.Success){
    var said=new Paragraph{Margin=new Thickness(0,0,0,12),Padding=new Thickness(12,0,0,0),BorderThickness=new Thickness(3,0,0,0)};
    said.SetResourceReference(Block.BorderBrushProperty,"Edge");said.SetResourceReference(TextElement.ForegroundProperty,"Muted");Fill(said,quote.Groups[1].Value);document.Blocks.Add(said);continue;
   }
   var paragraph=new Paragraph{Margin=new Thickness(0,0,0,code?0:chat?12:8)};
   var heading=Regex.Match(line,@"^(#{1,4})\s+(.*)$");
   if(code){paragraph.FontFamily=NativeTheme.Code;paragraph.Inlines.Add(new Run(line));}
   else if(heading.Success){paragraph.FontSize=chat?heading.Groups[1].Length switch{1=>19,2=>17,3=>15.5,_=>14.5}:heading.Groups[1].Length switch{1=>28,2=>22,3=>18,_=>16};paragraph.FontWeight=FontWeights.SemiBold;paragraph.Margin=chat?new Thickness(0,10,0,6):new Thickness(0,16,0,10);Fill(paragraph,heading.Groups[2].Value);}
   else Fill(paragraph,line);
   document.Blocks.Add(paragraph);
  }
  var view=new RichTextBox{Document=document,IsReadOnly=true,IsDocumentEnabled=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),Margin=new Thickness(-5,0,-5,chat?3:18),VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
  Emoji.Dress(document);Emoji.KeepInCopy(view);view.SetResourceReference(Control.ForegroundProperty,"Ink");return view;
 }
 internal static void OpenLink(string target)
 {
  try {
   if(Uri.TryCreate(target,UriKind.Absolute,out var uri)&&uri.Scheme is "https" or "http") {Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});return;}
   var local=target.Replace('/',Path.DirectorySeparatorChar);if(local.Length>3&&local[0]=='\\'&&char.IsLetter(local[1])&&local[2]==':')local=local[1..];
   local=Regex.Replace(local,@":\d+(?::\d+)?$","");
   if(Path.IsPathFullyQualified(local)&&File.Exists(local)) {var start=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};start.ArgumentList.Add("/select,"+Path.GetFullPath(local));Process.Start(start);return;}
   if(Path.IsPathFullyQualified(local)&&Directory.Exists(local)){Process.Start(new ProcessStartInfo(Path.GetFullPath(local)){UseShellExecute=true});return;}
   InApp.Show("Este destino não está disponível. Copie o endereço para consultá-lo.","Abrir referência");
  }catch(Exception e) when(e is IOException or System.ComponentModel.Win32Exception or ArgumentException){InApp.Show("Não foi possível abrir esta referência.","Abrir referência");}
 }
 static void OpenImage(string target)
 {
  try {
   if(Uri.TryCreate(target,UriKind.Absolute,out var web)&&web.Scheme is "https" or "http"){OpenLink(target);return;}
   var path=target.Replace('/',Path.DirectorySeparatorChar);if(path.Length>3&&path[0]=='\\'&&char.IsLetter(path[1])&&path[2]==':')path=path[1..];
   if(!Path.IsPathFullyQualified(path)||!File.Exists(path)){InApp.Show("A imagem não está disponível neste computador.","Imagem");return;}
   var image=new System.Windows.Media.Imaging.BitmapImage();image.BeginInit();image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;image.UriSource=new Uri(Path.GetFullPath(path));image.DecodePixelWidth=1600;image.EndInit();image.Freeze();
   if(Application.Current.MainWindow is MainWindow main)main.ShowPicture(Path.GetFileName(path),image);
  }catch(Exception e) when(e is IOException or NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException){InApp.Show("Não foi possível exibir a imagem.","Imagem");}
 }
}
