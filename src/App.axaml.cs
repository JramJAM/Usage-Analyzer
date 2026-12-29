using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;

namespace UsageAnalyzer;

public partial class App : Application
{
    internal static AppBuilder DesktopBuilder()
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect();
        if (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            builder.UseWaylandWithFallback();
        return builder;
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var settings = PlatformSettings;
        ApplyColors(settings?.GetColorValues() ?? new PlatformColorValues());
        if (settings != null)
            settings.ColorValuesChanged += (_, colors) => ApplyColors(colors);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }

    internal void ApplyColors(PlatformColorValues colors)
    {
        // Leave theme selection to Avalonia, including live OS changes and per-window variants.
        Resources.ThemeDictionaries[ThemeVariant.Light] = AppTheme.Palette(colors, dark: false);
        Resources.ThemeDictionaries[ThemeVariant.Dark] = AppTheme.Palette(colors, dark: true);
    }
}
