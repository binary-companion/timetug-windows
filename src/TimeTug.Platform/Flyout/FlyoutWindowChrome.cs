using TimeTug.Platform.Native;
using TimeTug.Presentation.Abstractions;

namespace TimeTug.Platform.Flyout;

/// <summary>
/// The Win32 calls the flyout window needs and WinUI does not wrap: a plain popup without a frame, rounded corners, no taskbar button
/// and no place in Alt+Tab, and an exact position in physical pixels above the taskbar. The app project may not call native code, so
/// they live here.
/// </summary>
public static class FlyoutWindowChrome
{
    /// <summary>Makes the window a frameless popup with rounded corners that has no taskbar button and is not listed in Alt+Tab.</summary>
    public static void StyleAsFlyout(nint hwnd)
    {
        WindowChrome.RemoveFrame(hwnd);
        WindowChrome.MakeToolWindow(hwnd);
        WindowChrome.RoundCorners(hwnd);
    }

    /// <summary>
    /// Puts the window exactly on <paramref name="bounds"/> (virtual-screen pixels) above the other windows, taskbar included. Done
    /// twice when the window shows: moving a window onto a monitor with another scale makes Windows resize it on the way, and the
    /// second call restores the size that was asked for.
    /// </summary>
    public static void Place(nint hwnd, PixelRect bounds, bool activate)
    {
        _ = WindowChrome.PlaceTopmost(hwnd, bounds.X, bounds.Y, bounds.Width, bounds.Height, activate: false);
        _ = WindowChrome.PlaceTopmost(hwnd, bounds.X, bounds.Y, bounds.Width, bounds.Height, activate);
    }

    /// <summary>The window's outer rectangle in physical pixels.</summary>
    public static PixelRect? OuterBounds(nint hwnd) => WindowChrome.OuterBounds(hwnd);

    /// <summary>True when the window has the extended styles of a tool window (not in Alt+Tab, no taskbar button).</summary>
    public static bool IsToolWindow(nint hwnd) => WindowChrome.IsToolWindow(hwnd);

    /// <summary>Which window has the keyboard now: its class name and the id of its process (for diagnosing a flyout that lost the active state).</summary>
    public static string DescribeForeground(nint ownHandle)
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == 0)
        {
            return "none";
        }

        var name = new char[128];
        var length = NativeMethods.GetClassName(foreground, name, name.Length);
        _ = NativeMethods.GetWindowThreadProcessId(foreground, out var process);
        return $"{(foreground == ownHandle ? "this window" : new string(name, 0, Math.Max(0, length)))} (process {process}{(process == Environment.ProcessId ? ", this app" : string.Empty)})";
    }

    /// <summary>The window's dots per inch (96 at 100 percent scaling).</summary>
    public static uint DpiOf(nint hwnd) => NativeMethods.GetDpiForWindow(hwnd);
}
