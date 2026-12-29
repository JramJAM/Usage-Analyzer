using System.Globalization;

namespace UsageAnalyzer;

internal static class ReportTests
{
    private const string A = @"X:\fictional\Atlas";
    private const string B = "/synthetic/Atlas";
    private static readonly DateTime Today = new(2032, 3, 1);

    // Supply UTC instants for local calendar boundaries, including leap day.
    private static DateTimeOffset Local(DateTime date) => new DateTimeOffset(date).ToUniversalTime();
    private static readonly Usage Main = new(Local(Today.AddHours(12)), "root", null, A,
        "alpha", "medium", 100, 80, 20, 12);

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Run()
    {
        MetricsAndFilters();
        Delegation();
        Calendar();
        ChartPeriods();
        Csv();
    }

    private static void MetricsAndFilters()
    {
        var next = Main with { At = Main.At.AddMinutes(1), Model = "beta", Effort = "high" };
        var other = Main with { Session = "other", Project = B, Cached = 0 };
        Usage[] source = [next, other, Main];
        var report = Report.Build(source, Section.Projects, Today, 1);
        Check(report.All == new Stats(300, 160, 60, 36, 0, 2, 0), "Count distinct threads across model changes");
        Check(report.All.Total == 360 && report.All.Fresh == 140 && report.All.Weight == 200,
            "Cache and reasoning are subsets, and weight excludes cached input");
        var a = report.Rows.Single(row => row.Key == A);
        var b = report.Rows.Single(row => row.Key == B);
        Check(a.Name != b.Name && a.Name.StartsWith("Atlas") && b.Name.StartsWith("Atlas"),
            "Duplicate project basenames need distinct, path-free labels");
        Check(a.Share == 0.4 && b.Share == 0.6, "Shares use new input plus output");
        Check(a.Entries.SequenceEqual(new[] { Main, next }), "Order session events chronologically");

        var filtered = Report.Build(source, Section.Projects, Today, 1, A, "alpha");
        Check(filtered.Rows.Single().Name == a.Name && filtered.Rows.Single().Share == 1 &&
            filtered.Rows.Single().Entries.Single() == Main, "Combine filters, preserve labels and rebase shares");
        var models = Report.Build(source, Section.Models, Today, 1);
        Check(models.Rows.Count == 2 && models.Rows.Single(r => r.Key == "alpha").Values.Total == 240,
            "Group model usage across projects");
        var effort = Report.Build(source, Section.Reasoning, Today, 1);
        Check(effort.Rows.Single(r => r.Key == "high").Entries.Single() == next, "Use per-event effort");
        var cached = Main with { Cached = 100, Output = 0, Reasoning = 0 };
        var zero = Report.Build([cached], Section.Projects, Today, 1);
        Check(zero.All.Total == 100 && zero.Rows.Single().Share == 0 && Stats.Ratio(0, 0) == 0,
            "Handle zero weight without NaN");
    }

    private static void Delegation()
    {
        var root = Main with { At = Local(Today.AddDays(-2)) };
        var child = Main with { At = Local(Today.AddDays(-1)), Session = "child", Parent = root.Session };
        var leaf = Main with { Parent = child.Session, Session = "leaf", Model = "beta" };
        var again = leaf with { At = leaf.At.AddMinutes(1) };
        var unrelated = Main with { Session = "solo", Project = B };
        Usage[] source = [again, root, unrelated, leaf, child];
        var tree = Report.Build(source, Section.Subagents, Today, 0).Rows.Single();
        Check(tree.Key == root.Session && tree.Values == new Stats(400, 320, 80, 48, 360, 1, 2),
            "Combine nested delegates once per thread and omit standalone threads from delegate rows");
        Check(tree.Values.Main == 120 && tree.Values.AgentFraction == 0.75, "Separate main and delegated tokens");
        var filtered = Report.Build(source, Section.Subagents, Today, 1, A, "beta");
        Check(filtered.Rows.Single().Key == root.Session && filtered.All.MainCount == 0 &&
            filtered.All.AgentCount == 1 && filtered.All.AgentTokens == 240,
            "Resolve ancestry through parents outside the date and model filters");
        var sessions = Report.Build(source, Section.Sessions, Today, 0);
        Check(sessions.Rows.Count == 4 && sessions.Rows.Single(r => r.Key == "leaf").Values.Total == 240,
            "Sessions keep nested delegates separate");
        var gap = Report.Build([root, leaf with { Root = root.Session }], Section.Subagents, Today, 0);
        Check(gap.Rows.Single().Values.Main == 120, "Group delegates with a recorded root despite a missing parent");
        Check(Report.Csv(Section.Subagents, [tree]).TrimEnd().EndsWith(",75,300") &&
              Report.Csv(Section.Subagents, filtered.Rows).TrimEnd().EndsWith(",100,"),
            "Export share and added overhead, leaving added blank if no main tokens were counted");
    }

