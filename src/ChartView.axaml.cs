using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using static UsageAnalyzer.MainWindow;

namespace UsageAnalyzer;

internal sealed record RankedItem(Breakdown Row, long Tokens, long Denominator)
{
    public string Name => Row.Name;
    public double Bar => Stats.Ratio(Tokens, Denominator);
    public string Count => Short(Tokens);
    public string Share => Denominator == 0 ? "—" : Percent(Bar);
    public string Description => $"{Name} · {Tokens:N0} tokens · {Share}\nOpen details";
}

public partial class ChartView : UserControl
{
    private Report? report;
    private long[] values = [];
    internal Section Grouping => (Section)GroupFilter.SelectedIndex;
    internal IReadOnlyList<Breakdown> RankedRows { get; private set; } = [];
    internal event Action? GroupingChanged;
    internal event Action<Breakdown>? RowOpened;

    public ChartView()
    {
        InitializeComponent();
        GroupFilter.ItemsSource = new[] { "Projects", "Models", "Reasoning" };
        GroupFilter.SelectedIndex = 0;
        GroupFilter.SelectionChanged += (_, _) => GroupingChanged?.Invoke();
        foreach (var button in new[] { TotalMetric, WeightMetric, AgentMetric })
            button.IsCheckedChanged += (_, _) =>
            {
                // Avalonia may notify the new button before clearing the previous one.
                if (button.IsChecked != true) return;
                metric = button == WeightMetric ? Metric.Weight : button == AgentMetric ? Metric.Agents : Metric.Total;
                UpdateMetric();
            };
        Trend.Inspected += Inspect;
        SizeChanged += (_, _) => Fit();
    }

    internal void SetReport(Report data, bool missing)
    {
        report = data;
        NoData.IsVisible = data.Rows.Count == 0;
        Scroller.IsVisible = !NoData.IsVisible;
        NoDataTitle.Text = missing ? "No session logs found" : "No usage in this selection";
        NoDataHint.Text = missing ? "Open Data source and choose your Codex folder." :
            "Try All time or clear the project and model filters.";
        var all = data.All;
        Range.Text = ActivityPanel.Range(data.Start, data.End);
        void Summary(RadioButton button, TextBlock label, string name, long value, string note)
        {
            label.Text = Short(value);
            string detail = $"{name} · {value:N0} tokens · {note}";
            AutomationProperties.SetName(button, detail);
            ToolTip.SetTip(button, detail + "\nSelect to chart this count.");
        }
        SessionNote.Text = $"{all.Sessions:N0} {(all.Sessions == 1 ? "session" : "sessions")}";
        WeightNote.Text = $"{Percent(Stats.Ratio(all.Weight, all.Total))} of total";
        AgentNote.Text = $"{Percent(all.AgentFraction)} of total";
        Summary(TotalMetric, TotalCount, "Total tokens", all.Total, SessionNote.Text);
        Summary(WeightMetric, WeightCount, "New input + output", all.Weight, WeightNote.Text);
        Summary(AgentMetric, AgentCount, "Subagent tokens", all.AgentTokens, AgentNote.Text);
        UpdateMix(all);
        UpdateMetric();
    }

    private enum Metric { Total, Weight, Agents }
    private Metric metric;

    private void UpdateMetric()
    {
        if (report == null) return;
        long Count(Stats s) => metric switch
        {
            Metric.Weight => s.Weight, Metric.Agents => s.AgentTokens, _ => s.Total
        };
        var periods = report.ChartPeriods();
        values = periods.Select(p => metric switch
        {
            Metric.Weight => p.Weight, Metric.Agents => p.Agents, _ => p.Total
        }).ToArray();
        string title = metric switch
        {
            Metric.Weight => "New input + output", Metric.Agents => "Subagent tokens", _ => "Total tokens"
        };
        TrendTitle.Text = periods[0].Start.Date == periods[^1].Start.Date ? "Hourly activity" :
            periods[0].Start == periods[0].End ? "Daily activity" : $"Activity per {(periods[0].End - periods[0].Start).Days + 1:N0} days";
        BarTitle.Text = title;
        AutomationProperties.SetName(Trend, title + " over time");
        long total = Count(report.All);
        Trend.IsVisible = PointDate.IsVisible = PointValue.IsVisible = total > 0;
        NoMetric.IsVisible = total == 0;
        NoMetric.Text = $"No {title.ToLowerInvariant()} in this selection.";
        Trend.SetSeries(periods, values);
        RankedRows = report.Rows.OrderByDescending(row => Count(row.Values)).ThenBy(row => row.Name).ToArray();
        RankList.ItemsSource = RankedRows.Select(row => new RankedItem(row, Count(row.Values), total)).ToArray();
        BarScroll.Offset = default;
    }

