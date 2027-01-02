using TimeTug.Engine;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.Platform.Telemetry;

/// <summary>
/// Leaves a file about an exception that ends the app; the next launch's engine picks it up. WinUI's and the process' own
/// unhandled-exception events miss two kinds of crash on the UI thread: an <c>async void</c> handler that fails after an await, and work
/// queued on the dispatcher. <see cref="Guard"/> and <see cref="Run"/> cover those. Nothing here handles the exception: the app still ends.
/// </summary>
public sealed class CrashCapture(Action<Exception> write)
{
    /// <summary>The app's capture, set before anything can fail; null in tests.</summary>
    public static CrashCapture? Current { get; set; }

    /// <summary>Writes the exception's type and stack, never its message, to the build's telemetry folder.</summary>
    public static CrashCapture For(TelemetryBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return new CrashCapture(exception => CrashFile.Write(build.Directory, build.CrashApp, exception));
    }

    public void Capture(Exception? exception)
    {
        if (exception is null)
        {
            return;
        }

        try
        {
            write(exception);
        }
#pragma warning disable CA1031 // The app is ending because of another exception, which must stay the one that is seen.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    /// <summary>Runs work that has nothing above it to catch what it throws.</summary>
    public void Run(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        try
        {
            work();
        }
        catch (Exception e) when (IsCaptured(e))
        {
            throw;
        }
    }

    /// <summary>The UI thread's context, with every callback run through <see cref="Run"/>.</summary>
    public SynchronizationContext Guard(SynchronizationContext inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        return new GuardedContext(this, inner);
    }

    /// <summary>Always false. A filter runs before the stack unwinds, so the crash goes on as if nobody had looked.</summary>
    private bool IsCaptured(Exception e)
    {
        Capture(e);
        return false;
    }

    private sealed class GuardedContext(CrashCapture capture, SynchronizationContext inner) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => inner.Post(s => capture.Run(() => d(s)), state);

        // What a sent callback throws goes to the sender, who may handle it.
        public override void Send(SendOrPostCallback d, object? state) => inner.Send(d, state);

        public override SynchronizationContext CreateCopy() => new GuardedContext(capture, inner.CreateCopy());

        public override void OperationStarted() => inner.OperationStarted();

        public override void OperationCompleted() => inner.OperationCompleted();
    }
}
