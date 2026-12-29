using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace UsageAnalyzer;

internal sealed record ActivityPeriod(Period Source, double Scale)
{
    public string Label => Source.Start == Source.End ? Source.Label :
        Source.Start.Month == Source.End.Month && Source.Start.Year == Source.End.Year
            ? $"{Source.Start:MMM d}–{Source.End.Day}" : $"{Source.Start:MMM d}–{Source.End:MMM d}";
    public string Main => Source.Main.ToString("N0");
    public string Agents => Source.Agents.ToString("N0");
    public string Total => Source.Total.ToString("N0");
    public string Hint => $"{ActivityPanel.Range(Source.Start, Source.End)}   ·   {Total} tokens\nMain   {Main}\nSubagents   {Agents}";
    public override string ToString() => Hint;
}

internal sealed record ActivitySession(Breakdown Source, string Model, string Effort)
{
    private Usage First => Source.Entries[0];
    public string Time => First.At.LocalDateTime.ToString("MMM d HH:mm");
    public string Role => First.Agent ? "Agent" : "Main";
    public string Tokens => Source.Values.Total.ToString("N0");
    public string Hint => $"{Source.Name}   ·   {Role}   ·   {First.At.LocalDateTime:g}\n{Model}   ·   {Effort}   ·   {Tokens} tokens\nOpen session details";
    public override string ToString() => Hint;
}

public partial class ActivityPanel : UserControl
{
    private long weight;
    private int periodDigits, sessionDigits;
    private bool multiDay;
    private string fullRange = "", shortRange = "";

    internal event Action<Breakdown>? SessionOpened;
    internal int PeriodCount => PeriodRows.ItemCount;

