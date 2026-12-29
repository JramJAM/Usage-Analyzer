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
        // Install checks and tests have no desktop lifetime and must leave the user profile alone.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var root = Environment.GetFolderPath(OperatingSystem.IsWindows()
                ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            LoadAppearance(Path.IsPathFullyQualified(root) ? Path.Combine(root, "JAM Usage Analyzer") : null,
                settings?.GetColorValues());
            desktop.MainWindow = new MainWindow();
        }
        else if (settings != null) ApplyContrast(settings.GetColorValues());
        if (settings != null)
            settings.ColorValuesChanged += (_, colors) => ApplyContrast(colors);
        base.OnFrameworkInitializationCompleted();
    }

    private ModePreference? preference;
    private ResourceDictionary? contrast;
    private ThemeVariant? suspendedMode;
    internal bool HighContrast => suspendedMode != null;
    internal event Action? ContrastChanged;

    private static ThemeVariant DesktopMode(PlatformColorValues colors) =>
        colors.ThemeVariant == PlatformThemeVariant.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    internal void LoadAppearance(string? folder, PlatformColorValues? colors)
    {
        preference = folder == null ? null : new ModePreference(folder);
        suspendedMode = null;
        RequestedThemeVariant = preference?.Read() ?? ThemeVariant.Default;
        if (colors != null) ApplyContrast(colors);
    }

    internal bool ToggleMode()
    {
        if (HighContrast) return true;
        var next = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        var mode = PlatformSettings is { } settings && next == DesktopMode(settings.GetColorValues())
            ? ThemeVariant.Default : next;
        RequestedThemeVariant = mode;
        return preference?.Save(mode) == true;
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
            // A desktop change can also make an override redundant while the app is closed.
            var mode = suspendedMode ?? RequestedThemeVariant;
            suspendedMode = null;
            if (mode == DesktopMode(colors))
            {
                mode = ThemeVariant.Default;
                preference?.Save(mode);
            }
            RequestedThemeVariant = mode;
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
