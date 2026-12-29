using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsageAnalyzer;

public partial class MainWindow
{
    private IPointer? licensePointer;
    private Point licenseStart;

    private void InstallLicenseCorner()
    {
        // Keep Avalonia's implicit capture on the border through mouse-up.
        LicenseTarget.AddHandler(PointerPressedEvent, LicensePressed, RoutingStrategies.Bubble, handledEventsToo: true);
        LicenseTarget.AddHandler(PointerMovedEvent, LicenseMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        LicenseTarget.AddHandler(PointerReleasedEvent, LicenseReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        LicenseTarget.PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer == licensePointer) licensePointer = null;
        };
        Deactivated += (_, _) => licensePointer = null;
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (e.Key is Key.LeftShift or Key.RightShift) licensePointer = null;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.LeftShift or Key.RightShift) &&
                (e.KeyModifiers != KeyModifiers.Shift || e.Key is Key.LeftCtrl or Key.RightCtrl or
                    Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)) licensePointer = null;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        // On Linux, the floating fullscreen title bar can be a sibling of the window.
        if (OperatingSystem.IsLinux())
        {
            Opened += (_, _) =>
            {
                if (this.GetVisualParent() is not InputElement host) return;
                host.AddHandler(PointerPressedEvent, LicenseDecorationPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
                Closed += (_, _) => host.RemoveHandler(PointerPressedEvent, LicenseDecorationPressed);
            };
        }
    }

    private void LicenseDecorationPressed(object? sender, PointerPressedEventArgs e)
    {
        if (WindowState != WindowState.FullScreen || e.Source is not Visual source ||
            source == this || this.IsVisualAncestorOf(source)) return;
        LicensePressed(sender, e);
        if (licensePointer == e.Pointer) e.Pointer.Capture(LicenseTarget);
    }

    private bool InLicenseArea(PointerPoint point)
    {
        var buttons = point.Properties;
        return !buttons.IsRightButtonPressed && !buttons.IsMiddleButtonPressed &&
            !buttons.IsXButton1Pressed && !buttons.IsXButton2Pressed &&
            point.Position.X >= 0 && point.Position.X < LicenseTarget.Width &&
            point.Position.Y >= 0 && point.Position.Y < LicenseTarget.Height;
    }

    private bool StillLicenseClick(PointerPoint point) =>
        InLicenseArea(point) && ((Vector)(point.Position - licenseStart)).Length < 4;

    private void LicensePressed(object? sender, PointerPressedEventArgs e)
    {
        licensePointer = null;
        var point = e.GetCurrentPoint(LicenseTarget);
        if (e.Pointer.Type != PointerType.Mouse || e.KeyModifiers != KeyModifiers.Shift || !InLicenseArea(point) ||
            (!point.Properties.IsLeftButtonPressed &&
             point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)) return;
        licenseStart = point.Position;
        licensePointer = e.Pointer;
        e.Handled = true;
    }

    private void LicenseMoved(object? sender, PointerEventArgs e)
    {
        if (e.Pointer == licensePointer && ((e.KeyModifiers & ~KeyModifiers.Shift) != 0 ||
            !StillLicenseClick(e.GetCurrentPoint(LicenseTarget)))) licensePointer = null;
    }

    private void LicenseReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (licensePointer != e.Pointer) return;
        licensePointer = null;
        e.Handled = true;
        var point = e.GetCurrentPoint(LicenseTarget);
        if (e.KeyModifiers != KeyModifiers.Shift || !StillLicenseClick(point) ||
            (point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonReleased &&
             e.InitialPressMouseButton != MouseButton.Left)) return;

        // Let mouse-up finish routing and release capture before the dialog takes focus.
        Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible && !OwnedWindows.OfType<LicenseWindow>().Any())
                _ = new LicenseWindow().ShowThemedDialog(this);
        });
    }
}
