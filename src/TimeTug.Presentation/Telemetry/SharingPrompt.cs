using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Flyout;

namespace TimeTug.Presentation.Telemetry;

/// <summary>
/// Opens the question window for someone who was never asked: the first launch after the update that brought the question. (A new install is
/// asked in the welcome window.) Never over a takeover: it then waits until the takeover is gone.
/// </summary>
public sealed class SharingPrompt(TelemetryModel telemetry, ITugPresence tug, IUiDispatcher ui, Action show) : IDisposable
{
    private bool _listening;
    private bool _done;

    /// <summary>Call it once, on the UI thread, when startup is over.</summary>
    public void Start()
    {
        tug.Changed += OnTugChanged;
        _listening = true;
        ShowIfDue();
    }

    public void Dispose()
    {
        _done = true;
        if (_listening)
        {
            _listening = false;
            tug.Changed -= OnTugChanged;
        }
    }

    private void OnTugChanged() => ui.Post(ShowIfDue);

    private void ShowIfDue()
    {
        if (_done || (telemetry.NeedsAnswer && tug.IsTugShowing))
        {
            return;
        }

        Dispose();
        if (telemetry.NeedsAnswer)
        {
            show();
        }
    }
}
