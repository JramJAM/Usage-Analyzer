using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace UsageAnalyzer;

internal static class AppTheme
{
    internal static ResourceDictionary Palette(PlatformColorValues colors, bool dark)
    {
        if (colors.ContrastPreference == ColorContrastPreference.High)
            return ContrastPalette(dark);

        Color Tone(string light, string night) => Color.Parse(dark ? night : light);
        var workspace = Tone("#F5F6F8", "#16191C");
        var rail = Tone("#EBEEF2", "#24292E");
        var track = Tone("#DCE2EA", "#374149");
        var ink = dark ? Colors.White : Colors.Black;
        var accent = colors.AccentColor1;
        var chart = EnsureContrast(accent, track, ink, 3.2);
        var selected = Mix(workspace, chart, dark ? .20 : .14);
        var heading = EnsureContrast(accent, selected, ink, 4.7);
        heading = EnsureContrast(heading, rail, ink, 4.7);

        // An amber Windows accent would make the two series indistinguishable.
        var agent = chart.R > chart.B && chart.G > chart.B
            ? Tone("#0066A6", "#76C8FF") : Tone("#975600", "#F1B960");
        return new ResourceDictionary
        {
            ["Workspace"] = new SolidColorBrush(workspace),
            ["Surface"] = new SolidColorBrush(Tone("#FFFFFF", "#1C2024")),
            ["Rail"] = new SolidColorBrush(rail),
            ["Line"] = new SolidColorBrush(Tone("#C6CED8", "#3B454E")),
            ["Rule"] = new SolidColorBrush(Tone("#DEE3EA", "#2C3339")),
            ["Muted"] = new SolidColorBrush(Tone("#435264", "#B8C5CE")),
            ["Track"] = new SolidColorBrush(track),
            ["Selected"] = new SolidColorBrush(selected),
            ["Chart"] = new SolidColorBrush(chart),
            ["AccentInk"] = new SolidColorBrush(heading),
            ["AccentButtonBackground"] = new SolidColorBrush(heading),
            ["AccentButtonForeground"] = new SolidColorBrush(workspace),
            ["Agent"] = new SolidColorBrush(agent),
            ["Record"] = new SolidColorBrush(Tone("#6552A6", "#B5BDFF"))
        };
    }

    private static ResourceDictionary ContrastPalette(bool dark)
    {
        // Windows contrast themes can use custom colors, including tinted backgrounds.
        var paper = dark ? Colors.Black : Colors.White;
        var text = dark ? Colors.White : Colors.Black;
        var highlight = dark ? Colors.Cyan : Colors.DarkBlue;
        var onHighlight = paper;
        if (OperatingSystem.IsWindows())
        {
            paper = SystemColor(5);        // COLOR_WINDOW
            text = SystemColor(8);         // COLOR_WINDOWTEXT
            highlight = SystemColor(13);   // COLOR_HIGHLIGHT
            onHighlight = SystemColor(14); // COLOR_HIGHLIGHTTEXT
        }
        var background = new SolidColorBrush(paper);
        var foreground = new SolidColorBrush(text);
        var selected = Mix(paper, highlight, .10);
        var accent = new SolidColorBrush(EnsureContrast(highlight, selected, text, 4.5));
        var result = new ResourceDictionary();
        foreach (var key in new[] { "Workspace", "Surface", "Rail", "Track", "ButtonBackground",
                     "ComboBoxBackground", "ComboBoxDropDownBackground", "TextControlBackground" })
            result[key] = background;
        foreach (var key in new[] { "Line", "Rule", "Muted", "Agent", "SystemControlForegroundBaseHighBrush",
                     "ButtonForeground", "ButtonBorderBrush", "ComboBoxForeground", "ComboBoxBorderBrush",
                     "ComboBoxItemForeground", "ComboBoxDropDownGlyphForeground", "TextControlForeground" })
            result[key] = foreground;
        result["Selected"] = new SolidColorBrush(selected);
        result["AccentInk"] = result["Chart"] = result["Record"] = accent;
        result["AccentButtonBackground"] = new SolidColorBrush(highlight);
        result["AccentButtonForeground"] = new SolidColorBrush(onHighlight);
        return result;
    }

    [DllImport("user32.dll")]
    private static extern uint GetSysColor(int index);

    private static Color SystemColor(int index)
    {
        uint bgr = GetSysColor(index);
        return Color.FromRgb((byte)bgr, (byte)(bgr >> 8), (byte)(bgr >> 16));
    }

    private static Color Mix(Color from, Color to, double fraction)
    {
        byte Blend(byte a, byte b) => (byte)Math.Round(a + (b - a) * fraction);
        return Color.FromRgb(Blend(from.R, to.R), Blend(from.G, to.G), Blend(from.B, to.B));
    }

    private static Color EnsureContrast(Color color, Color background, Color ink, double minimum)
    {
        for (int step = 0; step < 32; step++)
        {
            var candidate = Mix(color, ink, step / 32d);
            if (Contrast(candidate, background) >= minimum) return candidate;
        }
        return ink;
    }

    internal static double Contrast(Color a, Color b)
    {
        static double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        static double Luminance(Color c) =>
            .2126 * Linear(c.R / 255d) + .7152 * Linear(c.G / 255d) + .0722 * Linear(c.B / 255d);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
