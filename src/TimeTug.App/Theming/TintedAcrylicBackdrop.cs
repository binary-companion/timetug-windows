using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using TimeTug.Presentation.Tug;
using Windows.UI;

namespace TimeTug.App.Theming;

/// <summary>
/// An always-active desktop acrylic backdrop with a fixed tint, for windows that are never active (the chip, and a tug shown without the
/// keyboard): the built-in <c>DesktopAcrylicBackdrop</c> and <c>MicaBackdrop</c> show only a flat fallback colour on a window that is never
/// active (measured in docs/spikes/2026-10-chip-window-and-jumplist.md), so the controller is told its window is always active. The tint is explicit
/// because the configuration's theme made no difference to the colour; when Windows has transparency effects off the controller draws its fallback
/// colour, the same flat colour as the tint.
/// </summary>
#pragma warning disable CA1001 // The controller is disposed when the backdrop is disconnected from its window (OnTargetDisconnected).
internal sealed class TintedAcrylicBackdrop : SystemBackdrop
#pragma warning restore CA1001
{
    private static readonly Color ChipDarkTint = Color.FromArgb(255, 32, 32, 32);
    private static readonly Color ChipLightTint = Color.FromArgb(255, 243, 243, 243);
    private static readonly Color NavyTint = Color.FromArgb(255, TugBrand.Navy.R, TugBrand.Navy.G, TugBrand.Navy.B);

    private readonly Color _tint;
    private readonly float _tintOpacity;
    private readonly float _luminosityOpacity;
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _configuration;

    private TintedAcrylicBackdrop(Color tint, float tintOpacity, float luminosityOpacity, bool dark)
    {
        _tint = tint;
        _tintOpacity = tintOpacity;
        _luminosityOpacity = luminosityOpacity;
        Dark = dark;
    }

    /// <summary>False where desktop acrylic cannot be used at all; the window then paints a flat fill itself.</summary>
    public static bool IsSupported => DesktopAcrylicController.IsSupported();

    /// <summary>True for a dark tint (the chip's backdrop is made again when the theme changes).</summary>
    public bool Dark { get; }

    /// <summary>The chip's acrylic: a neutral tint of the theme's own colour.</summary>
    public static TintedAcrylicBackdrop Chip(bool dark) => new(dark ? ChipDarkTint : ChipLightTint, 0.7f, 0.5f, dark);

    /// <summary>The tug's acrylic: a navy tint, whatever the theme.</summary>
    public static TintedAcrylicBackdrop Navy() => new(NavyTint, (float)TugBrand.AcrylicTintOpacity, 0.25f, dark: true);

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        _configuration = new SystemBackdropConfiguration { IsInputActive = true, Theme = Dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light };
        _controller = new DesktopAcrylicController
        {
            TintColor = _tint,
            TintOpacity = _tintOpacity,
            LuminosityOpacity = _luminosityOpacity,
            FallbackColor = _tint,
        };
        _controller.AddSystemBackdropTarget(connectedTarget);
        _controller.SetSystemBackdropConfiguration(_configuration);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        _controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
        _configuration = null;
    }
}
