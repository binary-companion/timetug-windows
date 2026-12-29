using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TimeTug.Presentation.Flyout;

namespace TimeTug.App.Theming;

/// <summary>
/// Puts a window's background on, shared by the flyout, the tug and the chip: acrylic behind a transparent root, or a solid fill. The window decides which
/// (the person's choice, the system and the theme) and which acrylic: the flyout, which takes the keyboard, the built-in <c>DesktopAcrylicBackdrop</c>;
/// the tug and the chip <see cref="TintedAcrylicBackdrop"/>.
/// </summary>
internal static class WindowBackdrop
{
    /// <summary>
    /// Shows <paramref name="acrylic"/>, or the <paramref name="solid"/> brush when it is null, and returns which of the two the window now has. Pass the window's
    /// present backdrop to keep it: a new one starts the blur again.
    /// </summary>
    public static FlyoutBackdrop Apply(Window window, Panel root, SystemBackdrop? acrylic, Brush solid)
    {
        if (window.SystemBackdrop != acrylic)
        {
            window.SystemBackdrop = acrylic;
        }

        // A fully transparent brush still takes hits, so a click anywhere in the window reaches it.
        root.Background = acrylic is null ? solid : new SolidColorBrush(Colors.Transparent);
        return acrylic is null ? FlyoutBackdrop.Solid : FlyoutBackdrop.Material;
    }
}
