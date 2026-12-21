using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Alvis.Mac;

/// <summary>The pieces that every page is made of, and how the answers of the service are read.</summary>
static class Ui
{
    internal static readonly FontFamily Code = new("SF Mono, Menlo, Consolas, monospace");
    static readonly CultureInfo portuguese = CultureInfo.GetCultureInfo("pt-BR");

    internal static string S(JsonNode? node, string key) => node is JsonObject row ? row[key]?.ToString() ?? "" : "";
    internal static bool True(JsonNode? node, string key) => S(node, key) is "true" or "1";
    internal static IEnumerable<JsonNode> Rows(JsonNode? node, string key) => node is JsonObject row && row[key] is JsonArray list ? list.OfType<JsonNode>() : [];
    internal static IBrush Tone(string key) => Look.Tone(key);

    internal static TextBlock Text(string text, double size = 14, string tone = "Ink", bool strong = false, bool wrap = false) => new()
    {
        Text = text, FontSize = size, Foreground = Tone(tone), FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    internal static Control Icon(string name, double size = 18, IBrush? ink = null) => new Viewbox
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Child = new Canvas
        {
            Width = 24, Height = 24,
            Children = { new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(Icons.Paths[name]), Stroke = ink ?? Tone("Muted"), StrokeThickness = Icons.Stroke(size), StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round } }
        }
    };

    internal static StackPanel Across(double gap, params Control[] parts) => Fill(new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, VerticalAlignment = VerticalAlignment.Center }, parts);
    internal static StackPanel Down(double gap, params Control[] parts) => Fill(new StackPanel { Spacing = gap }, parts);
    static StackPanel Fill(StackPanel panel, Control[] parts) { panel.Children.AddRange(parts); return panel; }

    /// <summary>What is fixed on the right, and the rest of the line before it.</summary>
    internal static DockPanel Line(Control rest, params Control[] right)
    {
        var line = new DockPanel();
        foreach (var part in right.Reverse()) { DockPanel.SetDock(part, Dock.Right); line.Children.Add(part); }
        line.Children.Add(rest);
        return line;
    }

    internal static Border Card(Control child, string tone = "Surface", double padding = 16, double radius = 12) => new()
    {
        Child = child, Background = Tone(tone), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius), Padding = new Thickness(padding)
    };

    internal static Button Press(Control content, string name, Action action, string look = "")
    {
        var button = new Button { Content = content };
        if (look != "") button.Classes.Add(look);
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        return button;
    }
    internal static Button Press(string text, Action action, string look = "soft")
    {
        var words = Text(text, 13.5, look == "solid" ? "Surface" : "Ink");
        return Press(words, text, action, look);
    }
    internal static Button IconButton(string icon, string name, Action action, double size = 30)
    {
        var button = Press(Icon(icon, 17), name, action);
        button.Width = button.Height = size;
        button.Padding = new Thickness(0);
        ToolTip.SetTip(button, name);
        return button;
    }
    /// <summary>A line of a list, from edge to edge.</summary>
    internal static Button RowButton(Control content, string name, Action action, bool on = false)
    {
        var button = Press(content, name, action);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.CornerRadius = new CornerRadius(11);
        if (on) button.Background = Tone("Selection");
        AutomationProperties.SetItemStatus(button, on ? "Aberto" : "");
        return button;
    }

    internal static TextBox Field(string hint, string text = "", bool many = false)
    {
        var field = new TextBox { PlaceholderText = hint, Text = text, FontSize = 14, MinHeight = 34, Padding = new Thickness(11, 7), AcceptsReturn = many, TextWrapping = many ? TextWrapping.Wrap : TextWrapping.NoWrap };
        AutomationProperties.SetName(field, hint);
        return field;
    }

    internal static MenuItem Choice(string text, string icon, Action action, bool on = true)
    {
        var item = new MenuItem { Header = text, Icon = Icon(icon, 15), IsEnabled = on };
        item.Click += (_, _) => action();
        return item;
    }
    internal static void Drop(Control from, IEnumerable<Control> items, PlacementMode placement = PlacementMode.BottomEdgeAlignedLeft)
    {
        var menu = new MenuFlyout { Placement = placement };
        foreach (var item in items) menu.Items.Add(item);
        menu.ShowAt(from);
    }

    internal static Control Empty(string icon, string title, string text)
    {
        var words = Text(text, 13.5, "Muted", wrap: true);
        words.TextAlignment = TextAlignment.Center;
        words.MaxWidth = 380;
        var name = Text(title, 15, strong: true);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var mark = Icon(icon, 26);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        var all = Down(8, mark, name, words);
        all.HorizontalAlignment = HorizontalAlignment.Center;
        all.VerticalAlignment = VerticalAlignment.Center;
        all.Margin = new Thickness(24);
        return all;
    }

    // --- The face of an agent: a colour and some characters, always the same for the same agent ---
    static readonly string[] faces = [">_", "><", "^^", "--", "||", "^-"];
    static readonly string[] faceTones = ["#EE9C86", "#E9C06A", "#A8C98B", "#82C4BA", "#95B6EA", "#B9A8E6", "#E8A0BA", "#CDBFA2"];
    static int Seed(string id) => id.Aggregate(17, (sum, letter) => unchecked(sum * 31 + letter)) & int.MaxValue;
    internal static IBrush AgentTone(string id) => new SolidColorBrush(Color.Parse(faceTones[Seed(id) % faceTones.Length]));
    internal static Control Face(string id, double size = 34) => new Border
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size * .3), Background = AgentTone(id), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = faces[Seed(id) / faceTones.Length % faces.Length], FontFamily = Code, FontSize = size * .4, FontWeight = FontWeight.Bold,
            Foreground = new SolidColorBrush(Color.Parse("#26221C")), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }
    };

    internal static string When(string moment) => DateTimeOffset.TryParse(moment, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? When(at) : "";
    internal static string When(DateTimeOffset moment)
    {
        var at = moment.ToLocalTime();
        return at.Date == DateTime.Today ? at.ToString("HH:mm") : at.Date == DateTime.Today.AddDays(-1) ? "Ontem" : at.ToString(at.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy", portuguese);
    }
    internal static DateTimeOffset At(JsonNode? node, string key, double scale = 1) =>
        double.TryParse(S(node, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? DateTimeOffset.FromUnixTimeMilliseconds((long)(value * scale)) : default;
    internal static string Counted(int count, string one) => count == 1 ? "1 " + one : $"{count} {one}s";
    internal static string Provider(string code) => code switch { "claude" => "Claude", "codex" => "Codex", _ => code };
    internal static bool Found(string text, string word) => portuguese.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    internal static bool Busy(string state) => state is "starting" or "running" or "stopping" or "needs_input";
}
