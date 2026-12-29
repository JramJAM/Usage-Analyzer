using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using static UsageAnalyzer.InfoWindow;

namespace UsageAnalyzer;

public partial class MainWindow
{
    private async void SourceClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new InfoWindow("Data source", "Data source",
            "Read-only scan of local Codex history. Changes to the folder last until you close the app.");
        var source = dialog.Card("Current folder");
        source.Children.Add(Label(folder));
        Pair(source, "Session files read", $"{scan.Files:N0}");
        Pair(source, "Inaccessible items", $"{scan.Skipped:N0}");
        Pair(source, "Unreadable records", $"{scan.Malformed:N0}");
        source.Children.Add(Label("Choose your Codex home to include both sessions and archived_sessions, or choose either of those folders on its own.", "secondary"));

        var limits = dialog.Card("Recorded account usage");
        limits.Children.Add(Label("Latest reading for each window across all projects. Filters do not change these readings. They may be out of date.", "secondary"));
        var latest = (scan.Limits ?? []).GroupBy(l => l.Minutes).OrderBy(g => g.Key)
            .Select(g => g.MaxBy(l => l.At)!).ToArray();
        if (latest.Length == 0) limits.Children.Add(Label("No account limits were recorded in these logs."));
        foreach (var limit in latest)
        {
            Pair(limits, LimitName(limit.Minutes), $"{limit.Used:0.##}% used");
            limits.Children.Add(Label($"Logged {limit.At.LocalDateTime:g}   ·   Reset {limit.Reset.LocalDateTime:g}", "secondary"));
        }

