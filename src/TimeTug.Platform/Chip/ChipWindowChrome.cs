using TimeTug.Platform.Flyout;
using TimeTug.Platform.Native;
using TimeTug.Presentation.Abstractions;

namespace TimeTug.Platform.Chip;

/// <summary>
/// The Win32 calls the chip window needs and WinUI does not wrap: a frameless tool window with rounded corners that is never activated, an exact
/// position above the other windows without activation, and the mouse position in physical pixels (a drag cannot be measured in the window's own
/// coordinates, which move with it). The app project may not call native code, so they live here.
/// </summary>
public static class ChipWindowChrome
{
    /// <summary>
    /// A frameless popup with rounded corners, no taskbar button and no Alt+Tab entry (<c>WS_EX_TOOLWINDOW</c>), and <c>WS_EX_NOACTIVATE</c>. The style alone does
    /// not keep WinUI from activating the window on a press; <see cref="NoActivateGuard"/> does, and the window installs both.
    /// </summary>
    public static void Style(nint hwnd)
    {
        FlyoutWindowChrome.StyleAsFlyout(hwnd);
        WindowChrome.MakeNonActivating(hwnd);
    }

    /// <summary>Puts the window exactly on <paramref name="bounds"/> (virtual-screen pixels) above the other windows and shows it, without activating it. Done twice: moving onto a monitor with another scale makes Windows resize the window on the way.</summary>
    public static void Place(nint hwnd, PixelRect bounds)
    {
        _ = WindowChrome.PlaceTopmost(hwnd, bounds.X, bounds.Y, bounds.Width, bounds.Height, activate: false);
        _ = WindowChrome.PlaceTopmost(hwnd, bounds.X, bounds.Y, bounds.Width, bounds.Height, activate: false);
    }

    /// <summary>The mouse position in physical pixels (virtual-screen coordinates).</summary>
    public static (int X, int Y) CursorPosition() => NativeMethods.GetCursorPos(out var point) ? (point.X, point.Y) : (0, 0);

    /// <summary>The window's outer rectangle in physical pixels, or null when it cannot be read.</summary>
    public static PixelRect? OuterBounds(nint hwnd) => WindowChrome.OuterBounds(hwnd);

    /// <summary>True when the window is a tool window that is not an app window and refuses activation (<c>WS_EX_NOACTIVATE</c>), read back from Windows.</summary>
    public static bool HasChipStyles(nint hwnd) => WindowChrome.IsToolWindow(hwnd) && WindowChrome.IsNonActivating(hwnd);

    /// <summary>The window that has the keyboard now (0 when none).</summary>
    public static nint ForegroundWindow() => NativeMethods.GetForegroundWindow();
}
