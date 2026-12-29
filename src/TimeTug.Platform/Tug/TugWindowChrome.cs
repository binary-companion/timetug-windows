using TimeTug.Platform.Native;

namespace TimeTug.Platform.Tug;

/// <summary>The system colours a Windows contrast theme defines.</summary>
public enum SystemColorRole
{
    Window,
    WindowText,
    Highlight,
    HighlightText,
    GrayText,
    Hotlight,
}

/// <summary>
/// The few Win32 calls the tug window needs that WinUI does not wrap: no rounded corners or border on a window as big as
/// the monitor, an exact position above the other topmost windows (the taskbar included), and a check of who has the keyboard.
/// The app project may not call native code, so they live here.
/// </summary>
public static class TugWindowChrome
{
    /// <summary>
    /// Square corners and no border colour: a full-monitor window must not leave rounded gaps or a hairline at the edges. It is also a tool window
    /// (<c>WS_EX_TOOLWINDOW</c>, not <c>WS_EX_APPWINDOW</c>), so it has no taskbar button and no Alt+Tab entry by its style alone; the window's
    /// <c>IsShownInSwitchers = false</c> is a request to Explorer that is forgotten when Explorer restarts, the style is not.
    /// </summary>
    public static void StyleAsFullMonitorOverlay(nint hwnd)
    {
        WindowChrome.MakeToolWindow(hwnd);
        WindowChrome.SquareCorners(hwnd);
    }

    /// <summary>
    /// Makes the window one that never becomes the active window, even when it is clicked: a mirror must not take the
    /// keyboard from the main window, and when a window closes Windows must not hand the focus to a mirror.
    /// </summary>
    public static void MakeNonActivating(nint hwnd) => WindowChrome.MakeNonActivating(hwnd);

    /// <summary>
    /// Puts the window exactly on the given rectangle (virtual-screen pixels) at the top of the topmost windows. With
    /// <paramref name="activate"/> false it is shown without taking the keyboard, which mirrors must never do.
    /// </summary>
    public static bool PlaceTopmost(nint hwnd, int x, int y, int width, int height, bool activate) => WindowChrome.PlaceTopmost(hwnd, x, y, width, height, activate);

    /// <summary>One of the Windows system colours that a contrast theme sets, as red, green and blue.</summary>
    public static (byte R, byte G, byte B) SystemColor(SystemColorRole role)
    {
        var index = role switch
        {
            SystemColorRole.Window => 5,
            SystemColorRole.WindowText => 8,
            SystemColorRole.Highlight => 13,
            SystemColorRole.HighlightText => 14,
            SystemColorRole.GrayText => 17,
            _ => 26,
        };
        var colorRef = NativeMethods.GetSysColor(index);
        return ((byte)(colorRef & 0xFF), (byte)((colorRef >> 8) & 0xFF), (byte)((colorRef >> 16) & 0xFF));
    }

    /// <summary>The window's outer rectangle, the visible frame rectangle DWM draws and the client rectangle, with its styles (for diagnosing a window that does not cover its monitor).</summary>
    public static string Describe(nint hwnd)
    {
        _ = NativeMethods.GetWindowRect(hwnd, out var outer);
        _ = NativeMethods.GetClientRect(hwnd, out var client);
        _ = NativeMethods.DwmGetWindowAttributeRect(hwnd, 9, out var frame, 16);
        var style = NativeMethods.GetWindowLongPtr(hwnd, -16);
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, -20);
        return $"window {outer}, visible frame {frame}, client {client}, style 0x{style:X}, exstyle 0x{exStyle:X}";
    }

    /// <summary>The size of the window's drawable area; equal to the window's size when it has no frame.</summary>
    public static (int Width, int Height) ClientSize(nint hwnd)
    {
        _ = NativeMethods.GetClientRect(hwnd, out var client);
        return (client.Right - client.Left, client.Bottom - client.Top);
    }

    /// <summary>True when the window is the one Windows currently sends keyboard input to.</summary>
    public static bool IsForeground(nint hwnd) => hwnd != 0 && NativeMethods.GetForegroundWindow() == hwnd;
}
