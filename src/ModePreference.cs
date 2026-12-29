using Avalonia.Styling;

namespace UsageAnalyzer;

// Only a light or dark override needs storage. A missing file means follow the desktop.
internal sealed class ModePreference(string folder)
{
    private readonly string path = Path.Combine(folder, "appearance.txt");

    internal ThemeVariant Read()
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > 32) return ThemeVariant.Default;
            return File.ReadAllText(path).Trim() switch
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

    internal bool Save(ThemeVariant mode)
    {
        try
        {
            if (mode == ThemeVariant.Default)
            {
                File.Delete(path);
                return true;
            }

            Directory.CreateDirectory(folder);
            var temp = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temp, mode == ThemeVariant.Dark ? "dark" : "light");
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
