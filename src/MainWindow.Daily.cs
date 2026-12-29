using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace UsageAnalyzer;

public partial class MainWindow
{
    private bool dailyDirty;

    // Only the seven-day summary has one column per day. Keep the full report
    // scrollable for large project sets, with the comparison limited to four rows high.
    private void FitDaily()
    {
        Daily.IsVisible = Bounds.Height >= 930 && ReportArea.Bounds.Width >= 810 &&
            TotalRow.IsVisible && displayed.Count > 1 && report?.Periods.Count == 7;
        if (!Daily.IsVisible || !dailyDirty || report == null) return;
        dailyDirty = false;
        const string columns = "1.4*,*,*,*,*,*,*,*";
        DayLabels.Children.Clear();
        DayLabels.ColumnDefinitions = new ColumnDefinitions(columns);
        DayLabels.ColumnSpacing = 2;
        DayLabels.Height = 30;
        DayLabels.Children.Add(new TextBlock { Text = "Daily tokens", Classes = { "secondary" }, Margin = new Thickness(8, 0) });
        for (int day = 0; day < 7; day++)
        {
            var label = new TextBlock { Text = report.Periods[day].Label, Classes = { "secondary" },
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 0) };
            Grid.SetColumn(label, day + 1);
            DayLabels.Children.Add(label);
        }
        var values = new long[displayed.Count, 7];
        long peak = 1;
        for (int i = 0; i < displayed.Count; i++)
        {
            foreach (var entry in displayed[i].Entries)
            {
                int day = (entry.At.LocalDateTime.Date - report.Start).Days;
                values[i, day] += entry.Total;
                peak = Math.Max(peak, values[i, day]);
            }
        }
        for (int i = 0; i < displayed.Count; i++)
        {
            var cells = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 2 };
            var row = displayed[i];
            var name = new TextBlock { Text = row.Name, Margin = new Thickness(8, 0), FontSize = 12 };
            ToolTip.SetTip(name, row.Name);
            cells.Children.Add(name);
            for (int day = 0; day < 7; day++)
            {
                long tokens = values[i, day];
                var fill = new Border { Opacity = .3 * tokens / peak, Classes = { "heat" } };
                var count = new TextBlock { Text = tokens > 0 ? tokens.ToString("N0") : "—",
                    Margin = new Thickness(7, 0), Classes = { "count" } };
                var cell = new Panel { Children = { fill, count } };
                ToolTip.SetTip(cell, $"{row.Name} · {report.Periods[day].Label} · {tokens:N0} tokens");
                Grid.SetColumn(cell, day + 1);
                cells.Children.Add(cell);
            }
            var button = new Button { Content = cells, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                Padding = default, Height = 32, Classes = { "bare" } };
            int index = i;
            button.Click += (_, _) =>
            {
                Rows.SelectedIndex = index;
                Rows.ScrollIntoView(index);
            };
            DayRows.Children.Add(button);
        }
    }
}
