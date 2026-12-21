using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Alvis.Native;

// A local editor for the notebook's Markdown. Never load a document as XAML or import active clipboard objects.
internal sealed class NotebookEditor : RichTextBox
{
    readonly Brush accent,muted,rule;
    readonly Dictionary<Block,(string raw,string formatted)> originals=new();
    static readonly FontFamily taskFont=new("Segoe Fluent Icons, Segoe MDL2 Assets");
    string? unchanged;
    internal bool Source {get;private set;}
    static readonly Regex inline = new(@"(\*\*[^*\n]+\*\*|(?<!\*)\*[^*\n]+\*(?!\*)|<u>.+?</u>|~~[^~\n]+~~)",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(150));
    static readonly Regex separator = new(@"^\|(?: *:?-{3,}:? *\|){1,24}$");
    static readonly Regex marker = new("^(?:\uEA3A |\uE930 |• |\\d+\\. )");
    const double NormalSize=15,TitleSize=24,HeadingSize=19,SubheadingSize=16,LineSpacing=23;

    internal NotebookEditor(FontFamily font,Brush ink,Brush muted,Brush rule,Brush accent)
    {
        this.accent=accent;this.muted=muted;this.rule=rule;
        Background=Brushes.Transparent;BorderThickness=Padding=Margin=new Thickness(0);
        Foreground=ink;CaretBrush=SelectionBrush=accent;
        FontFamily=font;
        FontSize=NormalSize;VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        AcceptsReturn=true;AllowDrop=false;IsDocumentEnabled=true;
        AutomationProperties.SetName(this,"Texto da nota");
        DataObject.AddCopyingHandler(this,(_,e)=>{
            var selected=Selection.Text;
            if(!Source&&selected.IndexOfAny(['\uEA3A','\uE930'])>=0)
            {
                e.DataObject.SetData(DataFormats.UnicodeText,CheckText(selected));
                e.DataObject.SetData(DataFormats.Text,CheckText(selected));
            }
        });
        DataObject.AddPastingHandler(this,(_,e)=>{
            if(!e.DataObject.GetDataPresent(DataFormats.UnicodeText))e.CancelCommand();
            else e.FormatToApply=DataFormats.UnicodeText;
        });
        CommandBindings.Add(new(EditingCommands.ToggleBullets,(_,_)=>Prefix("- ")));
        CommandBindings.Add(new(EditingCommands.ToggleNumbering,(_,_)=>Prefix("1. ")));
        TextChanged+=(_,_)=>unchanged=null;
        PreviewKeyDown+=Keys;
        PreviewMouseLeftButtonDown+=(_,e)=>{
            var hit=GetPositionFromPoint(e.GetPosition(this),false);
            if(Source||IsReadOnly||hit?.Paragraph is not {} p)return;
            var text=Plain(p);
            if((text.StartsWith("\uEA3A ")||text.StartsWith("\uE930 "))&&new TextRange(p.ContentStart,hit).Text.Length<2){
                e.Handled=true;Focus();CaretPosition=p.ContentStart;Prefix("- [ ] ");
            }
        };
    }
    static string Plain(Paragraph p)=>new TextRange(p.ContentStart,p.ContentEnd).Text;
    static Paragraph Line()=>new(){Margin=new Thickness(0),LineHeight=LineSpacing};
    static void SetLevel(Paragraph p,int level)
    {
        p.FontSize=level switch{1=>TitleSize,2=>HeadingSize,3=>SubheadingSize,_=>NormalSize};
        p.LineHeight=level switch{1=>33,2=>28,3=>25,_=>LineSpacing};
        p.FontWeight=level==0?FontWeights.Normal:FontWeights.SemiBold;
    }
    static int Level(Paragraph p)=>p.FontSize switch{TitleSize=>1,HeadingSize=>2,SubheadingSize=>3,_=>0};
    void TaskGlyph(Paragraph p)
    {
        var prefix=Plain(p);
        if(!prefix.StartsWith("\uEA3A ")&&!prefix.StartsWith("\uE930 "))return;
        var glyph=new TextRange(After(p,0),After(p,1));
        glyph.ApplyPropertyValue(TextElement.FontFamilyProperty,taskFont);
        glyph.ApplyPropertyValue(TextElement.ForegroundProperty,prefix[0]=='\uE930'?accent:muted);
    }
    void FormatLine(Paragraph p,string line)
    {
        var heading=Regex.Match(line,@"^(#{1,3}) ");
        if(heading.Success){SetLevel(p,heading.Length-1);line=line[heading.Length..];}
        else if(line.StartsWith("- [ ] "))line="\uEA3A "+line[6..];
        else if(line.StartsWith("- [x] ")||line.StartsWith("- [X] "))line="\uE930 "+line[6..];
        else if(line.StartsWith("- "))line="• "+line[2..];
        int index=0;
        foreach(Match m in inline.Matches(line)){
            if(m.Index>index)p.Inlines.Add(new Run(line[index..m.Index]));
            var token=m.Value;
            if(token.StartsWith("**"))p.Inlines.Add(new Bold(new Run(token[2..^2])));
            else if(token.StartsWith("<u>"))p.Inlines.Add(new Underline(new Run(token[3..^4])));
            else if(token.StartsWith("~~"))p.Inlines.Add(new Run(token[2..^2]){TextDecorations=TextDecorations.Strikethrough});
            else p.Inlines.Add(new Italic(new Run(token[1..^1])));
            index=m.Index+m.Length;
        }
        if(index<line.Length)p.Inlines.Add(new Run(line[index..]));
        if(line.StartsWith("\uEA3A ")||line.StartsWith("\uE930 "))TaskGlyph(p);
    }
    static string CheckText(string value)=>value.Replace("\uEA3A","- [ ]").Replace("\uE930","- [x]");
    static string WriteLine(Paragraph p)
    {
        var text=new StringBuilder();
        void Collect(Inline item,bool underline=false,bool strike=false){
            underline|=item.TextDecorations?.Any(d=>d.Location==TextDecorationLocation.Underline)==true;
            strike|=item.TextDecorations?.Any(d=>d.Location==TextDecorationLocation.Strikethrough)==true;
            if(item is Span span){foreach(var child in span.Inlines)Collect(child,underline,strike);return;}
            if(item is LineBreak){text.Append('\n');return;}
            if(item is not Run run||run.Text=="")return;
            var s=run.Text;
            // A selection can include the task icon. Never put its private-use glyph in a file.
            if(s.StartsWith('\uEA3A')||s.StartsWith('\uE930')){
                text.Append(CheckText(s[..1]));s=s[1..];
                if(s=="")return;
            }
            if(run.FontWeight==FontWeights.Bold)s="**"+s+"**";
            if(run.FontStyle==FontStyles.Italic)s="*"+s+"*";
            if(underline)s="<u>"+s+"</u>";
            if(strike)s="~~"+s+"~~";
            text.Append(s);
        }
        foreach(var item in p.Inlines)Collect(item);
        var value=CheckText(text.ToString());
        if(Level(p)>0)return new string('#',Level(p))+" "+value;
        if(value.StartsWith("• "))return "- "+value[2..];
        return value;
    }

