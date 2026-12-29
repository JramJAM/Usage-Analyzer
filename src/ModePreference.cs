using Avalonia.Styling;

namespace UsageAnalyzer;

// A saved System Default is explicit, so a reset cannot reactivate a legacy mode.
internal sealed class ModePreference(string folder)
{
    private readonly string directory = PaletteLibrary.Profile(folder);
    private string PathName => Path.Combine(directory, "appearance.txt");

    internal ThemeVariant Read() => Read(out _);

    internal ThemeVariant Read(out string? id)
    {
        id = null;
        try
        {
            if (new DirectoryInfo(directory).LinkTarget != null) return ThemeVariant.Default;
            var file = new FileInfo(PathName);
            bool legacy = !file.Exists;
            if (legacy) file = new FileInfo(Path.Combine(folder, "appearance.txt"));
            string value = file.Exists && file.LinkTarget == null && file.Length <= 16 * 1024 * 1024
                ? File.ReadAllText(file.FullName).Trim() : "";
            if (!legacy && value.StartsWith("theme:", StringComparison.Ordinal)) id = value[6..];
            var mode = value switch
            {
                "dark" => ThemeVariant.Dark,
                "light" => ThemeVariant.Light,
                _ => ThemeVariant.Default
            };
            if (legacy) Save(mode, firstRun: true);
            return mode;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ThemeVariant.Default;
        }
    }

    internal bool Save(ThemeVariant mode, string? id = null, bool firstRun = false)
    {
        try
        {
            if (Directory.CreateDirectory(directory).LinkTarget != null) return false;
            var temp = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temp, id != null ? "theme:" + id :
                    mode == ThemeVariant.Dark ? "dark" : mode == ThemeVariant.Light ? "light" : "system");
                File.Move(temp, PathName, overwrite: !firstRun);
            }
            finally { File.Delete(temp); }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
