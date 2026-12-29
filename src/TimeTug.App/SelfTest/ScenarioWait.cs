#if SELFTEST
using System.Diagnostics;

namespace TimeTug.App.SelfTest;

/// <summary>Polls a condition until it holds or the wall-clock time is up (a stalled UI thread lengthens the wait, never the check).</summary>
internal static class ScenarioWait
{
    public static async Task<bool> UntilAsync(Func<bool> condition, int milliseconds, CancellationToken cancellation = default)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50, cancellation);
        }

        return condition();
    }

    public static async Task<bool> UntilAsync(Func<Task<bool>> condition, int milliseconds, CancellationToken cancellation = default)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds)
        {
            if (await condition())
            {
                return true;
            }

            await Task.Delay(50, cancellation);
        }

        return await condition();
    }
}
#endif
