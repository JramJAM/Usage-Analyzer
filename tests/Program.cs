using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsageAnalyzer;

internal static class TestRunner
{
    [STAThread]
    public static int Main(string[] args)
    {
        string? captures = null;
        bool native = args is ["--native"];
        if (args is ["--capture", var folder] && !Path.Exists(folder))
            captures = Directory.CreateDirectory(folder).FullName;
        else if (args.Length != 0 && !native)
            throw new ArgumentException("Use --capture with a new output folder, --native, or no arguments.");

        var home = Directory.CreateTempSubdirectory("usage-tests-");
        var original = Environment.GetEnvironmentVariable("CODEX_HOME");
        try
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", home.FullName);
            ReaderTests.Run();
            ReportTests.Run();
            CheckExport(home.FullName).GetAwaiter().GetResult();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var builder = native ? App.DesktopBuilder() : AppBuilder.Configure<App>().UseSkia()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            builder.SetupWithoutStarting();
            Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var passed = false;
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    var window = new MainWindow(false) { ShowActivated = false, ShowInTaskbar = false };
                    if (native) window.Opacity = 0;
                    window.Show();
                    try
                    {
                        window.UpdateLayout();
                        await Task.Delay(250); // Allow the first rendered frame to establish hit testing.
                        if (native)
                        {
                            string? backend = window.PlatformImpl?.GetType().Assembly.GetName().Name;
                            Console.WriteLine($"Window backend: {backend}");
                            if (OperatingSystem.IsLinux() && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY")))
                                Check(backend == "Avalonia.Wayland", "Expected a native Wayland window.");
                            window.LoadSnapshot(SampleUsage.Week(), SampleUsage.Today);
                            await Task.Delay(250);
                            Check(window.IsVisible && window.Rows.Items.Count == 4 && window.Bars.Bounds.Width > 0,
                                "Native dashboard layout");
                            await LicenseTests.RunNative(window);
                        }
                        else
                        {
                            LicenseTests.Run(window);
                            await Dashboard(window, captures);
                        }
                    }
                    finally { window.Close(); }
                    passed = true;
                }
                catch (Exception error) { Console.Error.WriteLine(error); }
                finally { stop.Cancel(); }
            });
            Dispatcher.UIThread.MainLoop(stop.Token);
            Console.WriteLine(passed ? $"Reader, report, export, license and {(native ? "native" : "headless")} dashboard tests passed."
                : "Dashboard run failed or timed out.");
            return passed ? 0 : 1;
        }
        finally
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", original);
            home.Delete(true);
        }
    }

    private static async Task CheckExport(string folder)
    {
        var report = Report.Build(SampleUsage.Week().Events, Section.Models, SampleUsage.Today, 7);
        var csv = Report.Csv(Section.Models, report.Rows.OrderBy(row => row.Name));
        string path = Path.Combine(folder, "usage.csv");
        await MainWindow.SaveCsv(path, csv + "longer old file");
        await MainWindow.SaveCsv(path, csv);
        Check(File.ReadAllText(path) == csv && Directory.GetFiles(folder).Length == 1,
            "Replacing a report leaves only the selected file with no stale trailing content.");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static async Task Dashboard(MainWindow window, string? captures)
    {
        static void Layout(Window view)
        {
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
            view.UpdateLayout();
        }

        async Task Capture(Window view, string name)
        {
            if (captures == null) return;
            Layout(view);
            await Task.Delay(250); // Let Fluent control transitions finish before rendering.
            Layout(view);
            using var target = new RenderTargetBitmap(new PixelSize((int)view.Bounds.Width, (int)view.Bounds.Height));
            target.Render(view);
            using var output = new FileStream(Path.Combine(captures, name + ".png"), FileMode.CreateNew);
            target.Save(output, PngBitmapEncoderOptions.Default);
        }

        void Click(Button button)
        {
            Check(button.IsEffectivelyVisible && button.IsEnabled, $"Unavailable button {button.Name}");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout(window);
        }

        async Task Dialog(Button button, string? capture = null)
        {
            Click(button);
            var dialog = window.OwnedWindows.OfType<Window>().Single();
            try
            {
                Layout(dialog);
                Check(dialog.IsVisible && dialog.Bounds.Width > 0 && dialog.Bounds.Height > 0,
                    $"Expected a visible dialog for {button.Name}");
                if (capture != null) await Capture(dialog, capture);
            }
            finally { dialog.Close(); }
            Layout(window);
            Check(window.IsVisible && !window.OwnedWindows.Any(), "Closing a dialog returns to the dashboard.");
        }

        Breakdown[] Rows() => window.Rows.Items.Cast<DisplayRow>().Select(r => r.Source).ToArray();
        void CheckBars()
        {
            Check(window.LimitBar.Bounds.Width < window.LimitBox.Bounds.Width,
                $"Account bar overflows its card ({window.LimitBar.Bounds}, {window.LimitBox.Bounds})");
            var bar = window.Rows.GetVisualDescendants().OfType<ProgressBar>().First();
            var holder = (Grid)bar.Parent!;
            Check(bar.Bounds.Left >= 0 && bar.Bounds.Right <= holder.Bounds.Width - 54 && bar.Bounds.Width > 0,
                $"Share bar overlaps another column ({bar.Bounds}, {holder.Bounds}, {bar.MinWidth}, {bar.Width})");
        }
        Layout(window);
        Check(window.Empty.IsVisible && !window.ExportButton.IsEnabled, "Empty reports cannot be exported.");
        var sample = SampleUsage.Week();
        window.LoadSnapshot(sample, SampleUsage.Today);
        Layout(window);
        Check(!window.Empty.IsVisible && window.ExportButton.IsEnabled && Rows().Length == 4 &&
            Rows().Sum(r => r.Values.Total) == sample.Events.Sum(e => e.Total), "Show the complete week by project.");
        Check(window.ActivityCard.IsVisible && window.Bars.Children.Count == 7 &&
            window.Dates.Children.Count == 7 && window.LimitBar.Value == 62, "Show daily activity and the weekly reading.");
        Check(window.ActualThemeVariant == ThemeVariant.Dark, "Expected dark mode.");
        await Capture(window, "projects");
        CheckBars();
        var first = window.Rows.GetVisualDescendants().OfType<Button>()
            .First(b => b.DataContext is DisplayRow row && row.Source == Rows()[0]);
        await Dialog(first, "details");
        Click(first);
        var details = window.OwnedWindows.OfType<InfoWindow>().Single();
        Click(details.Actions.Children.OfType<Button>().Single(b => Equals(b.Content, "Filter to project")));
        Check(Rows().Single().Share == 1 && window.ProjectFilter.SelectedIndex > 0, "Narrow the selection from row details.");
        window.ProjectFilter.SelectedIndex = 0;
        await Dialog(window.HelpButton);
        await Dialog(window.SourceButton);

        Click(window.Sort5);
        var totals = Rows().Select(r => r.Values.Total).Order().ToArray();
        Check(Rows().Select(r => r.Values.Total).SequenceEqual(totals.Reverse()), "Sort totals from largest to smallest.");
        Click(window.Sort5);
        Check(Rows().Select(r => r.Values.Total).SequenceEqual(totals), "Reverse the sort.");
        Click(window.ModelsButton);
        Check(Rows().Length == 4 && Rows().All(r => r.Entries.All(e => e.Model == r.Key)), "Show usage by model.");
        await Capture(window, "models");
        Click(window.ReasoningButton);
        Check(Rows().Length == 3 && Rows().All(r => r.Entries.All(e => e.Effort == r.Key)), "Show usage by effort.");
        Click(window.SubagentsButton);
        Check(Rows().Length == 7 && Rows().All(r => r.Values.AgentTokens > 0 && r.Values.Main > 0),
            "Show only parent threads with delegated work.");
        await Capture(window, "subagents");
        Click(window.SessionsButton);
        Check(Rows().Length == sample.Files && Rows().All(r => r.Values.Sessions == 1), "Show each session separately.");
        foreach (int index in new[] { 2, 3, 4 })
        {
            window.RangeFilter.SelectedIndex = index;
            Check(window.Bars.Children.Count is > 0 and <= 31 && Rows().Length == sample.Files, "Long-range chart buckets");
        }
        window.RangeFilter.SelectedIndex = 1;
        Click(window.ProjectsButton);

        window.ProjectFilter.SelectedIndex = 1;
        Check(Rows().Single().Name == "Field Notes", "Restrict the report to the selected project.");
        window.ModelFilter.SelectedIndex = window.ModelFilter.Items.Cast<object>().ToList()
            .FindIndex(item => item.ToString() == "gpt-5.4");
        window.RangeFilter.SelectedIndex = 0;
        Layout(window);
        var entry = Rows().Single().Entries.Single();
        Check(entry.Model == "gpt-5.4" && entry.At.LocalDateTime.Date == SampleUsage.Today &&
            window.Bars.Children.Count == 1 && window.LimitBar.Value == 62,
            "Combine project, model and date filters without changing account readings.");
        window.ProjectFilter.SelectedIndex = 4;
        Check(window.Empty.IsVisible && Rows().Length == 0 && !window.ExportButton.IsEnabled, "Handle no matching usage.");
        window.ProjectFilter.SelectedIndex = window.ModelFilter.SelectedIndex = 0;
        window.RangeFilter.SelectedIndex = 1;
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        Layout(window);
        Check(window.ActualThemeVariant == ThemeVariant.Light && Rows().Length == 4, "Switch theme and clear filters.");
        await Capture(window, "light");
        Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Layout(window);
        Check(window.Bounds.Size == new Size(720, 515) && window.Rows.Bounds.Height > 0 &&
            !window.ActivityCard.IsVisible && !window.LimitBox.IsVisible, "Keep the table usable at minimum size.");
        await Capture(window, "compact");
        CheckBars();
        var history = Directory.CreateDirectory(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")!, "sessions"));
        await File.WriteAllTextAsync(Path.Combine(history.FullName, "local.jsonl"),
            $$"""{"timestamp":"{{DateTimeOffset.Now:O}}","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":101,"output_tokens":42} } } }""");
        Click(window.RefreshButton);
        for (int i = 0; i < 200 && window.Loading.IsVisible; i++) await Task.Delay(20);
        Check(!window.Loading.IsVisible && window.TotalNumber.Text == "143" && Rows().Single().Name == "Unassigned",
            "Refresh app data from the isolated Codex home.");
    }
}