    private void Inspect(int index)
    {
        if (report == null) return;
        var period = report.ChartPeriods()[index];
        string date = report.Start == report.End ? period.Start.ToString("t") :
            period.Start == period.End ? period.Start.ToString("ddd, MMM d") : period.Label;
        PointDate.Text = values[index] == values.Max() ? $"Peak  ·  {date}" : date;
        PointValue.Text = $"{values[index]:N0} tokens";
    }

    private void OpenRank(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RankedItem item }) RowOpened?.Invoke(item.Row);
    }

    private void UpdateMix(Stats all)
    {
        MixCount.Text = Short(all.Total);
        double angle = -Math.PI / 2;
        void Slice(Avalonia.Controls.Shapes.Path arc, TextBlock count, TextBlock share, long tokens)
        {
            double fraction = Stats.Ratio(tokens, all.Total);
            count.Text = Short(tokens);
            share.Text = Percent(fraction);
            ToolTip.SetTip(count, $"{tokens:N0} tokens");
            double sweep = Math.Tau * fraction;
            arc.Data = RingArc(angle, sweep);
            angle += sweep;
        }
        Slice(CacheArc, CacheCount, CacheShare, all.Cached);
        Slice(NewArc, NewCount, NewShare, all.Fresh);
        Slice(OutArc, OutCount, OutShare, all.Output);
    }

    private static Geometry? RingArc(double start, double sweep)
    {
        if (sweep <= 0) return null;
        if (sweep >= Math.Tau) return new EllipseGeometry(new Rect(11, 11, 158, 158));
        // Leave a small gap without swallowing very small slices.
        double gap = Math.Min(.018, sweep / 5);
        static Point At(double a) => new(90 + 79 * Math.Cos(a), 90 + 79 * Math.Sin(a));
        var arc = new StreamGeometry();
        using var path = arc.Open();
        path.BeginFigure(At(start + gap), false);
        path.ArcTo(At(start + sweep - gap), new Size(79, 79), 0, sweep - 2 * gap > Math.PI,
            SweepDirection.Clockwise);
        path.EndFigure(false);
        return arc;
    }

    private void Fit()
    {
        bool stack = Bounds.Width < 980;
        bool tight = stack || Bounds.Height < 640;
        Dashboard.Classes.Set("tight", tight);
        var gap = tight ? 10 : 14;
        Dashboard.Margin = new Thickness(tight ? 10 : 18, tight ? 10 : 16);
        Dashboard.RowSpacing = Metrics.ColumnSpacing = Comparisons.ColumnSpacing = gap;
        Dashboard.Height = Math.Max(Bounds.Height - Dashboard.Margin.Top * 2, stack ? 770 : 552);
        Dashboard.RowDefinitions[2].Height = stack ? new GridLength(442) : GridLength.Star;
        if (stack != (Comparisons.RowDefinitions.Count == 2))
        {
            Comparisons.ColumnDefinitions = new ColumnDefinitions(stack ? "*" : "1.32*,*");
            Comparisons.RowDefinitions = new RowDefinitions(stack ? "*,*" : "*");
            Comparisons.RowSpacing = gap;
            Grid.SetColumn(MixPanel, stack ? 0 : 1);
            Grid.SetRow(MixPanel, stack ? 1 : 0);
        }
    }
}
