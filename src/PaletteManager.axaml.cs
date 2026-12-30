using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace UsageAnalyzer;

internal sealed record PaletteRow(AppPalette Theme, bool Personal)
{
    public string Name => Theme.Name.ReplaceLineEndings(" ");
    public string FileName => Personal ? "User Themes.json" : "JAM Themes.json";
    public string Detail => $"{Theme.Mode} · {FileName} · {Theme.Id.ReplaceLineEndings(" ")}";
    public string ExportAction => $"Export {Name}, {Theme.Mode} ({Theme.Id})";
    public string Action => $"Remove {Name}, {Theme.Mode} ({Theme.Id}) from {FileName}";
}

public partial class PaletteManager : Window
{
    private readonly App app;
    private AppPalette? pending;
    private bool reading;

    public PaletteManager() : this((App)Application.Current!) { }

    internal PaletteManager(App app)
    {
        this.app = app;
        InitializeComponent();
        if (Screens.Primary is { } screen)
            Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - 64);
        Closing += (_, e) => { if (reading) e.Cancel = true; };
        Opened += (_, _) => Add.Focus();
        Populate(app.Palettes.Warning);
    }

    private void Populate(string? message)
    {
        Rows.ItemsSource = app.Palettes.Themes.OrderBy(theme => theme.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(theme => new PaletteRow(theme, app.Palettes.IsPersonal(theme))).ToArray();
        Reset(message);
    }

    private void Reset(string? message)
    {
        pending = null;
        Confirm.IsVisible = false;
        Rows.IsEnabled = Whole.IsEnabled = Add.IsEnabled = Dismiss.IsEnabled = true;
        Status.Text = message ?? (app.Palettes.Themes.Count == 0 ? "No themes added yet." : "");
        ToolTip.SetTip(Status, Status.Text);
        if (IsVisible) Add.Focus();
    }

    private async void Choose(object? sender, RoutedEventArgs e)
    {
        string path;
        try
        {
            var items = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Add themes",
                FileTypeFilter = [new FilePickerFileType("JSON files") { Patterns = ["*.json"] }]
            });
            using var file = items.FirstOrDefault();
            if (file == null || !IsVisible) return;
            path = file.TryGetLocalPath() ?? "";
            if (!MainWindow.IsLocal(path) || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                Reset("Choose a JSON file on a local drive.");
                return;
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception)
        {
            Reset("Could not open the file picker. Check desktop permissions and try again.");
            return;
        }
        await Import(path);
    }

    internal async Task Import(string path)
    {
        if (reading || pending != null) return;
        reading = true;
        Whole.IsEnabled = Add.IsEnabled = Rows.IsEnabled = Dismiss.IsEnabled = false;
        Status.Text = "Reading themes…";
        var before = app.Palettes.Themes;
        try
        {
            var message = await app.Palettes.ImportAsync(path);
            if (before != app.Palettes.Themes) app.RefreshPalettes();
            Populate(message);
        }
        finally { reading = false; }
    }

    private void ExportRow(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PaletteRow row } button) return;
        button.ContextMenu = PaletteExportMenu.Create(this, app.Palettes, () => row.Theme, Reset);
        button.ContextMenu.Open(button);
    }

    private async void ExportAll(object? sender, RoutedEventArgs e) =>
        await PaletteExportMenu.Choose(this, app.Palettes, null, PaletteExport.Collection, Reset);

    private void RequestRemoval(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PaletteRow row }) return;
        pending = row.Theme;
        Prompt.Text = $"Remove from {row.FileName}? " +
            (row.Personal ? "" : "This affects everyone using this portable copy. ") +
            $"“{row.Name}” ({row.Theme.Mode}, {row.Theme.Id})";
        ToolTip.SetTip(Prompt, Prompt.Text);
        Status.Text = "";
        Rows.IsEnabled = Whole.IsEnabled = Add.IsEnabled = false;
        Confirm.IsVisible = true;
        Cancel.Focus();
    }

    private void RemoveTheme(object? sender, RoutedEventArgs e)
    {
        if (pending == null) return;
        var before = app.Palettes.Themes;
        var message = app.Palettes.Remove(pending.Id);
        if (before != app.Palettes.Themes)
        {
            bool active = app.SelectedPalette == pending;
            app.RefreshPalettes();
            if (active) message = app.SelectedPalette == null ? "Theme removed. System Default selected." :
                "Personal theme removed. The supplied version is now selected.";
        }
        Populate(message);
    }

    private void CancelRemoval(object? sender, RoutedEventArgs e) => Reset(null);
    private void DismissManager(object? sender, RoutedEventArgs e) => Close();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Escape) { base.OnKeyDown(e); return; }
        e.Handled = true;
        if (pending != null) Reset(null);
        else if (!reading) Close();
    }
}