    static string TableText(Table table)
    {
        var lines=new List<string>();
        foreach(var row in table.RowGroups[0].Rows){
            var cells=row.Cells.Select(c=>string.Join("<br>",c.Blocks.OfType<Paragraph>().Select(WriteLine))
                .Replace("|",@"\|").Replace("\n","<br>"));
            lines.Add("| "+string.Join(" | ",cells)+" |");
            if(lines.Count==1)lines.Add("|"+string.Concat(Enumerable.Repeat(" --- |",row.Cells.Count)));
        }
        return string.Join("\n",lines);
    }
    string Serialize(Block block)
    {
        string value=block switch{
            Paragraph p=>Source?Plain(p):WriteLine(p),
            Table table=>TableText(table),
            _=>new TextRange(block.ContentStart,block.ContentEnd).Text.TrimEnd('\r','\n')
        };
        // Keep untouched Markdown verbatim, including alignment markers and spacing in tables.
        return originals.TryGetValue(block,out var saved)&&value==saved.formatted?saved.raw:value;
    }
    internal string Text
    {
        get=>unchanged??=string.Join("\n",Document.Blocks.Select(Serialize)).Replace("\r\n","\n");
        set=>LoadText(value,false);
    }
    internal void LoadText(string value,bool source)
    {
        originals.Clear();
        var doc=new FlowDocument{PagePadding=new Thickness(0),FontFamily=source?NativeTheme.Code:FontFamily,
            FontSize=source?14:NormalSize,LineHeight=LineSpacing,Foreground=Foreground};
        var lines=value.Replace("\r\n","\n").Split('\n');
        bool code=false;
        for(int i=0;i<lines.Length;i++){
            var line=lines[i];
            if(!source&&!code&&i+1<lines.Length&&line.StartsWith('|')&&line.EndsWith('|')&&line.Length>=2&&separator.IsMatch(lines[i+1])){
                var data=new List<string[]>();
                int columns=lines[i+1].Count(c=>c=='|')-1;
                for(int j=i;j<lines.Length;j++){
                    if(j==i+1)continue;
                    var row=lines[j];
                    if(row.Length<2||!row.StartsWith('|')||!row.EndsWith('|'))break;
                    var cells=Regex.Split(row[1..^1],@"(?<!\\)\|");
                    if(cells.Length!=columns)break;
                    data.Add(cells.Select(x=>x.Trim().Replace(@"\|","|")).ToArray());
                }
                if(data.Count>0){
                    var table=MakeTable(data);doc.Blocks.Add(table);
                    originals[table]=(string.Join("\n",lines,i,data.Count+1),TableText(table));
                    i+=data.Count;continue;
                }
            }
            var p=Line();
            if(source||code||line.StartsWith("```"))p.Inlines.Add(new Run(line));
            else FormatLine(p,line);
            if(line.StartsWith("```"))code=!code;
            doc.Blocks.Add(p);
            if(!source&&line.Length>0){
                string formatted=WriteLine(p);
                if(line!=formatted)originals[p]=(line,formatted);
            }
        }
        Source=source;
        IsUndoEnabled=false;Document=doc;IsUndoEnabled=true;
        CaretPosition=doc.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        ScrollToHome();unchanged=value;
    }
    static TextPointer After(Paragraph p,int n)
    {
        var t=p.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        while(n-->0&&t.GetNextInsertionPosition(LogicalDirection.Forward) is {} next&&next.Paragraph==p)t=next;
        return t;
    }
    internal void Prefix(string prefix)
    {
        if(IsReadOnly||Source||CaretPosition.Paragraph is not {} p)return;
        Focus();
        var old=marker.Match(Plain(p)).Value;
        var add=prefix switch{"- [ ] "=>old=="\uEA3A "?"\uE930 ":"\uEA3A ","- "=>"• ","1. "=>"1. ",_=>""};
        if(old==add)add="";
        int level=prefix.Count(c=>c=='#');
        BeginChange();
        try{
            SetLevel(p,level==Level(p)?0:level);
            if(old!=""||add!=""){
                var range=new TextRange(After(p,0),After(p,old.Length));
                range.Text=add;
                if(add!=""&&prefix=="- [ ] ")TaskGlyph(p);
                CaretPosition=After(p,add.Length);
            }
        }finally{EndChange();}
    }
    internal void Format(RoutedUICommand command)
    {
        if(IsReadOnly||Source)return;
        Focus();
        if(command.CanExecute(null,this))command.Execute(null,this);
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(IsReadOnly||Source||CaretPosition.Paragraph is not {} p)return;
        if(e.Key==Key.Tab&&p.Parent is TableCell c){
            var row=(TableRow)c.Parent;var rows=((TableRowGroup)row.Parent).Rows;
            int step=Keyboard.Modifiers==ModifierKeys.Shift?-1:1;
            int target=rows.IndexOf(row)*row.Cells.Count+row.Cells.IndexOf(c)+step;
            if(target>=0&&target<rows.Count*row.Cells.Count){
                CaretPosition=rows[target/row.Cells.Count].Cells[target%row.Cells.Count].ContentStart.GetInsertionPosition(LogicalDirection.Forward);
                e.Handled=true;
            }else if(step>0&&rows.Count<100){TableAction("row");e.Handled=true;}
            return;
        }
        if(e.Key!=Key.Enter||Keyboard.Modifiers!=ModifierKeys.None||!Selection.IsEmpty)return;
        var text=Plain(p);
        var mark=marker.Match(text).Value;
        if(mark==""&&Level(p)==0)return;
        e.Handled=true;
        if(mark!=""&&mark==text){Prefix("");return;}
        BeginChange();
        try{
            var next=CaretPosition.InsertParagraphBreak();
            if(next.Paragraph is {} line)SetLevel(line,0);
            if(mark=="\uE930 ")mark="\uEA3A ";
            if(mark.EndsWith(". ")&&int.TryParse(mark[..^2],out var number))mark=$"{number+1}. ";
            CaretPosition=next;
            if(mark!=""){Selection.Text=mark;CaretPosition=Selection.End;if(CaretPosition.Paragraph is {} item)TaskGlyph(item);}
        }finally{EndChange();}
    }

