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
            var root = Environment.GetEnvironmentVariable(OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CONFIG_HOME");
            if (!Path.IsPathFullyQualified(root ?? ""))
                root = Environment.GetFolderPath(OperatingSystem.IsWindows()
                    ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.ApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
            LoadAppearance(Path.IsPathFullyQualified(root!) ? Path.Combine(root!, "JAM Usage Analyzer") : null,
                settings?.GetColorValues());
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
    private string? paletteFolder, paletteBundle;
    private PaletteLibrary? palettes;
    internal PaletteLibrary Palettes => palettes ??= new(paletteFolder, paletteBundle);
    internal AppPalette? SelectedPalette { get; private set; }
    internal bool HighContrast => suspendedMode != null;
    internal ThemeVariant? PreferredMode => suspendedMode ?? RequestedThemeVariant;
    internal string? AppearanceWarning { get; private set; }
    internal event Action? AppearanceChanged;

    private static ThemeVariant Variant(AppPalette? palette) => palette == null
        ? ThemeVariant.Default : palette.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    internal void LoadAppearance(string? folder, PlatformColorValues? colors, string? bundle = null)
    {
        preference = folder == null ? null : new ModePreference(folder);
        paletteFolder = folder;
        paletteBundle = bundle;
        palettes = new(folder, bundle);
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
        if (SelectedPalette != null && Palettes.Partner(SelectedPalette) is { } partner)
            return ChoosePalette(partner);
        var next = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        return Choose(null, next);
    }

    internal bool ChoosePalette(AppPalette? palette) => Choose(palette, Variant(palette));

    private bool Choose(AppPalette? palette, ThemeVariant mode)
    {
        if (!HighContrast && (SelectedPalette != palette || PreferredMode != mode)) PaletteEffects.Fade();
        SelectedPalette = palette;
        if (HighContrast) suspendedMode = mode;
        else RequestedThemeVariant = mode;
        bool saved = preference?.Save(mode, palette?.Id) == true;
        AppearanceWarning = saved ? null : "Appearance changed but could not be saved.";
        ApplyResources();
        return saved;
    }

    // Pick up edits from another Usage Analyzer window without overwriting them.
    internal void RefreshPalettes(bool reload = false)
    {
        if (reload)
        {
            palettes = new(paletteFolder, paletteBundle);
            if (SelectedPalette == null) return;
        }
        if (SelectedPalette is { } current)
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
