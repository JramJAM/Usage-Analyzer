using System.Text.Json.Nodes;

namespace UsageAnalyzer;

internal static class PaletteLibraryTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        var home = Directory.CreateTempSubdirectory("usage-palettes-");
        try { Task.Run(() => Exercise(home.FullName)).GetAwaiter().GetResult(); }
        finally { home.Delete(recursive: true); }
    }

    private static async Task Exercise(string folder)
    {
        string saved = Path.Combine(folder, "color-themes.json");
        string source = Path.Combine(folder, "sample.json");
        var library = new PaletteLibrary(folder);
        var first = library.Themes.First();
        var second = library.Partner(first)!;
        Check(second != null && first.Dark != second.Dark && library.Partner(second) == first,
            "Bundled pairs should work in both directions.");
        Check(!File.Exists(saved), "Viewing the catalog must not write settings.");
        var card = library.CreatePreviews(second).First();
        Check(card.Current == second && card.Alternate == first, "Open the card on its selected side.");
        card.Toggle();
        Check(card.Current == first && library.CreatePreviews(second).First().Current == second,
            "Preview toggles must be local to the picker.");

        JsonObject Sample(string id, string appearance, string partner)
        {
            var theme = first.Record.DeepClone().AsObject();
            theme["name"] = "Example";
            theme["appearance"] = appearance;
            theme["id"] = id;
            theme["pairedThemeId"] = partner;
            theme["custom"] = "Keep me";
            theme["swatches"]!["s1"] = "#123abc";
            theme["roles"]!["primaryText"] = "s1";
            return theme;
        }
        var light = Sample("Example-Light", "light", "example-dark");
        var dark = Sample("Example-Dark", "dark", "example-light");
        File.WriteAllText(source, light.ToJsonString());
        await library.ImportAsync(source);
        var imported = library.Find("EXAMPLE-LIGHT")!;
        Check(imported?.Color("primaryText") == "#123abc" && library.Partner(imported) == null,
            "Single exports may have a missing partner.");
        light["name"] = "Do not replace";
        var collection = new JsonObject { ["themes"] = new JsonArray(light, dark) };
        File.WriteAllText(source, collection.ToJsonString());
        await library.ImportAsync(source);
        Check(library.Find("example-light")?.Name == "Example" && library.Partner(imported!)?.Dark == true,
            "Skip existing IDs and pair separately imported exports.");
        library.Remove(first.Id);
        library = new PaletteLibrary(folder);
        Check(library.Find(first.Id) == null && library.Partner(second!) == null,
            "A removal must persist without hiding the remaining theme.");
        var document = JsonNode.Parse(File.ReadAllText(saved))!.AsObject();
        Check(document["jamThemeNames"]!.GetValue<bool>() && document["jamThemeLinks"]!.GetValue<bool>() &&
            document["jamDefaultThemes"]!.GetValue<bool>(), "Write Theme Builder migration markers.");

        document["customMetadata"] = 42;
        File.WriteAllText(saved, document.ToJsonString());
        library.Remove("example-dark");
        Check(library.Find("example-dark") != null && File.ReadAllText(saved) == document.ToJsonString(),
            "A concurrent edit must prevent stale writes.");
        library = new PaletteLibrary(folder);
        library.Remove("example-dark");
        var updated = JsonNode.Parse(File.ReadAllText(saved))!;
        Check(updated["customMetadata"]!.GetValue<int>() == 42 &&
            new PaletteLibrary(folder).Find("example-light")!.Record["custom"]!.GetValue<string>() == "Keep me",
            "Retain Theme Builder metadata and custom theme fields.");

        string previous = File.ReadAllText(saved);
        light["id"] = "new-theme";
        dark["roles"]!["primaryAction"] = "s6";
        foreach (var invalid in new[] { collection.ToJsonString(), "{\"themes\":[],\"themes\":[]}", "[]" })
        {
            File.WriteAllText(source, invalid);
            Check((await library.ImportAsync(source)).StartsWith("Could not") &&
                File.ReadAllText(saved) == previous && library.Find("new-theme") == null,
                "Invalid imports must leave the entire catalog unchanged.");
        }
        var legacy = first.Record.DeepClone();
        legacy.AsObject().Remove("pairedThemeId");
        legacy["name"] = $"{first.Name} {first.Mode}";
        var old = new JsonObject
        {
            ["jamDefaultThemes"] = true,
            ["themes"] = new JsonArray(legacy, second!.Record.DeepClone())
        };
        File.WriteAllText(saved, old.ToJsonString());
        library = new PaletteLibrary(folder);
        Check(library.Themes.Count == 2 && library.Themes[0].Name == first.Name &&
            library.CreatePreviews(null).Count == 1, "Migrate old names and links without restoring removed themes.");
        old["jamThemeLinks"] = true;
        File.WriteAllText(saved, old.ToJsonString());
        Check(new PaletteLibrary(folder).CreatePreviews(null).Count == 2,
            "Preserve explicit unlinks and show both sides of a one-way link.");
        File.WriteAllText(saved, "{");
        library = new PaletteLibrary(folder);
        library.Remove(first.Id);
        Check(library.Warning != null && File.ReadAllText(saved) == "{", "Never overwrite an unreadable library.");
    }
}
