using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;

namespace UsageAnalyzer;

public sealed class UsageTrend : Control
{
    private IReadOnlyList<Period> periods = [];
    private IReadOnlyList<long> values = [];
    private Rect plot;
    private bool hourly;
    private string reading = "No data";

    internal event Action<int>? Inspected;
    internal int InspectedIndex { get; private set; } = -1;

    public UsageTrend()
    {
        Focusable = true;
        ClipToBounds = true;
        AutomationProperties.SetName(this, "Token usage over time");
        AutomationProperties.SetHelpText(this, "Use Left and Right to inspect periods, Home for the first and End for the last.");
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        ((IResourceHost)this).ResourcesChanged += (_, _) => InvalidateVisual();
        GotFocus += (_, _) => InvalidateVisual();
        LostFocus += (_, _) => InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TrendPeer(this);

    private sealed class TrendPeer(UsageTrend trend) : ControlAutomationPeer(trend), IValueProvider
    {
        public bool IsReadOnly => true;
        public string Value => ((UsageTrend)Owner).reading;
        public void SetValue(string? value) => throw new InvalidOperationException("The chart is read-only.");
    }

    internal void SetSeries(IReadOnlyList<Period> periods, IReadOnlyList<long> values)
    {
        if (periods.Count != values.Count) throw new ArgumentException("Each period needs one value.", nameof(values));
        this.periods = periods;
        this.values = values;
        hourly = periods.Count > 1 && periods[0].Start.Date == periods[^1].Start.Date;
        InspectedIndex = -1;
        if (values.Count == 0)
        {
            reading = "No data";
            AutomationProperties.SetItemStatus(this, reading);
            InvalidateVisual();
            return;
        }
        int peak = 0;
        for (int i = 1; i < values.Count; i++)
            if (values[i] > values[peak]) peak = i;
        Inspect(peak);
    }

    private void Inspect(int index)
    {
        if (index == InspectedIndex || index < 0 || index >= values.Count) return;
        InspectedIndex = index;
        var period = periods[index];
        string date = hourly ? period.Start.ToString("g") : ActivityPanel.Range(period.Start, period.End);
        reading = $"{date}, {values[index]:N0} tokens";
        AutomationProperties.SetItemStatus(this, reading);
        InvalidateVisual();
        Inspected?.Invoke(index);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || values.Count == 0) return;
        switch (e.Key)
        {
            case Key.Left: Inspect(InspectedIndex - 1); break;
            case Key.Right: Inspect(InspectedIndex + 1); break;
            case Key.Home: Inspect(0); break;
            case Key.End: Inspect(values.Count - 1); break;
            default: return;
        }
        e.Handled = true;
    }

    private void InspectAt(double x)
    {
        if (plot.Width <= 0 || values.Count == 0) return;
        double fraction = Math.Clamp((x - plot.Left) / plot.Width, 0, 1);
        Inspect((int)Math.Round(fraction * (values.Count - 1)));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        InspectAt(e.GetPosition(this).X);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        InspectAt(e.GetPosition(this).X);
        e.Handled = true;
    }

    private static string Compact(double n) => n switch
    {
        >= 1e12 => $"{n / 1e12:0.##}T",
        >= 1e9 => $"{n / 1e9:0.##}B",
        >= 1e6 => $"{n / 1e6:0.##}M",
        >= 1e3 => $"{n / 1e3:0.##}K",
        _ => n.ToString("0")
    };

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush
            ? brush : TextElement.GetForeground(this) ?? Brushes.Transparent;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var box = new Rect(Bounds.Size);
        context.DrawRectangle(Brushes.Transparent, null, box);
        var ink = Brush("AccentInk");
        if (IsFocused) context.DrawRectangle(null, new Pen(ink, 1.5), box.Deflate(1), 4, 4);
        if (values.Count == 0) return;

