using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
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
        if (PlatformSettings is { } settings)
        {
            ApplyContrast(settings.GetColorValues());
            settings.ColorValuesChanged += (_, colors) => ApplyContrast(colors);
        }
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }

    private bool contrast;
    private void ApplyContrast(PlatformColorValues colors)
    {
        var high = colors.ContrastPreference == ColorContrastPreference.High;
        if (!high && !contrast) return;
        contrast = high;
        var dark = colors.ThemeVariant == PlatformThemeVariant.Dark;
        RequestedThemeVariant = high ? dark ? ThemeVariant.Dark : ThemeVariant.Light : ThemeVariant.Default;
        foreach (var key in new[] { "Workspace", "Rail", "Surface", "Selected", "Line", "Muted", "Chart", "Agent",
                     "AccentInk", "SystemControlForegroundBaseHighBrush" })
        {
            if (high)
            {
                var background = key is "Workspace" or "Rail" or "Surface" or "Selected";
                Resources[key] = dark == background ? Brushes.Black : Brushes.White;
            }
            else if (Resources.ContainsKey(key)) Resources.Remove(key);
        }
    }
}
