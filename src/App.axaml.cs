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
                settings?.GetColorValues(), ThemeBuilderFolder());
            desktop.MainWindow = new MainWindow();
        }
        else if (settings != null) ApplyContrast(settings.GetColorValues());
        if (settings != null)
            settings.ColorValuesChanged += (_, colors) => ApplyContrast(colors);
        base.OnFrameworkInitializationCompleted();
    }

    private ModePreference? preference;
    private ResourceDictionary? overrides;
    private ThemeVariant? suspendedMode;
    private string? paletteFolder;
    private PaletteLibrary? palettes;
    internal PaletteLibrary Palettes => palettes ??= new(paletteFolder);
    internal AppPalette? SelectedPalette { get; private set; }
    internal bool HighContrast => suspendedMode != null;
    internal ThemeVariant? PreferredMode => suspendedMode ?? RequestedThemeVariant;
    internal string? AppearanceWarning { get; private set; }
    internal event Action? AppearanceChanged;

    // Use the same per-user catalog as Theme Builder, independent of CODEX_HOME.
    private static string? ThemeBuilderFolder()
    {
        bool windows = OperatingSystem.IsWindows();
        var root = Environment.GetEnvironmentVariable(windows ? "LOCALAPPDATA" : "XDG_CONFIG_HOME");
        if (!Path.IsPathFullyQualified(root ?? ""))
        {
            root = Environment.GetFolderPath(windows ? Environment.SpecialFolder.LocalApplicationData :
                Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
            if (!Path.IsPathFullyQualified(root)) return null;
            if (!windows) root = Path.Combine(root, ".config");
        }
        return Path.Combine(root!, windows ? "JAM Theme Builder" : "jam-theme-builder");
    }

    private static ThemeVariant DesktopMode(PlatformColorValues colors) =>
        colors.ThemeVariant == PlatformThemeVariant.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    private static ThemeVariant Variant(AppPalette? palette) => palette == null
        ? ThemeVariant.Default : palette.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    internal void LoadAppearance(string? folder, PlatformColorValues? colors, string? sharedFolder = null)
    {
        preference = folder == null ? null : new ModePreference(folder);
        paletteFolder = sharedFolder;
        palettes = null;
        string? id = null;
        var mode = preference?.Read(out id) ?? ThemeVariant.Default;
        SelectedPalette = id == null ? null : Palettes.Find(id);
        AppearanceWarning = id != null && SelectedPalette == null
            ? "The saved theme is unavailable. Using System Default." : null;
        suspendedMode = null;
        RequestedThemeVariant = SelectedPalette == null ? mode : Variant(SelectedPalette);
        ApplyContrast(colors ?? new PlatformColorValues());
    }

    internal bool ToggleMode()
    {
        if (HighContrast) return true;
        if (SelectedPalette != null && Palettes.Partner(SelectedPalette) is { } partner)
            return ChoosePalette(partner);
        var next = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        var mode = PlatformSettings is { } settings && next == DesktopMode(settings.GetColorValues())
            ? ThemeVariant.Default : next;
        return Choose(null, mode);
    }

    internal bool ChoosePalette(AppPalette? palette) => Choose(palette, Variant(palette));

    private bool Choose(AppPalette? palette, ThemeVariant mode)
    {
        SelectedPalette = palette;
        if (HighContrast) suspendedMode = mode;
        else RequestedThemeVariant = mode;
        bool saved = preference?.Save(mode, palette?.Id) == true;
        AppearanceWarning = saved ? null : "Appearance changed but could not be saved.";
        ApplyResources();
        return saved;
    }

    // Re-read when opening the picker so edits made in Theme Builder are visible.
    internal void RefreshPalettes(bool reload = false)
    {
        if (reload)
        {
            palettes = new(paletteFolder);
            if (SelectedPalette == null) return;
        }
        if (SelectedPalette is { } current && Palettes.Warning == null)
        {
            var updated = Palettes.Find(current.Id);
            if (updated == null) { ChoosePalette(null); return; }
            SelectedPalette = updated;
            if (HighContrast) suspendedMode = Variant(updated);
            else RequestedThemeVariant = Variant(updated);
        }
        ApplyResources();
    }

    internal void ApplyContrast(PlatformColorValues colors)
    {
        if (colors.ContrastPreference == ColorContrastPreference.High)
        {
            suspendedMode ??= RequestedThemeVariant;
            RequestedThemeVariant = ThemeVariant.Default;
        }
        else
        {
            var mode = suspendedMode ?? RequestedThemeVariant;
            suspendedMode = null;
            // Only a built-in override can become redundant when the desktop changes.
            if (SelectedPalette == null && mode == DesktopMode(colors))
            {
                mode = ThemeVariant.Default;
                preference?.Save(mode);
            }
            RequestedThemeVariant = mode;
        }
        ApplyResources();
    }

    private void ApplyResources()
    {
        if (overrides != null) Resources.MergedDictionaries.Remove(overrides);
        overrides = HighContrast
            ? OperatingSystem.IsWindows() ? WindowsContrast.Resources() : null
            : SelectedPalette == null ? null : PaletteResources.Create(SelectedPalette);
        if (overrides != null) Resources.MergedDictionaries.Add(overrides);
        AppearanceChanged?.Invoke();
    }
}