    public ActivityPanel()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Fit();
        SessionRows.AddHandler(KeyDownEvent, SessionKeyDown, RoutingStrategies.Tunnel);
        Fit();
    }

    internal static string Range(DateTime start, DateTime end) => start == end ? start.ToString("MMM d, yyyy") :
        start.Year == end.Year ? $"{start:MMM d} – {end:MMM d, yyyy}" : $"{start:MMM d, yyyy} – {end:MMM d, yyyy}";

    internal void SetReport(Report report)
    {
        weight = report.All.Weight;
        fullRange = Range(report.Start, report.End);
        shortRange = report.Start.Year != report.End.Year ? $"{report.Start:yyyy} – {report.End:yyyy}" :
            report.Start == report.End ? $"{report.Start:MMM d}" : $"{report.Start:MMM d} – {report.End:MMM d}";
        ToolTip.SetTip(RangeCaption, fullRange);
        var peak = report.Periods.Max(p => p.Total);
        var step = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1, peak))));
        var scale = Math.Ceiling(peak / step) * step;
        periodDigits = peak.ToString("N0").Length;
        multiDay = report.Periods.Any(p => p.Start != p.End);
        EmptyChart.IsVisible = peak == 0;
        PeriodRows.IsVisible = PeriodLabels.IsVisible = peak > 0;
        PeriodRows.ItemsSource = peak == 0 ? Array.Empty<ActivityPeriod>() :
            report.Periods.Select(p => new ActivityPeriod(p, scale)).ToArray();
        ShowLatestOnLoad(PeriodRows);
        SelectRow(null);
    }

    private static void ShowLatestOnLoad(ListBox list)
    {
        list.LayoutUpdated -= ShowLatest;
        if (list.ItemCount > 0) list.LayoutUpdated += ShowLatest;
    }

    private static void ShowLatest(object? sender, EventArgs e)
    {
        // Chart View can hide the lists during a refresh. Wait for the new viewport,
        // then scroll once so later layout changes leave manual scrolling alone.
        if (sender is not ListBox { IsEffectivelyVisible: true, Scroll: ScrollViewer viewer } list ||
            viewer.Viewport.Height <= 0 || viewer.Extent.Height <= 0) return;
        list.LayoutUpdated -= ShowLatest;
        viewer.ScrollToEnd();
    }

    private void SetBarWidths(object? sender, EventArgs e)
    {
        if (sender is not Grid { DataContext: ActivityPeriod row } grid) return;
        var p = row.Source;
        grid.ColumnDefinitions = new ColumnDefinitions
        {
            new ColumnDefinition(p.Main, GridUnitType.Star),
            new ColumnDefinition(p.Agents, GridUnitType.Star),
            new ColumnDefinition(Math.Max(0, row.Scale - p.Total), GridUnitType.Star)
        };
    }

    internal void SelectRow(Breakdown? row)
    {
        LinkedPane.IsVisible = row != null;
        Grid.SetColumnSpan(ChartPane, row == null ? 2 : 1);
        SessionRows.SelectedIndex = -1;
        SessionRows.ItemsSource = null;
        if (row != null)
        {
            // Report entries are chronological. GroupBy keeps the first occurrence
            // order, including sessions whose model or effort changes between turns.
            var sessions = row.Entries.GroupBy(e => e.Session).Select(group =>
            {
                var entries = group.ToArray();
                var first = entries[0];
                var stats = Stats.From(entries);
                var note = $"{(first.Agent ? "Agent" : "Main")}  ·  {first.At.LocalDateTime:MMM d, HH:mm}";
                var source = new Breakdown(group.Key, Report.ProjectLabel(first.Project), note, stats,
                    Stats.Ratio(stats.Weight, weight), entries);
                return new ActivitySession(source,
                    entries.All(e => e.Model == first.Model) ? first.Model : "Mixed",
                    entries.All(e => e.Effort == first.Effort) ? first.Effort : "Mixed");
            }).ToArray();
            SessionCaption.Text = row.Name;
            SessionCount.Text = $"· {sessions.Length:N0}";
            ToolTip.SetTip(SessionCaption, SessionCaption.Text);
            sessionDigits = sessions.Length == 0 ? 0 : sessions.Max(s => s.Source.Values.Total).ToString("N0").Length;
            SessionRows.ItemsSource = sessions;
        }
        ShowLatestOnLoad(SessionRows);
        Fit();
    }

    private void SessionTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is not Control { DataContext: ActivitySession session }) return;
        e.Handled = true;
        SessionOpened?.Invoke(session.Source);
    }

    private void SessionKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space)) return;
        var session = (e.Source as Control)?.DataContext as ActivitySession ?? SessionRows.SelectedItem as ActivitySession;
        if (session == null) return;
        e.Handled = true;
        SessionOpened?.Invoke(session.Source);
    }

    private void Fit()
    {
        var width = Bounds.Width;
        var compact = width < 890;
        RangeCaption.Text = compact ? shortRange : fullRange;
        var size = compact ? 11.5 : width >= 1120 ? 14 : 13;
        var body = Bounds.Height - 64;
        // Avoid invalidating every cell when a splitter moves within the same size band.
        void Set(string key, object value)
        {
            if (!Resources.TryGetValue(key, out var old) || !Equals(old, value)) Resources[key] = value;
        }
        Set("ActivitySize", size);
        Set("ActivityLabelSize", compact ? 11d : 12d);
        Set("ActivityInset", new Thickness(compact ? 6 : 9, 0));
        Set("ActivityGap", compact ? 4d : 6d);
        Set("ActivityPeriodHeight", Math.Clamp(Math.Floor(body / 7), 27, 46));
        Set("ActivitySessionHeight", Math.Clamp(Math.Floor(body / 10), 25, 31));
        Set("ActivityDateWidth", size * (multiDay ? 8 : 4));
        Set("ActivityNumberWidth", Math.Min(Math.Max(66, width * .097), Math.Max(size * 4.7, size * .61 * periodDigits + 1)));
        Set("ActivityTokenWidth", Math.Min(Math.Max(80, width * .12), Math.Max(size * 4.7, size * .61 * sessionDigits + 1)));
    }
}
