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
        string saved = Path.Combine(PaletteLibrary.Profile(folder), "color-themes.json");
        var oldFile = Path.Combine(folder, "color-themes.json");
        var bundle = new PaletteLibrary(null);
        Check(bundle.Warning == null && !typeof(App).Assembly.GetManifestResourceNames()
            .Any(name => name.Contains("Themes", StringComparison.OrdinalIgnoreCase)),
            "Load the external catalog, without an embedded theme resource.");
        await CheckUpdates(Path.Combine(folder, "updates"), bundle);
        var oldTheme = bundle.Themes.First().Record.DeepClone();
        oldTheme["id"] = "retired-custom";
        var old = new JsonObject { ["themes"] = new JsonArray(oldTheme), ["jamDefaultThemes"] = true }.ToJsonString();
        File.WriteAllText(oldFile, old);
        File.WriteAllText(Path.Combine(folder, "appearance.txt"), "theme:retired-custom");
        string source = Path.Combine(folder, "sample.json");
        var library = new PaletteLibrary(folder);
        var first = library.Themes.First(t => !t.Dark && library.Partner(t) != null);
        var second = library.Partner(first)!;
        Check(second != null && first.Dark != second.Dark && library.Partner(second) == first,
            "Bundled pairs should work in both directions.");
        var fresh = new PaletteLibrary(Path.Combine(folder, "fresh"));
        Check(library.Themes.Select(t => t.Id).SequenceEqual(bundle.Themes.Select(t => t.Id)) &&
            library.Find("retired-custom") == null &&
            File.ReadAllText(saved) == File.ReadAllText(Path.Combine(PaletteLibrary.Profile(Path.Combine(folder, "fresh")), "color-themes.json")) &&
            fresh.Themes.Select(t => t.Id).SequenceEqual(library.Themes.Select(t => t.Id)),
            "Fresh and upgraded installations must start with only the external defaults.");
        var preferences = new ModePreference(folder);
        preferences.Read(out string? id);
        Check(id == null && File.ReadAllText(oldFile) == old, "Keep the old collection separate and ignore its selected theme.");
        var oldMode = Path.Combine(folder, "mode-upgrade");
        Directory.CreateDirectory(oldMode);
        File.WriteAllText(Path.Combine(oldMode, "appearance.txt"), "dark");
        var modePreference = new ModePreference(oldMode);
        Check(modePreference.Read() == Avalonia.Styling.ThemeVariant.Dark, "Retain a built-in mode on upgrade.");
        File.WriteAllText(Path.Combine(oldMode, "appearance.txt"), "light");
        Check(modePreference.Read() == Avalonia.Styling.ThemeVariant.Dark, "Read the legacy mode only once.");
        var cards = library.CreatePreviews(true);
        var card = cards.Single(p => p.Current == second);
        Check(card.Alternate == first && cards.All(c => c.Alternate == null || c.Current.Dark) &&
            cards.Select(c => c.Current.Name).SequenceEqual(cards.Select(c => c.Current.Name).Order(StringComparer.CurrentCultureIgnoreCase)),
            "Open in app mode, sorted by displayed name.");
        card.Toggle();
        Check(card.Current == first && !card.FollowMode(true) && library.CreatePreviews(true, cards).Any(c => c.Current == first)
            && library.CreatePreviews(true).All(c => c.Alternate == null || c.Current.Dark), "Previews are local to one picker.");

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
        light.Remove("scrimOpacity");
        light["sourceOrder"] = 3;
        light["schemaVersion"] = 2;
        light["treatments"] = new JsonObject { ["scrimOpacity"] = .31, ["hover"] = "legacy", ["extension"] = 1 };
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
        Check(imported!.ScrimOpacity == .31 && !imported.Record.ContainsKey("sourceOrder") &&
            imported.Record["treatments"]!["extension"]!.GetValue<int>() == 1 &&
            imported.Record["treatments"]!["hover"] == null, "Normalize legacy fields without losing extensions.");
        preferences.Save(Avalonia.Styling.ThemeVariant.Default, imported.Id);
        library.Remove(first.Id);
        library = new PaletteLibrary(folder);
        Check(library.Find(first.Id) == null && library.Partner(second!) == null,
            "A removal must persist without hiding the remaining theme.");
        var document = JsonNode.Parse(File.ReadAllText(saved))!.AsObject();
        preferences.Read(out id);
        Check(document["jamDefaultThemes"]!.AsArray().Count == bundle.Themes.Count && library.Find(id)?.Name == "Example" &&
            File.ReadAllText(oldFile) == old && File.ReadAllText(Path.Combine(folder, "appearance.txt")) == "theme:retired-custom",
            "A second launch must preserve additions, removals and selection without touching legacy files.");
        CheckSource(saved);

        document["Source"] = "old writer";
        document["source"] = "custom";
        document["customMetadata"] = 42;
        File.WriteAllText(saved, document.ToJsonString());
        library.Remove("example-dark");
        Check(library.Find("example-dark") != null && File.ReadAllText(saved) == document.ToJsonString(),
            "A concurrent edit must prevent stale writes.");
        library = new PaletteLibrary(folder);
        var pair = library.Find("example-dark")!;
        string together = Path.Combine(folder, "pair.json"), single = Path.Combine(folder, "single.json");
        string whole = Path.Combine(folder, "all.json"), day = Path.Combine(folder, "Example Light.json");
        string night = Path.Combine(folder, "Example Dark.json");
        library.Export(together, PaletteExport.Pair, pair);
        library.Export(single, PaletteExport.Single, pair);
        library.Export(whole, PaletteExport.Collection);
        File.WriteAllText(night, "preserve");
        try { library.Export(folder, PaletteExport.Separate, pair); throw new Exception("Collision ignored."); }
        catch (IOException) { }
        Check(!File.Exists(day) && File.ReadAllText(night) == "preserve", "No partial split on collision.");
        File.Delete(night);
        library.Export(folder, PaletteExport.Separate, pair);
        foreach (string file in new[] { together, single, whole, day, night })
        {
            var export = CheckSource(file);
            Check(export["customMetadata"]!.GetValue<int>() == 42 && export["source"]!.ToString() == "custom" &&
                !export.ContainsKey("jamDefaultThemes"), "Keep unrelated collection metadata in exports.");
        }
        var both = CheckSource(together)["themes"]!.AsArray();
        Check(both.Count == 2 && both[0]!["appearance"]!.ToString() == "light" &&
            JsonNode.DeepEquals(both[1], CheckSource(single)["themes"]![0]) &&
            JsonNode.DeepEquals(both[0], CheckSource(day)["themes"]![0]) &&
            JsonNode.DeepEquals(both[1], CheckSource(night)["themes"]![0]) &&
            JsonNode.DeepEquals(CheckSource(whole)["themes"], document["themes"]), "Export order or records changed.");
        var exchange = new PaletteLibrary(Path.Combine(folder, "exchange"));
        await exchange.ImportAsync(night);
        Check(exchange.Partner(exchange.Find(pair.Id)!) == null, "One half is a standalone variant.");
        await exchange.ImportAsync(day);
        Check(exchange.Partner(exchange.Find(pair.Id)!)?.Id == imported.Id, "Restore separately imported links.");
        library.Remove("example-dark");
        CheckSource(saved);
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
        var items = updated["themes"]!.AsArray();
        items.Clear();
        File.WriteAllText(saved, updated.ToJsonString());
        Check(new PaletteLibrary(folder).Themes.Count == 0, "Do not repopulate a deliberately cleared library.");
        File.WriteAllText(saved, "{");
        library = new PaletteLibrary(folder);
        library.Remove(first.Id);
        Check(library.Warning != null && File.ReadAllText(saved) == "{", "Never overwrite an unreadable library.");
    }

    private static async Task CheckUpdates(string folder, PaletteLibrary bundle)
    {
        Directory.CreateDirectory(folder);
        string external = Path.Combine(folder, "JAM Themes.json");
        string profile = PaletteLibrary.Profile(folder);
        string saved = Path.Combine(profile, "color-themes.json");
        PaletteLibrary Open() => new(folder, external);
        JsonNode Variant(string id, string? partner, bool dark)
        {
            var copy = bundle.Themes.First().Record.DeepClone().AsObject();
            copy["id"] = id;
            copy["appearance"] = dark ? "dark" : "light";
            if (partner == null) copy.Remove("pairedThemeId");
            else copy["pairedThemeId"] = partner;
            return copy;
        }
        void Publish(params JsonNode[] variants) =>
            File.WriteAllText(external, new JsonObject
            {
                ["themes"] = new JsonArray(variants.Select(t => t.DeepClone()).ToArray())
            }.ToJsonString());

        var day = Variant("Day", "night", false);
        var night = Variant("Night", "DAY", true);
        var custom = Variant("Custom", null, false);
        custom["name"] = "My edit";
        var collision = Variant("CUSTOM", null, true);
        // Historical identifiers, independent of which records ship today.
        const string lightId = "421D13B7-38D0-4E08-B97B-F294AF775769";
        const string darkId = "c4fe5895-fa42-44d0-bf1d-f25469ddeae5";
        var original = Variant(lightId, darkId, false);
        var partial = Variant(darkId, lightId, true);

        Check(Open().Warning != null && Open().Themes.Count == 0 && !File.Exists(saved),
            "No fallback on a fresh install without a catalog.");
        Publish(original, partial);
        var library = Open();
        library.Remove(lightId);
        var source = Path.Combine(folder, "custom.json");
        File.WriteAllText(source, custom.ToJsonString());
        await library.ImportAsync(source);
        var preferences = new ModePreference(folder);
        preferences.Save(Avalonia.Styling.ThemeVariant.Default, "Custom");
        var before = CheckSource(saved);
        before["extension"] = "keep";
        File.WriteAllText(saved, before.ToJsonString());

        Publish(original, collision, day, night);
        library = Open();
        preferences.Read(out var selected);
        Check(library.Themes.Select(t => t.Id).SequenceEqual([darkId, "Custom", "Day", "Night"]) &&
            library.Find(selected)?.Name == "My edit" && library.Partner(library.Find("night")!)?.Id == "Day" &&
            library.Partner(library.Find(darkId)!) == null, "Append new IDs without replacing or restoring variants.");
        var merged = CheckSource(saved);
        Check(merged["extension"]!.ToString() == "keep" && merged["themes"]!.AsArray().Count == 4 &&
            merged["jamDefaultThemes"]!.AsArray().Count == 5, "Persist additions and collisions immediately.");
        var snapshot = File.ReadAllBytes(saved);
        File.SetLastWriteTimeUtc(saved, DateTime.UnixEpoch.AddDays(1));
        var stamp = File.GetLastWriteTimeUtc(saved);
        Publish();
        Check(Open().Themes.Count == 4, "A smaller distribution cannot remove user themes.");
        Publish(day, night, original, collision);
        Check(Open().Themes.Count == 4 && File.GetLastWriteTimeUtc(saved) == stamp, "No write on an unchanged offer.");
        File.WriteAllText(external, "{");
        Check(Open().Warning != null && Open().Find(selected)?.Name == "My edit", "Corrupt bundle preserves selection.");
        File.Delete(external);
        library = Open();
        Check(library.Warning != null && File.ReadAllBytes(saved).SequenceEqual(snapshot),
            "Unavailable bundles cannot rewrite a valid profile.");
        foreach (var theme in library.Themes) library.Remove(theme.Id);
        Check(CheckSource(saved)["themes"]!.AsArray().Count == 0, "Library remains writable without the bundle.");
        Publish(day, night, collision, original, partial);
        Check(Open().Themes.Count == 0, "A restored bundle cannot resurrect a cleared catalog.");
        Publish(Variant("Later", null, false));
        Check(Open().Themes.Single().Id == "Later", "Recover and append later releases.");

        // Simulate an unmarked, cleared installation upgrading directly to
        // an expanded collection with some original IDs temporarily absent.
        File.WriteAllText(saved, """{"themes":[],"extension":"original"}""");
        Publish(original, day, night);
        Check(Open().Themes.Select(t => t.Id).SequenceEqual(["Day", "Night"]),
            "An unmarked profile gets only genuinely new IDs on its first upgrade.");
        Publish(original, partial);
        library = Open();
        Check(library.Themes.Count == 2 && CheckSource(saved)["extension"]!.ToString() == "original",
            "Original IDs absent at migration must stay removed when reintroduced.");
        string export = Path.Combine(folder, "user.json");
        library.Export(export, PaletteExport.Collection);
        var result = CheckSource(export);
        Check(!result.ContainsKey("jamDefaultThemes") && !result.ContainsKey("jamLegacyDefaults"),
            "Never export private upgrade markers.");

        string broken = """{"themes":[],"jamDefaultThemes":[null]}""";
        File.WriteAllText(saved, broken);
        Check(Open().Warning != null && File.ReadAllText(saved) == broken, "Do not overwrite invalid history.");
        File.Delete(external);
        File.Delete(saved);
        await Open().ImportAsync(source);
        Publish(original);
        Check(Open().Themes.Count == 2, "Import before first successful bundle read must not trigger legacy migration.");
    }

    private static JsonObject CheckSource(string path)
    {
        var document = JsonNode.Parse(File.ReadAllText(path), documentOptions:
            new System.Text.Json.JsonDocumentOptions { AllowDuplicateProperties = false })!.AsObject();
        Check(document["Source"]!.ToString() == "https://github.com/JramJAM", "Missing canonical Source.");
        return document;
    }
}
