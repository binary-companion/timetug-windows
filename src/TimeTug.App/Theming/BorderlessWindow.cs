using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace TimeTug.App.Theming;

/// <summary>
/// The WinUI window settings the flyout, the tug and the chip share: no title bar or border, no resizing or minimize and maximize boxes,
/// always on top, and no taskbar button or Alt+Tab entry. The window styles that back this up for each feature are in TimeTug.Platform.
/// </summary>
internal static class BorderlessWindow
{
    public static void Configure(Window window)
    {
        if (window.AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }

        window.AppWindow.IsShownInSwitchers = false;
    }
}
