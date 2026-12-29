using Avalonia.Styling;

namespace UsageAnalyzer;

// Only the selected ID or the built-in mode belongs to Usage Analyzer.
internal sealed class ModePreference(string folder)
{
    private readonly string path = Path.Combine(folder, "appearance.txt");

    internal ThemeVariant Read() => Read(out _);

    internal ThemeVariant Read(out string? id)
    {
        id = null;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > 16 * 1024 * 1024) return ThemeVariant.Default;
            string value = File.ReadAllText(path).Trim();
            if (value.StartsWith("theme:", StringComparison.Ordinal)) id = value[6..];
            return value switch
            {
                "dark" => ThemeVariant.Dark,
                "light" => ThemeVariant.Light,
                _ => ThemeVariant.Default
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ThemeVariant.Default;
        }
    }

    internal bool Save(ThemeVariant mode, string? id = null)
    {
        try
        {
            if (mode == ThemeVariant.Default && id == null)
            {
                File.Delete(path);
                return true;
            }

            Directory.CreateDirectory(folder);
            var temp = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temp, id != null ? "theme:" + id : mode == ThemeVariant.Dark ? "dark" : "light");
                File.Move(temp, path, overwrite: true);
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
