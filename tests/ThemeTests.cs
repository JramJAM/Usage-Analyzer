using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace UsageAnalyzer;

internal static class ThemeTests
{
    private static Color Read(string key)
    {
        var app = Application.Current!;
        app.TryGetResource(key, app.ActualThemeVariant, out var value);
        return value switch
        {
            ISolidColorBrush brush => brush.Color,
            Color color => color,
            _ => throw new InvalidOperationException($"Missing theme resource {key}")
        };
    }

    internal static void Run()
    {
        var app = (App)Application.Current!;
        var original = app.RequestedThemeVariant;
        if (original != ThemeVariant.Default) throw new InvalidOperationException("App appearance must follow the system.");
        try
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                app.RequestedThemeVariant = variant;
                var key = variant == ThemeVariant.Dark ? "SystemAccentColorLight2" : "SystemAccentColorDark2";
                if (Read("AccentInk") != Read(key))
                    throw new InvalidOperationException($"Expected {key} for {variant} accent text.");
                if (Read("SystemControlPageBackgroundChromeLowBrush") == Read("SystemControlForegroundBaseHighBrush"))
                    throw new InvalidOperationException("System text and background must differ.");
            }
            if (OperatingSystem.IsWindows())
            {
                app.ApplyContrast(new PlatformColorValues { ContrastPreference = ColorContrastPreference.High });
                if (Read("SystemControlPageBackgroundChromeLowBrush") != Read("SystemControlBackgroundChromeMediumBrush") ||
                    Read("AccentInk") != Read("SystemControlForegroundBaseHighBrush"))
                    throw new InvalidOperationException("Use the Windows contrast theme for both panes and headings.");
            }
        }
        finally
        {
            app.ApplyContrast(app.PlatformSettings!.GetColorValues());
            app.RequestedThemeVariant = original;
        }
    }

    internal static void CheckPersistence(App app, string folder)
    {
        var preference = new ModePreference(folder);
        var light = new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Light };
        var dark = new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Dark };
        var contrast = new PlatformColorValues { ContrastPreference = ColorContrastPreference.High };
        foreach (var mode in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            var opposite = mode == ThemeVariant.Dark ? light : dark;
            var match = mode == ThemeVariant.Dark ? dark : light;
            if (!preference.Save(mode)) throw new InvalidOperationException("Could not save a test mode.");
            app.LoadAppearance(folder, contrast);
            if (!app.HighContrast || app.RequestedThemeVariant != ThemeVariant.Default || preference.Read() != mode)
                throw new InvalidOperationException("Starting in high contrast must preserve the saved preference.");
            app.ApplyContrast(opposite);
            if (app.HighContrast || app.RequestedThemeVariant != mode)
                throw new InvalidOperationException("Restore the override after high contrast.");
            app.ApplyContrast(match);
            if (app.RequestedThemeVariant != ThemeVariant.Default || Directory.EnumerateFiles(folder).Any())
                throw new InvalidOperationException("A live desktop match must clear the preference.");

            if (!preference.Save(mode)) throw new InvalidOperationException("Could not save a test mode.");
            app.LoadAppearance(folder, match);
            app.LoadAppearance(folder, opposite);
            if (app.RequestedThemeVariant != ThemeVariant.Default || Directory.EnumerateFiles(folder).Any())
                throw new InvalidOperationException("A desktop match while closed must restore automatic mode.");
        }
        File.WriteAllText(Path.Combine(folder, "appearance.txt"), "invalid");
        app.LoadAppearance(folder, light);
        if (app.RequestedThemeVariant != ThemeVariant.Default)
            throw new InvalidOperationException("Ignore invalid appearance settings.");
        var blocked = new ModePreference(Path.Combine(folder, "appearance.txt"));
        if (blocked.Save(ThemeVariant.Dark)) throw new InvalidOperationException("Report an unwritable setting.");
        preference.Save(ThemeVariant.Default);
    }

    internal static void CheckWindow(MainWindow window)
    {
        var app = Application.Current!;
        if (window.Background is not ISolidColorBrush background ||
            background.Color != Read("SystemControlPageBackgroundChromeLowBrush"))
            throw new InvalidOperationException("The report must use the Fluent page background.");
        var original = Read("SystemAccentColorLight2");
        try
        {
            // Simulate a system resource change without touching desktop preferences.
            var replacement = original == Colors.Orange ? Colors.Azure : Colors.Orange;
            app.Resources["SystemAccentColorLight2"] = replacement;
            if (window.InspectorIcon.Foreground is not ISolidColorBrush live || live.Color != replacement)
                throw new InvalidOperationException("Existing controls must receive live system accent changes.");
        }
        finally { app.Resources.Remove("SystemAccentColorLight2"); }
        if (Read("AccentInk") != original) throw new InvalidOperationException("Restoring the system accent failed.");
    }
}
