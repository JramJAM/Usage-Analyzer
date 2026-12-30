using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace UsageAnalyzer;

internal enum PaletteExport { Single, Pair, Separate, Collection }

internal sealed partial class PaletteLibrary
{
    private JsonObject CombinedMetadata()
    {
        var fields = defaults.Metadata.DeepClone().AsObject();
        foreach (var field in personal.Metadata) fields[field.Key] = field.Value?.DeepClone();
        return fields;
    }

    private static byte[] Serialize(IEnumerable<AppPalette> themes, JsonObject metadata)
    {
        var document = metadata.DeepClone().AsObject();
        document.Insert(0, "Source", "https://github.com/JramJAM");
        document["themes"] = new JsonArray(themes.Select(t => t.Record.DeepClone()).ToArray());
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, new JsonSerializerOptions { WriteIndented = true });
        if (bytes.Length > MaxBytes) throw new InvalidDataException("The collection exceeds 16 MiB.");
        return bytes;
    }

    private static bool Portable(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 250 ||
            !OperatingSystem.IsWindows() && Encoding.UTF8.GetByteCount(name) > 250 ||
            name.Any(c => c < ' ' || "<>:\"/\\|?*".Contains(c))) return false;
        string stem = name.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return false;
        return !(stem.Length == 4 && (stem[..3] is "COM" or "LPT") && "123456789¹²³".Contains(stem[3]));
    }

    private string Stem(AppPalette theme, bool pair) =>
        !pair && Themes.Any(t => t.Dark != theme.Dark && string.Equals(t.Name, theme.Name, StringComparison.OrdinalIgnoreCase))
            ? $"{theme.Name} {theme.Mode}" : theme.Name;

    internal string SuggestedName(AppPalette? theme, PaletteExport kind)
    {
        string stem = theme == null ? "JAM Themes" : Stem(theme, kind == PaletteExport.Pair);
        return Portable(stem) ? stem + ".json" : "theme.json";
    }

    internal void Export(string destination, PaletteExport kind, AppPalette? theme = null)
    {
        if (!MainWindow.IsLocal(destination)) throw new IOException("Choose a local destination.");
        var files = new List<(string Target, byte[] Bytes)>();
        if (kind == PaletteExport.Collection) files.Add((destination, Serialize(Themes, CombinedMetadata())));
        else if (theme == null || Find(theme.Id) != theme) throw new InvalidDataException("Choose a theme again.");
        else if (kind == PaletteExport.Single) files.Add((destination, Serialize([theme], Owner(theme).Metadata)));
        else
        {
            var other = Partner(theme) ?? throw new InvalidDataException("Choose a linked theme.");
            AppPalette[] pair = theme.Dark ? [other, theme] : [theme, other];
            if (kind == PaletteExport.Pair)
            {
                var metadata = Owner(theme) == Owner(other) ? Owner(theme).Metadata : CombinedMetadata();
                files.Add((destination, Serialize(pair, metadata)));
            }
            else foreach (var item in pair)
            {
                string stem = string.Equals(theme.Name, other.Name, StringComparison.OrdinalIgnoreCase)
                    ? $"{item.Name} {item.Mode}" : item.Name;
                if (!Portable(stem)) throw new IOException("A theme name cannot be used as a filename. Export it individually.");
                files.Add((Path.Combine(destination, stem + ".json"), Serialize([item], Owner(item).Metadata)));
            }
        }

        // Check the entire batch before creating anything. Never overwrite a
        // working collection, an import, or a file created during the export.
        foreach (var (target, _) in files)
        {
            if (!target.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a JSON filename.");
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (new[] { defaults, personal }.Any(c => c.FileName != null &&
                string.Equals(Path.GetFullPath(c.FileName), Path.GetFullPath(target), comparison)))
                throw new IOException("Choose a filename outside the two working collections.");
            if (Path.Exists(target) || new FileInfo(target).LinkTarget != null)
                throw new IOException("A file already exists. Choose another name or folder.");
        }
        var staged = new List<string>();
        int completed = 0;
        try
        {
            foreach (var (target, bytes) in files)
            {
                string temp = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
                using var output = CreateTemporary(temp);
                staged.Add(temp);
                output.Write(bytes);
                output.Flush(true);
            }
            foreach (var (target, _) in files)
            {
                File.Move(staged[completed], target);
                completed++;
            }
        }
        catch (Exception ex) when (completed > 0 && FileError(ex))
        {
            throw new IOException($"Only {Path.GetFileName(files[0].Target)} was exported. Choose another folder.", ex);
        }
        finally
        {
            foreach (string temp in staged.Skip(completed)) File.Delete(temp);
        }
    }

    private static FileStream CreateTemporary(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }
}

internal static class PaletteExportMenu
{
    internal static ContextMenu Create(Window owner, PaletteLibrary library, Func<AppPalette> current, Action<string> status)
    {
        var menu = new ContextMenu();
        void Add(string label, PaletteExport kind)
        {
            var item = new MenuItem { Header = label };
            item.Click += async (_, _) => await Choose(owner, library, current(), kind, status);
            menu.Items.Add(item);
        }
        if (library.Partner(current()) != null)
        {
            Add("Export light and dark together…", PaletteExport.Pair);
            Add("Export light and dark separately…", PaletteExport.Separate);
        }
        Add("Export theme…", PaletteExport.Single);
        return menu;
    }

    internal static async Task Choose(Window owner, PaletteLibrary library, AppPalette? theme, PaletteExport kind,
        Action<string> status)
    {
        try
        {
            using IStorageItem? item = kind == PaletteExport.Separate
                ? (await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    { Title = "Export light and dark as two JSON files" })).FirstOrDefault()
                : await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = kind == PaletteExport.Collection ? "Export whole collection" :
                        kind == PaletteExport.Pair ? "Export light and dark together" : "Export theme",
                    SuggestedFileName = library.SuggestedName(theme, kind),
                    DefaultExtension = "json", ShowOverwritePrompt = false,
                    FileTypeChoices = [new FilePickerFileType("JSON files") { Patterns = ["*.json"] }]
                });
            if (item == null || !owner.IsVisible) return;
            if (item.TryGetLocalPath() is not { } path) throw new IOException("Choose a local drive.");
            library.Export(path, kind, theme);
            status(kind == PaletteExport.Separate ? "Exported two JSON files." : "Exported " + Path.GetFileName(path));
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or InvalidDataException) { status(e.Message); }
        catch (Exception) { status("Could not export themes. Choose a writable local folder and try again."); }
    }
}
