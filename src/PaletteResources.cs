using Avalonia.Controls;
using Avalonia.Media;

namespace UsageAnalyzer;

internal static class PaletteResources
{
    private static double Luminance(Color c)
    {
        static double Linear(double x) => x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
        return .2126 * Linear(c.R / 255d) + .7152 * Linear(c.G / 255d) + .0722 * Linear(c.B / 255d);
    }

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    // Even a low-contrast imported palette must leave the controls usable.
    private static Color Ink(Color ink, Color paper) => Contrast(ink, paper) >= 4.5 ? ink :
        Contrast(Colors.Black, paper) >= 4.5 ? Colors.Black : Colors.White;

    private static Color Mix(Color a, Color b, double amount)
    {
        byte Blend(byte x, byte y) => (byte)Math.Round(x + (y - x) * amount);
        return Color.FromRgb(Blend(a.R, b.R), Blend(a.G, b.G), Blend(a.B, b.B));
    }

    internal static ResourceDictionary Create(AppPalette theme)
    {
        var result = new ResourceDictionary();
        Color Role(string key) => Color.Parse(theme.Color(key));
        void Paint(Color color, params string[] keys)
        {
            var brush = new SolidColorBrush(color);
            foreach (string key in keys) result[key] = brush;
        }
        void Pair(string control, string background, string foreground, string state = "")
        {
            var fill = Role(background);
            Paint(fill, control + "Background" + state);
            Paint(Ink(Role(foreground), fill), control + "Foreground" + state);
        }

        var page = Role("appBackground");
        var text = Ink(Role("primaryText"), page);
        Color Surface(string role) => Contrast(text, Role(role)) >= 4.5 ? Role(role) : page;
        var surface = Surface("surface");
        var accent = Role("primaryAction");
        var ink = Ink(Role("linkText"), page);
        // Distinguish the two accent series in the token mix even when the
        // author assigned the same swatch to links and primary actions.
        if (ink == accent) ink = Mix(ink, text, .32);
        result["SystemAccentColorDark2"] = result["SystemAccentColorLight2"] = ink;
        result["SystemAccentColor"] = accent;
        Paint(page, "SystemControlPageBackgroundChromeLowBrush");
        Paint(surface, "SystemControlBackgroundChromeMediumBrush");
        Paint(Surface("alternateSurface"), "SystemControlBackgroundChromeMediumLowBrush");
        Paint(text, "SystemControlForegroundBaseHighBrush", "ListBoxForeground", "ListBoxItemForeground",
            "ListBoxItemForegroundSelected", "ListBoxItemForegroundPointerOver", "ListBoxItemForegroundSelectedPointerOver");
        Paint(Ink(Role("secondaryText"), surface), "SystemControlForegroundBaseMediumHighBrush");
        Paint(Mix(surface, text, .17), "SystemControlBackgroundBaseLowBrush", "SystemControlBackgroundListLowBrush");
        Paint(Mix(surface, text, .12), "SystemControlBackgroundListMediumBrush");
        Paint(Mix(surface, Role("selectedBackground"), .12), "SystemControlHighlightListLowBrush");
        Paint(Role("controlBorder"), "ButtonBorderBrush", "ComboBoxBorderBrush", "TextControlBorderBrush");
        Paint(Role("focusIndicator"), "SystemControlFocusVisualPrimaryBrush");
        Paint(Role("elevatedSurface"), "ComboBoxDropDownBackground", "ToolTipBackground");
        Paint(Ink(text, Role("elevatedSurface")), "ComboBoxItemForeground", "ToolTipForeground");
        Paint(Ink(Role("inputText"), Role("inputBackground")), "ComboBoxDropDownGlyphForeground");

        Pair("Button", "secondaryAction", "onSecondaryAction");
        Pair("AccentButton", "primaryAction", "onPrimaryAction");
        Pair("AccentButton", "primaryHover", "onPrimaryHover", "PointerOver");
        Pair("AccentButton", "primaryPressed", "onPrimaryPressed", "Pressed");
        foreach (var control in new[] { "Button", "ComboBox", "ComboBoxItem", "TextControl" })
        {
            Pair(control, "alternateSurface", "primaryText", "PointerOver");
            Pair(control, "primaryPressed", "onPrimaryPressed", "Pressed");
        }
        Pair("ComboBox", "inputBackground", "inputText");
        Pair("TextControl", "inputBackground", "inputText");
        Pair("TextControl", "inputBackground", "inputText", "Focused");
        Pair("ComboBoxItem", "selectedBackground", "selectedForeground", "Selected");
        return result;
    }
}
