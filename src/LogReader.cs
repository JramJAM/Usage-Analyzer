using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace UsageAnalyzer;

internal sealed record Usage(DateTimeOffset At, string Session, string? Parent, string Project,
    string Model, string Effort, long Input, long Cached, long Output, long Reasoning)
{
    public long Total => Input + Output;
    public bool Agent => Parent != null;
    // An intermediate agent may have metadata but no usage in the result.
    public string? Root { get; init; }
}

internal sealed record UsageLimit(DateTimeOffset At, int Minutes, DateTimeOffset Reset, double Used);

internal sealed record ScanResult(IReadOnlyList<Usage> Events, int Files, int Skipped, int Malformed,
    IReadOnlyList<UsageLimit>? Limits = null);

internal sealed class LogReader
{
    private const string Unknown = "Unknown";
    private const string Unassigned = "Unassigned";
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly record struct Counts(long Input, long Cached, long Output, long Reasoning);
    private readonly record struct Reading(DateTimeOffset At, Counts? Total, Counts? Last);
    private sealed record Sample(Reading Reading, string Model, string Effort);
    private sealed class Log(string fallback)
    {
        public string Id = fallback;
        public string? Parent, Root, Fork;
        public DateTimeOffset? Started;
        public bool HasMeta;
        public string Project = Unassigned, Model = Unknown, Effort = Unknown;
        public int Malformed;
        public readonly List<Sample> Samples = [];
        public readonly List<UsageLimit> Limits = [];
    }

    // Publish only complete scans. An overlapping refresh can safely retain the old snapshot.
    private sealed record CachedLog(long Size, DateTime Modified, Log Data);
    private volatile Dictionary<string, CachedLog> cache = new(PathComparer);

