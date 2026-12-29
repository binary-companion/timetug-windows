#if SELFTEST
using System.Runtime.InteropServices;
using TimeTug.Presentation.Abstractions;

namespace TimeTug.Platform.Native;

/// <summary>
/// Copies a window or a rectangle of the screen into memory and returns it as opaque 32-bit BGRA pixels, top row first. Every GDI object is released before the
/// method returns (a caller goes on to write a file asynchronously, and a device context must be released on the thread that got it).
/// </summary>
internal static class GdiScreenCopy
{
    private const uint PwRenderFullContent = 0x2;
    private const uint SrcCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;

    /// <summary>The window as it paints itself (PrintWindow with PW_RENDERFULLCONTENT), or null and the reason.</summary>
    public static byte[]? OfWindow(nint hwnd, int width, int height, out string? error) =>
        Copy(width, height, (_, memory) => NativeMethods.PrintWindow(hwnd, memory, PwRenderFullContent) ? null : "PrintWindow returned false", out error);

    /// <summary>The rectangle of the desktop as the person sees it, layered windows included, or null and the reason.</summary>
    public static byte[]? OfScreen(PixelRect area, out string? error) =>
        Copy(area.Width, area.Height, (screen, memory) => NativeMethods.BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, SrcCopy | CaptureBlt) ? null : "BitBlt failed", out error);

    // paint gets the screen's and the memory device context and returns null, or why it failed.
    private static byte[]? Copy(int width, int height, Func<nint, nint, string?> paint, out string? error)
    {
        if (width <= 0 || height <= 0 || (long)width * height > Array.MaxLength / 4)
        {
            error = $"invalid capture size {width}x{height}";
            return null;
        }

        var screen = NativeMethods.GetDC(0);
        if (screen == 0)
        {
            error = "GetDC failed";
            return null;
        }

        nint memory = 0;
        nint bitmap = 0;
        try
        {
            memory = NativeMethods.CreateCompatibleDC(screen);
            bitmap = NativeMethods.CreateCompatibleBitmap(screen, width, height);
            if (memory == 0 || bitmap == 0)
            {
                error = memory == 0 ? "CreateCompatibleDC failed" : "CreateCompatibleBitmap failed";
                return null;
            }

            var previous = NativeMethods.SelectObject(memory, bitmap);
            if (previous == 0)
            {
                error = "SelectObject failed";
                return null;
            }

            nint selected;
            try
            {
                error = paint(screen, memory);
            }
            finally
            {
                selected = NativeMethods.SelectObject(memory, previous);
            }

            if (error is not null)
            {
                return null;
            }

            // GetDIBits requires a deselected bitmap. biSize excludes the trailing colour table.
            if (selected == 0)
            {
                error = "Could not deselect the capture bitmap";
                return null;
            }

            var info = new NativeBitmapInfo
            {
                Size = (uint)Marshal.OffsetOf<NativeBitmapInfo>(nameof(NativeBitmapInfo.Colour0)),
                Width = width,
                Height = -height,
                Planes = 1,
                BitCount = 32,
            };
            var pixels = new byte[width * height * 4];
            var lines = NativeMethods.GetDIBits(memory, bitmap, 0, (uint)height, pixels, ref info, 0);
            if (lines != height)
            {
                error = $"GetDIBits returned {lines} of {height} lines";
                return null;
            }

            // GDI leaves the alpha byte at 0; make the picture opaque.
            for (var i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;
            }

            return pixels;
        }
        finally
        {
            if (memory != 0)
            {
                _ = NativeMethods.DeleteDC(memory);
            }

            if (bitmap != 0)
            {
                _ = NativeMethods.DeleteObject(bitmap);
            }

            _ = NativeMethods.ReleaseDC(0, screen);
        }
    }
}
#endif
