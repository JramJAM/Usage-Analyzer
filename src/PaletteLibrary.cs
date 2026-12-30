using System.Text.Json;
using System.Text.Json.Nodes;

namespace UsageAnalyzer;

internal sealed class AppPalette
{
    private static readonly string[] Roles =
    [
        "appBackground", "navigationBackground", "surface", "alternateSurface", "elevatedSurface",
        "primaryText", "secondaryText", "navigationText", "disabledText", "decorativeBorder",
        "controlBorder", "selectedBorder", "focusIndicator", "navigationFocus", "primaryAction",
        "onPrimaryAction", "primaryHover", "onPrimaryHover", "primaryPressed", "onPrimaryPressed",
        "secondaryAction", "onSecondaryAction", "inputBackground", "inputText", "placeholder",
        "inputBorder", "selectedBackground", "selectedForeground", "linkText", "linkHover",
        "modalScrim", "graphicAccent", "successBackground", "successForeground", "warningBackground",
        "warningForeground", "errorBackground", "errorForeground", "informationBackground", "informationForeground"
    ];
    internal JsonObject Record { get; }
    internal string Swatch(string key) => Record["swatches"]![key]!.GetValue<string>();
    internal string Id { get; }
    internal string? PairedThemeId { get; }
    internal string Name { get; }
    internal string Description { get; }
    internal bool Dark { get; }
    internal double ScrimOpacity { get; }
    internal string Mode => Dark ? "Dark" : "Light";
    internal string Color(string role) => Swatch(Record["roles"]![role]!.GetValue<string>());

    private static string Text(JsonObject item, string key)
    {
        string? value = item[key]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException();
        return value;
    }

    private static string ReadId(JsonObject item, string key)
    {
        string id = Text(item, key);
        if (id != id.Trim()) throw new InvalidDataException();
        return id;
    }

    private static void CheckOpacity(JsonObject item)
    {
        if (!item.TryGetPropertyValue("scrimOpacity", out var value)) return;
        if (value is not JsonValue node || !node.TryGetValue<JsonElement>(out var number) ||
            number.ValueKind != JsonValueKind.Number) throw new InvalidDataException();
        // A JSON fraction just outside the allowed range can round to zero or one.
        var opacity = number.GetDouble();
        if (opacity is < 0 or > 1 ||
            opacity == 0 && double.IsNegative(opacity) && !JsonNode.DeepEquals(value, 0) ||
            opacity == 1 && !number.GetRawText().AsSpan().TrimStart("0.").StartsWith("9") && !JsonNode.DeepEquals(value, 1))
            throw new InvalidDataException();
    }

    internal AppPalette(JsonObject item)
    {
        if (item.ContainsKey("schemaVersion") && item["schemaVersion"]?.GetValue<int>() != 2 ||
            item.ContainsKey("sourceOrder") && item["sourceOrder"]?.GetValue<int>() is not > 0)
            throw new InvalidDataException();
        Record = item;
        Id = ReadId(item, "id");
        if (item.ContainsKey("pairedThemeId")) PairedThemeId = ReadId(item, "pairedThemeId");
        Name = Text(item, "name");
        Description = item.ContainsKey("description")
            ? item["description"]?.GetValue<string>() ?? throw new InvalidDataException() : "";
        Dark = Text(item, "appearance") switch
        {
            "light" => false,
            "dark" => true,
            _ => throw new InvalidDataException()
        };
        if (item["swatches"] is not JsonObject colors || item["roles"] is not JsonObject assignments)
            throw new InvalidDataException();
        for (int i = 1; i <= 5; i++)
        {
            string hex = Text(colors, $"s{i}");
            if (hex.Length != 7 || hex[0] != '#' || hex.AsSpan(1).ContainsAnyExcept("0123456789abcdefABCDEF"))
                throw new InvalidDataException();
        }
        foreach (string role in Roles)
        {
            string key = Text(assignments, role);
            if (key is not ("s1" or "s2" or "s3" or "s4" or "s5")) throw new InvalidDataException();
        }
        CheckOpacity(item);
        if (item.ContainsKey("treatments"))
        {
            if (item["treatments"] is not JsonObject legacy) throw new InvalidDataException();
            CheckOpacity(legacy);
            foreach (var state in new[] { "hover", "pressed", "selected", "focus", "disabled" })
                if (legacy.ContainsKey(state))
                {
                    Text(legacy, state);
                    legacy.Remove(state);
                }
            if (legacy.Remove("scrimOpacity", out var opacity) && !item.ContainsKey("scrimOpacity"))
                item["scrimOpacity"] = opacity;
            if (legacy.Count == 0) item.Remove("treatments");
        }
        ScrimOpacity = item["scrimOpacity"]?.GetValue<double>() ?? .48;
        if (JsonNode.DeepEquals(item["scrimOpacity"], JsonNode.Parse("0.48"))) item.Remove("scrimOpacity");
        item.Remove("schemaVersion");
        item.Remove("sourceOrder");
        item.Remove("collectionVersion");
        if (Description.Length == 0) item.Remove("description");
    }
}

