using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace UsageAnalyzer;

internal sealed record DisplayRow(Breakdown Source, double Bar, string Share,
    string Cell2, string Cell3, string Cell4, string Cell5);

public partial class MainWindow : Window
{
    private readonly Button[] navigation, sorts;
    private readonly LogReader reader = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly string defaultHome = Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } home
        ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
    private string folder;
    private ScanResult scan = new([], 0, 0, 0);
    private Report? report;
    private Section section;
    private int order = 1;
    private bool descending = true;
    private bool busy, configuring;
    private List<Breakdown> displayed = [];
    private DateTime today = DateTime.Today;
    private static readonly int[] DayCounts = [1, 7, 30, 90, 0];

    private sealed record Choice(string? Value, string Caption)
    {
        public override string ToString() => Caption;
    }

    public MainWindow() : this(true) { }

    internal MainWindow(bool scanOnOpen)
    {
        InitializeComponent();
        InstallLicenseCorner();
        folder = defaultHome;
        navigation = [ProjectsButton, ModelsButton, ReasoningButton, SubagentsButton, SessionsButton];
        sorts = [Sort0, Sort1, Sort2, Sort3, Sort4, Sort5];
        RangeFilter.ItemsSource = new[] { "Today", "Last 7 days", "Last 30 days", "Last 90 days", "All time" };
        RangeFilter.SelectedIndex = 1;
        foreach (var filter in new[] { RangeFilter, ProjectFilter, ModelFilter })
            filter.SelectionChanged += (_, _) => { if (!configuring) Update(); };
        if (scanOnOpen && Screens.Primary is { } screen)
        {
            Width = Math.Min(Width, screen.WorkingArea.Width / screen.Scaling - 20);
            Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - 52);
        }
        SizeChanged += (_, _) => Fit();
        if (OperatingSystem.IsWindows() && scanOnOpen)
        {
            TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.None];
            PropertyChanged += (_, e) =>
            {
                if (e.Property != ActualTransparencyLevelProperty) return;
                if (ActualTransparencyLevel == WindowTransparencyLevel.Mica) Background = Brushes.Transparent;
                else ClearValue(BackgroundProperty);
            };
        }
        Fit();
        LoadSnapshot(scan, today);
        if (scanOnOpen) Opened += async (_, _) => await Refresh();
        Closed += (_, _) => lifetime.Cancel();
        AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.F5) { e.Handled = true; await Refresh(); }
        }, RoutingStrategies.Tunnel);
    }

    private void Fit()
    {
        double w = Bounds.Width > 0 ? Bounds.Width : Width;
        double h = Bounds.Height > 0 ? Bounds.Height : Height;
        bool small = w < 960;
        bool compact = w < 880;
        Layout.Classes.Set("compact", compact);
        Layout.ColumnDefinitions[0].Width = new GridLength(small ? 170 : 195);
        AppName.FontSize = small ? 12 : 14;
        Main.Margin = small ? new Thickness(12) : new Thickness(24, 20, 24, 14);
        bool narrow = w < 810;
        Heading.IsVisible = !narrow;
        ProjectFilter.Width = narrow ? Math.Max(120, w - 550) : small ? 136 : 170;
        ModelFilter.Width = small ? 139 : 155;
        RangeFilter.Width = small ? 143 : 146;
        Heading.FontSize = small ? 19 : 27;
        ActivityCard.IsVisible = h >= 640;
        ActivityCard.Height = Math.Clamp(h * .26, 158, 225);
        LimitBox.IsVisible = h >= 620;
        UpdateTitles();
    }

    private async Task Refresh()
    {
        if (busy) return;
        busy = true;
        RefreshButton.IsEnabled = SourceButton.IsEnabled = ExportButton.IsEnabled = false;
        Loading.IsVisible = true;
        Status.Text = "Reading local sessions…";
        if (scan.Files == 0) EmptyTitle.Text = "Reading local sessions…";
        try
        {
            var data = await Task.Run(() => reader.Scan(folder, lifetime.Token));
            if (!lifetime.IsCancellationRequested) LoadSnapshot(data, DateTime.Today);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            Status.Text = "Could not refresh. Check the data source.";
            EmptyTitle.Text = "Could not read sessions";
        }
        finally
        {
            busy = false;
            RefreshButton.IsEnabled = SourceButton.IsEnabled = true;
            Loading.IsVisible = false;
            ExportButton.IsEnabled = displayed.Count > 0;
        }
    }

    internal void LoadSnapshot(ScanResult data, DateTime date)
    {
        scan = data;
        today = date.Date;
        configuring = true;
        var names = Report.ProjectNames(scan.Events);
        SetChoices(ProjectFilter, "All projects", names.OrderBy(kv => kv.Value).Select(kv => new Choice(kv.Key, kv.Value)));
        SetChoices(ModelFilter, "All models", scan.Events.Select(e => e.Model).Distinct().Order().Select(m => new Choice(m, m)));
        configuring = false;
        Status.Text = $"{scan.Files:N0} files  ·  {scan.Skipped + scan.Malformed:N0} skipped";
        ToolTip.SetTip(Status, $"{scan.Skipped:N0} inaccessible items and {scan.Malformed:N0} unreadable records");
        UpdateLimit();
        Update();
    }

    private static void SetChoices(ComboBox box, string all, IEnumerable<Choice> choices)
    {
        var selected = (box.SelectedItem as Choice)?.Value;
        var items = choices.Prepend(new(null, all)).ToArray();
        box.ItemsSource = items;
        box.SelectedIndex = Math.Max(0, Array.FindIndex(items, item => item.Value == selected));
    }

    private void UpdateLimit()
    {
        var limit = scan.Limits?.OrderByDescending(l => l.At).ThenByDescending(l => l.Minutes).FirstOrDefault();
        LimitUsed.IsVisible = LimitBar.IsVisible = LimitAt.IsVisible = limit != null;
        if (limit == null)
        {
            LimitTitle.Text = "Account limit";
            LimitReset.Text = "No reading in these logs";
            ToolTip.SetTip(LimitBox, null);
            return;
        }
        LimitTitle.Text = LimitName(limit.Minutes);
        LimitUsed.Text = $"{limit.Used:0.#}% used";
        LimitBar.Value = limit.Used;
        LimitAt.Text = $"Logged {limit.At.LocalDateTime:MMM d, HH:mm}";
        LimitReset.Text = $"Reset {limit.Reset.LocalDateTime:MMM d, HH:mm}";
        ToolTip.SetTip(LimitBox, "Latest recorded account usage across all projects. Open Data source for all limits.");
    }

    private static string LimitName(int minutes) => minutes switch
    {
        10080 => "Weekly limit", 1440 => "Daily limit", _ when minutes % 60 == 0 => $"{minutes / 60}-hour limit",
        _ => $"{minutes}-minute limit"
    };

    private static string Short(long n) => n switch
    {
        >= 1_000_000_000 => $"{n / 1e9:0.##}B", >= 1_000_000 => $"{n / 1e6:0.##}M",
        >= 1_000 => $"{n / 1e3:0.#}K", _ => n.ToString("N0")
    };

    private static string Percent(double ratio) => ratio is > 0 and < 0.001 ? "<0.1%" : $"{ratio * 100:0.#}%";

    private void Update()
    {
        Heading.Text = section.ToString();
        for (int i = 0; i < navigation.Length; i++) navigation[i].Classes.Set("chosen", i == (int)section);
        report = Report.Build(scan.Events, section, today, DayCounts[Math.Max(0, RangeFilter.SelectedIndex)],
            (ProjectFilter.SelectedItem as Choice)?.Value, (ModelFilter.SelectedItem as Choice)?.Value);
        ToolTip.SetTip(ProjectFilter, (ProjectFilter.SelectedItem as Choice)?.Value ?? "All projects");
        ToolTip.SetTip(ModelFilter, ModelFilter.SelectedItem?.ToString());
        var all = report.All;
        TotalNumber.Text = Short(all.Total);
        TotalNote.Text = $"{all.Sessions:N0} {(all.Sessions == 1 ? "session" : "sessions")}  ·  {Short(all.Cached)} cached";
        WeightNumber.Text = Short(all.Weight);
        WeightNote.Text = $"{Short(all.Fresh)} in  ·  {Short(all.Output)} out";
        AgentNumber.Text = Percent(all.AgentFraction);
        AgentNote.Text = $"{all.AgentCount:N0} {(all.AgentCount == 1 ? "agent" : "agents")}  ·  {Short(all.AgentTokens)} tokens";
        ToolTip.SetTip(TotalNumber, $"{all.Total:N0} tokens, including {all.Cached:N0} cached input");
        ToolTip.SetTip(WeightNumber, $"{all.Fresh:N0} new input + {all.Output:N0} output, including {all.Reasoning:N0} reasoning");
        ToolTip.SetTip(AgentNumber, $"{all.AgentTokens:N0} subagent tokens / {all.Total:N0} total");
        TableTitle.Text = section switch
        {
            Section.Projects => "Usage by project", Section.Models => "Usage by model",
            Section.Reasoning => "Usage by reasoning level", Section.Subagents => "Threads with subagents",
            _ => "Individual sessions"
        };
        Method.Text = section == Section.Subagents
            ? "Added = subagent tokens ÷ main tokens. Totals above include all filtered sessions."
            : "Estimated share uses new input + output. Actual allowance use may differ.";
        ToolTip.SetTip(Method, Method.Text);
        Empty.IsVisible = report.Rows.Count == 0;
        EmptyTitle.Text = scan.Files == 0 ? "No session logs found" :
            section == Section.Subagents ? "No subagents in this selection" : "No usage in this selection";
        EmptyNote.Text = scan.Files == 0 ? "Open Data source and choose your Codex folder." :
            "Try All time or clear the project and model filters.";
        DrawChart(report);
        ShowRows();
    }

    private void DrawChart(Report data)
    {
        ChartDates.Text = data.Start == data.End ? data.End.ToString("MMM d, yyyy") :
            $"{data.Start:MMM d, yyyy} – {data.End:MMM d, yyyy}";
        long peak = data.Periods.Max(p => p.Total);
        double unit = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1, peak))) - 1);
        double rounded = Math.Ceiling(peak / (2 * unit)) * 2 * unit;
        long scale = rounded >= long.MaxValue ? long.MaxValue : Math.Max(peak, Math.Max(2, (long)rounded));
        AxisMax.Text = Short(scale);
        AxisHalf.Text = Short(scale / 2);
        var count = data.Periods.Count;
        foreach (var grid in new[] { Bars, Dates })
        {
            grid.Children.Clear();
            grid.ColumnDefinitions.Clear();
            for (int i = 0; i < count; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }
        int step = (int)Math.Ceiling(count / 7d);
        for (int i = 0; i < count; i++)
        {
            var period = data.Periods[i];
            var pane = new Grid
            {
                Background = Brushes.Transparent,
                RowDefinitions = {
                    new RowDefinition(new GridLength(scale - period.Total, GridUnitType.Star)),
                    new RowDefinition(new GridLength(period.Agents, GridUnitType.Star)),
                    new RowDefinition(new GridLength(period.Main, GridUnitType.Star))
                }
            };
            for (int part = 1; part <= 2; part++)
            {
                var bar = new Border { MaxWidth = 48, Margin = new Thickness(count > 18 ? 2 : 5, 0),
                    CornerRadius = part == 1 || period.Agents == 0 ? new CornerRadius(4, 4, 0, 0) : new CornerRadius(0) };
                bar.Classes.Add(part == 2 ? "mainBar" : "agentBar");
                Grid.SetRow(bar, part);
                pane.Children.Add(bar);
            }
            string tip = $"{period.Label}   ·   {period.Total:N0} tokens\nMain   {period.Main:N0}\nSubagents   {period.Agents:N0}";
            AutomationProperties.SetName(pane, tip);
            ToolTip.SetTip(pane, tip);
            Grid.SetColumn(pane, i);
            Bars.Children.Add(pane);
            if (i % step != 0 || count - i < step / 2d) continue;
            var label = new TextBlock { Text = period.Start.ToString("MMM d"), FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center };
            label.Classes.Add("secondary");
            Grid.SetColumn(label, i);
            Grid.SetColumnSpan(label, Math.Min(step, count - i));
            if (step > 1) label.HorizontalAlignment = HorizontalAlignment.Left;
            Dates.Children.Add(label);
        }
    }

    private void UpdateTitles()
    {
        bool agents = section == Section.Subagents;
        bool compact = Layout.Classes.Contains("compact");
        var name = section switch { Section.Projects => "Project", Section.Models => "Model", Section.Reasoning => "Effort",
            Section.Sessions => "Session", _ => compact ? "Thread" : "Parent thread" };
        var titles = agents ? new[] { name, compact ? "Agents %" : "Agent share", "Main", "Agents", "Added", "Total" } :
            [name, compact ? "Est. %" : "Est. share", compact ? "New in" : "New input", "Output",
                compact ? "Reason." : "Reasoning", "Total"];
        for (int i = 0; i < sorts.Length; i++)
            sorts[i].Content = titles[i] + (i == order ? descending ? " ↓" : " ↑" : "");
        ToolTip.SetTip(Sort1, agents ? "Subagent tokens as a share of this thread's total" : "Share of all new input + output in this selection");
        ToolTip.SetTip(Sort4, agents ? "Subagent tokens divided by main tokens" : "Reasoning is already included in output");
    }

    private void ShowRows()
    {
        if (report == null) return;
        bool agents = section == Section.Subagents;
        UpdateTitles();
        double Metric(Breakdown r) => order switch
        {
            1 => agents ? r.Values.AgentFraction : r.Share,
            2 => agents ? r.Values.Main : r.Values.Fresh,
            3 => agents ? r.Values.AgentTokens : r.Values.Output,
            4 => agents ? Stats.Ratio(r.Values.AgentTokens, r.Values.Main) : r.Values.Reasoning,
            _ => r.Values.Total
        };
        var sorted = order == 0 ? (descending ? report.Rows.OrderByDescending(r => r.Name) : report.Rows.OrderBy(r => r.Name))
            : (descending ? report.Rows.OrderByDescending(Metric) : report.Rows.OrderBy(Metric));
        displayed = sorted.ThenByDescending(r => r.Values.Total).ThenBy(r => r.Name).ToList();
        Rows.ItemsSource = displayed.Select(r =>
        {
            var v = r.Values;
            var share = agents ? v.AgentFraction : r.Share;
            return new DisplayRow(r, 100 * share, Percent(share), Short(agents ? v.Main : v.Fresh),
                Short(agents ? v.AgentTokens : v.Output), agents ? v.Main == 0 ? "—" : Percent(Stats.Ratio(v.AgentTokens, v.Main))
                : Short(v.Reasoning), Short(v.Total));
        }).ToArray();
        ExportButton.IsEnabled = displayed.Count > 0 && !busy;
        if (displayed.Count > 0) Rows.ScrollIntoView(0);
    }

    private void Navigate(object? sender, RoutedEventArgs e)
    {
        section = (Section)Array.IndexOf(navigation, sender as Button);
        order = section == Section.Subagents ? 3 : 1;
        descending = true;
        Update();
    }

    private void SortClick(object? sender, RoutedEventArgs e)
    {
        int next = Array.IndexOf(sorts, sender as Button);
        descending = next == order ? !descending : next != 0;
        order = next;
        ShowRows();
    }

    private async void RefreshClick(object? sender, RoutedEventArgs e) => await Refresh();
}