    private static void Calendar()
    {
        var start = Today.AddDays(-2);
        var first = Main with { At = Local(start) };
        var last = Main with { At = Local(Today.AddDays(1).AddTicks(-1)), Session = "agent", Parent = "root" };
        var before = Main with { At = Local(start.AddTicks(-1)) };
        var after = Main with { At = Local(Today.AddDays(1)) };
        var report = Report.Build([after, first, before, last], Section.Projects, Today.AddHours(10), 3);
        Check(report.Start == start && report.End == Today && report.All.Total == 240, "Inclusive local calendar days");
        Check(report.Periods.SequenceEqual(new[] {
            new Period(start, start, 120, 0, 40),
            new Period(start.AddDays(1), start.AddDays(1), 0, 0, 0),
            new Period(Today, Today, 0, 120, 40)
        }), "Keep empty leap day and split agent activity");
        var empty = Report.Build([], Section.Models, Today, 0);
        Check(empty.Start == Today && empty.Periods.Single().Total == 0 && empty.Rows.Count == 0,
            "Empty all-time report");
        var oldest = Main with { At = Local(Today.AddDays(-60)) };
        var wide = Report.Build([after, Main, oldest], Section.Models, Today, 0);
        Check(wide.Start == Today.AddDays(-60) && wide.Periods.Count == 21 &&
            wide.Periods.First().End == Today.AddDays(-58) && wide.Periods.Last() == new Period(Today, Today, 120, 0, 40)
            && wide.Periods.Sum(p => p.Total) == 240, "Bound all-time buckets and clip the last period to today");
        Check(ReferenceEquals(wide.ChartPeriods(), wide.Periods) && wide.ChartPeriods().Sum(p => p.Weight) == 80,
            "Reuse multi-day periods and exclude cached input from chart weight");
    }

    private static void ChartPeriods()
    {
        var first = Main with { At = Local(Today), Session = "solo" };
        var last = Main with { At = Local(Today.AddDays(1).AddTicks(-1)), Session = "child", Parent = "root", Cached = 0 };
        var report = Report.Build([first, Main, last, Main with { Project = B }, Main with { Model = "beta" },
            Main with { At = Local(Today.AddTicks(-1)) }, Main with { At = Local(Today.AddDays(1)) }],
            Section.Subagents, Today, 1, A, "alpha");
        var hours = report.ChartPeriods();
        Check(hours.Count == 24 && hours.Select((p, h) => p.Start == Today.AddHours(h) && p.End == p.Start).All(x => x),
            "Chart every local hour starting at midnight");
        Check(hours[0].Main == 120 && hours[1].Total == 0 && hours[12].Weight == 40 &&
            hours[23].Agents == 120 && hours[23].Weight == 120 && hours.Sum(p => p.Weight) == 200 &&
            hours.Sum(p => p.Total) == report.All.Total && report.Periods.Single() == new Period(Today, Today, 240, 120, 200),
            "Keep standalone threads, delegates and empty hours after filtering while Power stays daily");
        Check(Report.Build([last, Main, first], Section.Projects, Today, 0).ChartPeriods().SequenceEqual(hours),
            "Use hourly charts for all-time ranges covering one day");
    }

    private static void Csv()
    {
        var later = Main with { At = Main.At.AddMinutes(2) };
        var other = Main with { Session = "second", Project = B, Cached = 10 };
        var row = Report.Build([other, later, Main], Section.Projects, Today, 1).Rows.Single(r => r.Key == A);
        var heading = Report.Csv(Section.Projects, []);
        Check(heading.TrimEnd().Split(',').Length == 16, "CSV header on empty exports");
        var first = Main.At.ToLocalTime().ToString("O", CultureInfo.InvariantCulture);
        var last = later.At.ToLocalTime().ToString("O", CultureInfo.InvariantCulture);
        var csv = Report.Csv(Section.Projects, [row with { Name = "A, \"B\"" }]);
        Check(csv == heading + $"Projects,\"A, \"\"B\"\"\",{first},{last},1,0,40,160,40,24,240,0,240,42.1053,0,0"
            + Environment.NewLine, "Export labels, timestamps, token subsets and invariant percentage without paths or IDs");
        foreach (string name in new[] { "=1+1", "  +2", "-3", "@value", "\ttext", "\rtext" })
        {
            var safe = Report.Csv(Section.Projects, [row with { Name = name }]);
            Check(safe.StartsWith(heading + $"Projects,\"'{name}\",", StringComparison.Ordinal),
                "Escape spreadsheet formulas and leading control characters");
        }
    }
}