        string? next = null;
        var reset = dialog.AddAction("Use default");
        reset.IsEnabled = folder != defaultHome;
        reset.Click += (_, _) => { next = defaultHome; dialog.Close(); };
        var choose = dialog.AddAction("Choose folder…");
        var error = Label("");
        error.IsVisible = false;
        source.Children.Add(error);
        choose.Click += async (_, _) =>
        {
            choose.IsEnabled = false;
            try
            {
                var items = await dialog.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "Choose a local Codex home, sessions or archived_sessions folder",
                    AllowMultiple = false
                });
                using var selected = items.FirstOrDefault();
                if (selected == null || !dialog.IsVisible) return;
                if (selected.TryGetLocalPath() is not { } path || !IsLocal(path))
                {
                    error.Text = "Choose a folder on a local drive.";
                    error.IsVisible = true;
                    return;
                }
                next = path;
                dialog.Close();
            }
            catch (Exception)
            {
                error.Text = "Could not open the folder picker. Check desktop permissions and try again.";
                error.IsVisible = true;
            }
            finally { choose.IsEnabled = true; }
        };
        await dialog.ShowThemedDialog(this);
        if (next != null && IsVisible)
        {
            folder = next;
            await Refresh();
        }
    }

    private async void HelpClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new InfoWindow("How it works", "How it works",
            "Use Ctrl+Tab to switch between Power View and Chart View. Both use the same project, model and date filters.");
        void Explain(string title, string description) => dialog.Card(title).Children.Add(Label(description));
        Explain("Chart View", "Choose a token count to change the line and the ranked bars. Point to the line or focus it and press Left or Right for exact counts. Choose Today for hourly totals. Open a bar for details.");
        Explain("Power View", "Use Alt+1 through Alt+5 to open a report. Select a column to sort and use the arrow keys to inspect rows. Press Enter or double-click a row for full details.");
        Explain("Color themes", "Select the palette beside the sun or moon. Preview with a card’s sun or moon, then select the card to apply it. Use Add/remove themes to import or export JSON files. Right-click or Shift-click the toolbar sun or moon to restore System Default.");
        Explain("Inspector and activity", "Drag the inspector divider or focus it and use Left or Right. Select a linked session for details about its work in the current row. On large windows the seven-day grid compares daily totals across rows.");
        Explain("Estimated share", "Each row’s new input plus output is divided by the same total for your selection. Each token has equal weight. This helps compare projects, but actual allowance use can vary by model, caching and other factors.");
        Explain("Token counts", "Total tokens include all input and output. Cached input is part of input. Reasoning tokens are part of output. New input is what remains after subtracting cached input. Unknown means the log did not specify a model or effort.");
        Explain("Subagent overhead", "Subagent share is the portion of total tokens used by delegated sessions. Added compares their tokens to the main thread’s tokens. A dash means there were no main tokens in the selection. This comparison cannot tell how much work the main thread would have done alone.");
        Explain("Local history", "Dates follow your computer’s time zone. A project is the session’s working folder. Delegated work follows its parent project when available. Press F5 to read new records. Missing or incomplete logs can affect totals.");
        Explain("Privacy and account limits", "The app reads local usage records without sending logs anywhere. Data source shows the last recorded account limits, which can be stale. CSV exports include names, times and usage figures. Review them before sharing.");
        await dialog.ShowThemedDialog(this);
    }

    private void SelectRow(object? sender, SelectionChangedEventArgs e)
    {
        if (!configuring) UpdateInspector();
    }

    private void UpdateInspector()
    {
        InspectorBody.Children.Clear();
        ActivityCard.SelectRow(Selection);
        if (Selection is not { } row) return;
        InspectorTitle.Text = row.Name;
        ToolTip.SetTip(InspectorTitle, row.Name);
        InspectorIcon.Data = (Avalonia.Media.Geometry)Resources[section + "Icon"]!;
        var first = row.Entries[0].At.LocalDateTime;
        var last = row.Entries[^1].At.LocalDateTime;
        InspectorTime.Text = first == last ? $"{first:MMM d, HH:mm}" : $"{first:MMM d, HH:mm} – {last:MMM d, HH:mm}";
        ToolTip.SetTip(InspectorTime, $"{first:g} – {last:g}");
        FilterCaption.Text = FilterTitle(section);
        FilterButton.IsVisible = CanFilter(row, section);
        PopulateDetails(row, section);
        InspectorScroll.Offset = default;
    }

    private static string FilterTitle(Section view) => view == Section.Projects ? "Filter to project" : "Filter to model";
    private ComboBox RowFilter(Section view) => view == Section.Projects ? ProjectFilter : ModelFilter;

    private bool CanFilter(Breakdown row, Section view) =>
        view is Section.Projects or Section.Models && (RowFilter(view).SelectedItem as Choice)?.Value != row.Key;

    private void FilterSelection(object? sender, RoutedEventArgs e)
    {
        if (Selection is { } row && CanFilter(row, section)) FilterTo(row, section);
    }

    private void FilterTo(Breakdown row, Section view)
    {
        var filter = RowFilter(view);
        filter.SelectedItem = filter.Items.OfType<Choice>().First(c => c.Value == row.Key);
    }

    private async void OpenRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: DisplayRow { Source: { } row } display })
        {
            Rows.SelectedItem = display;
            await ShowDetails(row, section);
        }
    }

    private async void OpenSelection(object? sender, RoutedEventArgs e)
    {
        if (Selection is { } row && (sender == DetailsButton || e.Source is Control { DataContext: DisplayRow }))
            await ShowDetails(row, section);
    }

    private async Task ShowDetails(Breakdown row, Section view)
    {
        var entries = row.Entries;
        var v = row.Values;
        var dialog = new InfoWindow("Usage details", row.Name,
            $"{entries[0].At.LocalDateTime:g} – {entries[^1].At.LocalDateTime:g}   ·   {v.Sessions:N0} {(v.Sessions == 1 ? "session" : "sessions")}");
        PopulateDetails(row, view, dialog);
        if (CanFilter(row, view))
            dialog.AddAction(FilterTitle(view)).Click += (_, _) => { FilterTo(row, view); dialog.Close(); };
        await dialog.ShowThemedDialog(this);
    }

    private void PopulateDetails(Breakdown row, Section view, InfoWindow? dialog = null)
    {
        StackPanel Group(string title)
        {
            if (dialog != null) return dialog.Card(title);
            var panel = new StackPanel();
            panel.Children.Add(Label(title, "heading"));
            InspectorBody.Children.Add(new Border { Classes = { "group" }, Child = panel });
            return panel;
        }
        void Detail(StackPanel panel, string name, string value)
        {
            if (dialog != null) { Pair(panel, name, value); return; }
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 5, Classes = { "pair" } };
            var caption = new TextBlock { Text = name, Classes = { "secondary" } };
            ToolTip.SetTip(caption, name);
            var number = new TextBlock { Text = value, Classes = { "count" } };
            Grid.SetColumn(number, 1);
            line.Children.Add(caption);
            line.Children.Add(number);
            panel.Children.Add(line);
        }

        var v = row.Values;
        var entries = row.Entries;
        var usage = Group($"Total tokens · {v.Total:N0}");
        Detail(usage, "New input", $"{v.Fresh:N0}");
        Detail(usage, "Cached input", $"{v.Cached:N0}");
        Detail(usage, "Output", $"{v.Output:N0}");
        Detail(usage, "Reasoning within output", $"{v.Reasoning:N0}");
        Detail(usage, "New input + output", $"{v.Weight:N0}");
        Detail(usage, "Estimated share", Percent(row.Share));
        var agents = Group("Delegation");
        Detail(agents, $"Main tokens  ·  {v.MainCount:N0} {(v.MainCount == 1 ? "session" : "sessions")}", $"{v.Main:N0}");
        Detail(agents, $"Subagent tokens  ·  {v.AgentCount:N0} {(v.AgentCount == 1 ? "session" : "sessions")}", $"{v.AgentTokens:N0}");
        Detail(agents, "Subagent share of total", Percent(v.AgentFraction));
        Detail(agents, "Added relative to main", v.Main == 0 ? "—" : Percent(Stats.Ratio(v.AgentTokens, v.Main)));

        var models = Group("Tokens by model and effort");
        foreach (var g in entries.GroupBy(item => (item.Model, item.Effort)).OrderByDescending(g => g.Sum(x => x.Total)))
            Detail(models, $"{g.Key.Model}  ·  {g.Key.Effort}", $"{g.Sum(x => x.Total):N0}");
        var projects = Group("Project folders");
        foreach (var g in entries.GroupBy(item => item.Project).OrderByDescending(g => g.Sum(x => x.Total)))
            Detail(projects, g.Key, $"{g.Sum(x => x.Total):N0}");
        if (view is Section.Sessions or Section.Subagents)
        {
            var session = Group(view == Section.Sessions ? "Session ID" : "Parent thread ID");
            session.Children.Add(Label(row.Key));
            if (view == Section.Sessions && entries[0].Parent is { } parent)
                session.Children.Add(Label($"Parent thread   {parent}", "secondary"));
        }
    }

    internal static bool IsLocal(string path) => Path.IsPathFullyQualified(path) &&
        (!OperatingSystem.IsWindows() || (!new Uri(path).IsUnc &&
            new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Network));

    private async void ExportClick(object? sender, RoutedEventArgs e)
    {
        var rows = Charts.IsVisible ? Charts.RankedRows : displayed;
        if (rows.Count == 0 || busy) return;
        var group = Charts.IsVisible ? Charts.Grouping : section;
        var csv = Report.Csv(group, rows);
        try
        {
            using var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save usage report with names, dates and token counts",
                SuggestedFileName = $"usage-{group.ToString().ToLowerInvariant()}-{today:yyyy-MM-dd}.csv",
                DefaultExtension = "csv", ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("CSV report") { Patterns = ["*.csv"] }]
            });
            if (file == null) return;
            if (file.TryGetLocalPath() is not { } path || !IsLocal(path) ||
                !string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            {
                await ShowMessage("Choose a local CSV file", "Select Export CSV again and save the report with a .csv extension on a local drive.");
                return;
            }
            await SaveCsv(path, csv);
            Status.Text = "CSV saved";
        }
        catch (Exception)
        {
            if (IsVisible) await ShowMessage("Could not save the report", "Close the file if it is open, then choose a writable folder and try again.");
        }
    }

    internal static async Task SaveCsv(string path, string csv)
    {
        // Replace the destination only after the complete report is on disk.
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (stream)
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
                await writer.WriteAsync(csv);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private async Task ShowMessage(string title, string message)
    {
        var dialog = new InfoWindow(title, title, "") { Height = 330 };
        dialog.Body.Children.Add(Label(message));
        await dialog.ShowThemedDialog(this);
    }
}
