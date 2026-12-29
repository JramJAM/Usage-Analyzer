using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace UsageAnalyzer;

public partial class PaletteCard : UserControl
{
    private static readonly string[] SampleRoles =
    [
        "appBackground", "controlBorder", "navigationBackground", "navigationText", "primaryAction",
        "onPrimaryAction", "surface", "decorativeBorder", "primaryText", "graphicAccent"
    ];

    internal PalettePreview Preview { get; } = null!;

    public PaletteCard() => InitializeComponent();

    internal PaletteCard(PalettePreview preview, App app) : this()
    {
        Preview = preview;
        Option.Click += (_, _) =>
        {
            app.ChoosePalette(preview.Current);
            Option.Focus();
            this.BringIntoView();
        };
        Variant.Click += (_, _) =>
        {
            preview.Toggle();
            Render();
            Update(app);
        };
        Render();
    }

    internal void Render()
    {
        var theme = Preview.Current;
        Caption.Text = theme.Name.ReplaceLineEndings(" ");
        Description.Text = theme.Description.ReplaceLineEndings(" ");
        string label = $"{Caption.Text}, {theme.Mode}";
        AutomationProperties.SetName(Option, label);
        AutomationProperties.SetHelpText(Option, Description.Text);
        ToolTip.SetTip(Option, $"{label}\n{Description.Text}".TrimEnd());
        Badge.IsVisible = Preview.Alternate == null;
        Variant.IsVisible = !Badge.IsVisible;
        Mode.Text = Badge.Text = theme.Mode;
        Sun.IsVisible = !theme.Dark;
        Moon.IsVisible = theme.Dark;
        if (Preview.Alternate is { } other)
        {
            var help = $"Preview {other.Name} ({other.Mode}). Select the card to apply it.";
            AutomationProperties.SetName(Variant, help);
            ToolTip.SetTip(Variant, help);
        }
        foreach (string role in SampleRoles)
            Sample.Resources[role] = SolidColorBrush.Parse(theme.Color(role));
        Swatches.Children.Clear();
        for (int i = 1; i <= 5; i++)
            Swatches.Children.Add(new Border
            {
                Background = SolidColorBrush.Parse(theme.Swatch($"s{i}")),
                Margin = new Thickness(1, 0), CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(90, 128, 128, 128))
            });
    }

    internal void Update(App app)
    {
        Sample.IsVisible = Swatches.IsVisible = !app.HighContrast;
        Check.IsVisible = app.SelectedPalette == Preview.Current;
        Option.Classes.Set("chosen", Check.IsVisible);
    }
}
