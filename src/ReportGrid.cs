using Avalonia;
using Avalonia.Controls;

namespace UsageAnalyzer;

// Give column headings, virtualized rows and the selection total the same layout.
// A Grid must own its ColumnDefinitions, so share the proportions, not the instances.
public sealed class ReportGrid : Grid
{
    public static readonly StyledProperty<string> LayoutModeProperty =
        AvaloniaProperty.Register<ReportGrid, string>(nameof(LayoutMode), "Summary");

    public string LayoutMode
    {
        get => GetValue(LayoutModeProperty);
        set => SetValue(LayoutModeProperty, value);
    }

    public ReportGrid()
    {
        Margin = new Thickness(9, 0, 5, 0);
        ColumnSpacing = 5;
        SetColumns();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LayoutModeProperty) SetColumns();
    }

    private void SetColumns() => ColumnDefinitions = new ColumnDefinitions(LayoutMode switch
    {
        "Threads" => "1.5*,2*,1.35*,1*,0,1*,0.85*,1*,16",
        "Sessions" => "1.38*,1.85*,1.03*,0.95*,0.95*,0.92*,0.98*,1*,16",
        _ => "1.38*,0.8*,1.4*,1*,1*,0.93*,1*,1.08*,16"
    });
}

internal sealed record DisplayRow(Breakdown? Source, string Name, string Note, double Bar,
    string Share, string Input, string Cached, string Output, string Reasoning, string Total)
{
    public bool ShowBar => Source != null;
    public string Description => Source?.Description ?? $"Selection, {Total} tokens";
    public override string ToString() => Description;
}
