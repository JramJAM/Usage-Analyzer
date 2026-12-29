using System.Globalization;

namespace UsageAnalyzer;

internal enum Section { Projects, Models, Reasoning, Subagents, Sessions }

internal sealed record Stats(long Input, long Cached, long Output, long Reasoning, long AgentTokens, int MainCount, int AgentCount)
{
    public long Total => Input + Output;
    public long Main => Total - AgentTokens;
    public long Fresh => Input - Cached;
    public long Weight => Fresh + Output;
    public int Sessions => MainCount + AgentCount;
    public double AgentFraction => Ratio(AgentTokens, Total);
    public static double Ratio(long part, long total) => total > 0 ? (double)part / total : 0;

    public static Stats From(IEnumerable<Usage> entries)
    {
        long input = 0, cache = 0, output = 0, reasoning = 0, agents = 0;
        var main = new HashSet<string>();
        var children = new HashSet<string>();
        foreach (var e in entries)
        {
            input += e.Input;
            cache += e.Cached;
            output += e.Output;
            reasoning += e.Reasoning;
            if (e.Agent)
            {
                agents += e.Total;
                children.Add(e.Session);
            }
            else main.Add(e.Session);
        }
        return new(input, cache, output, reasoning, agents, main.Count, children.Count);
    }
}

internal sealed record Period(DateTime Start, DateTime End, long Main, long Agents, long Weight)
{
    public static Period From(DateTime start, DateTime end, Stats? values) =>
        new(start, end, values?.Main ?? 0, values?.AgentTokens ?? 0, values?.Weight ?? 0);

    public long Total => Main + Agents;
    public string Label => Start == End ? Start.ToString("MMM d") : $"{Start:MMM d} – {End:MMM d}";
}

internal sealed record Breakdown(string Key, string Name, string Note, Stats Values, double Share,
    IReadOnlyList<Usage> Entries)
{
    public string Description => $"{Name}, {Note}, {Values.Total:N0} tokens, {Share:P1} estimated share";
}

internal sealed record Report(Stats All, List<Breakdown> Rows, List<Period> Periods, DateTime Start, DateTime End)
{
    private IReadOnlyList<Period>? Hours { get; init; }
    internal IReadOnlyList<Period> ChartPeriods() => Hours ?? Periods;

    public static string ProjectLabel(string path)
    {
        var parts = path.TrimEnd('/', '\\').Split('/', '\\');
        return string.IsNullOrEmpty(parts[^1]) ? path : parts[^1];
    }

    // Retain distinct project identities even when two directories have the same name.
    public static Dictionary<string, string> ProjectNames(IEnumerable<Usage> events)
    {
        var names = new Dictionary<string, string>();
        foreach (var group in events.Select(e => e.Project).Distinct().Order().GroupBy(ProjectLabel, StringComparer.OrdinalIgnoreCase))
        {
            var paths = group.ToList();
            for (int i = 0; i < paths.Count; i++)
                names[paths[i]] = paths.Count == 1 ? group.Key : $"{group.Key} ({i + 1})";
        }
        return names;
    }

