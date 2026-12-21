using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Alvis.Mac;

/// <summary>The two themes of the app. The values are the ones of DESIGN.md.</summary>
static class Look
{
    static readonly (string Key, string Light, string Dark)[] tones =
    [
        ("Backdrop", "#E9E9E7", "#101011"), ("Pane", "#F5F5F4", "#1F1F22"), ("Surface", "#FFFFFF", "#18181A"),
        ("InputSurface", "#FAFAF9", "#28282B"), ("ButtonSurface", "#ECECEA", "#3D3D41"), ("Popup", "#FFFFFF", "#1F1F22"),
        ("Composer", "#FAFAF9", "#2C2C30"), ("Edge", "#E2E2DF", "#313135"), ("Selection", "#E3E3E0", "#3D3D41"),
        ("Bubble", "#F2F2F0", "#28282B"), ("Ink", "#1D1D1F", "#F1F1EF"), ("Muted", "#636366", "#A9A9AC"),
        ("Good", "#4F7F52", "#8CBB8B"), ("Warn", "#9A6A12", "#DDB056"), ("Danger", "#B3372F", "#F09A8E")
    ];
    static Application app = null!;
    static JsonObject choices = new();

    /// <summary>Where the app keeps its own choices. The conversations belong to the service.</summary>
    internal static string Home => Environment.GetEnvironmentVariable("ALVIS_MAC_HOME") is { Length: > 0 } home ? home
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Alvis");
    static string File => Path.Combine(Home, "appearance.json");

    internal static event Action? Changed;
    internal static bool Dark => app.ActualThemeVariant == ThemeVariant.Dark;
    internal static string Mode => choices["theme"]?.ToString() is "light" or "dark" ? choices["theme"]!.ToString() : "system";

    internal static void Start(Application application)
    {
        app = application;
        try { choices = JsonNode.Parse(System.IO.File.ReadAllText(File)) as JsonObject ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { choices = new(); }
        app.RequestedThemeVariant = Variant;
        Paint();
        app.ActualThemeVariantChanged += (_, _) => { Paint(); Changed?.Invoke(); };
    }

    static ThemeVariant Variant => Mode switch { "light" => ThemeVariant.Light, "dark" => ThemeVariant.Dark, _ => ThemeVariant.Default };

    internal static void Choose(string mode)
    {
        choices["theme"] = mode;
        Directory.CreateDirectory(Home);
        var draft = File + ".new";
        System.IO.File.WriteAllText(draft, choices.ToJsonString());
        System.IO.File.Move(draft, File, true);
        app.RequestedThemeVariant = Variant;
    }

    static void Paint()
    {
        foreach (var (key, light, dark) in tones) app.Resources[key] = new SolidColorBrush(Color.Parse(Dark ? dark : light));
        // The controls of the toolkit (fields, menus, scroll bars) follow the same tones.
        var ink = Tone("Ink");
        foreach (var key in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused", "MenuFlyoutItemForeground" }) app.Resources[key] = ink;
        foreach (var key in new[] { "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused" }) app.Resources[key] = Tone("Muted");
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused" }) app.Resources[key] = Tone("InputSurface");
        foreach (var key in new[] { "TextControlBorderBrush", "TextControlBorderBrushPointerOver" }) app.Resources[key] = Tone("Edge");
        app.Resources["TextControlBorderBrushFocused"] = Tone("Muted");
        app.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
        app.Resources["MenuFlyoutPresenterBackground"] = app.Resources["FlyoutPresenterBackground"] = Tone("Popup");
        app.Resources["MenuFlyoutPresenterBorderBrush"] = Tone("Edge");
        app.Resources["OverlayCornerRadius"] = new CornerRadius(12);
        app.Resources["ControlCornerRadius"] = new CornerRadius(9);
        app.Resources["SystemAccentColor"] = ((SolidColorBrush)ink).Color;
        app.Resources["TextControlSelectionHighlightColor"] = new SolidColorBrush(Color.Parse(Dark ? "#5A6E96" : "#B9CDF5"));
    }

    internal static IBrush Tone(string key) => (IBrush)app.Resources[key]!;
}
