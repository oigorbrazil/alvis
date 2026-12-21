using System.Text.Json;
using System.Text.Json.Nodes;
using Alvis.Native;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using static Alvis.Mac.Ui;

namespace Alvis.Mac;

// The window: the areas, the connection to the local service and what opens over a page.
public partial class MainWindow : Window
{
    readonly LocalApi api = new();
    readonly string address;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer noticeClock = new() { Interval = TimeSpan.FromSeconds(6) };
    Border stage = new();                  // the open area
    Panel sheets = new();                  // what opens over it
    StackPanel rail = new();
    TextBlock place = new();
    Border notice = new();
    string area = "";
    int ticks, lost;
    bool ready, leaving, ticking;

    static readonly (string Key, string Name, string Icon)[] areas =
        [("agents", "Agentes", "chat"), ("tasks", "Tarefas", "tasks"), ("notes", "Anotações", "book"), ("library", "Biblioteca", "library"), ("devices", "Dispositivos", "laptop"), ("settings", "Configurações", "gear")];

    internal string Area => area;
    internal bool Ready => ready;
    internal string Notice => notice.IsVisible ? notice.Tag?.ToString() ?? "" : "";

    public MainWindow() : this([]) { }
    public MainWindow(string[] arguments)
    {
        int at = Array.IndexOf(arguments, "--url");
        address = at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : "";
        Title = "Alvis";
        Width = 1240; Height = 820; MinWidth = 820; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = 44;
        FontSize = 14;
        FontFamily = new FontFamily("avares://Alvis/Assets/Fonts#Inter");
        Frame();
        Look.Changed += Repaint;
        clock.Tick += (_, _) => Tick();
        noticeClock.Tick += (_, _) => HideNotice();
        Opened += (_, _) => Run(Connect);
        Closing += LeaveSafely;
        Closed += (_, _) => { remoteSession.Cancel(); Look.Changed -= Repaint; clock.Stop(); noticeClock.Stop(); api.Dispose(); };
    }

