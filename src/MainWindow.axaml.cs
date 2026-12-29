using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace UsageAnalyzer;

public partial class MainWindow : Window
{
    private readonly Button[] navigation, sorts;
    private readonly LogReader reader = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly string defaultHome = Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } home
        ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
    private string folder;
    private ScanResult scan = new([], 0, 0, 0);
    private Report? report;
    private Section section;
    private int order = 1;
    private bool descending = true;
    private bool busy, configuring;
    private List<Breakdown> displayed = [];
    private DateTime today = DateTime.Today;
    private static readonly int[] DayCounts = [1, 7, 30, 90, 0];

    private sealed record Choice(string? Value, string Caption)
    {
        public override string ToString() => Caption;
    }

    public MainWindow() : this(true) { }

    internal MainWindow(bool scanOnOpen)
    {
        InitializeComponent();
        var app = (App)Application.Current!;
        ActualThemeVariantChanged += (_, _) => UpdateAppearanceButton();
        app.AppearanceChanged += UpdateAppearanceButton;
        Closed += (_, _) => app.AppearanceChanged -= UpdateAppearanceButton;
        UpdateAppearanceButton();
        AppearanceButton.RightTapped += (_, e) =>
        {
            e.Handled = true;
            ChangeAppearance(reset: true);
        };
        AppearanceButton.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            resetOnClick = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => resetOnClick = false);
        }, RoutingStrategies.Tunnel);
        AppearanceButton.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                e.Handled = true;
                ChangeAppearance(reset: true);
            }
        }, RoutingStrategies.Tunnel);
        InstallLicenseCorner();
        folder = defaultHome;
        navigation = [ProjectsButton, ModelsButton, ReasoningButton, SubagentsButton, SessionsButton];
        sorts = [Sort0, Sort1, Sort2, Sort3, Sort4, Sort5, Sort6, Sort7];
        RangeFilter.ItemsSource = new[] { "Today", "Last 7 days", "Last 30 days", "Last 90 days", "All time" };
        RangeFilter.SelectedIndex = 1;
        foreach (var filter in new[] { RangeFilter, ProjectFilter, ModelFilter })
            filter.SelectionChanged += (_, _) => { if (!configuring) Update(); };
        if (scanOnOpen && Screens.Primary is { } screen)
        {
            Width = Math.Min(Width, screen.WorkingArea.Width / screen.Scaling - 20);
            Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - 52);
        }
        SizeChanged += (_, _) => Fit();
        if (OperatingSystem.IsWindows() && scanOnOpen)
        {
            TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.None];
            PropertyChanged += (_, e) =>
            {
                if (e.Property == ActualTransparencyLevelProperty) UpdateBackdrop();
            };
        }
        Fit();
        LoadSnapshot(scan, today);
        if (scanOnOpen) Opened += async (_, _) => await Refresh();
        Closed += (_, _) => lifetime.Cancel();
        AddHandler(KeyDownEvent, HandleKeys, RoutingStrategies.Tunnel);
        ActivityCard.SessionOpened += async row => await ShowDetails(row, Section.Sessions);
        ChartMode.IsCheckedChanged += (_, _) => SwitchMode(ChartMode.IsChecked == true);
        Charts.GroupingChanged += UpdateCharts;
        Charts.RowOpened += async row => await ShowDetails(row, Charts.Grouping);
        ReportArea.SizeChanged += (_, _) => FitReport();
        Divider.DragCompleted += (_, _) => inspectorWidth = Workspace.ColumnDefinitions[2].Width.Value;
        Divider.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right) inspectorWidth = Workspace.ColumnDefinitions[2].Width.Value;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private Breakdown? Selection => (Rows.SelectedItem as DisplayRow)?.Source;
    private bool collapseInspector, overlayInspector;
    private bool? showActivity;
    private double? inspectorWidth;
    private bool fitting;

    private void SwitchMode(bool chart)
    {
        Charts.IsVisible = chart;
        PowerSummary.IsVisible = Workspace.IsVisible = !chart;
        KeysHint.Text = chart
            ? "Ctrl + Tab   Switch view    ·    ← →   Inspect chart    ·    F5   Refresh"
            : "Alt + 1–5   Views    ·    ↑ ↓   Rows    ·    Enter   Details    ·    F5   Refresh";
        if (chart) UpdateCharts();
        else Fit();
        UpdateExport();
    }

    private Report BuildReport(Section group) =>
        Report.Build(scan.Events, group, today, DayCounts[Math.Max(0, RangeFilter.SelectedIndex)],
            (ProjectFilter.SelectedItem as Choice)?.Value, (ModelFilter.SelectedItem as Choice)?.Value);

    private void UpdateCharts()
    {
        if (!Charts.IsVisible || report == null) return;
        Charts.SetReport(Charts.Grouping == section ? report : BuildReport(Charts.Grouping), scan.Files == 0);
    }

    private void UpdateExport() =>
        ExportButton.IsEnabled = !busy && (Charts.IsVisible ? Charts.RankedRows.Count : displayed.Count) > 0;

    private async void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            var next = Charts.IsVisible ? PowerMode : ChartMode;
            next.IsChecked = true;
            next.Focus();
        }
        else if (e.Key == Key.F5)
        {
            e.Handled = true;
            await Refresh();
        }
        else if (e.KeyModifiers == KeyModifiers.Alt && e.Key is >= Key.D1 and <= Key.D5)
        {
            e.Handled = true;
            PowerMode.IsChecked = true;
            ChangeView((Section)(e.Key - Key.D1));
            Rows.Focus();
        }
        else if (e.Key == Key.Escape && overlayInspector && !Charts.IsVisible)
        {
            e.Handled = true;
            ToggleInspector(this, e);
        }
        else if (e.Key == Key.Enter && Rows.IsKeyboardFocusWithin && Selection is { } row)
        {
            e.Handled = true;
            await ShowDetails(row, section);
        }
        else if (e.Key is Key.Up or Key.Down && e.KeyModifiers == KeyModifiers.None &&
                 (Rows.IsKeyboardFocusWithin || navigation.Any(b => b.IsFocused)) && displayed.Count > 0)
        {
            e.Handled = true;
            Rows.SelectedIndex = Math.Clamp(Rows.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, displayed.Count - 1);
            Rows.ScrollIntoView(Rows.SelectedIndex);
            Rows.Focus();
        }
    }

    private async void OpenPalettes(object? sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current!;
        app.RefreshPalettes(reload: true);
        await new PalettePicker(app).ShowThemedDialog(this);
        PaletteButton.Focus();
    }

    private bool resetOnClick;
    private void SwitchAppearance(object? sender, RoutedEventArgs e) => ChangeAppearance(resetOnClick);

    private void ChangeAppearance(bool reset)
    {
        var app = (App)Application.Current!;
        if (!(reset ? app.ChoosePalette(null) : app.ToggleMode()))
        {
            Status.Text = "Appearance changed but could not be saved.";
            ToolTip.SetTip(Status, "Check write access to your local app settings folder.");
        }
    }

    private void UpdateBackdrop()
    {
        var app = (App)Application.Current!;
        if (ActualTransparencyLevel == WindowTransparencyLevel.Mica && app.SelectedPalette == null && !app.HighContrast)
            Background = Brushes.Transparent;
        else ClearValue(BackgroundProperty);
    }

    private void UpdateAppearanceButton()
    {
        bool dark = ActualThemeVariant == ThemeVariant.Dark;
        Moon.IsVisible = dark;
        Sun.IsVisible = !dark;
        var app = (App)Application.Current!;
        UpdateBackdrop();
        var selected = app.SelectedPalette;
        var partner = selected == null ? null : app.Palettes.Partner(selected);
        string source = app.HighContrast ? "system high contrast" : selected?.Name ??
            (app.PreferredMode == ThemeVariant.Default ? "System Default" : "Manual");
        string label = $"App appearance: {(dark ? "Dark" : "Light")} ({source})";
        string target = partner != null ? $"{partner.Name} ({partner.Mode})" : dark ? "light mode" : "dark mode";
        string help = $"Click to switch to {target}. Right-click or Shift-click to restore System Default." +
            (app.HighContrast ? " High contrast takes priority." : "");
        ToolTip.SetTip(PaletteButton, selected == null ? "Color themes" : $"Color themes · {selected.Name} ({selected.Mode})");
        ToolTip.SetTip(AppearanceButton, $"{label}\n{help}");
        AutomationProperties.SetName(AppearanceButton, label);
        AutomationProperties.SetHelpText(AppearanceButton, help);
    }

    private void ToggleInspector(object? sender, RoutedEventArgs e)
    {
        if (Bounds.Width < 1010) overlayInspector = !overlayInspector;
        else collapseInspector = !collapseInspector;
        Fit();
        if (!Inspector.IsVisible) InspectorToggle.Focus();
    }

    private void ToggleActivity(object? sender, RoutedEventArgs e)
    {
        showActivity = !ActivityCard.IsVisible;
        Fit();
    }

    private void Fit()
    {
        if (fitting) return;
        fitting = true;
        try
        {
            double w = Bounds.Width > 0 ? Bounds.Width : Width;
            double h = Bounds.Height > 0 ? Bounds.Height : Height;
            bool narrow = w < 1010;
            Layout.Classes.Set("short", h <= 750);
            Layout.Classes.Set("small", w < 900);
            Layout.Classes.Set("narrow", w < 790);
            if (report != null) UpdateSummary(report.All, w);
            Layout.Classes.Set("wide", w >= 1500);
            Summary.MinHeight = h <= 750 ? 59 : 69;
            // Allow for the wider date filter and different font metrics on Linux.
            PowerCaption.IsVisible = ChartCaption.IsVisible = w >= (OperatingSystem.IsWindows() ? 935 : 975);
            Commands.ColumnSpacing = w < 1100 ? 3 : 6;
            SourceCaption.IsVisible = ExportCaption.IsVisible = w >= (OperatingSystem.IsWindows() ? 1075 : 1165);
            ProjectFilter.Width = w < 790 ? 125 : w < 1100 ? 138 : 152;
            ModelFilter.Width = w < 790 ? 137 : w < 1100 ? 154 : 157;
            RangeFilter.Width = (OperatingSystem.IsWindows() ? 148 : 162) - (w < 790 ? 20 : 0);
            KeysHint.IsVisible = w >= 1030;
            LimitBox.IsVisible = w >= 825;
            if (!narrow || Selection == null) overlayInspector = false;
            bool dock = !narrow && !collapseInspector && Selection != null;
            InspectorToggle.IsEnabled = Selection != null;
            Inspector.IsVisible = dock || overlayInspector;
            ToolTip.SetTip(InspectorToggle, Inspector.IsVisible ? "Hide inspector" : "Show inspector");
            Divider.IsVisible = dock;
            Grid.SetColumn(Inspector, overlayInspector ? 0 : 2);
            Inspector.HorizontalAlignment = overlayInspector ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            Inspector.Width = overlayInspector ? 310 : double.NaN;
            var col = Workspace.ColumnDefinitions[2];
            Workspace.ColumnDefinitions[1].Width = new GridLength(dock ? 5 : 0);
            col.MinWidth = dock ? 284 : 0;
            col.MaxWidth = dock ? w - 725 : double.PositiveInfinity;
            col.Width = new GridLength(dock ? Math.Min(w - 725, inspectorWidth ?? Math.Clamp(w / 4, 294, 380)) : 0);
            ActivityToggle.IsVisible = h < 650 || section is Section.Sessions or Section.Subagents || showActivity == false;
            ActivityCard.IsVisible = showActivity ?? h >= 650;
            ActivityCard.Height = Math.Min(h - 312, h <= 750 ? 321 : Math.Min(405, Math.Round(h * .43)));
            ActivityCaption.Text = ActivityCard.IsVisible ? "Hide activity" : "Show activity";
            FitReport();
        }
        finally { fitting = false; }
    }

    private void FitReport()
    {
        bool compact = ReportArea.Bounds.Width < 890;
        Layout.Classes.Set("compact", compact);
        UpdateTitles();
        FitDaily();
    }

    private async Task Refresh()
    {
        if (busy) return;
        busy = true;
        RefreshButton.IsEnabled = LimitBox.IsEnabled = SourceButton.IsEnabled = ExportButton.IsEnabled = false;
        Loading.IsVisible = true;
        Status.Text = "Reading local sessions…";
        if (scan.Files == 0) EmptyTitle.Text = "Reading local sessions…";
        try
        {
            var data = await Task.Run(() => reader.Scan(folder, lifetime.Token));
            if (!lifetime.IsCancellationRequested) LoadSnapshot(data, DateTime.Today);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            Status.Text = "Could not refresh. Check the data source.";
            EmptyTitle.Text = "Could not read sessions";
        }
        finally
        {
            busy = false;
            RefreshButton.IsEnabled = LimitBox.IsEnabled = SourceButton.IsEnabled = true;
            Loading.IsVisible = false;
            UpdateExport();
        }
    }

    internal void LoadSnapshot(ScanResult data, DateTime date)
    {
        scan = data;
        today = date.Date;
        configuring = true;
        var names = Report.ProjectNames(scan.Events);
        SetChoices(ProjectFilter, "All projects", names.OrderBy(kv => kv.Value).Select(kv => new Choice(kv.Key, kv.Value)));
        SetChoices(ModelFilter, "All models", scan.Events.Select(e => e.Model).Distinct().Order().Select(m => new Choice(m, m)));
        configuring = false;
        int skipped = scan.Skipped + scan.Malformed;
        Status.Text = $"{(skipped > 0 ? "!" : "✓")}  {scan.Files:N0} files  ·  {skipped:N0} skipped";
        ToolTip.SetTip(Status, $"{scan.Skipped:N0} inaccessible items and {scan.Malformed:N0} unreadable records");
        UpdateLimit();
        Update(section == Section.Projects ? Selection?.Key : null);
    }

    private static void SetChoices(ComboBox box, string all, IEnumerable<Choice> choices)
    {
        var selected = (box.SelectedItem as Choice)?.Value;
        var items = choices.Prepend(new(null, all)).ToArray();
        box.ItemsSource = items;
        box.SelectedIndex = Math.Max(0, Array.FindIndex(items, item => item.Value == selected));
    }

    private void UpdateLimit()
    {
        var limit = scan.Limits?.OrderByDescending(l => l.At).ThenByDescending(l => l.Minutes).FirstOrDefault();
        LimitUsed.IsVisible = LimitBar.IsVisible = LimitAt.IsVisible = limit != null;
        if (limit == null)
        {
            LimitTitle.Text = "No account reading";
            ToolTip.SetTip(LimitBox, null);
            return;
        }
        LimitTitle.Text = "Recorded " + LimitName(limit.Minutes).Replace(" limit", "").ToLowerInvariant();
        LimitUsed.Text = $"{limit.Used:0.#}%";
        LimitBar.Value = limit.Used;
        LimitAt.Text = $"·  {limit.At.LocalDateTime:MMM d, HH:mm}";
        ToolTip.SetTip(LimitBox, $"{LimitName(limit.Minutes)} across all projects · {limit.Used:0.##}% used\n" +
            $"Logged {limit.At.LocalDateTime:g} · Reset {limit.Reset.LocalDateTime:g}\nOpen Data source for all limits.");
    }

    private static string LimitName(int minutes) => minutes switch
    {
        10080 => "Weekly limit", 1440 => "Daily limit", _ when minutes % 60 == 0 => $"{minutes / 60}-hour limit",
        _ => $"{minutes}-minute limit"
    };

    internal static string Short(long n) => n switch
    {
        >= 1_000_000_000 => $"{n / 1e9:0.##}B", >= 1_000_000 => $"{n / 1e6:0.##}M",
        >= 1_000 => $"{n / 1e3:0.#}K", _ => n.ToString("N0")
    };

    internal static string Percent(double ratio) => ratio is > 0 and < 0.001 ? "<0.1%" : $"{ratio * 100:0.#}%";

    private void Update(string? keepProject = null)
    {
        Layout.Classes.Set("sessions", section == Section.Sessions);
        Layout.Classes.Set("threads", section == Section.Subagents);
        for (int i = 0; i < navigation.Length; i++) navigation[i].Classes.Set("chosen", i == (int)section);
        report = BuildReport(section);
        UpdateCharts();
        ToolTip.SetTip(ProjectFilter, (ProjectFilter.SelectedItem as Choice)?.Value ?? "All projects");
        ToolTip.SetTip(ModelFilter, ModelFilter.SelectedItem?.ToString());
        ToolTip.SetTip(RangeFilter, RangeFilter.SelectedItem);
        var all = report.All;
        ToolTip.SetTip(TotalNumber, $"{all.Total:N0} tokens in {all.Sessions:N0} sessions, including {all.Cached:N0} cached input");
        ToolTip.SetTip(WeightNumber, $"{all.Fresh:N0} new input + {all.Output:N0} output, including {all.Reasoning:N0} reasoning");
        ToolTip.SetTip(AgentNumber, $"{all.AgentTokens:N0} subagent tokens / {all.Total:N0} total");
        Method.Text = section == Section.Subagents
            ? "Added = subagent tokens ÷ main tokens. Summary includes all filtered sessions."
            : "Est. share = row (new input + output) ÷ selection (new input + output). Actual allowance use may differ.";
        ToolTip.SetTip(Method, Method.Text);
        Empty.IsVisible = report.Rows.Count == 0;
        EmptyTitle.Text = scan.Files == 0 ? "No session logs found" :
            section == Section.Subagents ? "No subagents in this selection" : "No usage in this selection";
        EmptyNote.Text = scan.Files == 0 ? "Open Data source and choose your Codex folder." :
            "Try All time or clear the project and model filters.";
        ActivityCard.SetReport(report);
        ShowRows(keepProject);
    }

    private void UpdateSummary(Stats all, double width)
    {
        bool small = width < 900;
        TotalNumber.Text = all.Total.ToString("N0");
        TotalNote.Text = $"{all.Sessions:N0} {(all.Sessions == 1 ? "session" : "sessions")}" +
            (small ? "" : $"  ·  {Short(all.Cached)} cached");
        WeightNumber.Text = all.Weight.ToString("N0");
        WeightNote.Text = small ? $"{Short(all.Fresh)} in" : $"{Short(all.Fresh)} in  ·  {Short(all.Output)} out";
        AgentNumber.Text = Percent(all.AgentFraction);
        AgentNote.Text = $"{all.AgentCount:N0} {(all.AgentCount == 1 ? "agent" : "agents")}" +
            (small ? "" : $"  ·  {Short(all.AgentTokens)} tokens");
    }

    private void UpdateTitles()
    {
        bool agents = section == Section.Subagents;
        bool compact = Layout.Classes.Contains("compact");
        var name = section switch { Section.Projects => "Project", Section.Models => "Model", Section.Reasoning => "Effort",
            Section.Sessions => "Session", _ => compact ? "Thread" : "Parent thread" };
        string[] titles = agents
            ? [name, compact ? "Agents %" : "Agent share", "Main", "Agents", "Added", "Total", "Agents / time", ""]
            : [name, compact ? "Est. %" : "Est. share", compact ? "New in" : "New input", "Output",
               compact ? "Reason." : "Reasoning", "Total", section == Section.Sessions ? "Role / time" : "Sessions", "Cached"];
        Sort7.IsVisible = !agents;
        for (int i = 0; i < sorts.Length; i++)
        {
            sorts[i].Content = titles[i] + (i == order ? descending ? " ↓" : " ↑" : "");
            sorts[i].Classes.Set("active", i == order);
        }
        ToolTip.SetTip(Sort1, agents ? "Subagent tokens as a share of this thread's total" : "Share of all new input + output in this selection");
        ToolTip.SetTip(Sort4, agents ? "Subagent tokens divided by main tokens" : "Reasoning is already included in output");
        ToolTip.SetTip(Sort6, section == Section.Sessions ? "Sort by first usage time" :
            agents ? "Sort by number of subagents" : "Sort by session count");
    }

    private DisplayRow FormatRow(Breakdown? row)
    {
        var v = row?.Values ?? report!.All;
        bool agents = section == Section.Subagents;
        double share = agents ? v.AgentFraction : row?.Share ?? Stats.Ratio(v.Weight, v.Weight);
        var note = section is Section.Subagents or Section.Sessions ? row?.Note : null;
        return new(row, row?.Name ?? "Selection", note ?? v.Sessions.ToString("N0"), 100 * share,
            Percent(share), (agents ? v.Main : v.Fresh).ToString("N0"), agents ? "" : v.Cached.ToString("N0"),
            (agents ? v.AgentTokens : v.Output).ToString("N0"),
            agents ? v.Main == 0 ? "—" : Percent(Stats.Ratio(v.AgentTokens, v.Main)) : v.Reasoning.ToString("N0"),
            v.Total.ToString("N0"));
    }

    private void ShowRows(string? keep = null)
    {
        if (report == null) return;
        bool agents = section == Section.Subagents;
        double Metric(Breakdown r) => order switch
        {
            1 => agents ? r.Values.AgentFraction : r.Share,
            2 => agents ? r.Values.Main : r.Values.Fresh,
            3 => agents ? r.Values.AgentTokens : r.Values.Output,
            4 => agents ? Stats.Ratio(r.Values.AgentTokens, r.Values.Main) : r.Values.Reasoning,
            6 => section == Section.Sessions ? r.Entries[0].At.UtcTicks : agents ? r.Values.AgentCount : r.Values.Sessions,
            7 => r.Values.Cached,
            _ => r.Values.Total
        };
        var sorted = order == 0 ? (descending ? report.Rows.OrderByDescending(r => r.Name) : report.Rows.OrderBy(r => r.Name))
            : (descending ? report.Rows.OrderByDescending(Metric) : report.Rows.OrderBy(Metric));
        displayed = sorted.ThenByDescending(r => r.Values.Total).ThenBy(r => r.Name).ToList();
        configuring = true;
        Rows.ItemsSource = displayed.Select(FormatRow).ToArray();
        Rows.SelectedIndex = displayed.Count == 0 ? -1 : Math.Max(0, displayed.FindIndex(r => r.Key == keep));
        configuring = false;
        if (Rows.SelectedIndex >= 0) Rows.ScrollIntoView(Rows.SelectedIndex);
        TotalRow.IsVisible = displayed.Count > 0 && section is Section.Projects or Section.Models or Section.Reasoning;
        SelectionTotal.Content = TotalRow.IsVisible ? FormatRow(null) : null;
        UpdateExport();
        UpdateInspector();
        DayRows.Children.Clear();
        dailyDirty = true;
        Fit();
    }

    private void Navigate(object? sender, RoutedEventArgs e) =>
        ChangeView((Section)Array.IndexOf(navigation, sender as Button));

    private void ChangeView(Section next)
    {
        section = next;
        showActivity = null;
        order = section == Section.Subagents ? 3 : 1;
        descending = true;
        Update();
    }

    private void SortClick(object? sender, RoutedEventArgs e)
    {
        int next = Array.IndexOf(sorts, sender as Button);
        descending = next == order ? !descending : next != 0;
        order = next;
        ShowRows(Selection?.Key);
    }

    private async void RefreshClick(object? sender, RoutedEventArgs e) => await Refresh();
}
