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
                if (legacy.ContainsKey(state)) Text(legacy, state);
        }
    }
}

internal sealed class PalettePreview(AppPalette current, AppPalette? alternate)
{
    internal AppPalette Current => current;
    internal AppPalette? Alternate => alternate;

    internal void Toggle()
    {
        if (alternate != null) (current, alternate) = (alternate, current);
    }
}

internal sealed class PaletteLibrary
{
    private const int MaxBytes = 16 * 1024 * 1024;
    private readonly string? path;
    private byte[]? original;
    private JsonObject metadata = new();
    private Dictionary<string, AppPalette> byId = new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyList<AppPalette> Themes { get; private set; } = [];
    internal string? Warning { get; }

    internal PaletteLibrary(string? folder)
    {
        AppPalette[] saved = [];
        if (folder != null)
        {
            path = Path.Combine(folder, "color-themes.json");
            try
            {
                if (new DirectoryInfo(folder).LinkTarget != null) throw new InvalidDataException();
                original = Read(path);
                saved = Parse(original, false, out metadata);
                if (metadata.ContainsKey("jamThemeNames"))
                {
                    SetThemes(saved);
                    return;
                }
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
            catch (Exception e) when (FileError(e))
            {
                Warning = "Cannot read color-themes.json. Check Theme Builder's settings folder and reopen the picker.";
            }
        }
        using var defaults = typeof(PaletteLibrary).Assembly.GetManifestResourceStream("UsageAnalyzer.Themes")
            ?? throw new InvalidDataException("Missing embedded themes.");
        var bytes = new byte[defaults.Length];
        defaults.ReadExactly(bytes);
        var bundled = Parse(bytes, false, out _);
        if (!metadata.ContainsKey("jamDefaultThemes"))
        {
            var known = saved.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            saved = [.. saved, .. bundled.Where(t => !known.Contains(t.Id))];
            metadata["jamDefaultThemes"] = true;
        }

        // Mirror Theme Builder's one-time migration without resurrecting removals or explicit unlinks.
        var defaultsById = bundled.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var theme in saved)
        {
            if (!defaultsById.TryGetValue(theme.Id, out var source)) continue;
            if (!metadata.ContainsKey("jamThemeLinks") && theme.PairedThemeId == null && source.PairedThemeId != null)
                theme.Record["pairedThemeId"] = source.PairedThemeId;
            if (theme.Name == $"{source.Name} {source.Mode}") theme.Record["name"] = source.Name;
        }
        metadata["jamThemeLinks"] = true;
        metadata["jamThemeNames"] = true;
        SetThemes(saved.Select(t => new AppPalette(t.Record)).ToArray());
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

    internal IReadOnlyList<PalettePreview> CreatePreviews(AppPalette? selected)
    {
        var cards = new List<PalettePreview>();
        var seen = new HashSet<AppPalette>();
        foreach (var theme in Themes)
        {
            if (!seen.Add(theme)) continue;
            var partner = Partner(theme);
            if (partner != null) seen.Add(partner);
            var card = new PalettePreview(theme, partner);
            if (partner != null && partner.Id == selected?.Id) card.Toggle();
            cards.Add(card);
        }
        return cards;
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
        root.Remove("themes");
        extra = root;
        return result.ToArray();
    }

    internal async Task<string> ImportAsync(string file)
    {
        if (Warning != null) return Warning;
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
        if (Warning != null) return Warning;
        if (path == null) return "No settings folder is available.";
        try
        {
            var document = metadata.DeepClone().AsObject();
            document["themes"] = new JsonArray(items.Select(t => t.Record.DeepClone()).ToArray());
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, new JsonSerializerOptions { WriteIndented = true });
            if (bytes.Length > MaxBytes) return "The theme library would exceed 16 MiB.";
            string directory = Path.GetDirectoryName(path)!;
            var folder = OperatingSystem.IsWindows() ? Directory.CreateDirectory(directory) :
                Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            var temp = Path.Combine(folder.FullName, Path.GetRandomFileName());
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            bool created = false;
            try
            {
                using (var output = new FileStream(temp, options))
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
            return "Could not save color themes. Check Theme Builder's settings folder and reopen the picker.";
        }
    }
}