    public ScanResult Scan(string home, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var previous = cache;
        var current = new Dictionary<string, CachedLog>(PathComparer);
        var pending = new Stack<DirectoryInfo>();
        int skipped = 0, malformed = 0;
        try
        {
            var folder = new DirectoryInfo(home);
            if (OperatingSystem.IsWindows() && (folder.FullName.StartsWith(@"\\", StringComparison.Ordinal) ||
                new DriveInfo(folder.Root.FullName).DriveType == DriveType.Network))
                return new([], 0, 1, 0, []);
            if (PathComparer.Equals(folder.Name, "sessions") || PathComparer.Equals(folder.Name, "archived_sessions"))
                pending.Push(folder);
            else
            {
                foreach (string name in new[] { "sessions", "archived_sessions" })
                {
                    var child = new DirectoryInfo(Path.Combine(folder.FullName, name));
                    if (child.Exists) pending.Push(child);
                }
                if (!folder.Exists) skipped++;
            }
        }
        catch (Exception e) when (IsFileError(e)) { skipped++; }

        byte[] buffer = new byte[128 * 1024];
        while (pending.TryPop(out var directory))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) { skipped++; continue; }
                foreach (var item in directory.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (item.Attributes.HasFlag(FileAttributes.ReparsePoint)) { skipped++; continue; }
                        if (item is DirectoryInfo sub) { pending.Push(sub); continue; }
                        if (item is not FileInfo file || !file.Extension.Equals(".jsonl", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!previous.TryGetValue(file.FullName, out var entry) ||
                            entry.Size != file.Length || entry.Modified != file.LastWriteTimeUtc)
                        {
                            entry = new(file.Length, file.LastWriteTimeUtc, Read(file, ref buffer, token));
                        }
                        current[file.FullName] = entry;
                        malformed += entry.Data.Malformed;
                    }
                    catch (Exception e) when (IsFileError(e)) { skipped++; }
                }
            }
            catch (Exception e) when (IsFileError(e)) { skipped++; }
        }

        var logs = current.Values.Select(v => v.Data).ToArray();
        var events = Combine(logs, token, ref malformed);
        var limits = logs.SelectMany(log => log.Limits).Distinct().OrderBy(l => l.At).ToArray();
        token.ThrowIfCancellationRequested();
        cache = current;
        return new(events, logs.Length, skipped, malformed, limits);
    }

    private static bool IsFileError(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    // Read UTF-8 in blocks. A single tool result or embedded image can span many megabytes.
    // Discard oversized records through the next newline without allocating the whole string.
    private static Log Read(FileInfo file, ref byte[] buffer, CancellationToken token)
    {
        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        var log = new Log(Path.GetFileNameWithoutExtension(file.Name));
        int retained = 0;
        bool dropping = false;
        long remaining = stream.Length;
        while (remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            int read = stream.Read(buffer, retained, (int)Math.Min(remaining, buffer.Length - retained));
            if (read == 0) break;
            remaining -= read;
            int end = retained + read, start = 0;
            while (start < end)
            {
                int newline = Array.IndexOf(buffer, (byte)'\n', start, end - start);
                if (newline < 0) break;
                if (!dropping) Parse(buffer.AsMemory(start, newline - start), log);
                dropping = false;
                start = newline + 1;
            }
            retained = dropping ? 0 : end - start;
            if (retained > 0 && start > 0) Buffer.BlockCopy(buffer, start, buffer, 0, retained);
            if (retained == buffer.Length && remaining > 0)
            {
                if (buffer.Length < 1024 * 1024) Array.Resize(ref buffer, buffer.Length * 2);
                else
                {
                    if (!Irrelevant(buffer)) log.Malformed++;
                    retained = 0;
                    dropping = true;
                }
            }
        }
        if (retained > 0) Parse(buffer.AsMemory(0, retained), log);
        return log;
    }

    // Fast path for compact Codex records. Other JSON layouts use the normal parser.
    private static bool Irrelevant(ReadOnlySpan<byte> line)
    {
        var head = line[..Math.Min(128, line.Length)];
        return head.IndexOf("\"type\":\"response_item\""u8) >= 0 ||
               head.IndexOf("\"type\":\"compacted\""u8) >= 0 ||
               (head.IndexOf("\"type\":\"event_msg\",\"payload\":{\"type\":\""u8) >= 0 &&
                line[..Math.Min(160, line.Length)].IndexOf("\"token_count\""u8) < 0);
    }

    private static void Parse(ReadOnlyMemory<byte> line, Log log)
    {
        if (line.Span.StartsWith("\uFEFF"u8)) line = line[3..];
        if (line.Length == 0 || Irrelevant(line.Span) || line.Span.IndexOfAnyExcept((byte)' ', (byte)'\t', (byte)'\r') < 0)
            return;
        try
        {
            using var json = JsonDocument.Parse(line);
            var row = json.RootElement;
            var data = Get(row, "payload");
            switch (Text(row, "type"))
            {
                case "session_meta":
                    // Forked rollouts can include the original thread's metadata after their own.
                    if (log.HasMeta) return;
                    log.HasMeta = true;
                    var subagent = Get(Get(data, "source"), "subagent");
                    log.Id = Text(data, "id") ?? Text(data, "session_id") ?? log.Id;
                    log.Root = Text(data, "session_id");
                    log.Fork = Text(data, "forked_from_id");
                    log.Parent = Text(data, "parent_thread_id") ??
                        Text(Get(subagent, "thread_spawn"), "parent_thread_id") ??
                        Text(subagent, "parent_thread_id");
                    if (log.Parent == null && subagent.ValueKind is JsonValueKind.Object or JsonValueKind.String)
                        log.Parent = log.Root != log.Id ? log.Root ?? Unknown : Unknown;
                    log.Started = Time(data) ?? Time(row);
                    log.Project = Project(Text(data, "cwd"));
                    log.Model = Text(data, "model") ?? Unknown;
                    log.Effort = Text(data, "effort") ?? Unknown;
                    break;
                case "turn_context":
                    if (log.Project == Unassigned) log.Project = Project(Text(data, "cwd"));
                    var settings = Get(Get(data, "collaboration_mode"), "settings");
                    log.Model = Text(data, "model") ?? Text(settings, "model") ?? Unknown;
                    log.Effort = Text(data, "effort") ?? Text(data, "reasoning_effort") ??
                        Text(settings, "reasoning_effort") ?? Unknown;
                    break;
                case "event_msg" when Text(data, "type") == "token_count":
                    if (Time(row) is not { } at) { log.Malformed++; return; }
                    AddLimits(Get(data, "rate_limits"), at, log);
                    var info = Get(data, "info");
                    var total = Tokens(Get(info, "total_token_usage"));
                    var last = Tokens(Get(info, "last_token_usage"));
                    if (total != null || last != null)
                        log.Samples.Add(new(new(at, total, last), log.Model, log.Effort));
                    else if (info.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                        log.Malformed++;
                    break;
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            log.Malformed++;
        }
    }

    private static JsonElement Get(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) ? value : default;

    private static string? Text(JsonElement obj, string key)
    {
        var value = Get(obj, key);
        if (value.ValueKind != JsonValueKind.String) return null;
        // Metadata reaches labels and CSV cells. Ignore unreasonable or multiline values.
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text) || text.Length > (key == "cwd" ? 32767 : 256)) return null;
        foreach (char c in text)
            if (char.IsControl(c) || c is '\u2028' or '\u2029') return null;
        return text;
    }

    private static DateTimeOffset? Time(JsonElement obj) =>
        Get(obj, "timestamp") is { ValueKind: JsonValueKind.String } t && t.TryGetDateTimeOffset(out var at) ? at : null;

    private static long? Number(JsonElement obj, string key) =>
        Get(obj, key) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt64(out long n) && n >= 0 ? n : null;

    private static Counts? Tokens(JsonElement value)
    {
        long? input = Number(value, "input_tokens"), output = Number(value, "output_tokens");
        if (input == null || output == null || input.Value > long.MaxValue - output.Value) return null;
        long cached = Number(value, "cached_input_tokens") ?? Number(value, "cached_tokens") ?? 0;
        long reasoning = Number(value, "reasoning_output_tokens") ?? 0;
        return new(input.Value, Math.Min(input.Value, cached), output.Value, Math.Min(output.Value, reasoning));
    }

    private static void AddLimits(JsonElement meter, DateTimeOffset at, Log log)
    {
        if (Text(meter, "limit_id") is not (null or "codex" or "default")) return;
        Add(Get(meter, "primary"));
        Add(Get(meter, "secondary"));
        void Add(JsonElement window)
        {
            var percent = Get(window, "used_percent");
            if (Number(window, "window_minutes") is long minutes and > 0 and <= int.MaxValue &&
                Number(window, "resets_at") is long reset and > 0 and <= 253402300799 &&
                percent.ValueKind == JsonValueKind.Number && percent.TryGetDouble(out var used) && used is >= 0 and <= 100)
                log.Limits.Add(new(at, (int)minutes, DateTimeOffset.FromUnixTimeSeconds(reset), used));
        }
    }

    private static string Project(string? cwd)
    {
        if (cwd == null) return Unassigned;
        if (cwd.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) cwd = @"\\" + cwd[8..];
        else if (cwd.StartsWith(@"\\?\", StringComparison.Ordinal)) cwd = cwd[4..];
        var parts = cwd.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i + 2 < parts.Length; i++)
            if ((parts[i].Equals(".codex", StringComparison.OrdinalIgnoreCase) ||
                 parts[i].Equals("Codex", StringComparison.OrdinalIgnoreCase)) &&
                DateOnly.TryParseExact(parts[i + 1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                return "Projectless";
        return cwd.Length > 1 && !(cwd.Length == 3 && cwd[1] == ':') ? cwd.TrimEnd('/', '\\') : cwd;
    }

    private static List<Usage> Combine(Log[] logs, CancellationToken token, ref int malformed)
    {
        var ids = StringComparer.OrdinalIgnoreCase;
        var groups = logs.ToLookup(l => l.Id, ids);
        var metadata = groups.ToDictionary(g => g.Key, g => g.FirstOrDefault(l => l.HasMeta) ?? g.First(),
            ids);
        // A large main thread can have many children. Index its readings just once.
        var indexed = new Dictionary<string, HashSet<Reading>>(ids);
        HashSet<Reading> Index(string id)
        {
            if (!indexed.TryGetValue(id, out var readings))
                indexed[id] = readings = groups[id].SelectMany(l => l.Samples).Select(s => s.Reading).ToHashSet();
            return readings;
        }
        var result = new List<Usage>();
        long accepted = 0;
        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            var log = metadata[group.Key];
            var owner = log;
            var rootId = log.Id;
            var ancestors = new HashSet<string>(ids) { log.Id };
            while (owner.Parent is { } parent && parent != Unknown && ancestors.Add(parent))
            {
                rootId = parent;
                if (!metadata.TryGetValue(parent, out var next)) break;
                owner = next;
            }
            // session_id also identifies the root when the direct parent log is unavailable.
            var recordedRoot = log.Root ?? owner.Root;
            if (log.Parent != null && recordedRoot != null && !ids.Equals(recordedRoot, log.Id))
            {
                ancestors.Add(recordedRoot);
                rootId = recordedRoot;
                if (metadata.TryGetValue(recordedRoot, out var root)) owner = root;
            }
            if (metadata.TryGetValue(rootId, out var known)) rootId = known.Id;
            string project = owner.Project == Unassigned ? log.Project : owner.Project;
            for (var fork = log.Fork; fork != null && ancestors.Add(fork);)
                fork = metadata.GetValueOrDefault(fork)?.Fork;
            ancestors.Remove(log.Id);
            // Only compare exact matches within a lineage. Concurrent unrelated calls can be identical.
            var inherited = ancestors.Select(Index).ToArray();
            Counts previous = default;
            bool first = true;
            foreach (var sample in group.SelectMany(l => l.Samples).DistinctBy(s => s.Reading).OrderBy(s => s.Reading.At))
            {
                token.ThrowIfCancellationRequested();
                var reading = sample.Reading;
                Counts delta;
                if (reading.Total is { } total)
                {
                    // Cached input and reasoning are subsets of input and output, never extra tokens.
                    bool reset = total.Input < previous.Input || total.Output < previous.Output;
                    if (reset) previous = default;
                    delta = new(total.Input - previous.Input, total.Cached - previous.Cached,
                        total.Output - previous.Output, total.Reasoning - previous.Reasoning);
                    if (first && log.Fork != null && reading.Last is { } last) delta = last;
                    previous = total;
                }
                else
                {
                    delta = reading.Last!.Value;
                    if (delta.Input + delta.Output > long.MaxValue - (previous.Input + previous.Output))
                    {
                        malformed++;
                        continue;
                    }
                    previous = new(previous.Input + delta.Input, previous.Cached + delta.Cached,
                        previous.Output + delta.Output, previous.Reasoning + delta.Reasoning);
                }
                first = false;
                if ((delta.Input == 0 && delta.Output == 0) ||
                    (ancestors.Count > 0 && reading.At < log.Started) ||
                    inherited.Any(history => history.Contains(reading))) continue;
                // Every report aggregates a subset of these non-negative events using Int64.
                if (delta.Input + delta.Output > long.MaxValue - accepted)
                {
                    malformed++;
                    continue;
                }
                accepted += delta.Input + delta.Output;
                result.Add(new(reading.At, log.Id, log.Parent, project, sample.Model, sample.Effort,
                    delta.Input, Math.Clamp(delta.Cached, 0, delta.Input),
                    delta.Output, Math.Clamp(delta.Reasoning, 0, delta.Output))
                    { Root = log.Parent == null ? null : rootId });
            }
        }
        result.Sort((a, b) => a.At.CompareTo(b.At));
        return result;
    }
}
