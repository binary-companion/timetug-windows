using Microsoft.UI.Dispatching;
using TimeTug.Platform.Telemetry;

namespace TimeTug.App;

/// <summary>The app's way to queue work on the UI thread. No unhandled-exception event sees what such work throws, so it is captured here.</summary>
internal static class GuardedDispatcherQueue
{
    public static bool TryRun(this DispatcherQueue queue, Action work) => queue.TryRun(DispatcherQueuePriority.Normal, work);

    public static bool TryRun(this DispatcherQueue queue, DispatcherQueuePriority priority, Action work) => queue.TryEnqueue(priority, () =>
    {
        if (CrashCapture.Current is { } crashes)
        {
            crashes.Run(work);
        }
        else
        {
            work();
        }
    });
}
