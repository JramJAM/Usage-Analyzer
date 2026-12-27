using System;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsageAnalyzer;

internal static class LicenseTests
{
    [DllImport("user32.dll")]
    private static extern bool GetKeyboardState([Out] byte[] state);
    [DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] state);
    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    public static async Task RunNative(MainWindow window)
    {
        if (OperatingSystem.IsWindows())
        {
            // Only the test thread receives these messages. Leave the system pointer in place.
            var handle = window.TryGetPlatformHandle()!.Handle;
            var origin = window.PointToScreen(default);
            var saved = new byte[256];
            Check(GetKeyboardState(saved), "Read the thread's modifier state.");
            try
            {
                var keys = new byte[256];
                keys[0x10] = keys[0xa0] = 0x80;
                Check(SetKeyboardState(keys), "Set Shift for the test thread.");
                int edge = (int)Math.Ceiling(8 * window.RenderScaling);
                for (int y = 0; y < edge; y++)
                for (int x = 0; x < edge; x++)
                {
                    nint screen = ((origin.Y + y) << 16) | ((origin.X + x) & 0xffff);
                    Check(SendMessageW(handle, 0x84, 0, screen) == 1, "Windows must route the entire corner to the client.");
                }
                SendMessageW(handle, 0x200, 4, 0);
                SendMessageW(handle, 0x201, 5, 0);
                SendMessageW(handle, 0x202, 4, 0);
            }
            finally { Check(SetKeyboardState(saved), "Restore the test thread's modifier state."); }
        }
        else new LicenseWindow { ShowActivated = false }.Show(window);
        await Task.Delay(250);
        var dialog = window.OwnedWindows.OfType<LicenseWindow>().Single();
        Check(dialog.IsVisible && dialog.Terms.Text!.Contains("Software: JAM Usage Analyzer"), "Native license text.");
        dialog.Close();
        Check(window.IsVisible && !window.OwnedWindows.Any(), "Native owner remains open.");
    }

    public static void Run(MainWindow window)
    {
        const RawInputModifiers shift = RawInputModifiers.Shift;
        var center = new Point(4, 4);
        var outside = new Point(8, 4);
        window.UpdateLayout();
        var target = window.FindControl<Border>("LicenseTarget")
            ?? throw new InvalidOperationException("Missing license corner.");
        Check(target.TranslatePoint(default, window) == new Point(0, 0) && target.Bounds.Size == new Size(8, 8),
            "The target must occupy the top-left 8 by 8 logical pixels.");
        for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++)
            Check(window.InputHitTest(new Point(x, y)) == target, $"Missed the corner at ({x}, {y}).");

        void ExpectClosed(string action)
        {
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
            Check(!window.OwnedWindows.OfType<LicenseWindow>().Any(), $"License stayed or became visible after {action}.");
        }

        void RejectClick(Point point, RawInputModifiers modifiers, MouseButton button = MouseButton.Left)
        {
            window.MouseMove(point, modifiers);
            window.MouseDown(point, button, modifiers);
            window.MouseUp(point, button, modifiers);
            ExpectClosed($"{modifiers} + {button} at {point}");
        }

        RejectClick(center, RawInputModifiers.None);
        RejectClick(center, shift | RawInputModifiers.Control);
        RejectClick(center, shift | RawInputModifiers.Alt);
        RejectClick(center, shift, MouseButton.Right);
        RejectClick(center, shift, MouseButton.Middle);
        RejectClick(outside, shift);
        RejectClick(new Point(4, 8), shift);

        window.MouseDown(center, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(center, MouseButton.Left, shift);
        ExpectClosed("pressing Shift too late");
        window.MouseDown(center, MouseButton.Left, shift);
        window.MouseUp(center, MouseButton.Left, RawInputModifiers.None);
        ExpectClosed("releasing Shift too early");
        window.MouseDown(center, MouseButton.Left, shift);
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.LeftShift });
        window.MouseUp(center, MouseButton.Left, shift);
        ExpectClosed("releasing and pressing Shift again");
        window.MouseDown(center, MouseButton.Left, shift);
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.LeftCtrl,
            KeyModifiers = KeyModifiers.Shift | KeyModifiers.Control });
        window.MouseUp(center, MouseButton.Left, shift);
        ExpectClosed("pressing an extra modifier during the click");

        var edge = new Point(7, 4);
        window.MouseDown(outside, MouseButton.Left, shift);
        window.MouseUp(edge, MouseButton.Left, shift);
        ExpectClosed("starting outside");
        window.MouseDown(edge, MouseButton.Left, shift);
        window.MouseUp(outside, MouseButton.Left, shift);
        ExpectClosed("ending outside");
        foreach (var move in new[] { outside, new Point(3, 4) })
        {
            window.MouseDown(edge, MouseButton.Left, shift);
            window.MouseMove(move, shift | RawInputModifiers.LeftMouseButton);
            window.MouseUp(edge, MouseButton.Left, shift);
            ExpectClosed($"dragging to {move} and back");
        }

        window.MouseMove(center, shift);
        window.MouseDown(center, MouseButton.Left, shift);
        ExpectClosed("mouse-down alone");
        window.MouseUp(center, MouseButton.Left, shift);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Background);
        var dialog = window.OwnedWindows.OfType<LicenseWindow>().Single();
        try
        {
            var terms = dialog.FindControl<TextBox>("Terms");
            Check(dialog.IsVisible && terms is { IsReadOnly: true, Text: { } text } &&
                text.Contains("Copyright 2026 JramJAM") && text.Contains("Software: JAM Usage Analyzer") &&
                text.Contains("Commons Clause") && text.Contains("License: MIT License"),
                "Expected the embedded JAM Usage Analyzer license in a read-only dialog.");
            dialog.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Close"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ExpectClosed("clicking Close");
            Check(window.IsVisible, "Closing the license closed the main window.");
        }
        finally
        {
            if (dialog.IsVisible) dialog.Close();
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
