#if SELFTEST
using TimeTug.Platform.Native;
using TimeTug.Presentation.Abstractions;

namespace TimeTug.Platform.Capture;

/// <summary>What a region of the screen looked like: where the picture was saved and how bright it is on average (0 black, 255 white).</summary>
public sealed record RegionCapture(string? Path, double MeanLuminance, int DistinctColours, string? Error)
{
    public bool Succeeded => Path is not null && DistinctColours > 1;
}

/// <summary>
/// Self-test only (it does not exist in a Release build): copies a rectangle of the desktop as the person sees it, windows of other kinds
/// included (a native menu is a window of its own, which a capture of the app's window never contains), and finds the native menu that is open.
/// </summary>
public static class ScreenRegion
{
    /// <summary>The window class every Win32 popup menu has.</summary>
    private const string MenuClass = "#32768";

    /// <summary>The bounds of the largest popup menu that is visible now (the tray icon's menu is one), or null when none is.</summary>
    public static PixelRect? OpenNativeMenu()
    {
        PixelRect? best = null;
        var name = new char[16];
        EnumWindowsProc callback = (hwnd, _) =>
            {
                var length = NativeMethods.GetClassName(hwnd, name, name.Length);
                if (length == MenuClass.Length && new string(name, 0, length) == MenuClass && NativeMethods.IsWindowVisible(hwnd) && NativeMethods.GetWindowRect(hwnd, out var r))
                {
                    var found = new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                    if (best is not { } current || found.Width * found.Height > current.Width * current.Height)
                    {
                        best = found;
                    }
                }

                return 1;
            };
        _ = NativeMethods.EnumWindows(callback, 0);
        GC.KeepAlive(callback);
        return best;
    }

    /// <summary>Every popup menu window there is, visible or not, as text (for a note when a menu did not show where it should).</summary>
    public static string DescribeMenus()
    {
        var lines = new List<string>();
        var name = new char[16];
        EnumWindowsProc callback = (hwnd, _) =>
            {
                var length = NativeMethods.GetClassName(hwnd, name, name.Length);
                if (length == MenuClass.Length && new string(name, 0, length) == MenuClass && NativeMethods.GetWindowRect(hwnd, out var r))
                {
                    lines.Add($"{(NativeMethods.IsWindowVisible(hwnd) ? "visible" : "hidden")} {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}");
                }

                return 1;
            };
        _ = NativeMethods.EnumWindows(callback, 0);
        GC.KeepAlive(callback);
        return lines.Count == 0 ? "no menu windows" : string.Join("; ", lines);
    }

    /// <summary>Copies the rectangle of the screen to <paramref name="path"/> and measures its mean brightness.</summary>
    public static async Task<RegionCapture> CaptureAsync(PixelRect area, string path)
    {
        if (area.Width <= 0 || area.Height <= 0)
        {
            return new RegionCapture(null, 0, 0, $"region is {area.Width}x{area.Height}");
        }

        if (GdiScreenCopy.OfScreen(area, out var error) is not { } pixels)
        {
            return new RegionCapture(null, 0, 0, error);
        }

        double sum = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            sum += (0.0722 * pixels[i]) + (0.7152 * pixels[i + 1]) + (0.2126 * pixels[i + 2]);
        }

        await PngWriter.WriteAsync(pixels, area.Width, area.Height, path);
        return new RegionCapture(path, sum / (pixels.Length / 4), PixelAnalysis.CountDistinctColours(pixels, 1000), null);
    }
}
#endif
