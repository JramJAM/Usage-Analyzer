using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace UsageAnalyzer;

public partial class InfoWindow : Window
{
    public InfoWindow() => InitializeComponent();

    internal InfoWindow(string title, string heading, string summary) : this()
    {
        Title = title;
        Headline.Text = heading;
        Summary.Text = summary;
        if (Screens.Primary is { } screen)
            Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - 64);
    }

    internal static TextBlock Label(string text, string? style = null)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None };
        if (style != null) label.Classes.Add(style);
        return label;
    }

    internal StackPanel Card(string heading)
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(Label(heading, "h2"));
        Body.Children.Add(new Border { Classes = { "group" }, Child = content });
        return content;
    }

    internal static void Pair(StackPanel panel, string label, string value)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        row.Children.Add(Label(label, "secondary"));
        var number = Label(value, "value");
        Grid.SetColumn(number, 1);
        row.Children.Add(number);
        panel.Children.Add(row);
    }

    internal Button AddAction(string caption)
    {
        var button = new Button { Classes = { "accent" }, Content = caption, Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center };
        Actions.Children.Insert(Actions.Children.Count - 1, button);
        return button;
    }

    private void CloseClick(object? sender, RoutedEventArgs e) => Close();
}
