using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;

namespace UsageAnalyzer;

public partial class PalettePicker : Window
{
    private readonly App app;
    private IReadOnlyList<AppPalette>? catalog;
    private readonly List<Button> options = [];

    public PalettePicker() : this((App)Application.Current!) { }

    internal PalettePicker(App app)
    {
        this.app = app;
        InitializeComponent();
        if (Screens.Primary is { } screen)
        {
            Width = Math.Min(Width, screen.WorkingArea.Width / screen.Scaling - 24);
            Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - 64);
        }
        SystemChoice.Click += (_, _) => app.ChoosePalette(null);
        Viewport.SizeChanged += (_, _) =>
        {
            Choices.Columns = Math.Clamp((int)((Viewport.Bounds.Width - 20) / 300), 1, 3);
            bool narrow = Viewport.Bounds.Width < 490;
            Grid.SetColumnSpan(Selection, narrow ? 2 : 1);
            Grid.SetRow(Actions, narrow ? 1 : 0);
        };
        Refresh();
        Opened += (_, _) =>
        {
            app.AppearanceChanged += Refresh;
            var active = options.FirstOrDefault(o => o.Classes.Contains("chosen")) ?? SystemChoice;
            active.Focus();
            active.BringIntoView();
        };
        Closed += (_, _) => app.AppearanceChanged -= Refresh;
        AddHandler(KeyDownEvent, Navigate, RoutingStrategies.Tunnel);
    }

    private void Refresh()
    {
        if (catalog != app.Palettes.Themes)
        {
            catalog = app.Palettes.Themes;
            var previews = app.Palettes.CreatePreviews(app.SelectedPalette);
            Hint.Text = previews.Count == 0 ? "Use Add/remove themes to import a JSON theme or collection." :
                previews.Any(p => p.Alternate != null) ? "Use the sun or moon to preview. Select a card to apply it." :
                "Select a card to apply it.";
            Choices.Children.Clear();
            options.Clear();
            options.Add(SystemChoice);
            foreach (var preview in previews)
            {
                var card = new PaletteCard(preview, app);
                Choices.Children.Add(card);
                options.Add(card.Option);
            }
        }
        foreach (PaletteCard card in Choices.Children) card.Update(app);
        var mode = app.SelectedPalette is { } selected ? $"{selected.Name} ({selected.Mode})" :
            app.PreferredMode == ThemeVariant.Default ? "System Default" :
            app.PreferredMode == ThemeVariant.Dark ? "Dark mode" : "Light mode";
        SystemCheck.IsVisible = app.SelectedPalette == null && app.PreferredMode == ThemeVariant.Default;
        SystemChoice.Classes.Set("chosen", SystemCheck.IsVisible);
        Selection.Text = $"{mode} selected.";
        ToolTip.SetTip(Selection, Selection.Text);
        Warning.Text = app.Palettes.Warning ?? app.AppearanceWarning ??
            (app.HighContrast ? "High contrast takes priority." : null);
        Warning.IsVisible = Warning.Text != null;
    }

    private void Navigate(object? sender, KeyEventArgs e)
    {
        int index = options.FindIndex(o => o.IsFocused);
        if (index < 0) return;
        int last = options.Count - 1, columns = Choices.Columns;
        int next = e.Key switch
        {
            Key.Home => 0,
            Key.End => last,
            Key.Left => index - 1,
            Key.Right => index + 1,
            Key.Up => index - columns,
            Key.Down when index == 0 => 1,
            Key.Down => (index - 1) / columns == (last - 1) / columns ? index : index + columns,
            _ => int.MinValue
        };
        if (next == int.MinValue) return;
        e.Handled = true;
        var option = options[Math.Clamp(next, 0, last)];
        option.Focus(NavigationMethod.Directional);
        option.BringIntoView();
        option.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private async void ManageThemes(object? sender, RoutedEventArgs e)
    {
        await new PaletteManager(app).ShowDialog(this);
        Manage.Focus();
    }

    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
}
