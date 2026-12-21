using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

/// <summary>The Markdown that the agents write: headings, lists, tables, code and links.</summary>
static partial class Markdown
{
    [GeneratedRegex(@"(\[[^\]]+\]\((?:<[^>]+>|[^)]+)\)|\*\*[^*]+\*\*|`[^`]+`)")] private static partial Regex Marks();
    [GeneratedRegex(@"^\[([^\]]+)\]\((?:<([^>]+)>|([^)]+))\)$")] private static partial Regex Link();
    [GeneratedRegex(@"^\s*\|?\s*:?-{3,}:?\s*(\||$)")] private static partial Regex Rule();
    [GeneratedRegex(@"^(#{1,4})\s+(.*)$")] private static partial Regex Heading();
    [GeneratedRegex(@"^(\s*)(?:[-*+]|(\d+)[.)])\s+(?:\[([ xX])\]\s+)?(.*)$")] private static partial Regex Item();

    internal static Control Render(string source, Action<string> open)
    {
        var page = new StackPanel { Spacing = 8 };
        var lines = source.Replace("\r\n", "\n").Split('\n');
        for (int at = 0; at < lines.Length; at++)
        {
            var line = lines[at];
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.TrimStart().StartsWith("```"))
            {
                var code = new List<string>();
                while (++at < lines.Length && !lines[at].TrimStart().StartsWith("```")) code.Add(lines[at]);
                page.Children.Add(CodeBlock(string.Join("\n", code), line.Trim().Trim('`').Trim()));
            }
            else if (line.Contains('|') && at + 1 < lines.Length && lines[at + 1].Contains('|') && Rule().IsMatch(lines[at + 1]))
            {
                var rows = new List<string[]> { Cells(line) };
                for (at++; at + 1 < lines.Length && lines[at + 1].Contains('|'); at++) rows.Add(Cells(lines[at + 1]));
                page.Children.Add(Table(rows));
            }
            else if (Heading().Match(line) is { Success: true } title)
                page.Children.Add(Words(title.Groups[2].Value, open, title.Groups[1].Length switch { 1 => 22, 2 => 18, 3 => 16, _ => 14.5 }, true));
            else if (Item().Match(line) is { Success: true } item)
            {
                var mark = item.Groups[3].Success ? item.Groups[3].Value == " " ? "☐" : "☑" : item.Groups[2].Success ? item.Groups[2].Value + "." : "•";
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("24,*"), Margin = new Thickness(Math.Min(4, item.Groups[1].Length / 2) * 18, -3, 0, 0) };
                var sign = Text(mark, 14, "Muted");
                sign.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
                var words = Words(item.Groups[4].Value, open);
                Grid.SetColumn(words, 1);
                row.Children.Add(sign);
                row.Children.Add(words);
                page.Children.Add(row);
            }
            else
            {
                var text = line;
                while (at + 1 < lines.Length && lines[at + 1].Trim() != "" && !Starts(lines[at + 1])) text += "\n" + lines[++at];
                page.Children.Add(Words(text, open));
            }
        }
        return page;
    }

    static bool Starts(string line) => line.TrimStart().StartsWith("```") || line.Contains('|') || Heading().IsMatch(line) || Item().IsMatch(line);
    static string[] Cells(string line) => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray();

    static SelectableTextBlock Words(string text, Action<string> open, double size = 14, bool strong = false)
    {
        var block = new SelectableTextBlock { FontSize = size, LineHeight = Math.Round(size * 1.5), TextWrapping = TextWrapping.Wrap, Foreground = Tone("Ink"), FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal, SelectionBrush = Tone("Selection") };
        // A link is a run of the same line, so it wraps and can be selected. The place of the click says which one it is.
        var links = new List<(int From, int To, string Target)>();
        int at = 0;
        void Add(string words, Action<Run>? look = null)
        {
            var run = new Run(words);
            look?.Invoke(run);
            block.Inlines!.Add(run);
            at += words.Length;
        }
        foreach (var part in Marks().Split(text))
        {
            if (part == "") continue;
            if (Link().Match(part) is { Success: true } link)
            {
                links.Add((at, at + link.Groups[1].Length, link.Groups[2].Success ? link.Groups[2].Value : link.Groups[3].Value));
                Add(link.Groups[1].Value, run => run.TextDecorations = TextDecorations.Underline);
            }
            else if (part.StartsWith("**") && part.EndsWith("**") && part.Length > 4) Add(part[2..^2], run => run.FontWeight = FontWeight.SemiBold);
            else if (part.StartsWith('`') && part.EndsWith('`') && part.Length > 2) Add(part[1..^1], run => { run.FontFamily = Code; run.FontSize = size - 1; });
            else Add(part);
        }
        if (links.Count == 0) return block;
        string Under(PointerEventArgs e)
        {
            var hit = block.TextLayout.HitTestPoint(e.GetPosition(block));
            return hit.IsInside ? links.FirstOrDefault(one => hit.TextPosition >= one.From && hit.TextPosition < one.To).Target ?? "" : "";
        }
        block.PointerMoved += (_, e) =>
        {
            var target = Under(e);
            block.Cursor = new Cursor(target != "" ? StandardCursorType.Hand : StandardCursorType.Ibeam);
            ToolTip.SetTip(block, target != "" ? target : null);
        };
        block.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && string.IsNullOrEmpty(block.SelectedText) && Under(e) is { Length: > 0 } target) open(target);
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        return block;
    }

    static Control CodeBlock(string code, string language)
    {
        var words = new SelectableTextBlock { Text = code, FontFamily = Code, FontSize = 12.5, LineHeight = 19, Foreground = Tone("Ink"), SelectionBrush = Tone("Selection") };
        Button copy = null!;
        copy = Press("Copiar", async () => { if (TopLevel.GetTopLevel(copy)?.Clipboard is { } clipboard) await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, code); }, "");
        copy.Padding = new Thickness(7, 2);
        return Card(Down(6, Line(Text(language == "" ? "Código" : language, 12, "Muted"), copy), new ScrollViewer { Content = words, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }), "Pane", 12, 10);
    }

    internal static Control Table(List<string[]> rows)
    {
        int width = rows.Max(row => row.Length);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("Auto", width))), RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", rows.Count))) };
        for (int y = 0; y < rows.Count; y++)
            for (int x = 0; x < width; x++)
            {
                var words = new SelectableTextBlock { Text = x < rows[y].Length ? rows[y][x].Replace("**", "").Replace("`", "") : "", FontSize = 13, MaxWidth = 320, TextWrapping = TextWrapping.Wrap, Foreground = Tone("Ink"), FontWeight = y == 0 ? FontWeight.SemiBold : FontWeight.Normal, SelectionBrush = Tone("Selection") };
                var cell = new Border { Child = words, Padding = new Thickness(10, 6), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(0, 0, 0, y == rows.Count - 1 ? 0 : 1) };
                Grid.SetRow(cell, y);
                Grid.SetColumn(cell, x);
                grid.Children.Add(cell);
            }
        var card = Card(new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }, "Surface", 0, 10);
        card.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        return card;
    }
}
