using Avalonia;

namespace UsageAnalyzer;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var builder = App.DesktopBuilder();
        if (args is not ["--check-install"]) return builder.StartWithClassicDesktopLifetime(args);
        builder.SetupWithoutStarting();
        var window = new MainWindow(false);
        var license = new LicenseWindow();
        string support = Path.Combine(AppContext.BaseDirectory, "app");
        using var resource = typeof(App).Assembly.GetManifestResourceStream("UsageAnalyzer.Themes")!;
        using var themes = new MemoryStream();
        resource.CopyTo(themes);
        bool ok = themes.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(support, "JAM Themes.json"))) &&
            new PaletteLibrary(null).Themes.Count == 26 && window.Icon != null && window.LicenseTarget.Width == 8 &&
            license.Terms.Text == File.ReadAllText(Path.Combine(support, "LICENSE")) &&
            File.Exists(Path.Combine(support, "README.md")) &&
            File.Exists(Path.Combine(support, "THIRD-PARTY-NOTICES.txt"));
        license.Close();
        window.Close();
        return ok ? 0 : 1;
    }
}
