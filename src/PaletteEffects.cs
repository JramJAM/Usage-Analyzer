using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace UsageAnalyzer;

internal static class PaletteEffects
{
    // Add a sibling to the existing content. Never reparent the focused control.
    private static Border Cover(Panel root, int order)
    {
        var margin = root.Margin;
        var layer = new Border
        {
            IsHitTestVisible = false,
            ZIndex = order,
            Margin = new Thickness(-margin.Left, -margin.Top, -margin.Right, -margin.Bottom)
        };
        if (root is Grid grid)
        {
            Grid.SetRowSpan(layer, Math.Max(1, grid.RowDefinitions.Count));
            Grid.SetColumnSpan(layer, Math.Max(1, grid.ColumnDefinitions.Count));
        }
        root.Children.Add(layer);
        return layer;
    }

    internal static async Task ShowThemedDialog(this Window dialog, Window owner)
    {
        if (Application.Current is not App app || owner.Content is not Panel root)
        {
            await dialog.ShowDialog(owner);
            return;
        }
        var shade = Cover(root, 100);
        void Update()
        {
            var palette = app.HighContrast ? null : app.SelectedPalette;
            shade.Background = palette == null ? null : SolidColorBrush.Parse(palette.Color("modalScrim"));
            shade.Opacity = palette?.ScrimOpacity ?? 0;
        }
        app.AppearanceChanged += Update;
        try
        {
            Update();
            await dialog.ShowDialog(owner);
        }
        finally
        {
            app.AppearanceChanged -= Update;
            root.Children.Remove(shade);
        }
    }

    // A short-lived, in-memory copy of the old frame keeps all live controls
    // interactive as the new resources and templates are applied.
    private static Action? stopFade;

    internal static void Fade()
    {
        stopFade?.Invoke();
        if (Application.Current is not App { HighContrast: false,
                ApplicationLifetime: IClassicDesktopStyleApplicationLifetime desktop } app ||
            !AnimationsEnabled()) return;

        List<(Panel Root, Border Layer, RenderTargetBitmap Frame)> frames = [];
        foreach (var window in desktop.Windows)
        {
            if (!window.IsVisible || window.WindowState == WindowState.Minimized ||
                window.Content is not Panel root || window.Bounds.Width < 1 || window.Bounds.Height < 1) continue;

            // Bound the temporary allocation on large, high-DPI displays.
            var size = window.Bounds.Size;
            double scale = Math.Min(window.RenderScaling, Math.Sqrt(3_000_000 / (size.Width * size.Height)));
            RenderTargetBitmap? frame = null;
            try
            {
                frame = new RenderTargetBitmap(PixelSize.FromSize(size, scale), new Vector(96 * scale, 96 * scale));
                frame.Render(window);
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
            {
                frame?.Dispose();
                continue;
            }
            var layer = Cover(root, 101);
            layer.Background = new ImageBrush(frame) { Stretch = Stretch.Fill };
            frames.Add((root, layer, frame));
        }
        if (frames.Count == 0) return;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        var elapsed = new Stopwatch();
        void Stop()
        {
            timer.Stop();
            app.AppearanceChanged -= CheckContrast;
            stopFade = null;
            foreach (var (root, layer, frame) in frames)
            {
                root.Children.Remove(layer);
                layer.Background = null;
                frame.Dispose();
            }
        }
        void CheckContrast()
        {
            if (app.HighContrast) Stop();
        }
        stopFade = Stop;
        app.AppearanceChanged += CheckContrast;
        timer.Tick += (_, _) =>
        {
            double remaining = 1 - elapsed.Elapsed.TotalMilliseconds / 200;
            if (remaining <= 0) { Stop(); return; }
            foreach (var (_, layer, _) in frames) layer.Opacity = remaining * remaining;
        };
        Dispatcher.UIThread.Post(() =>
        {
            if (stopFade != Stop) return;
            elapsed.Start();
            timer.Start();
        }, DispatcherPriority.Loaded);
    }

    // Avalonia's color settings expose contrast, but not reduced motion.
    private static bool AnimationsEnabled()
    {
        if (OperatingSystem.IsWindows())
            return SystemParametersInfoW(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out int enabled, 0) && enabled != 0;
        if (!OperatingSystem.IsLinux()) return false;
        try
        {
            const string key = "enable-animations";
            var source = g_settings_schema_source_get_default();
            if (source == 0) return false;
            var schema = g_settings_schema_source_lookup(source, "org.gnome.desktop.interface", 1);
            if (schema == 0) return false;
            try
            {
                if (g_settings_schema_has_key(schema, key) == 0) return false;
                var settings = g_settings_new_full(schema, 0, 0);
                if (settings == 0) return false;
                try { return g_settings_get_boolean(settings, key) != 0; }
                finally { g_object_unref(settings); }
            }
            finally { g_settings_schema_unref(schema); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfoW(uint action, uint param, out int value, uint flags);

    private const string Gio = "libgio-2.0.so.0";
    [DllImport(Gio)] private static extern nint g_settings_schema_source_get_default();
    [DllImport(Gio)] private static extern nint g_settings_schema_source_lookup(nint source, string id, int recursive);
    [DllImport(Gio)] private static extern int g_settings_schema_has_key(nint schema, string key);
    [DllImport(Gio)] private static extern void g_settings_schema_unref(nint schema);
    [DllImport(Gio)] private static extern nint g_settings_new_full(nint schema, nint backend, nint path);
    [DllImport(Gio)] private static extern int g_settings_get_boolean(nint settings, string key);
    [DllImport("libgobject-2.0.so.0")] private static extern void g_object_unref(nint obj);
}
