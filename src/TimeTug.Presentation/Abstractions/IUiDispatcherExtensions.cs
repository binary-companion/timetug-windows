namespace TimeTug.Presentation.Abstractions;

/// <summary>Runs work on the UI thread: inline when already there, otherwise posted.</summary>
public static class UiDispatcherExtensions
{
    public static void RunOnUi(this IUiDispatcher ui, Action action)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(action);
        if (ui.HasThreadAccess)
        {
            action();
        }
        else
        {
            ui.Post(action);
        }
    }
}
