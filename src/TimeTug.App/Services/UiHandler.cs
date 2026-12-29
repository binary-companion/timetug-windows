namespace TimeTug.App.Services;

/// <summary>Runs work an async UI event handler started, ignoring the window closing underneath it.</summary>
internal static class UiHandler
{
    public static async Task RunAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            // The window is closing; there is nobody left to tell.
        }
    }
}
