using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace UsageAnalyzer;

internal static class ThemeTests
{
    internal static void Run()
    {
        var app = (App)Application.Current!;
        var original = app.RequestedThemeVariant;
        var target = new Border();
        using var binding = target.Bind(Border.BackgroundProperty, app.GetResourceObservable("AccentInk"));
        Color Read(string key) => app.TryGetResource(key, app.ActualThemeVariant, out var value) &&
            value is ISolidColorBrush brush ? brush.Color : throw new InvalidOperationException($"Missing {key}");
        try
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                app.RequestedThemeVariant = variant;
                foreach (var accent in new[] { Colors.White, Colors.Black, Colors.Yellow, Colors.Orange, Colors.Navy, Colors.Teal })
                {
                    app.ApplyColors(new PlatformColorValues { AccentColor1 = accent });
                    if (target.Background is not ISolidColorBrush live || live.Color != Read("AccentInk"))
                        throw new InvalidOperationException("An existing control missed an accent change.");
                    foreach (var key in new[] { "Workspace", "Rail", "Surface", "Selected" })
                        if (AppTheme.Contrast(Read("AccentInk"), Read(key)) < 4.5 ||
                            AppTheme.Contrast(Read("Muted"), Read(key)) < 4.5)
                            throw new InvalidOperationException($"Unreadable text on {variant} {key} with {accent}.");
                    foreach (var key in new[] { "Chart", "Agent", "Record" })
                        if (AppTheme.Contrast(Read(key), Read("Track")) < 3)
                            throw new InvalidOperationException($"Unreadable {variant} {key} with {accent}.");
                    if (AppTheme.Contrast(Read("AccentButtonForeground"), Read("AccentButtonBackground")) < 4.5)
                        throw new InvalidOperationException($"Unreadable {variant} action button with {accent}.");
                }
                var prior = Read("Selected");
                app.ApplyColors(new PlatformColorValues { AccentColor1 = Colors.Orange });
                if (prior == Read("Selected") || Read("Chart") == Read("Agent"))
                    throw new InvalidOperationException("Selections must follow accent changes and chart series must differ.");
            }
            app.ApplyColors(new PlatformColorValues { ContrastPreference = ColorContrastPreference.High });
            if (Read("Workspace") != Read("Surface") || Read("Muted") != Read("SystemControlForegroundBaseHighBrush"))
                throw new InvalidOperationException("Contrast mode must use system text on system backgrounds.");
        }
        finally
        {
            app.ApplyColors(app.PlatformSettings?.GetColorValues() ?? new PlatformColorValues());
            app.RequestedThemeVariant = original;
        }
    }
}