    public static Report Build(IReadOnlyList<Usage> source, Section section, DateTime today, int days,
        string? project = null, string? model = null)
    {
        var names = ProjectNames(source);
        // Resolve ancestry before applying filters so that delegates outside their parent's
        // date range or running another model still group with their original thread.
        var parents = source.Where(e => e.Parent != null).DistinctBy(e => e.Session)
            .ToDictionary(e => e.Session, e => e.Parent!);
        string Root(string id)
        {
            var seen = new HashSet<string>();
            while (parents.TryGetValue(id, out string? parent) && seen.Add(id)) id = parent;
            return id;
        }
        var end = today.Date;
        var start = days == 0 ? DateTime.MinValue : end.AddDays(1 - days);
        var data = source.Where(e => (project == null || e.Project == project) && (model == null || e.Model == model)
                && e.At.LocalDateTime.Date >= start && e.At.LocalDateTime.Date <= end)
            .OrderBy(e => e.At).ToArray();
        if (days == 0) start = data.Length == 0 ? end : data[0].At.LocalDateTime.Date;
        var all = Stats.From(data);
        var rows = new List<Breakdown>();
        foreach (var g in data.GroupBy(e => section switch {
            Section.Projects => e.Project, Section.Models => e.Model, Section.Reasoning => e.Effort,
            Section.Subagents => e.Root ?? Root(e.Session), _ => e.Session
        }))
        {
            var stats = Stats.From(g);
            if (section == Section.Subagents && stats.AgentCount == 0) continue;
            var first = g.First();
            string name = section switch
            {
                Section.Projects => names[g.Key],
                Section.Subagents or Section.Sessions => names[first.Project],
                Section.Reasoning when g.Key.Length > 0 => char.ToUpperInvariant(g.Key[0]) + g.Key[1..],
                _ => g.Key
            };
            string note = section switch
            {
                Section.Subagents => $"{stats.AgentCount} {(stats.AgentCount == 1 ? "agent" : "agents")}  ·  {first.At.LocalDateTime:MMM d, HH:mm}",
                Section.Sessions => $"{(first.Agent ? "Agent" : "Main")}  ·  {first.At.LocalDateTime:MMM d, HH:mm}",
                _ => $"{stats.Sessions:N0} {(stats.Sessions == 1 ? "session" : "sessions")}"
            };
            rows.Add(new(g.Key, name, note, stats, Stats.Ratio(stats.Weight, all.Weight), g.ToArray()));
        }
        var periods = new List<Period>();
        int length = (end - start).Days + 1;
        int span = length <= 31 ? 1 : (int)Math.Ceiling(length / 30d);
        var byPeriod = data.GroupBy(e => (e.At.LocalDateTime.Date - start).Days / span)
            .ToDictionary(g => g.Key, g => Stats.From(g));
        for (int i = 0; i * span < length; i++)
        {
            var values = byPeriod.GetValueOrDefault(i);
            periods.Add(Period.From(start.AddDays(i * span), start.AddDays(Math.Min(length, (i + 1) * span) - 1), values));
        }
        return new(all, rows, periods, start, end) { Hours = length == 1 ? BuildHours(data, start) : null };
    }

    private static Period[] BuildHours(IEnumerable<Usage> data, DateTime start)
    {
        // Subagent rows omit standalone threads, so aggregate from the full filtered data.
        var byHour = data.GroupBy(e => e.At.LocalDateTime.Hour).ToDictionary(g => g.Key, g => Stats.From(g));
        var hours = new Period[24];
        for (int hour = 0; hour < hours.Length; hour++)
        {
            var time = start.AddHours(hour);
            hours[hour] = Period.From(time, time, byHour.GetValueOrDefault(hour));
        }
        return hours;
    }

    public static string Csv(Section section, IEnumerable<Breakdown> rows)
    {
        static string Quote(string text)
        {
            if (text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@' || text.StartsWith('\t') || text.StartsWith('\r'))
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
        static string Percent(double value) => (100 * value).ToString("0.####", CultureInfo.InvariantCulture);
        var output = new System.Text.StringBuilder();
        output.AppendLine("View,Name,First local event,Last local event,Main sessions,Subagents,New input,Cached input,Output,Reasoning within output,Main tokens,Subagent tokens,Total tokens,Estimated share percent,Subagent share percent,Added relative to main percent");
        foreach (var row in rows)
        {
            var v = row.Values;
            output.AppendLine(string.Join(",", section, Quote(row.Name),
                row.Entries[0].At.ToLocalTime().ToString("O", CultureInfo.InvariantCulture),
                row.Entries[^1].At.ToLocalTime().ToString("O", CultureInfo.InvariantCulture),
                v.MainCount, v.AgentCount, v.Fresh, v.Cached, v.Output, v.Reasoning, v.Main, v.AgentTokens,
                v.Total, Percent(row.Share), Percent(v.AgentFraction),
                v.Main == 0 ? "" : Percent(Stats.Ratio(v.AgentTokens, v.Main))));
        }
        return output.ToString();
    }
}