        var text = Brush("SystemControlForegroundBaseMediumHighBrush");
        var face = new Typeface(TextElement.GetFontFamily(this));
        double fontSize = Math.Max(12, TextElement.GetFontSize(this) - 1);
        FormattedText Label(string s) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, fontSize, text);

        double peak = values.Max();
        double unit = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1, peak / 4))));
        double step = Math.Max(1, Math.Ceiling(peak / 4 / unit) * unit);
        int intervals = Math.Clamp((int)Math.Ceiling(peak / step), 2, 4);
        var ticks = Enumerable.Range(0, intervals + 1).Select(i => Label(Compact(i * step))).ToArray();
        string format = hourly ? "t" : (periods[^1].Start - periods[0].Start).TotalDays >= 365 ? "MMM d, yy" : "MMM d";
        var dates = periods.Select(p => Label(p.Start.ToString(format))).ToArray();
        double left = Math.Max(ticks.Max(t => t.Width) + 18, dates[0].Width / 2 + 5);
        double top = Math.Max(11, ticks[0].Height / 2 + 3);
        double width = box.Width - left - Math.Max(10, dates[^1].Width / 2 + 5);
        double height = box.Height - top - dates[0].Height - 16;
        if (width <= 0 || height <= 0) return;
        plot = new Rect(left, top, width, height);
        double X(int i) => left + width * (values.Count == 1 ? .5 : (double)i / (values.Count - 1));

        bool contrast = Application.Current is App { HighContrast: true };
        var grid = new Pen(Brush("SystemControlBackgroundBaseLowBrush"));
        for (int i = 0; i <= intervals; i++)
        {
            double y = plot.Bottom - height * i / intervals;
            context.DrawLine(grid, new Point(left, y), new Point(plot.Right, y));
            context.DrawText(ticks[i], new Point(left - 11 - ticks[i].Width, y - ticks[i].Height / 2));
        }
        // Use one regular stride and reserve the final label even for uneven ranges.
        double gap = dates.Max(d => d.Width) + 24;
        int last = dates.Length - 1;
        int stride = Math.Max(1, (int)Math.Ceiling(last * gap / width));
        for (int i = 0; i <= last; i++)
        {
            if (i != last && (i % stride != 0 || X(last) - X(i) < gap)) continue;
            context.DrawText(dates[i], new Point(X(i) - dates[i].Width / 2, plot.Bottom + 10));
        }

        var points = values.Select((v, i) => new Point(X(i), plot.Bottom - height * v / (intervals * step))).ToArray();
        if (points.Length > 1)
        {
            if (!contrast && peak > 0 && ink is ISolidColorBrush solid)
            {
                var color = solid.Color;
                var fade = new LinearGradientBrush
                {
                    StartPoint = RelativePoint.TopLeft,
                    EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(45, color.R, color.G, color.B), 0),
                        new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1)
                    }
                };
                context.DrawGeometry(fade, null, Curve(points, plot.Bottom));
            }
            context.DrawGeometry(null, new Pen(ink, 2.25), Curve(points, null));
        }
        var selected = points[InspectedIndex];
        using (context.PushOpacity(contrast ? 1 : .55))
            context.DrawLine(new Pen(ink, 1, new DashStyle([4, 4], 0)), new Point(selected.X, top), new Point(selected.X, plot.Bottom));
        var paper = Brush("SystemControlPageBackgroundChromeLowBrush");
        var rim = new Pen(ink, 1.5);
        foreach (var point in points) context.DrawEllipse(paper, rim, point, 2.75, 2.75);
        if (!contrast)
            using (context.PushOpacity(.18)) context.DrawEllipse(ink, null, selected, 10, 10);
        context.DrawEllipse(ink, new Pen(paper, 2), selected, 5.5, 5.5);
    }

    private static StreamGeometry Curve(Point[] points, double? baseline)
    {
        // Harmonic-mean tangents on equal intervals keep each segment between its two samples.
        double Slope(int i)
        {
            if (i == 0) return points[1].Y - points[0].Y;
            if (i == points.Length - 1) return points[^1].Y - points[^2].Y;
            double a = points[i].Y - points[i - 1].Y, b = points[i + 1].Y - points[i].Y;
            return a * b <= 0 ? 0 : 2 * a * b / (a + b);
        }
        var geometry = new StreamGeometry();
        using var path = geometry.Open();
        path.BeginFigure(points[0], baseline.HasValue);
        for (int i = 1; i < points.Length; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            double dx = (b.X - a.X) / 3;
            path.CubicBezierTo(new Point(a.X + dx, a.Y + Slope(i - 1) / 3),
                new Point(b.X - dx, b.Y - Slope(i) / 3), b, true);
        }
        if (baseline is double y)
        {
            path.LineTo(new Point(points[^1].X, y), true);
            path.LineTo(new Point(points[0].X, y), true);
        }
        path.EndFigure(baseline.HasValue);
        return geometry;
    }
}