internal sealed class PalettePreview(AppPalette current, AppPalette? alternate, int index)
{
    private bool? appDark;
    internal int Index => index;
    internal bool Overridden(bool dark) => appDark == dark && alternate != null && current.Dark != dark;

    internal bool FollowMode(bool dark)
    {
        if (appDark == dark) return false;
        appDark = dark;
        if (alternate == null || current.Dark == dark) return false;
        Toggle();
        return true;
    }

    internal AppPalette Current => current;
    internal AppPalette? Alternate => alternate;

    internal void Toggle()
    {
        if (alternate != null) (current, alternate) = (alternate, current);
    }
}

internal sealed partial class PaletteLibrary
{
    private const int MaxBytes = 16 * 1024 * 1024;
    private readonly string? path;
    private byte[]? original;
    private JsonObject metadata = new();
    private Dictionary<string, AppPalette> byId = new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyList<AppPalette> Themes { get; private set; } = [];
    private readonly string? profileError;
    private readonly string? bundleWarning;
    internal string? Warning => profileError ?? bundleWarning;
    internal bool ProfileAvailable => profileError == null;
    internal static string BundlePath => Path.Combine(AppContext.BaseDirectory, "app", "JAM Themes.json");

    // The versioned directory is the migration boundary. Never open, merge or
    // rewrite an earlier local catalog or Theme Builder's shared settings.
    internal static string Profile(string folder) => Path.Combine(folder, "appearance-v2");

