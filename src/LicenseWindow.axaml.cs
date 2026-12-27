using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace UsageAnalyzer;

public partial class LicenseWindow : Window
{
    public LicenseWindow()
    {
        InitializeComponent();
        using var resource = typeof(App).Assembly.GetManifestResourceStream("UsageAnalyzer.License")!;
        using var reader = new StreamReader(resource);
        Terms.Text = reader.ReadToEnd();
        Terms.CaretIndex = 0;
    }

    private void CloseClick(object? sender, RoutedEventArgs e) => Close();
}
