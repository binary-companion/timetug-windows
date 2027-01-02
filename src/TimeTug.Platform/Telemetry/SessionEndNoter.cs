using TimeTug.Platform.OsState;

namespace TimeTug.Platform.Telemetry;

/// <summary>
/// Tells the engine that the app is ending as intended when the person signs out or Windows shuts down or updates the app. Windows may end
/// the process as soon as the message is answered, so this waits for the engine, but not for long.
/// </summary>
public sealed class SessionEndNoter : IDisposable
{
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(2);

    private readonly IWindowMessageSource _messages;
    private readonly Func<Task> _noteCleanExit;
    private readonly TimeSpan _limit;

    public SessionEndNoter(IWindowMessageSource messages, Func<Task> noteCleanExit, TimeSpan? limit = null)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(noteCleanExit);
        _messages = messages;
        _noteCleanExit = noteCleanExit;
        _limit = limit ?? DefaultLimit;
        _messages.MessageReceived += OnMessage;
    }

    public void Dispose() => _messages.MessageReceived -= OnMessage;

    private void OnMessage(WindowMessage message)
    {
        // Zero means that something cancelled the end of the session.
        if (message is not { Id: WindowMessage.EndSession, WParam: not 0 })
        {
            return;
        }

        try
        {
            _noteCleanExit().Wait(_limit);
        }
        catch (AggregateException)
        {
            // The next launch counts an unexpected exit; there is no time left to do better.
        }
    }
}
