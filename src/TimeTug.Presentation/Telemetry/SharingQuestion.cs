namespace TimeTug.Presentation.Telemetry;

/// <summary>The question whether TimeTug may share, before it is answered. Both switches start off, and only the first answer counts.</summary>
public sealed class SharingQuestion(TelemetryModel telemetry)
{
    private bool _answered;

    public bool Summaries { get; set; }

    public bool CrashReports { get; set; }

    /// <summary>The button: keeps what the switches say.</summary>
    public void Confirm() => Answer(Summaries, CrashReports);

    /// <summary>The window was closed without the button: no to both.</summary>
    public void Decline() => Answer(false, false);

    private void Answer(bool summaries, bool crashReports)
    {
        if (!_answered)
        {
            _answered = true;
            telemetry.Answer(summaries, crashReports);
        }
    }
}
