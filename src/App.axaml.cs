using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Controls;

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
        if (settings != null)
        {
            ApplyContrast(settings.GetColorValues());
            settings.ColorValuesChanged += (_, colors) => ApplyContrast(colors);
        }
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }

    private ResourceDictionary? contrast;

    internal void ApplyContrast(PlatformColorValues colors)
    {
        // Fluent owns the regular light, dark and accent resources. Only override
        // them when Windows supplies a contrast theme, including user-edited colors.
        if (contrast != null)
        {
            Resources.MergedDictionaries.Remove(contrast);
            contrast = null;
        }
        if (OperatingSystem.IsWindows() && colors.ContrastPreference == ColorContrastPreference.High)
        {
            contrast = WindowsContrast.Resources();
            Resources.MergedDictionaries.Add(contrast);
        }
    }
}
