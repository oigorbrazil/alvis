using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace Alvis.Mac;

public partial class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
        AvaloniaXamlLoader.Load(this);
        Look.Start(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow(desktop.Args ?? []);
            desktop.MainWindow = window;
            var settings = new NativeMenuItem("Configurações…") { Gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta) };
            settings.Click += (_, _) => window.Go("settings");
            NativeMenu.SetMenu(this, new NativeMenu { settings });
        }
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // The package checks this on the Mac before saying that it is ready.
        if (args.Contains("--check-runtime")) return 0;
        return Build().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect()
        .With(Fonts);
    internal static FontManagerOptions Fonts => new() { DefaultFamilyName = "avares://Alvis/Assets/Fonts#Inter" };
}
