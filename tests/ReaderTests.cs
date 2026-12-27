using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace UsageAnalyzer;

internal static class ReaderTests
{
    private static readonly DateTimeOffset Epoch = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static string Row(int second, string type, object payload) =>
        JsonSerializer.Serialize(new { timestamp = Epoch.AddSeconds(second), type, payload });

    private static string Meta(string id, string cwd, string? parent = null) =>
        Row(0, "session_meta", new { id, cwd, parent_thread_id = parent });

    private static object Counts(long input, long output, long cached = 0, long reasoning = 0) =>
        new { input_tokens = input, output_tokens = output, cached_input_tokens = cached,
            reasoning_output_tokens = reasoning, total_tokens = input + output };

    private static string Tokens(int second, object? total, object? last = null, object? limits = null) =>
        Row(second, "event_msg", new { type = "token_count", rate_limits = limits,
            info = total == null && last == null ? null : new { total_token_usage = total, last_token_usage = last } });

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Log reader: " + message);
    }

    public static void Run()
    {
        var temp = Directory.CreateTempSubdirectory("usage-reader-tests-");
        try
        {
            string active = Directory.CreateDirectory(Path.Combine(temp.FullName, "sessions", "2030", "01")).FullName;
            string archived = Directory.CreateDirectory(Path.Combine(temp.FullName, "archived_sessions")).FullName;
            var reader = new LogReader();
            var file = Path.Combine(active, "root.jsonl");
            string first = Tokens(1, Counts(20, 7, 8, 2), Counts(20, 7, 8, 2));
            File.WriteAllLines(file, [
                Meta("root", @"\\?\C:\Projects\Demo\"),
                Row(0, "turn_context", new { model = "alpha", effort = "medium" }),
                first,
                Tokens(2, Counts(20, 7, 8, 2), Counts(0, 0)),
                Row(2, "turn_context", new { model = "beta", effort = "xhigh" }),
                Tokens(3, Counts(50, 19, 23, 10), Counts(30, 12, 15, 8)),
                Tokens(4, Counts(6, 4, 1, 2)),
                Tokens(5, null, Counts(2, 1)),
                Tokens(6, Counts(10, 7, 3, 3))
            ], new UTF8Encoding(true));
            File.Copy(file, Path.Combine(archived, "duplicate.jsonl"));
            File.WriteAllText(Path.Combine(temp.FullName, "outside.jsonl"), Tokens(0, Counts(999, 999)));

            var scan = reader.Scan(temp.FullName);
            Check(scan is { Files: 2, Skipped: 0, Malformed: 0 } && scan.Events.Count == 5, "active/archive overlap");
            Check(scan.Events[0] is { Model: "alpha", Effort: "medium", Agent: false, Total: 27 }
                  && scan.Events[0].Project == @"C:\Projects\Demo", "initial context and Windows path");
            Check(scan.Events[1] is { Model: "beta", Effort: "xhigh", Input: 30, Output: 12, Cached: 15, Reasoning: 8,
                Total: 42 }, "per-turn context and inclusive counters");
            Check(scan.Events[2].Total == 10 && scan.Events[3].Total == 3 && scan.Events[4].Total == 4,
                "reset and last-only counts");
            Check(reader.Scan(archived).Files == 1 && reader.Scan(Path.Combine(temp.FullName, "sessions")).Files == 1,
                "direct selection of either history folder");

            File.WriteAllLines(Path.Combine(active, "fork.jsonl"), [
                Row(2, "session_meta", new { id = "fork", session_id = "root", cwd = "/tmp/fork",
                    forked_from_id = "root", source = new { subagent = new { thread_spawn = new { parent_thread_id = "root" } } } }),
                Meta("root", "/tmp/old"), first,
                Row(3, "turn_context", new { model = "gamma" }),
                Tokens(7, Counts(23, 9, 8, 2), Counts(3, 2))
            ]);
            File.WriteAllLines(Path.Combine(active, "nested.jsonl"), [
                Meta("nested", "/tmp/nested", "fork"), Tokens(8, Counts(2, 1))
            ]);
            File.WriteAllLines(Path.Combine(active, "branch.jsonl"), [
                Row(0, "session_meta", new { id = "branch", forked_from_id = "root" }),
                first, Tokens(9, Counts(30, 10))
            ]);
            scan = reader.Scan(temp.FullName);
            Check(scan.Events.Count == 8 && scan.Events.Count(e => e.Agent) == 2, "inherited history counted once");
            Check(scan.Events[5] is { Session: "fork", Parent: "root", Model: "gamma", Effort: "Unknown", Total: 5 },
                "first metadata wins over inherited metadata");
            Check(scan.Events[6] is { Session: "nested", Parent: "fork", Total: 3 } &&
                  scan.Events.Where(e => e.Agent).All(e => e.Project == @"C:\Projects\Demo"), "root attribution");
            Check(scan.Events[7] is { Agent: false, Total: 13, Project: "Unassigned" }, "ordinary fork");

            var meter = new { window_minutes = 300, used_percent = 12.5, resets_at = Epoch.AddHours(3).ToUnixTimeSeconds() };
            var week = new { window_minutes = 10080, used_percent = 0, resets_at = Epoch.AddDays(7).ToUnixTimeSeconds() };
            var usage = Path.Combine(archived, "limits.jsonl");
            File.WriteAllLines(usage, [
                Meta("meter", "/home/example/.codex/2030-01-01/example-thread"),
                Tokens(11, null, null, new { limit_id = "codex", primary = meter, secondary = week }),
                Tokens(12, Counts(1, 1), null, new { limit_id = "other", primary = meter }),
                Tokens(13, null, null, new { primary = meter }),
                Tokens(14, null, null, new { primary = new { window_minutes = 0, used_percent = 1, resets_at = 1000 },
                    secondary = new { window_minutes = 10, used_percent = 101, resets_at = 1000 } }),
                Tokens(15, null, null, new { primary = new { window_minutes = 10, used_percent = 0, resets_at = long.MaxValue } }),
            ]);
            File.Copy(usage, Path.Combine(active, "copy.jsonl"));
            scan = reader.Scan(temp.FullName);
            Check(scan.Events[^1] is { Project: "Projectless", Total: 2, Model: "Unknown" }, "projectless grouping");
            Check(scan.Limits is { Count: 3 } && scan.Limits.Any(l => l is { Minutes: 300, Used: 12.5 } &&
                l.Reset == Epoch.AddHours(3)) && scan.Limits.Any(l => l is { Minutes: 10080, Used: 0 }),
                "deduplicated valid Codex limits, including meter-only rows");

            var growing = Path.Combine(active, "open.jsonl");
            string tail = Tokens(16, Counts(40, 20, 80, 50));
            using (var stream = new FileStream(growing, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                stream.Write(Encoding.UTF8.GetBytes(Meta("growing", @"D:\Documents\Codex\2030-01-01\sample") +
                    "\n{bad json}\n" + Row(15, "response_item", new { text = new string('a', 1_200_000) }) +
                    "\n" + tail[..^4]));
                stream.Flush();
                scan = reader.Scan(temp.FullName);
                Check(scan.Malformed == 2 && scan.Events.Count == 9, "malformed input and partial final line");
                stream.Write(Encoding.UTF8.GetBytes(tail[^4..]));
                stream.Flush();
                scan = reader.Scan(temp.FullName);
                Check(scan.Malformed == 1 && scan.Events.Count == 10 && scan.Events[^1] is
                    { Project: "Projectless", Cached: 40, Reasoning: 20, Total: 60 }, "live append, no newline, bounded subsets");
            }
            File.Delete(growing);
            Check(reader.Scan(temp.FullName).Events.Count == 9, "removed files leave the cache");
            Check(reader.Scan(Path.Combine(temp.FullName, "missing")).Skipped > 0, "missing source");
            CheckAncestry(temp.FullName);
            CheckInvalidRecords(temp.FullName);
            if (OperatingSystem.IsWindows())
                Check(reader.Scan(@"\\example.invalid\logs\sessions") is { Files: 0, Skipped: 1 },
                    "UNC sources are rejected before access");
            else
            {
                string linked = Path.Combine(temp.FullName, "linked");
                Directory.CreateDirectory(linked);
                Directory.CreateSymbolicLink(Path.Combine(linked, "sessions"), active);
                Check(reader.Scan(linked) is { Files: 0, Skipped: 1 }, "linked sessions folder skipped");
            }
            try
            {
                reader.Scan(temp.FullName, new CancellationToken(true));
                throw new InvalidOperationException("Log reader ignored cancellation");
            }
            catch (OperationCanceledException) { }
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static void CheckAncestry(string home)
    {
        var folder = Directory.CreateDirectory(Path.Combine(home, "ancestry", "sessions")).FullName;
        void Save(string file, params string[] lines) => File.WriteAllLines(Path.Combine(folder, file + ".jsonl"), lines);
        var copied = Tokens(1, Counts(10, 1));
        Save("root", Meta("root", "/project"), copied);
        Save("intermediate", Meta("bridge", "/other", "root"));
        Save("grandchild", Meta("child", "/agent", "bridge"), copied, Tokens(2, Counts(13, 3)));
        Save("missing", Row(0, "session_meta", new { id = "orphan", session_id = "root",
            cwd = "/other", parent_thread_id = "missing" }), copied, Tokens(3, Counts(11, 4)));
        Save("independent", Meta("independent", "/another"), copied);
        Save("fork", Row(0, "session_meta", new { id = "fork", forked_from_id = "root" }));
        Save("branch", Row(0, "session_meta", new { id = "branch", forked_from_id = "fork" }),
            copied, Tokens(4, Counts(15, 4)));
        Save("truncated", Row(5, "session_meta", new { id = "truncated", forked_from_id = "absent" }),
            Tokens(6, Counts(101, 50), Counts(1, 2)), Tokens(7, Counts(103, 52)));
        var events = new LogReader().Scan(folder).Events;
        Check(events.Count == 7 && events.Count(e => e.Total == 11) == 2,
            "identical readings in unrelated sessions remain distinct");
        Check(events.Single(e => e.Session == "child") is { Root: "root", Parent: "bridge", Project: "/project", Total: 5 },
            "agent grouping through a parent that logged no tokens");
        Check(events.Single(e => e.Session == "orphan") is { Root: "root", Parent: "missing", Project: "/project", Total: 4 },
            "recorded root used when an intermediate parent is missing");
        Check(events.Single(e => e.Session == "branch") is { Agent: false, Total: 8 },
            "copied history through multiple forks");
        Check(events.Where(e => e.Session == "truncated").Sum(e => e.Total) == 7,
            "fork starts with last usage if copied history was omitted");
    }

    private static void CheckInvalidRecords(string home)
    {
        var folder = Directory.CreateDirectory(Path.Combine(home, "invalid", "sessions")).FullName;
        string file = Path.Combine(folder, "invalid.jsonl");
        File.WriteAllLines(file, [
            Meta("invalid", "/sample"),
            Row(0, "turn_context", new { model = "multi\nline", effort = new string('x', 300) }),
            Tokens(1, Counts(-1, 0)),
            Tokens(2, Counts(long.MaxValue, 1)),
            Tokens(3, Counts(5, 1)),
            Tokens(4, null, Counts(long.MaxValue, 0)),
            Tokens(5, Counts(6, 3)),
            Tokens(6, Counts(0, long.MaxValue)),
            Tokens(7, Counts(2, 1))
        ]);
        var scan = new LogReader().Scan(folder);
        Check(scan.Malformed == 4 && scan.Events.Count == 3 && scan.Events.Sum(e => e.Total) == 12,
            "negative counts, per-record, last-only and aggregate overflow skipped; later records survive");
        Check(scan.Events[0] is { Model: "Unknown", Effort: "Unknown" }, "invalid labels ignored");
    }
}
