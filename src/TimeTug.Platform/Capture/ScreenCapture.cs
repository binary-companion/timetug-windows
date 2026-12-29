#if SELFTEST
using System.Runtime.InteropServices;
using TimeTug.Platform.Native;

namespace TimeTug.Platform.Capture;

/// <summary>The outcome of one capture attempt.</summary>
/// <param name="Method">Which technique was used.</param>
/// <param name="Path">The PNG written, or null when the attempt failed.</param>
/// <param name="DistinctColours">Distinct colours found, capped at 1000.</param>
/// <param name="Error">Why the attempt failed, or null.</param>
public sealed record CaptureOutcome(string Method, string? Path, int DistinctColours, string? Error)
{
    public bool Succeeded => Path is not null && DistinctColours > 1;
}

/// <summary>Captures a top-level window to a PNG without needing the window to be visible on a physical display.</summary>
public static class ScreenCapture
{
    /// <summary>Captures the window with PrintWindow (PW_RENDERFULLCONTENT), which asks the window to paint itself.</summary>
    public static async Task<CaptureOutcome> WindowAsync(nint hwnd, string path)
    {
        const string method = "PrintWindow";
        try
        {
            // Capture the whole window (frame included) so the title bar is part of the picture.
            if (!NativeMethods.GetWindowRect(hwnd, out var outer))
            {
                return new CaptureOutcome(method, null, 0, "GetWindowRect failed");
            }

            var width = outer.Right - outer.Left;
            var height = outer.Bottom - outer.Top;
            if (width <= 0 || height <= 0)
            {
                return new CaptureOutcome(method, null, 0, $"window is {width}x{height}");
            }

            if (GdiScreenCopy.OfWindow(hwnd, width, height, out var error) is not { } pixels)
            {
                return new CaptureOutcome(method, null, 0, error);
            }

            await PngWriter.WriteAsync(pixels, width, height, path);
            return new CaptureOutcome(method, path, PixelAnalysis.CountDistinctColours(pixels, 1000), null);
        }
        catch (Exception ex) when (ex is COMException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return new CaptureOutcome(method, null, 0, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
#endif
