using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media;

namespace UsageAnalyzer;

internal static class WindowsContrast
{
    [DllImport("user32.dll")]
    private static extern uint GetSysColor(int index);

    private static SolidColorBrush Brush(int index)
    {
        uint bgr = GetSysColor(index);
        return new SolidColorBrush(Color.FromRgb((byte)bgr, (byte)(bgr >> 8), (byte)(bgr >> 16)));
    }

    internal static ResourceDictionary Resources()
    {
        var paper = Brush(5);        // COLOR_WINDOW
        var text = Brush(8);         // COLOR_WINDOWTEXT
        var highlight = Brush(13);   // COLOR_HIGHLIGHT
        var onHighlight = Brush(14); // COLOR_HIGHLIGHTTEXT
        var resources = new ResourceDictionary();
        foreach (var key in new[] { "SystemControlPageBackgroundChromeLowBrush", "SystemControlBackgroundChromeMediumBrush",
                     "SystemControlBackgroundChromeMediumLowBrush", "SystemControlBackgroundListMediumBrush",
                     "SystemControlHighlightListLowBrush", "ButtonBackground", "ComboBoxBackground",
                     "ComboBoxDropDownBackground", "TextControlBackground" })
            resources[key] = paper;
        foreach (var key in new[] { "SystemControlBackgroundBaseLowBrush", "SystemControlBackgroundListLowBrush",
                     "SystemControlForegroundBaseMediumHighBrush", "SystemControlForegroundBaseHighBrush",
                     "ButtonForeground", "ButtonBorderBrush", "ComboBoxForeground", "ComboBoxBorderBrush",
                     "ComboBoxItemForeground", "ComboBoxDropDownGlyphForeground", "TextControlForeground" })
            resources[key] = text;
        resources["SystemAccentColorDark2"] = resources["SystemAccentColorLight2"] = text.Color;
        resources["AccentButtonBackground"] = highlight;
        resources["AccentButtonForeground"] = onHighlight;
        return resources;
    }
}
