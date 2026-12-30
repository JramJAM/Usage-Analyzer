using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
            app.LoadAppearance(folder, match);
            app.LoadAppearance(folder, opposite);
            if (app.RequestedThemeVariant != mode || preference.Read() != mode)
                throw new InvalidOperationException("Explicit modes persist even when they match the desktop.");
        }
        File.WriteAllText(Path.Combine(PaletteLibrary.Profile(folder), "appearance.txt"), "invalid");
        app.LoadAppearance(folder, light);
        if (app.RequestedThemeVariant != ThemeVariant.Default)
            throw new InvalidOperationException("Ignore invalid appearance settings.");
        var blocked = new ModePreference(Path.Combine(PaletteLibrary.Profile(folder), "appearance.txt"));
        if (blocked.Save(ThemeVariant.Dark)) throw new InvalidOperationException("Report an unwritable setting.");
        preference.Save(ThemeVariant.Default);
    }

    internal static async Task CheckPicker(MainWindow window, Func<Window, string, int, Task> capture)
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
        }
        var app = (App)Application.Current!;
        var colors = app.PlatformSettings!.GetColorValues();
        string home = Environment.GetEnvironmentVariable("CODEX_HOME")!;
        var shared = Path.Combine(home, "theme-builder");
        var local = Path.Combine(home, "settings");
        var bundle = Path.Combine(home, "picker-defaults.json");
        File.Copy(PaletteLibrary.BundlePath, bundle);
        var dark = new PlatformColorValues { ThemeVariant = PlatformThemeVariant.Dark };
        var contrast = new PlatformColorValues { ContrastPreference = ColorContrastPreference.High };
        app.LoadAppearance(local, colors, bundle);
        app.RequestedThemeVariant = ThemeVariant.Dark;
        var original = Read("SystemControlPageBackgroundChromeLowBrush");
        var row = window.Rows.SelectedItem;
        Click(window.PaletteButton);
        var picker = window.OwnedWindows.OfType<PalettePicker>().Single();
        picker.UpdateLayout();
        var cards = picker.Choices.Children.Cast<PaletteCard>();
        var first = cards.First(c => c.Preview.Alternate != null);
        Check(cards.Select(c => c.Preview.Current.Id).SequenceEqual(app.Palettes.CreatePreviews(true).Select(c => c.Current.Id))
            && cards.All(c => c.Preview.Alternate == null || c.Preview.Current.Dark), "Show sorted dark pairs.");
        first.Variant.Focus();
        picker.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        picker.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        Check(!first.Preview.Current.Dark && app.SelectedPalette == null && window.ActualThemeVariant == ThemeVariant.Dark,
            "The preview switch must leave the current appearance untouched.");
        Click(first.Option);
        Check(cards.All(c => c.Preview.Alternate == null || !c.Preview.Current.Dark),
            "Applying the preview changes other paired cards to the same mode.");
        Click(first.Variant);
        Check(!first.Check.IsVisible && !app.SelectedPalette!.Dark, "Hide the check while previewing its partner.");
        Click(first.Option);
        var theme = first.Preview.Current;
        Check(app.SelectedPalette == theme && first.Check.IsVisible && !picker.SystemCheck.IsVisible &&
            window.Background is ISolidColorBrush page && page.Color == Color.Parse(theme.Color("appBackground")) &&
            window.Rows.SelectedItem == row, "Apply a custom palette without disturbing the report.");
        await capture(picker, "themes", 2);
        await capture(picker, "themes-preview", 1);
        Click(picker.Manage);
        var manager = picker.OwnedWindows.OfType<PaletteManager>().Single();
        manager.UpdateLayout();
        Check(manager.Rows.ItemCount == app.Palettes.Themes.Count, "Expose individual variants in the manager.");
        await capture(manager, "manager", 1);
        var buttons = manager.Rows.GetVisualDescendants().OfType<Button>().ToArray();
        var export = buttons.First(b => Equals(b.Content, "Export…") && b.DataContext is PaletteRow row && row.Theme == theme);
        Click(export);
        Check(export.ContextMenu?.Items.Count == 3, "Offer single, linked and split exports.");
        export.ContextMenu!.Close();
        var remove = buttons.First(b => Equals(b.Content, "Remove…"));
        Click(remove);
        Check(manager.Confirm.IsVisible && !manager.Rows.IsEnabled && manager.Prompt.Text!.Contains("JAM Themes.json"), "Confirm before removing a theme.");
        Click(manager.Cancel);
        Check(!manager.Confirm.IsVisible && !Directory.Exists(shared), "Cancelling must leave the catalog untouched.");
        var importFile = Path.Combine(home, "sample-theme.json");
        var sample = theme.Record.DeepClone();
        sample["id"] = "test-custom";
        sample["name"] = "Example";
        sample.AsObject().Remove("pairedThemeId");
        File.WriteAllText(importFile, sample.ToJsonString());
        int count = picker.Choices.Children.Count;
        await manager.Import(importFile);
        Check(picker.Choices.Children.Count == count + 1 &&
            new PaletteLibrary(local, bundle).Find("test-custom") != null && app.SelectedPalette == theme,
            "Imports update the local library and the open picker without changing the selection.");
        var sunrise = sample.DeepClone();
        sunrise["name"] = "Alpha";
        sunrise["appearance"] = "light";
        sunrise["id"] = "alpha";
        sunrise["pairedThemeId"] = "zulu";
        var sunset = sample.DeepClone();
        sunset["name"] = "Zulu";
        sunset["id"] = "zulu";
        sunset["pairedThemeId"] = "ALPHA";
        File.WriteAllText(importFile, new System.Text.Json.Nodes.JsonObject
            { ["themes"] = new System.Text.Json.Nodes.JsonArray(sunrise, sunset) }.ToJsonString());
        await manager.Import(importFile);
        first = cards.Single(c => c.Preview.Current == theme);
        Click(manager.Dismiss);
        var renamed = (PaletteCard)picker.Choices.Children.Last();
        Check(renamed.Preview.Current.Id == "zulu", "Order pairs by the displayed name.");
        renamed.Variant.Focus();
        Click(renamed.Variant);
        Check(picker.Choices.Children[0] == renamed && renamed.Variant.IsFocused &&
            renamed.Preview.Current.Id == "alpha" && app.SelectedPalette == theme,
            "Switching names moves the preview without changing focus or selection.");
        Click(renamed.Variant);
        picker.Width = 430;
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
        picker.UpdateLayout();
        await capture(picker, "picker-small", 1);
        Check(picker.Choices.Columns == 1 && first.Check.IsVisible, $"Keep selections when resizing to one column. {picker.Bounds}, {picker.Choices.Columns}, {first.Check.IsVisible}");
        Click(picker.Done);
        await capture(window, "themed", 1);
        Click(window.AppearanceButton);
        Check(app.SelectedPalette == app.Palettes.Partner(theme) && window.Sun.IsVisible, "Switch within a pair.");
        await capture(window, "themed-light", 1);
        Click(window.AppearanceButton);
        app.LoadAppearance(local, dark, bundle);
        Check(app.SelectedPalette?.Id == theme.Id && app.RequestedThemeVariant == ThemeVariant.Dark,
            "Keep a custom selection when the desktop matches on restart.");
        app.ApplyContrast(contrast);
        Check(app.HighContrast && window.AppearanceButton.IsEnabled && app.RequestedThemeVariant == ThemeVariant.Default,
            "High contrast takes priority over custom resources.");
        app.ApplyContrast(dark);
        Check(Read("SystemControlPageBackgroundChromeLowBrush") == Color.Parse(theme.Color("appBackground")),
            "Leaving high contrast restores custom colors.");
        var point = window.AppearanceButton.TranslatePoint(new Point(12, 12), window)!.Value;
        window.MouseMove(point, RawInputModifiers.Shift);
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
        Check(app.SelectedPalette == null && app.RequestedThemeVariant == ThemeVariant.Default,
            "Shift-click restores System Default.");
        app.ChoosePalette(app.Palettes.Find(theme.Id));
        window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
        Check(app.SelectedPalette == null && app.RequestedThemeVariant == ThemeVariant.Default,
            "Right-click restores System Default.");
        app.ChoosePalette(app.Palettes.Find(theme.Id));
        var changed = theme.Record.DeepClone();
        changed["name"] = "Updated default";
        changed["swatches"]!["s1"] = "#012345";
        File.WriteAllText(bundle, new System.Text.Json.Nodes.JsonObject
            { ["themes"] = new System.Text.Json.Nodes.JsonArray(changed) }.ToJsonString());
        app.RefreshPalettes(reload: true);
        Check(app.SelectedPalette?.Name == "Updated default" && app.SelectedPalette.Swatch("s1") == "#012345",
            "Reload edits to the selected default by ID.");
        File.Copy(PaletteLibrary.BundlePath, bundle, overwrite: true);
        var external = new PaletteLibrary(local, bundle);
        external.Remove(theme.Id);
        Click(window.PaletteButton);
        picker = window.OwnedWindows.OfType<PalettePicker>().Single();
        Check(app.SelectedPalette == null && picker.SystemCheck.IsVisible && app.Palettes.Find(theme.Id) == null &&
            !Directory.Exists(shared), "Notice local removals on reopen without touching Theme Builder.");
        picker.SystemChoice.Focus();
        picker.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Check(app.SelectedPalette == ((PaletteCard)picker.Choices.Children[0]).Preview.Current, "Down applies the first card.");
        picker.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
        Check(app.SelectedPalette == ((PaletteCard)picker.Choices.Children.Last()).Preview.Current, "End selects the last card.");
        picker.KeyPress(Key.Home, RawInputModifiers.None, PhysicalKey.Home, null);
        Check(app.SelectedPalette == null && picker.SystemCheck.IsVisible, "Home returns to System Default.");
        var standalone = picker.Choices.Children.Cast<PaletteCard>().Single(c => c.Preview.Current.Id == "test-custom");
        Check(!standalone.Variant.IsVisible && standalone.Badge.IsVisible &&
            standalone.Option.ContextMenu?.Items.Count == 1, "Unpaired cards have a fixed mode and a single export.");
        Click(standalone.Option);
        Check(picker.Selection.Text == "Example selected." && app.ToggleMode() && app.SelectedPalette == null &&
            app.RequestedThemeVariant == ThemeVariant.Light, "Unpaired themes switch to a built-in mode.");
        Click(picker.SystemChoice);
        Check(app.SelectedPalette == null && picker.SystemCheck.IsVisible, "Select System Default from the picker.");
        Click(picker.Done);
        app.ChoosePalette(app.Palettes.Find("test-custom"));
        foreach (string? contents in new[] { "{", """{"themes":[]}""", null })
        {
            if (contents == null) File.Delete(bundle);
            else File.WriteAllText(bundle, contents);
            app.RefreshPalettes(reload: true);
            Check(app.SelectedPalette?.Id == "test-custom", "Keep a personal selection on reload.");
            app.LoadAppearance(local, colors, bundle);
            Check(app.SelectedPalette?.Id == "test-custom", "Keep a personal selection on restart.");
        }
        File.Delete(Path.Combine(local, "User Themes.json"));
        Click(window.PaletteButton);
        picker = window.OwnedWindows.OfType<PalettePicker>().Single();
        Check(picker.Choices.Children.Count == 0 && picker.SystemCheck.IsVisible && app.SelectedPalette == null &&
            app.ToggleMode() && app.ToggleMode(), "Missing files leave System Default and both built-in modes.");
        Click(picker.SystemChoice);
        Click(picker.Done);
        app.LoadAppearance(local, colors);
        app.RequestedThemeVariant = ThemeVariant.Dark;
        Check(Read("SystemControlPageBackgroundChromeLowBrush") == original, "Remove all custom overrides.");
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