    void Frame()
    {
        Background = Tone("Backdrop");
        Foreground = Tone("Ink");
        place = Text("", 13, strong: true);
        place.HorizontalAlignment = HorizontalAlignment.Center;
        rail = new StackPanel { Spacing = 4, Margin = new Thickness(8, 0) };
        stage = new Border { Background = Tone("Surface"), CornerRadius = new CornerRadius(12), ClipToBounds = true, Margin = new Thickness(0, 0, 8, 8) };
        sheets = new Panel();
        notice = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 20), IsVisible = false };
        // The bar moves the window. The three buttons of macOS stay at its left.
        var bar = new Border { Child = place, Background = Brushes.Transparent, Height = 44 };
        WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
        var side = new Border { Width = 56, Child = rail };
        var page = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(side, Dock.Left);
        page.Children.Add(bar);
        page.Children.Add(side);
        page.Children.Add(stage);
        Content = new Panel { Children = { page, sheets, notice } };
        PaintRail();
    }

    void PaintRail()
    {
        rail.Children.Clear();
        foreach (var (key, name, icon) in areas)
        {
            var open = key == area;
            var button = Press(Icon(icon, 20, Tone(open ? "Ink" : "Muted")), name, () => Go(key));
            button.Width = button.Height = 40;
            button.Padding = new Thickness(0);
            button.CornerRadius = new CornerRadius(12);
            button.IsEnabled = ready;
            if (open) button.Background = Tone("Selection");
            ToolTip.SetTip(button, name);
            ToolTip.SetPlacement(button, PlacementMode.Right);
            rail.Children.Add(button);
        }
        place.Text = areas.FirstOrDefault(one => one.Key == area).Name ?? "Alvis";
    }

    /// <summary>Another theme: everything is drawn again with its tones, without losing what was being written.</summary>
    void Repaint()
    {
        KeepDraft();
        prompt = null;
        turns.Clear();
        Frame();
        if (ready) ShowArea(); else Waiting();
    }

    // --- The local service ---

    void Waiting()
    {
        var mark = Mark(72);
        var words = Text("Abrindo o Alvis…", 14, "Muted");
        words.HorizontalAlignment = HorizontalAlignment.Center;
        var all = Down(14, mark, words);
        all.HorizontalAlignment = HorizontalAlignment.Center;
        all.VerticalAlignment = VerticalAlignment.Center;
        stage.Child = all;
    }

    /// <summary>The symbol of the app, with the corners of a macOS icon.</summary>
    internal static Border Mark(double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size * .225), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center,
        Child = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://Alvis/Assets/alvis.png"))) }
    };

    async Task Connect()
    {
        Waiting();
        clock.Stop();
        try
        {
            if (address != "") api.Configure(address); else await Service.Start(api);
            await api.Call("/api/ping");
            ready = true;
            await LoadAgents();
            clock.Start();
            if (address == "") Run(ResumeDevices);
            Go(area == "" ? "agents" : area);
        }
        catch (Exception e) when (Expected(e))
        {
            ready = false;
            PaintRail();
            var retry = Press("Tentar de novo", () => Run(Connect), "solid");
            retry.HorizontalAlignment = HorizontalAlignment.Center;
            var all = Down(4, Empty("alert", "O Alvis não abriu", e.Message), retry);
            all.VerticalAlignment = VerticalAlignment.Center;
            stage.Child = all;
        }
    }

    internal static bool Expected(Exception e) => e is IOException or HttpRequestException or OperationCanceledException or JsonException or UnauthorizedAccessException;

    /// <summary>One action of the workspace. The message of a failure is already written for the person.</summary>
    internal Task<JsonNode> Ask(string action, object? data = null)
    {
        var body = data is null ? new JsonObject() : JsonSerializer.SerializeToNode(data)!.AsObject();
        body["action"] = action;
        return api.Call("/api/agent-workspace", body, retryRead: action is "projects" or "project" or "chat" or "tasks" or "files" or "trash" or "permissions");
    }

    /// <summary>What a click starts. A failure is said at the bottom of the window.</summary>
    internal async void Run(Func<Task> work)
    {
        try { await work(); }
        catch (Exception e) when (Expected(e))
        {
            Say(e is HttpRequestException ? "O serviço local não respondeu. Tente de novo." : e is OperationCanceledException ? "Demorou mais do que o esperado. Tente de novo." : e.Message);
        }
    }

    async void Tick()
    {
        if (ticking || !ready) return;
        ticking = true;
        ticks++;
        if (ticks % 3 == 0 && waitingLogin && area == "devices") Run(CheckLogin);
        if (ticks % 30 == 0 && deviceOwner != "") Run(() => RefreshDevices(false));
        try
        {
            if (ticks % 20 == 0) await api.Call("/api/ping", seconds: 10);
            if (area == "agents") await FollowChat(ticks);
            else if (area == "tasks" && ticks % 3 == 0) await ReadTasks();
            lost = 0;
        }
        catch (HttpRequestException)
        {
            // The service ended, because the computer slept or it was updated: another one takes its place.
            if (++lost >= 3 && address == "")
            {
                lost = 0;
                try { await Service.Start(api); } catch (Exception e) when (Expected(e)) { Say(e.Message); }
            }
        }
        catch (Exception e) when (Expected(e)) { }
        finally { ticking = false; }
    }

    // --- Areas ---

    internal void Go(string key) => Run(async () =>
    {
        if (!ready || key != "notes" && !await LeaveNotes()) return;
        KeepDraft();
        area = key;
        ShowArea();
    });

    void ShowArea()
    {
        PaintRail();
        switch (area)
        {
            case "agents": AgentsPage(); break;
            case "devices": Run(DevicesPage); break;
            case "tasks": Run(TasksPage); break;
            case "notes": Run(NotesPage); break;
            case "library": Run(LibraryPage); break;
            case "settings": Run(SettingsPage); break;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.Escape && sheets.Children.Count > 0) { CloseSheet(); e.Handled = true; return; }
        if (e.KeyModifiers != KeyModifiers.Meta || sheets.Children.Count > 0 || !ready) return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.D5: Go(areas[e.Key - Key.D1].Key); break;
            case Key.OemComma: Go("settings"); break;
            case Key.N when area == "notes": Run(NewNote); break;
            case Key.N when area == "tasks": TaskSheet(); break;
            case Key.N when area == "agents": NewChat(); break;
            default: e.Handled = false; break;
        }
    }

    async void LeaveSafely(object? sender, WindowClosingEventArgs e)
    {
        if (leaving || !NoteChanged) return;
        e.Cancel = true;
        bool saved = false;
        try { saved = await SaveNote(); } catch (Exception problem) when (Expected(problem)) { Say(problem.Message); }
        if (!saved) return;
        leaving = true;
        Close();
    }

    // --- What opens over the page ---

    internal void Say(string text, string action = "", Action? after = null)
    {
        noticeClock.Stop();
        var words = Text(text, 13.5, wrap: true);
        words.MaxWidth = 460;
        var row = Across(12, words);
        if (after is not null) row.Children.Add(Press(action, () => { HideNotice(); after(); }));
        var card = Card(row, "Popup", 12, 12);
        card.BoxShadow = BoxShadows.Parse("0 6 24 0 #30000000");
        notice.Child = card;
        notice.Tag = text;
        notice.IsVisible = true;
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        noticeClock.Start();
    }
    void HideNotice() { noticeClock.Stop(); notice.IsVisible = false; }

    internal void CloseSheet() => sheets.Children.Clear();

    internal void Sheet(string title, Control body, params Control[] actions)
    {
        CloseSheet();
        var foot = Across(8, actions);
        foot.HorizontalAlignment = HorizontalAlignment.Right;
        var all = Down(16, Line(Text(title, 17, strong: true), IconButton("close", "Fechar", CloseSheet)), body);
        if (actions.Length > 0) all.Children.Add(foot);
        var card = Card(all, "Popup", 22, 16);
        card.Width = 480;
        card.BoxShadow = BoxShadows.Parse("0 12 40 0 #40000000");
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        card.Margin = new Thickness(20);
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        // A click outside does not close it: what was written would be lost.
        sheets.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#50000000")) });
        sheets.Children.Add(card);
    }

    internal void Confirm(string title, string text, string action, Func<Task> work) =>
        Sheet(title, Text(text, 14, "Muted", wrap: true), Press("Cancelar", CloseSheet), Press(action, () => { CloseSheet(); Run(work); }, "solid"));

    internal void AskName(string title, string hint, string text, string action, Func<string, Task> work)
    {
        var field = Field(hint, text);
        void Done() { if (field.Text?.Trim() is { Length: > 0 } name) Run(async () => { await work(name); CloseSheet(); }); }
        field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Done(); } };
        Sheet(title, field, Press("Cancelar", CloseSheet), Press(action, Done, "solid"));
        Dispatcher.UIThread.Post(() => { field.Focus(); field.SelectAll(); });
    }

    /// <summary>A choice among a few, as a button that opens a menu.</summary>
    internal static Button Select(string name, IReadOnlyList<(string Key, string Text)> options, string chosen, Action<string> choose)
    {
        var words = Text(options.FirstOrDefault(one => one.Key == chosen).Text ?? "Escolher", 13.5);
        Button button = null!;
        button = Press(Across(8, words, Icon("chevron-down", 13)), name, () => Drop(button, options.Select(one =>
        {
            var item = Choice(one.Text, "check", () => { chosen = one.Key; words.Text = one.Text; choose(one.Key); });
            if (one.Key != chosen) item.Icon = null;
            return item;
        })), "line");
        button.HorizontalAlignment = HorizontalAlignment.Left;
        return button;
    }

    internal static Control Titled(string name, Control field, string hint = "")
    {
        var all = Down(6, Text(name, 13, "Muted"), field);
        if (hint != "") all.Children.Add(Text(hint, 12.5, "Muted", wrap: true));
        return all;
    }

    // --- Files of this computer ---

    static readonly HashSet<string> documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".docx", ".doc", ".pages", ".rtf", ".odt", ".xlsx", ".xls", ".numbers", ".ods", ".csv", ".pptx", ".ppt", ".key", ".odp",
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".heic", ".bmp", ".tif", ".tiff", ".mp3", ".wav", ".m4a", ".mp4", ".mov"
    };
    static readonly HashSet<string> texts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".txt", ".log", ".json", ".yaml", ".yml", ".toml", ".xml", ".svg", ".html", ".htm", ".css", ".js", ".mjs", ".ts", ".tsx", ".jsx", ".py", ".sh", ".cs", ".java",
        ".swift", ".kt", ".go", ".rs", ".rb", ".php", ".c", ".h", ".cpp", ".hpp", ".sql", ".ini", ".cfg", ".vue"
    };
    /// <summary>A document opens in its program and a text in the editor. Anything else is only shown in the Finder: what an agent made is never run.</summary>
    internal static string[] Opening(string path) =>
        Directory.Exists(path) ? ["-R", path] : texts.Contains(Path.GetExtension(path)) ? ["-t", path] : documents.Contains(Path.GetExtension(path)) ? [path] : ["-R", path];

    internal void OpenFile(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) { Say("Este arquivo não está mais no lugar."); return; }
        Run(() => { Service.Open(Opening(path)); return Task.CompletedTask; });
    }
    internal void Reveal(string path) => Run(() => { Service.Open("-R", path); return Task.CompletedTask; });

    internal void OpenLink(string target)
    {
        if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto")
        {
            Run(() => { Service.Open(uri!.AbsoluteUri); return Task.CompletedTask; });
            return;
        }
        var path = uri is { IsFile: true } && target.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? uri.LocalPath : Uri.UnescapeDataString(target);
        path = System.Text.RegularExpressions.Regex.Replace(path, @"(#L\d+.*|:\d+(:\d+)?)$", "");
        if (!Path.IsPathRooted(path) && S(opened?["project"], "path") is { Length: > 0 } root) path = Path.Combine(root, path);
        OpenFile(path);
    }

    internal async Task Copy(string text)
    {
        if (Clipboard is null) return;
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(Clipboard, text);
        Say("Copiado.");
    }
}