    internal PaletteLibrary(string? folder, string? bundlePath = null)
    {
        var offered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool legacy = false;
        bool migrate = false;
        if (folder != null)
        {
            string directory = Profile(folder);
            path = Path.Combine(directory, "color-themes.json");
            try
            {
                if (new DirectoryInfo(directory).LinkTarget != null) throw new InvalidDataException();
                original = Read(path);
                var saved = Parse(original, false, out metadata);
                SetThemes(saved);
                if (metadata["jamDefaultThemes"] is JsonArray history)
                {
                    foreach (var value in history)
                    {
                        if (value is not JsonValue node || !node.TryGetValue<string>(out var id) ||
                            string.IsNullOrWhiteSpace(id) || id.Trim() != id) throw new InvalidDataException();
                        offered.Add(id);
                    }
                    legacy = metadata["jamLegacyDefaults"]?.GetValue<bool>() ?? false;
                }
                else
                {
                    // A saved, unmarked library (including an empty one) has
                    // already been offered the original generation of IDs.
                    if (metadata.ContainsKey("jamDefaultThemes") && metadata["jamDefaultThemes"]?.GetValue<bool>() != true)
                        throw new InvalidDataException();
                    legacy = migrate = true;
                }
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
            catch (Exception e) when (FileError(e))
            {
                profileError = "Cannot read saved color themes. Check color-themes.json in Usage Analyzer’s settings and reopen the picker.";
                return;
            }
        }

        AppPalette[] bundled;
        try
        {
            bundled = Parse(Read(bundlePath ?? BundlePath), false, out var extra);
            if (original == null)
            {
                metadata = extra;
                metadata.Remove("jamLegacyDefaults");
            }
        }
        catch (Exception e) when (FileError(e))
        {
            bundleWarning = "Cannot read app/JAM Themes.json. Restore a valid collection and reopen Color themes.";
            // An import while the bundle is unavailable must still create a
            // fresh profile, not a legacy one. Leave existing profiles alone.
            if (original == null) metadata["jamDefaultThemes"] = new JsonArray();
            return;
        }

        int previousCount = offered.Count;
        var additions = new List<AppPalette>();
        foreach (var theme in bundled)
        {
            // Remember collisions too. Removing a customized copy afterwards
            // must never install the bundled version on the next launch.
            if (!offered.Add(theme.Id) || Find(theme.Id) != null) continue;
            if (legacy && LegacyDefaults.Contains(theme.Id)) continue;
            additions.Add(theme);
        }
        if (original != null && !migrate && previousCount == offered.Count) return;
        if (legacy) metadata["jamLegacyDefaults"] = true;
        metadata["jamDefaultThemes"] = new JsonArray(offered.Order(StringComparer.OrdinalIgnoreCase)
            .Select(id => JsonValue.Create(id)).ToArray());
        AppPalette[] updated = [.. Themes, .. additions];
        if (path == null) SetThemes(updated);
        else profileError = Save(updated);
    }

    private void SetThemes(AppPalette[] items)
    {
        byId = items.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        Themes = items;
    }

    internal AppPalette? Find(string? id) => id == null ? null : byId.GetValueOrDefault(id);

    internal AppPalette? Partner(AppPalette theme) =>
        Find(theme.PairedThemeId) is { } other && other.Dark != theme.Dark &&
        string.Equals(other.PairedThemeId, theme.Id, StringComparison.OrdinalIgnoreCase) ? other : null;

    internal IReadOnlyList<PalettePreview> CreatePreviews(bool dark, IEnumerable<PalettePreview>? previous = null)
    {
        var overrides = previous?.Where(p => p.Overridden(dark)).Select(p => p.Current.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cards = new List<PalettePreview>();
        var seen = new HashSet<AppPalette>();
        foreach (var theme in Themes)
        {
            if (!seen.Add(theme)) continue;
            var partner = Partner(theme);
            if (partner != null) seen.Add(partner);
            var card = new PalettePreview(theme, partner, cards.Count);
            card.FollowMode(dark);
            if (card.Alternate != null && overrides?.Contains(card.Alternate.Id) == true) card.Toggle();
            cards.Add(card);
        }
        return cards.OrderBy(c => c.Current.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException or
        InvalidDataException or ArgumentException or JsonException or InvalidOperationException or
        FormatException or NotSupportedException;

    private static byte[] Read(string file)
    {
        if ((File.GetAttributes(file) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException();
        using var stream = File.OpenRead(file);
        return ReadCurrent(stream);
    }

    private static byte[] ReadCurrent(FileStream stream)
    {
        if (stream.Length > MaxBytes) throw new InvalidDataException();
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static AppPalette[] Parse(ReadOnlySpan<byte> bytes, bool allowSingle, out JsonObject extra)
    {
        if (bytes.StartsWith("\uFEFF"u8)) bytes = bytes[3..];
        extra = new JsonObject();
        var reader = new Utf8JsonReader(bytes);
        while (reader.Read())
            if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName) _ = reader.GetString();
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
        if (JsonNode.Parse(bytes, documentOptions: options) is not JsonObject root)
            throw new InvalidDataException();
        if (allowSingle && !root.ContainsKey("themes")) return [new AppPalette(root)];
        if (root["themes"] is not JsonArray items ||
            root.ContainsKey("schemaVersion") && root["schemaVersion"]?.GetValue<int>() != 2 ||
            root.ContainsKey("collectionVersion") && string.IsNullOrWhiteSpace(root["collectionVersion"]?.GetValue<string>()))
            throw new InvalidDataException();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<AppPalette>();
        foreach (var item in items)
        {
            if (item is not JsonObject record) throw new InvalidDataException();
            var theme = new AppPalette(record);
            if (!ids.Add(theme.Id)) throw new InvalidDataException();
            result.Add(theme);
        }
        root.Remove("Source");
        root.Remove("schemaVersion");
        root.Remove("collectionVersion");
        root.Remove("themes");
        extra = root;
        return result.ToArray();
    }

    internal async Task<string> ImportAsync(string file)
    {
        if (profileError != null) return profileError;
        AppPalette[] incoming;
        try { incoming = await Task.Run(() => Parse(Read(file), true, out _)); }
        catch (Exception e) when (FileError(e))
        {
            return "Could not add themes. Choose a valid Theme Builder JSON file up to 16 MiB.";
        }
        if (incoming.Length == 0) return "This collection has no themes.";
        var added = incoming.Where(t => Find(t.Id) == null).ToArray();
        int skipped = incoming.Length - added.Length;
        if (added.Length == 0) return $"Skipped {skipped}. All theme IDs are already in your library.";
        if (Save([.. Themes, .. added]) is string error) return error;
        return (added.Length == 1 ? "Added 1 theme." : $"Added {added.Length} themes.") +
            (skipped == 0 ? "" : $" Skipped {skipped} existing {(skipped == 1 ? "ID" : "IDs")}.");
    }

    internal string Remove(string id)
    {
        if (Find(id) is not { } match) return "Choose a theme in your library.";
        return Save(Themes.Where(t => t != match).ToArray()) ?? "Theme removed.";
    }

    private string? Save(AppPalette[] items)
    {
        if (profileError != null) return profileError;
        if (path == null) return "No settings folder is available.";
        try
        {
            var bytes = Serialize(items, library: true);
            string directory = Path.GetDirectoryName(path)!;
            var folder = OperatingSystem.IsWindows() ? Directory.CreateDirectory(directory) :
                Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            var temp = Path.Combine(folder.FullName, Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var output = CreateTemporary(temp))
                {
                    created = true;
                    output.Write(bytes);
                    output.Flush(flushToDisk: true);
                }
                if (original == null) File.Move(temp, path);
                else
                {
                    if ((File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
                        throw new UnauthorizedAccessException();
                    using var current = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    if (!ReadCurrent(current).AsSpan().SequenceEqual(original))
                        return "The library changed on disk. Reopen the picker before editing themes.";
                    File.Replace(temp, path, null);
                }
                created = false;
            }
            finally { if (created) File.Delete(temp); }
            original = bytes;
            SetThemes(items);
            return null;
        }
        catch (Exception e) when (FileError(e))
        {
            return "Could not save color themes. Check Usage Analyzer’s settings folder and reopen the picker.";
        }
    }
}
