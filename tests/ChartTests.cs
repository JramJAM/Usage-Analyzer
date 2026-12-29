using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsageAnalyzer;

internal static class ChartTests
{
    internal static void Run(MainWindow window)
    {
        var charts = window.Charts;
        var initialRow = window.Rows.SelectedIndex;
        var sample = SampleUsage.Week();

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        void Layout()
        {
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
            window.UpdateLayout();
        }

        void Inspect(Key key, int expected)
        {
            charts.Trend.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
            Check(charts.Trend.InspectedIndex == expected, $"Inspect period {expected} with {key}.");
        }

        void Ranking(Section section, Func<Stats, long> metric)
        {
            Layout();
            var report = Report.Build(sample.Events, section, SampleUsage.Today, 7);
            Check(charts.RankedRows.Select(r => r.Key).SequenceEqual(
                report.Rows.OrderByDescending(r => metric(r.Values)).Select(r => r.Key)),
                $"Rank all {section} rows by the selected metric.");
            Inspect(Key.Home, 0);
            var first = Stats.From(sample.Events.Where(e => e.At.LocalDateTime.Date == report.Start));
            Check(AutomationProperties.GetItemStatus(charts.Trend)?.Contains($"{metric(first):N0} tokens") == true,
                "The timeline and ranked bars must use the same metric.");
        }

        window.Rows.SelectedIndex = 1;
        var target = window.ChartMode.TranslatePoint(new Point(12, 12), window)!.Value;
        window.MouseMove(target, RawInputModifiers.None);
        window.MouseDown(target, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(target, MouseButton.Left, RawInputModifiers.None);
        Ranking(Section.Projects, v => v.Total);
        Check(charts.Trend.IsEffectivelyVisible && !window.Rows.IsEffectivelyVisible, "Show Chart View alone.");
        Inspect(Key.Right, 1);
        Inspect(Key.Left, 0);
        Inspect(Key.End, 6);
        window.MouseMove(charts.Trend.TranslatePoint(new Point(2, 32), window)!.Value, RawInputModifiers.None);
        Check(charts.Trend.InspectedIndex == 0 && charts.PointValue.Text == "290,190 tokens",
            "Pointer inspection shows the exact count for the first day.");
        window.MouseMove(new Point(840, 14), RawInputModifiers.None);
        charts.GroupFilter.SelectedIndex = 2;
        charts.WeightMetric.IsChecked = true;
        Ranking(Section.Reasoning, v => v.Weight);
        window.PowerMode.IsChecked = true;
        Layout();
        Check(window.Rows.IsEffectivelyVisible && window.Rows.SelectedIndex == 1 &&
            window.InspectorTitle.Text == "Harbor", "Retain the selected Power View project.");
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Tab, KeyModifiers = KeyModifiers.Control });
        Layout();
        Check(charts.IsEffectivelyVisible && charts.GroupFilter.SelectedIndex == 2 && charts.WeightMetric.IsChecked == true,
            "Ctrl+Tab restores chart grouping and metric.");

        charts.GroupFilter.SelectedIndex = 1;
        charts.TotalMetric.IsChecked = true;
        Ranking(Section.Models, v => v.Total);
        var model = charts.RankedRows[0].Key;
        charts.RankList.GetVisualDescendants().OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout();
        var details = window.OwnedWindows.OfType<InfoWindow>().Single();
        details.Actions.Children.OfType<Button>().Single(b => Equals(b.Content, "Filter to model"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout();
        Check(window.ProjectFilter.SelectedIndex == 0 && window.ModelFilter.SelectedItem?.ToString() == model &&
            charts.RankedRows.Single().Key == model, "Filter by the chart model while Power View groups by project.");

        window.ModelFilter.SelectedIndex = 0;
        charts.GroupFilter.SelectedIndex = 0;
        charts.AgentMetric.IsChecked = true;
        Ranking(Section.Projects, v => v.AgentTokens);
        window.ProjectFilter.SelectedIndex = 4; // Swatches has no delegated work or events today.
        Layout();
        Check(charts.NoMetric.IsEffectivelyVisible && !charts.NoData.IsVisible && charts.RankedRows.Single().Name == "Swatches",
            "Distinguish zero subagent tokens from missing usage.");
        window.RangeFilter.SelectedIndex = 0;
        Layout();
        Check(charts.NoData.IsEffectivelyVisible && !charts.NoMetric.IsEffectivelyVisible && charts.RankedRows.Count == 0 &&
            !window.ExportButton.IsEnabled, "Clear chart results and disable export when no events match.");
        window.ProjectFilter.SelectedIndex = 1;
        charts.TotalMetric.IsChecked = true;
        Layout();
        Inspect(Key.End, 23);
        window.RangeFilter.SelectedIndex = 3;
        Layout();
        Inspect(Key.End, 29);
        Check(charts.TrendTitle.Text == "Activity per 3 days", "Show the bucket size for a longer date range.");
        window.RangeFilter.SelectedIndex = 0;
        window.PowerMode.IsChecked = true;
        Layout();
        Check(window.Rows.ItemCount == 1 && window.ActivityCard.PeriodCount == 1 && window.ExportButton.IsEnabled,
            "Power View shares filters and keeps a daily period for Today.");
        window.ProjectFilter.SelectedIndex = 0;
        window.RangeFilter.SelectedIndex = 1;
        window.Rows.SelectedIndex = initialRow;
        Layout();
    }
}
