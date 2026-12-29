using TimeTug.Presentation.Abstractions;

namespace TimeTug.Platform.Native;

/// <summary>
/// The borderless, tool-window and topmost window operations the flyout, tug and chip share: the Win32 style bits, the DWM corner and border
/// attributes, and exact placement in physical pixels. The feature chrome classes expose only what their window needs.
/// </summary>
internal static class WindowChrome
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const int DwmaWindowCornerPreference = 33;
    private const int DwmaBorderColor = 34;
    private const int DwmcpDoNotRound = 1;
    private const int DwmcpRound = 2;
    private const uint DwmaColorNone = 0xFFFFFFFE;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpFrameChanged = 0x0020;
    private static readonly nint HwndTopmost = -1;
    private const nint WsPopup = unchecked((int)0x80000000);

    // WS_CAPTION (border and dialog frame), WS_THICKFRAME, WS_SYSMENU, WS_MINIMIZEBOX, WS_MAXIMIZEBOX.
    private const nint FrameStyles = 0x00C00000 | 0x00040000 | 0x00080000 | 0x00020000 | 0x00010000;
    private const nint WsExNoActivate = 0x08000000;
    private const nint WsExToolWindow = 0x00000080;
    private const nint WsExAppWindow = 0x00040000;

    /// <summary>
    /// Turns the window into a plain popup. WinUI's borderless presenter leaves a dialog frame (a 3 pixel light edge on every side), which would
    /// show the desktop at the monitor's edge; with the frame styles gone the client area is the whole window.
    /// </summary>
    public static void RemoveFrame(nint hwnd)
    {
        var style = NativeMethods.GetWindowLongPtr(hwnd, GwlStyle);
        var wanted = (style & ~FrameStyles) | WsPopup;
        if (wanted != style)
        {
            _ = NativeMethods.SetWindowLongPtr(hwnd, GwlStyle, wanted);
        }
    }

    /// <summary>Gives the window no taskbar button and no Alt+Tab entry by its style alone (<c>WS_EX_TOOLWINDOW</c>, not <c>WS_EX_APPWINDOW</c>).</summary>
    public static void MakeToolWindow(nint hwnd)
    {
        var style = NativeMethods.GetWindowLongPtr(hwnd, GwlExStyle);
        _ = NativeMethods.SetWindowLongPtr(hwnd, GwlExStyle, (style | WsExToolWindow) & ~WsExAppWindow);
    }

    /// <summary>Makes the window one that never becomes the active window, even when it is clicked (<c>WS_EX_NOACTIVATE</c>).</summary>
    public static void MakeNonActivating(nint hwnd)
    {
        var style = NativeMethods.GetWindowLongPtr(hwnd, GwlExStyle);
        _ = NativeMethods.SetWindowLongPtr(hwnd, GwlExStyle, style | WsExNoActivate);
    }

    /// <summary>Rounded corners on a frameless popup.</summary>
    public static void RoundCorners(nint hwnd)
    {
        var corner = DwmcpRound;
        _ = NativeMethods.DwmSetWindowAttributeInt(hwnd, DwmaWindowCornerPreference, ref corner, sizeof(int));
    }

    /// <summary>Square corners and no border colour: a full-monitor window must not leave rounded gaps or a hairline at the edges.</summary>
    public static void SquareCorners(nint hwnd)
    {
        var corner = DwmcpDoNotRound;
        _ = NativeMethods.DwmSetWindowAttributeInt(hwnd, DwmaWindowCornerPreference, ref corner, sizeof(int));
        var border = DwmaColorNone;
        _ = NativeMethods.DwmSetWindowAttributeUInt(hwnd, DwmaBorderColor, ref border, sizeof(uint));
    }

    /// <summary>
    /// Puts the window on the given rectangle (virtual-screen pixels) at the top of the topmost windows. With <paramref name="activate"/> false it is
    /// shown without taking the keyboard, which mirrors must never do.
    /// </summary>
    public static bool PlaceTopmost(nint hwnd, int x, int y, int width, int height, bool activate)
    {
        RemoveFrame(hwnd);
        return NativeMethods.SetWindowPos(hwnd, HwndTopmost, x, y, width, height, SwpShowWindow | SwpFrameChanged | (activate ? 0 : SwpNoActivate));
    }

    /// <summary>The window's outer rectangle in physical pixels.</summary>
    public static PixelRect? OuterBounds(nint hwnd) =>
        NativeMethods.GetWindowRect(hwnd, out var rect) ? new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top) : null;

    /// <summary>True when the window has the extended styles of a tool window (not in Alt+Tab, no taskbar button).</summary>
    public static bool IsToolWindow(nint hwnd)
    {
        var style = NativeMethods.GetWindowLongPtr(hwnd, GwlExStyle);
        return (style & WsExToolWindow) != 0 && (style & WsExAppWindow) == 0;
    }

    /// <summary>True when the window refuses activation (<c>WS_EX_NOACTIVATE</c>), read back from Windows.</summary>
    public static bool IsNonActivating(nint hwnd) => (NativeMethods.GetWindowLongPtr(hwnd, GwlExStyle) & WsExNoActivate) != 0;
}
