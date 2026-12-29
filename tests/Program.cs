using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Input;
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
            PaletteLibraryTests.Run();
            CheckExport(home.FullName).GetAwaiter().GetResult();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var builder = native ? App.DesktopBuilder() : AppBuilder.Configure<App>().UseSkia()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            builder.SetupWithoutStarting();
            var app = (App)Application.Current!;
            string preferences = Path.Combine(home.FullName, "settings");
            app.LoadAppearance(preferences, app.PlatformSettings!.GetColorValues());
            if (!native)
            {
                ThemeTests.Run();
                ThemeTests.CheckPersistence(app, preferences);
                Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            }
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
                            var colors = Application.Current!.PlatformSettings!.GetColorValues();
                            Console.WriteLine($"Window backend: {backend}, mode: {window.ActualThemeVariant}, accent: {colors.AccentColor1}.");
                            Check(Application.Current.RequestedThemeVariant == ThemeVariant.Default &&
                                window.ActualThemeVariant == (colors.ThemeVariant == PlatformThemeVariant.Dark ? ThemeVariant.Dark : ThemeVariant.Light),
                                "Follow the current system application appearance.");
                            if (OperatingSystem.IsWindows() && colors.ContrastPreference != ColorContrastPreference.High)
                                Check(window.TryFindResource("SystemAccentColor", window.ActualThemeVariant, out var accent) &&
                                      Equals(accent, colors.AccentColor1), "Fluent uses the Windows accent.");
                            if (OperatingSystem.IsLinux() && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY")))
                                Check(backend == "Avalonia.Wayland", "Expected a native Wayland window.");
                            window.LoadSnapshot(SampleUsage.Week(), SampleUsage.Today);
                            await Task.Delay(250);
                            Check(window.IsVisible && window.Rows.Items.Count == 4 && window.ActivityCard.Bounds.Width > 0,
                                "Native dashboard layout");
                            window.ChartMode.IsChecked = true;
                            window.UpdateLayout();
                            Check(window.Charts.Trend.IsEffectivelyVisible && window.Charts.Trend.Bounds.Width > 0 &&
                                window.Charts.RankedRows.Count == 4, "Native Chart View layout");
                            window.PowerMode.IsChecked = true;
                            window.UpdateLayout();
                            if (colors.ContrastPreference != ColorContrastPreference.High)
                            {
                                var initial = window.ActualThemeVariant;
                                window.AppearanceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                var selected = window.ActualThemeVariant;
                                Check(selected != initial, "Change the native window mode.");
                                app.RequestedThemeVariant = ThemeVariant.Default;
                                app.LoadAppearance(preferences, colors);
                                Check(window.ActualThemeVariant == selected, "Restore the saved mode on startup.");
                                window.AppearanceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                app.LoadAppearance(preferences, colors);
                                Check(window.ActualThemeVariant == initial && app.RequestedThemeVariant == initial,
                                    "Switching back keeps an explicit mode.");
                                app.ChoosePalette(null);
                                app.LoadAppearance(preferences, colors);
                                Check(app.RequestedThemeVariant == ThemeVariant.Default, "Remember an explicit reset.");
                                var palette = app.Palettes.Themes[0];
                                Check(app.ChoosePalette(palette) && app.ToggleMode() &&
                                    app.SelectedPalette == app.Palettes.Partner(palette) && app.ChoosePalette(null),
                                    "Apply a native palette, switch to its partner and restore System Default.");
                            }
                            await LicenseTests.RunNative(window);
                        }
                        else
                        {
                            LicenseTests.Run(window);
                            await Dashboard(window, captures);
                        }
                    }
                    finally { window.Close(); }
                    await CheckActivityScroll(home.FullName);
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

    private static async Task CheckActivityScroll(string home)
    {
        var history = Directory.CreateDirectory(Path.Combine(home, "sessions"));
        void AddProject(string folder, int tokens) =>
            File.WriteAllText(Path.Combine(history.FullName, $"{folder}.jsonl"),
                $$"""{"type":"session_meta","payload":{"cwd":"/examples/{{folder}}/Notes"} }""" + "\n" +
                $$"""{"timestamp":"{{DateTimeOffset.Now:O}}","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":{{tokens}},"output_tokens":5} } } }""");
        AddProject("west", 500);
        for (int i = 0; i < 30; i++)
        {
            var at = DateTimeOffset.Now.AddHours(-i);
            File.WriteAllText(Path.Combine(history.FullName, $"scroll-{i}.jsonl"),
                $$"""{"timestamp":"{{at:O}}","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":100,"output_tokens":5} } } }""");
        }

        var window = new MainWindow { ShowActivated = false, ShowInTaskbar = false, Opacity = 0, Height = 700 };
        window.RangeFilter.SelectedIndex = 2; // Make both tables overflow even at the default text size.
        var lists = new[] { window.ActivityCard.PeriodRows, window.ActivityCard.SessionRows };
        async Task CheckLatest(string action)
        {
            for (int i = 0; i < 250; i++)
            {
                await Task.Delay(20);
                window.UpdateLayout();
                if (!window.Loading.IsVisible && lists.All(list => list.ItemCount >= 30 &&
                    list.Scroll is ScrollViewer viewer && viewer.ScrollBarMaximum.Y > 0 &&
                    Math.Abs(viewer.Offset.Y - viewer.ScrollBarMaximum.Y) < 1 &&
                    list.ContainerFromIndex(list.ItemCount - 1) != null)) return;
            }
            throw new InvalidOperationException($"Expected both tables at the bottom after {action}. " +
                string.Join(", ", lists.Select(list => $"{list.Name} {list.Scroll?.Offset.Y}/{list.Scroll?.Extent.Height}")));
        }

        window.Show();
        try
        {
            await CheckLatest("opening");
            foreach (var list in lists) list.Scroll!.Offset = default;
            window.UpdateLayout();
            await Task.Delay(100);
            Check(lists.All(list => list.Scroll!.Offset.Y == 0), "Allow scrolling back through earlier activity.");
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F5 });
            await CheckLatest("F5");
            foreach (var list in lists) list.Scroll!.Offset = default;
            window.ChartMode.IsChecked = true;
            window.UpdateLayout();
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F5 });
            for (int i = 0; i < 250 && window.Loading.IsVisible; i++) await Task.Delay(20);
            Check(!window.Loading.IsVisible, "Finish the refresh while Power View is hidden.");
            window.PowerMode.IsChecked = true;
            await CheckLatest("F5 in Chart View");

            // A new project changes both the selected project's rank and its display name.
            window.Rows.SelectedIndex = 1;
            Check(window.InspectorTitle.Text == "Notes", "Select the second project before refreshing.");
            AddProject("east", 1000);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F5 });
            for (int i = 0; i < 250 && window.Loading.IsVisible; i++) await Task.Delay(20);
            window.UpdateLayout();
            Check(window.Rows.SelectedIndex == 2 &&
                (window.Rows.SelectedItem as DisplayRow)?.Source?.Key == "/examples/west/Notes" &&
                window.InspectorTitle.Text == "Notes (2)" &&
                window.ActivityCard.SessionRows.Items.Cast<ActivitySession>().Single().Source.Key == "west",
                "F5 keeps the selected project, inspector and linked sessions together after reordering.");
            window.LoadSnapshot(SampleUsage.Week(), SampleUsage.Today);
            Check(window.Rows.SelectedIndex == 0, "Select the first available project if the old one disappeared.");
        }
        finally { window.Close(); }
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

        async Task Capture(Window view, string name, int scale = 1)
        {
            if (captures == null) return;
            Layout(view);
            await Task.Delay(250); // Let Fluent control transitions finish before rendering.
            Layout(view);
            using var target = new RenderTargetBitmap(new PixelSize((int)view.Bounds.Width * scale, (int)view.Bounds.Height * scale),
                new Vector(96 * scale, 96 * scale));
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
                if (capture != null) await Capture(dialog, capture, 2);
            }
            finally { dialog.Close(); }
            Layout(window);
            Check(window.IsVisible && !window.OwnedWindows.Any(), "Closing a dialog returns to the dashboard.");
        }

        Breakdown[] Rows() => window.Rows.Items.Cast<DisplayRow>().Select(r => r.Source!).ToArray();
        void CheckBars()
        {
            Check(window.LimitBar.Bounds.Width < window.LimitBox.Bounds.Width,
                $"Account bar overflows its card ({window.LimitBar.Bounds}, {window.LimitBox.Bounds})");
            var bar = window.Rows.GetVisualDescendants().OfType<ProgressBar>().First();
            var holder = (Grid)bar.Parent!;
            Check(bar.Bounds.Left >= 0 && bar.Bounds.Right <= holder.Bounds.Width - 46 && bar.Bounds.Width > 0,
                $"Share bar overlaps another column ({bar.Bounds}, {holder.Bounds}, {bar.MinWidth}, {bar.Width})");
        }
        Layout(window);
        Check(window.Empty.IsVisible && !window.ExportButton.IsEnabled, "Empty reports cannot be exported.");
        void KeyPress(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
            Layout(window);
        }
        var sample = SampleUsage.Week();
        window.LoadSnapshot(sample, SampleUsage.Today);
        Layout(window);
        Check(!window.Empty.IsVisible && window.ExportButton.IsEnabled && Rows().Length == 4 &&
            Rows().Sum(r => r.Values.Total) == sample.Events.Sum(e => e.Total), "Show the complete week by project.");
        Check(window.ActivityCard.IsVisible && window.ActivityCard.PeriodCount == 7 &&
            window.ActivityCard.SessionRows.ItemCount == 10 && window.LimitBar.Value == 62, "Show daily activity and the weekly reading.");
        Check(window.ActualThemeVariant == ThemeVariant.Dark, "Expected dark mode.");
        await Capture(window, "projects", 2);
        await Capture(window, "default");
        await ThemeTests.CheckPicker(window, Capture);
        window.ChartMode.IsChecked = true;
        Layout(window);
        await Capture(window, "charts", 2);
        await Capture(window, "chart-preview");
        Click(window.AppearanceButton);
        await Capture(window, "chart-light");
        Click(window.AppearanceButton);
        window.Width = 1024;
        window.Height = 700;
        Layout(window);
        await Capture(window, "chart-small");
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        window.RangeFilter.SelectedIndex = 0;
        Layout(window);
        Check(window.Charts.Trend.Bounds.Height >= 150 && window.Charts.Scroller.ScrollBarMaximum.Y > 0,
            "Keep the hourly plot readable and the lower charts reachable at minimum size.");
        await Capture(window, "chart-hourly");
        window.RangeFilter.SelectedIndex = 1;
        window.Width = 1280;
        window.Height = 800;
        window.PowerMode.IsChecked = true;
        Layout(window);
        ChartTests.Run(window);
        ThemeTests.CheckWindow(window);
        Layout(window);
        CheckBars();
        var first = window.DetailsButton;
        await Dialog(first, "details");
        Click(first);
        var details = window.OwnedWindows.OfType<InfoWindow>().Single();
        Click(details.Actions.Children.OfType<Button>().Single(b => Equals(b.Content, "Filter to project")));
        Check(Rows().Single().Share == 1 && window.ProjectFilter.SelectedIndex > 0, "Narrow the selection from row details.");
        window.ProjectFilter.SelectedIndex = 0;
        Check(window.InspectorTitle.Text == "Field Notes" && window.Inspector.IsVisible &&
            window.TotalNumber.Text == "3,099,570" && window.WeightNumber.Text == "1,000,284",
            "Exact totals and the initial inspector must reflect the same sample.");
        window.Rows.SelectedIndex = 1;
        Layout(window);
        Check(window.InspectorTitle.Text == "Harbor" && window.ActivityCard.SessionRows.ItemCount == 6,
            "The inspector and linked sessions must update together.");
        var linked = window.ActivityCard.SessionRows.Items.Cast<ActivitySession>().ToArray();
        Check(linked.Sum(s => s.Source.Values.Total) == Rows()[1].Values.Total &&
              Math.Abs(linked.Sum(s => s.Source.Share) - Rows()[1].Share) < 1e-9, "Session totals reconcile with the row.");
        Click(window.FilterButton);
        Check(Rows().Single().Name == "Harbor" && !window.FilterButton.IsVisible, "Filter from the inspector.");
        window.ProjectFilter.SelectedIndex = 0;
        Layout(window);
        Click(window.CloseInspector);
        Check(!window.Inspector.IsVisible && window.Rows.Bounds.Width > 1200, "Reclaim the inspector width.");
        Click(window.InspectorToggle);
        Check(window.Inspector.IsVisible, "Restore the inspector.");
        KeyPress(Key.D2, KeyModifiers.Alt);
        Check(Rows().All(r => r.Entries.All(e => e.Model == r.Key)), "Alt+2 opens Models.");
        KeyPress(Key.D1, KeyModifiers.Alt);
        KeyPress(Key.Down);
        Check(window.InspectorTitle.Text == "Harbor", "Keyboard row selection updates the inspector.");
        KeyPress(Key.Up);
        KeyPress(Key.Enter);
        window.OwnedWindows.OfType<InfoWindow>().Single().Close();
        Layout(window);
        await Dialog(window.HelpButton);
        await Dialog(window.SourceButton);
        var beforeResize = window.Inspector.Bounds.Width;
        window.Divider.Focus();
        window.Divider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left });
        Layout(window);
        Check(window.Inspector.Bounds.Width > beforeResize, "Keyboard splitter expands inspector.");
        window.Divider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        Layout(window);
        Check(window.Inspector.Bounds.Width == beforeResize, "Keyboard splitter shrinks inspector.");
        window.Rows.Focus();

        Click(window.Sort7);
        Check(Rows().Select(r => r.Values.Cached).SequenceEqual(Rows().Select(r => r.Values.Cached).OrderDescending()),
            "Sort by exact cached input.");
        Click(window.Sort5);
        var totals = Rows().Select(r => r.Values.Total).Order().ToArray();
        Check(Rows().Select(r => r.Values.Total).SequenceEqual(totals.Reverse()), "Sort totals from largest to smallest.");
        Click(window.Sort5);
        Check(Rows().Select(r => r.Values.Total).SequenceEqual(totals), "Reverse the sort.");
        Click(window.ModelsButton);
        Check(Rows().Length == 4 && Rows().All(r => r.Entries.All(e => e.Model == r.Key)), "Show usage by model.");
        await Capture(window, "models", 2);
        Click(window.ReasoningButton);
        Check(Rows().Length == 3 && Rows().All(r => r.Entries.All(e => e.Effort == r.Key)), "Show usage by effort.");
        Click(window.SubagentsButton);
        Check(Rows().Length == 7 && Rows().All(r => r.Values.AgentTokens > 0 && r.Values.Main > 0),
            "Show only parent threads with delegated work.");
        await Capture(window, "subagents", 2);
        var list = window.ActivityCard.SessionRows;
        list.SelectedIndex = 1;
        var agent = (ActivitySession)list.SelectedItem!;
        Check(agent.Source.Entries[0].Agent, "Select a linked agent.");
        Layout(window);
        var item = list.ContainerFromIndex(1)!;
        item.Focus();
        item.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        var sessionDialog = window.OwnedWindows.OfType<InfoWindow>().Single();
        Layout(sessionDialog);
        var labels = sessionDialog.Body.GetVisualDescendants().OfType<TextBlock>().Select(label => label.Text).ToArray();
        Check(labels.Contains(agent.Source.Key) && labels.Contains("Parent thread   " + agent.Source.Entries[0].Parent),
            "Linked agent shows its own session ID and the actual parent thread.");
        sessionDialog.Close();
        Layout(window);
        Click(window.SessionsButton);
        Check(Rows().Length == sample.Files && Rows().All(r => r.Values.Sessions == 1), "Show each session separately.");
        await Capture(window, "sessions", 2);
        Click(window.ActivityToggle);
        Check(!window.ActivityCard.IsVisible, "Collapse activity for longer reports.");
        Click(window.ActivityToggle);
        Check(window.ActivityCard.IsVisible, "Restore activity.");
        foreach (int index in new[] { 2, 3, 4 })
        {
            window.RangeFilter.SelectedIndex = index;
            Check(window.ActivityCard.PeriodCount is > 0 and <= 31 && Rows().Length == sample.Files, "Long-range chart buckets");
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
            window.ActivityCard.PeriodCount == 1 && window.LimitBar.Value == 62,
            "Combine project, model and date filters without changing account readings.");
        window.ProjectFilter.SelectedIndex = 4;
        Check(window.Empty.IsVisible && Rows().Length == 0 && !window.ExportButton.IsEnabled, "Handle no matching usage.");
        window.ProjectFilter.SelectedIndex = window.ModelFilter.SelectedIndex = 0;
        window.RangeFilter.SelectedIndex = 1;
        var app = (App)Application.Current!;
        Check(window.Moon.IsVisible && !window.Sun.IsVisible &&
            AutomationProperties.GetName(window.AppearanceButton)!.Contains("Dark"), "Moon shows dark mode.");
        window.AppearanceButton.Focus();
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        Layout(window);
        Check(window.ActualThemeVariant == ThemeVariant.Light && Rows().Length == 4 && window.Sun.IsVisible &&
            !window.Moon.IsVisible && AutomationProperties.GetName(window.AppearanceButton)!.Contains("Light"),
            "Space switches to light mode and shows the sun.");
        await Capture(window, "light");
        Click(window.AppearanceButton);
        Check(window.Moon.IsVisible && window.ActualThemeVariant == ThemeVariant.Dark, "Switch back to dark mode.");
        app.ApplyContrast(new PlatformColorValues { ContrastPreference = ColorContrastPreference.High });
        Check(window.AppearanceButton.IsEnabled && app.RequestedThemeVariant == ThemeVariant.Default,
            "Contrast themes temporarily take priority.");
        app.ApplyContrast(app.PlatformSettings!.GetColorValues());
        Check(window.AppearanceButton.IsEnabled && window.ActualThemeVariant == ThemeVariant.Dark,
            "Leaving high contrast restores the previous mode.");
        window.Width = 1920;
        window.Height = 1080;
        Layout(window);
        Check(window.Daily.IsVisible && window.DayRows.Children.Count == 4, "Compare daily tokens on large screens.");
        await Capture(window, "large");
        window.Width = 1024;
        window.Height = 700;
        Layout(window);
        Check(!window.Daily.IsVisible && window.Inspector.IsVisible && window.ActivityCard.IsVisible,
            "Compact window keeps both panes.");
        await Capture(window, "small");
        foreach (int width in new[] { 1165, 1130, 1100, 1075, 1040, 1010, 975, 940, 935, 900, 875, 790, 720 })
        {
            window.Width = width;
            Layout(window);
            Check(window.RefreshButton.Bounds.Right < window.AppearanceButton.Bounds.Left &&
                window.AppearanceButton.Bounds.Right < window.PaletteButton.Bounds.Left &&
                window.PaletteButton.Bounds.Right < window.SourceButton.Bounds.Left &&
                window.HelpButton.Bounds.Right <= window.Commands.Bounds.Width,
                $"Toolbar clipped at {width}: help ends at {window.HelpButton.Bounds.Right} of {window.Commands.Bounds.Width}.");
        }
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Layout(window);
        Check(window.Bounds.Size == new Size(720, 515) && window.Rows.Bounds.Height > 0 &&
            !window.ActivityCard.IsVisible && !window.LimitBox.IsVisible, "Keep the table usable at minimum size.");
        await Capture(window, "compact");
        CheckBars();
        Click(window.InspectorToggle);
        Check(window.Inspector.IsVisible, "Show the inspector at minimum width.");
        Click(window.CloseInspector);
        var example = sample.Events[0];
        window.LoadSnapshot(new ScanResult([example, example with { At = example.At.AddMinutes(10), Model = "other", Effort = "low" }],
            1, 0, 0), SampleUsage.Today);
        var merged = window.ActivityCard.SessionRows.Items.Cast<ActivitySession>().Single();
        Check(merged.Model == "Mixed" && merged.Effort == "Mixed" && merged.Source.Values.Total == 2 * example.Total &&
            merged.Source.Share == 1, "Merge multiple records from one linked session.");
        var history = Directory.CreateDirectory(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")!, "sessions"));
        await File.WriteAllTextAsync(Path.Combine(history.FullName, "local.jsonl"),
            $$"""{"timestamp":"{{DateTimeOffset.Now:O}}","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":101,"output_tokens":42} } } }""");
        Click(window.RefreshButton);
        for (int i = 0; i < 200 && window.Loading.IsVisible; i++) await Task.Delay(20);
        Check(!window.Loading.IsVisible && window.TotalNumber.Text == "143" && Rows().Single().Name == "Unassigned",
            "Refresh app data from the isolated Codex home.");
    }
}