    TableCell Cell(string value)
    {
        var cell=new TableCell{BorderBrush=rule,
            BorderThickness=new Thickness(1),Padding=new Thickness(8,4,8,4)};
        foreach(var part in value.Split("<br>")){var p=Line();FormatLine(p,part);cell.Blocks.Add(p);}
        return cell;
    }
    Table MakeTable(IEnumerable<string[]> data)
    {
        var table=new Table{CellSpacing=0,Margin=new Thickness(0,6,0,8)};
        var group=new TableRowGroup();table.RowGroups.Add(group);
        foreach(var values in data){
            var row=new TableRow();
            foreach(var value in values)row.Cells.Add(Cell(value));
            group.Rows.Add(row);
        }
        return table;
    }
    internal bool InTable=>CaretPosition.Paragraph?.Parent is TableCell;
    internal void TableAction(string action)
    {
        if(IsReadOnly||Source||CaretPosition.Paragraph is not {} p)return;
        Focus();
        BeginChange();
        try{
            if(p.Parent is not TableCell cell){
                var table=MakeTable([["",""],["",""]]);
                if(Plain(p)==""&&p.Parent==Document)Document.Blocks.InsertBefore(p,table);
                else if(p.Parent==Document){Document.Blocks.InsertAfter(p,table);if(table.NextBlock==null)Document.Blocks.Add(Line());}
                else return;
                CaretPosition=table.ContentStart.GetInsertionPosition(LogicalDirection.Forward);return;
            }
            var row=(TableRow)cell.Parent;var group=(TableRowGroup)row.Parent;
            var grid=(Table)group.Parent;
            int x=row.Cells.IndexOf(cell),y=group.Rows.IndexOf(row);
            if(action=="remove"||action=="del-row"&&group.Rows.Count==1||action=="del-col"&&row.Cells.Count==1){
                if(grid.NextBlock==null)Document.Blocks.Add(Line());
                CaretPosition=grid.NextBlock!.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
                Document.Blocks.Remove(grid);return;
            }
            if(action=="row"&&group.Rows.Count<100){
                var added=new TableRow();
                for(int i=0;i<row.Cells.Count;i++)added.Cells.Add(Cell(""));
                group.Rows.Insert(++y,added);x=0;
            }else if(action=="col"&&row.Cells.Count<24){
                x++;foreach(var r in group.Rows)r.Cells.Insert(x,Cell(""));
            }else if(action=="del-row"){group.Rows.Remove(row);y=Math.Min(y,group.Rows.Count-1);}
            else if(action=="del-col"){foreach(var r in group.Rows)r.Cells.RemoveAt(x);x=Math.Min(x,row.Cells.Count-1);}
            CaretPosition=group.Rows[y].Cells[x].ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        }finally{EndChange();}
    }
}
