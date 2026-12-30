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
        var bundle = new PaletteLibrary(null, PaletteLibrary.BundlePath);
        Check(bundle.Warning == null && bundle.Themes.Count > 0 && !typeof(App).Assembly.GetManifestResourceNames()
            .Any(name => name.Contains("Themes", StringComparison.OrdinalIgnoreCase)),
            "Load the external catalog, without an embedded theme resource.");
        var template = bundle.Themes.First();
        await CheckUpdates(Path.Combine(folder, "updates"), template);

        string saved = Path.Combine(folder, "User Themes.json");
        string external = Path.Combine(folder, "JAM Themes.json");
        PaletteLibrary Open() => new(folder, external);
        var oldFile = Path.Combine(folder, "color-themes.json");
        var combined = Path.Combine(Directory.CreateDirectory(PaletteLibrary.Profile(folder)).FullName, "color-themes.json");
        var old = Collection(Variant(template, "retired-custom"));
        File.WriteAllText(oldFile, old);
        File.WriteAllText(combined, old);
        File.WriteAllText(Path.Combine(folder, "appearance.txt"), "theme:retired-custom");
        string source = Path.Combine(folder, "sample.json");
        File.WriteAllText(external, Collection(Variant(template, "Day", "Night"), Variant(template, "Night", "DAY", true)));
        var library = Open();
        var first = library.Find("day")!;
        var second = library.Partner(first)!;
        Check(second != null && first.Dark != second.Dark && library.Partner(second) == first,
            "Bundled pairs should work in both directions.");
        Check(library.Themes.Count == 2 && library.Find("retired-custom") == null && !File.Exists(saved),
            "Ignore both obsolete collections without seeding a personal file.");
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
        library = Open();
        Check(library.Find(first.Id) == null && library.Partner(second!) == null,
            "A removal must persist without hiding the remaining theme.");
        var document = JsonNode.Parse(File.ReadAllText(saved))!.AsObject();
        preferences.Read(out id);
        Check(document["themes"]!.AsArray().Count == 2 && File.ReadAllText(combined) == old && library.Find(id)?.Name == "Example" &&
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
        // Start with a pair imported separately, then move one half to the other source.
        var records = document["themes"]!.AsArray();
        var defaultDark = records.Single(t => t!["id"]!.ToString() == "Example-Dark")!;
        records.Remove(defaultDark);
        File.WriteAllText(saved, document.ToJsonString());
        var defaults = CheckSource(external);
        defaults["vendor"] = "Sample";
        defaults["themes"]!.AsArray().Add(defaultDark);
        File.WriteAllText(external, defaults.ToJsonString());
        library = Open();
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
            if (file != single && file != night)
                Check(export["customMetadata"]!.GetValue<int>() == 42 && export["source"]!.ToString() == "custom",
                    "Retain personal metadata when exporting a personal variant.");
            if (file != day)
                Check(export["vendor"]!.ToString() == "Sample", "Retain default metadata when exporting a default variant.");
        }
        var both = CheckSource(together)["themes"]!.AsArray();
        Check(both.Count == 2 && both[0]!["appearance"]!.ToString() == "light" &&
            JsonNode.DeepEquals(both[1], CheckSource(single)["themes"]![0]) &&
            JsonNode.DeepEquals(both[0], CheckSource(day)["themes"]![0]) &&
            JsonNode.DeepEquals(both[1], CheckSource(night)["themes"]![0]) &&
            JsonNode.DeepEquals(CheckSource(whole)["themes"],
                new JsonArray(library.Themes.Select(t => t.Record.DeepClone()).ToArray())), "Export order or records changed.");
        var exchange = new PaletteLibrary(Path.Combine(folder, "exchange"), Path.Combine(folder, "missing.json"));
        await exchange.ImportAsync(night);
        Check(exchange.Partner(exchange.Find(pair.Id)!) == null, "One half is a standalone variant.");
        await exchange.ImportAsync(day);
        Check(exchange.Partner(exchange.Find(pair.Id)!)?.Id == imported.Id, "Restore separately imported links.");
        library.Remove("example-dark");
        Check(File.ReadAllText(saved) == document.ToJsonString() && CheckSource(external)["vendor"]!.ToString() == "Sample",
            "Removing the default half must not alter the personal half.");
        await library.ImportAsync(night);
        library.Remove("example-dark");
        var updated = CheckSource(saved);
        Check(updated["customMetadata"]!.GetValue<int>() == 42 &&
            Open().Find("example-light")!.Record["custom"]!.GetValue<string>() == "Keep me",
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
        library.Remove("example-light");
        library.Remove(second!.Id);
        Check(CheckSource(saved)["themes"]!.AsArray().Count == 0 && CheckSource(external)["themes"]!.AsArray().Count == 0 &&
            Open().Themes.Count == 0, "Leave valid empty collections after deleting the last theme in each.");
    }

    private static JsonObject Variant(AppPalette template, string id, string? partner = null, bool dark = false)
    {
        var copy = template.Record.DeepClone().AsObject();
        copy["id"] = id;
        copy["name"] = id;
        copy["appearance"] = dark ? "dark" : "light";
        if (partner == null) copy.Remove("pairedThemeId");
        else copy["pairedThemeId"] = partner;
        return copy;
    }

    private static string Collection(params JsonObject[] items) =>
        new JsonObject { ["themes"] = new JsonArray(items.Select(t => t.DeepClone()).ToArray()) }.ToJsonString();

    private static async Task CheckUpdates(string folder, AppPalette template)
    {
        Directory.CreateDirectory(folder);
        string external = Path.Combine(folder, "JAM Themes.json");
        string saved = Path.Combine(folder, "User Themes.json");
        string source = Path.Combine(folder, "import.json");
        PaletteLibrary Open() => new(folder, external);
        JsonObject Sample(string id) => Variant(template, id);
        string Defaults(int count, string prefix) =>
            Collection(Enumerable.Range(1, count).Select(i => Sample(prefix + i)).ToArray());

        Check(Open().Themes.Count == 0 && !File.Exists(external) && !File.Exists(saved),
            "Missing files should not trigger regeneration.");
        foreach (var reserved in new[] { saved, external })
        {
            try { Open().Export(reserved, PaletteExport.Collection); throw new Exception("Export seeded a working file."); }
            catch (IOException) { }
        }
        string original = Defaults(10, "Default");
        File.WriteAllText(external, original);
        var library = Open();
        File.WriteAllText(source, "{");
        await library.ImportAsync(source);
        var exact = Sample("Default1");
        exact["sourceOrder"] = 1;
        File.WriteAllText(source, exact.ToJsonString());
        await library.ImportAsync(source);
        Check(!File.Exists(saved) && library.Themes.Count == 10, "Invalid and normalized duplicate imports create no file.");

        var beforeImport = Open();
        var sameName = Sample("Custom");
        sameName["name"] = "Default1";
        File.WriteAllText(source, Collection(sameName, Sample("Alpha"), Sample("Zulu")));
        await library.ImportAsync(source);
        var preferences = new ModePreference(folder);
        preferences.Save(Avalonia.Styling.ThemeVariant.Default, "Custom");
        string personal = File.ReadAllText(saved);
        Check(library.Themes.Count == 13 && library.Themes.Count(t => t.Name == "Default1") == 2 &&
            CheckSource(saved)["themes"]!.AsArray().Count == 3 && File.ReadAllText(external) == original,
            "Keep equal display names with distinct IDs and import to personal storage only.");
        File.WriteAllText(source, Sample("Concurrent").ToJsonString());
        await beforeImport.ImportAsync(source);
        Check(File.ReadAllText(saved) == personal && beforeImport.Find("Concurrent") == null,
            "A second window cannot overwrite a personal file created since opening.");
        var names = library.CreatePreviews(false).Select(c => c.Current.Name).ToArray();
        Check(names.SequenceEqual(names.Order(StringComparer.CurrentCultureIgnoreCase)), "Sort both files together.");
        library.Remove("Default2");
        library.Remove("Default3");
        Check(CheckSource(external)["themes"]!.AsArray().Count == 8 && Open().Themes.Count == 11 &&
            Open().Find("Default2") == null && Open().Find("Default3") == null && File.ReadAllText(saved) == personal,
            "Remove two defaults only from JAM Themes.json.");
        File.WriteAllText(external, Defaults(4, "Next"));
        library = Open();
        Check(library.Themes.Count == 7 && library.Find("Default1") == null && library.Find("Next4") != null,
            "The new four defaults replace all previous defaults.");
        var edited = Sample("Next4");
        edited["name"] = "New name";
        edited["swatches"]!["s1"] = "#987abc";
        File.WriteAllText(external, Collection(edited));
        library = Open();
        Check(library.Find("Next4")?.Name == "New name" && library.Find("Next4")?.Swatch("s1") == "#987abc",
            "Reload changes to an existing default.");
        File.WriteAllText(external, original);
        library = Open();
        preferences.Read(out var selected);
        Check(library.Themes.Count == 13 && library.Find("Default2") != null && library.Find("Default3") != null &&
            library.Find(selected)?.Id == "Custom" && File.ReadAllText(saved) == personal,
            "Restoring the bundle restores deleted defaults without changing personal themes or selection.");

        var stale = Open();
        var replacement = Sample("DEFAULT1");
        replacement["name"] = "Personal override";
        File.WriteAllText(source, replacement.ToJsonString());
        await library.ImportAsync(source);
        Check(Open().Find("Default1")?.Name == "Personal override" && Open().Themes.Count == 13,
            "A changed personal record overrides a default by case-insensitive ID.");
        stale.Remove("Default1");
        Check(File.ReadAllText(external) == original, "Reject stale ownership when another window adds an override.");
        library.Remove("DEFAULT1");
        Check(library.Find("Default1")?.Name == "Default1" && File.ReadAllText(external) == original,
            "Removing a personal override reveals its default.");
        File.WriteAllText(external, original + " ");
        library.Remove("Default1");
        Check(File.ReadAllText(external) == original + " ", "Reject a stale default write.");

        foreach (string target in new[] { external, saved })
        {
            string before = File.ReadAllText(target);
            var attributes = File.GetAttributes(target);
            try
            {
                File.SetAttributes(target, attributes | FileAttributes.ReadOnly);
                Open().Remove(target == external ? "Default1" : "Custom");
                Check(File.ReadAllText(target) == before, "Do not replace a read-only file.");
            }
            finally { File.SetAttributes(target, attributes); }
        }

        File.WriteAllText(external, Collection());
        Check(Open().Find(selected) != null && Open().Themes.Count == 3, "An empty bundle leaves personal themes available.");
        File.Delete(external);
        library = Open();
        File.WriteAllText(source, Sample("Later").ToJsonString());
        await library.ImportAsync(source);
        Check(Open().Find(selected) != null && Open().Find("Later") != null && !File.Exists(external),
            "Import without recreating a missing bundle.");
        File.WriteAllText(external, "{");
        library = Open();
        library.Remove("Later");
        Check(library.Warning != null && Open().Find(selected) != null && Open().Find("Later") == null &&
            File.ReadAllText(external) == "{", "A damaged default file must not block personal edits.");
        File.WriteAllText(external, original);
        File.WriteAllText(saved, "{");
        library = Open();
        await library.ImportAsync(source);
        library.Remove("Default1");
        Check(library.Warning != null && File.ReadAllText(saved) == "{" && Open().Themes.Count == 9 &&
            Open().Find("Default1") == null, "A damaged personal file blocks imports but permits default edits.");
    }

    private static JsonObject CheckSource(string path)
    {
        var document = JsonNode.Parse(File.ReadAllText(path), documentOptions:
            new System.Text.Json.JsonDocumentOptions { AllowDuplicateProperties = false })!.AsObject();
        Check(document["Source"]!.ToString() == "https://github.com/JramJAM", "Missing canonical Source.");
        return document;
    }
}
