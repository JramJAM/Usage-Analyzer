namespace UsageAnalyzer;

internal static class SampleUsage
{
    public static readonly DateTime Today = new(2026, 10, 18);

    public static ScanResult Week()
    {
        var events = new List<Usage>();
        const string field = "Field Notes", harbor = "Harbor", planner = "Pocket Planner", colors = "Swatches";
        const string main = "gpt-5.4", mini = "gpt-5.4-mini", code = "gpt-5.3-codex", fast = "gpt-5-mini";

        // One synthetic aggregate per session. Each delegated session starts after its parent.
        void Thread(int daysAgo, int hour, string project, string model, string effort,
            long input, long cached, long output, params int[] delegates)
        {
            var at = new DateTimeOffset(Today.AddDays(-daysAgo).AddHours(hour).AddMinutes(events.Count * 7 % 60));
            var id = $"sample-{events.Count + 1}";
            events.Add(new(at, id, null, "/examples/" + project, model, effort,
                input, cached, output, effort == "high" ? output * 2 / 3 : output / 3));
            for (int i = 0; i < delegates.Length; i++)
            {
                long tokens = delegates[i];
                events.Add(new(at.AddMinutes(5 + i * 7), $"{id}-{i + 1}", id, "/examples/" + project,
                    i == 0 ? mini : code, i == 0 ? "medium" : "low",
                    tokens * 9 / 10, tokens * 6 / 10, tokens / 10, tokens / 25));
            }
        }

        Thread(6, 10, field, main, "high", 182400, 139520, 12510, 41700);
        Thread(6, 14, colors, fast, "low", 51400, 36352, 2180);
        Thread(5, 9, harbor, code, "high", 284210, 204800, 18740, 82650, 52300);
        Thread(5, 13, field, mini, "medium", 116840, 91136, 5610);
        Thread(4, 11, planner, mini, "medium", 126200, 89600, 9500, 28900);
        Thread(3, 9, field, main, "high", 416320, 293760, 28760, 92500, 71800, 24700);
        Thread(3, 16, colors, fast, "low", 84260, 64256, 5200);
        Thread(2, 12, harbor, main, "medium", 217600, 169984, 14520, 57500);
        Thread(2, 15, planner, code, "high", 89510, 70144, 6420);
        Thread(1, 10, planner, code, "high", 224720, 180224, 11280, 69700, 42300);
        Thread(1, 14, field, main, "high", 245380, 179200, 19640);
        Thread(0, 9, harbor, code, "medium", 102620, 72448, 7240);
        Thread(0, 12, field, main, "high", 172900, 128512, 11360, 68200);
        var recorded = new DateTimeOffset(Today.AddHours(13).AddMinutes(42));
        return new(events, events.Count, 0, 0, [
            new(recorded, 300, recorded.AddHours(2), 24),
            new(recorded, 10080, recorded.AddDays(3), 62)
        ]);
    }
}
