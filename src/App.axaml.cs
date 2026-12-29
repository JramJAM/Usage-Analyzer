using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Controls;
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
    private ThemeVariant? suspendedMode;
    internal bool HighContrast => suspendedMode != null;
    internal event Action? ContrastChanged;

    private static ThemeVariant DesktopMode(PlatformColorValues colors) =>
        colors.ThemeVariant == PlatformThemeVariant.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    internal void ToggleMode()
    {
        if (HighContrast) return;
        var next = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        RequestedThemeVariant = PlatformSettings is { } settings && next == DesktopMode(settings.GetColorValues())
            ? ThemeVariant.Default : next;
    }

    internal void ApplyContrast(PlatformColorValues colors)
    {
        bool wasHighContrast = HighContrast;
        if (colors.ContrastPreference == ColorContrastPreference.High)
        {
            suspendedMode ??= RequestedThemeVariant;
            RequestedThemeVariant = ThemeVariant.Default;
        }
        else
        {
            // Resume automatic changes as soon as the desktop matches the temporary mode.
            var mode = suspendedMode ?? RequestedThemeVariant;
            suspendedMode = null;
            RequestedThemeVariant = mode == DesktopMode(colors) ? ThemeVariant.Default : mode;
        }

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
        if (wasHighContrast != HighContrast) ContrastChanged?.Invoke();
    }
}
