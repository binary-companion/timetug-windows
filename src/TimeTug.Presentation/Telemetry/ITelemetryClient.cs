namespace TimeTug.Presentation.Telemetry;

/// <summary>How a telemetry command went.</summary>
public enum TelemetryOutcome
{
    Done,

    /// <summary>The disk refused some of it; the engine tries again.</summary>
    Pending,

    /// <summary>Telemetry is off, in use by another copy of the app, or the engine is gone.</summary>
    Unavailable,

    /// <summary>The file could not be written.</summary>
    Failed,
}

/// <summary>What would be sent, as JSON texts: the waiting reports and the summary of this week so far.</summary>
public sealed record TelemetryPreviewInfo(IReadOnlyList<string> Waiting, string CurrentWeekSoFar);

/// <summary>Stands in for an engine without telemetry.</summary>
public sealed class UnavailableTelemetryClient : ITelemetryClient
{
    private static readonly Task<TelemetryOutcome> Unavailable = Task.FromResult(TelemetryOutcome.Unavailable);

    private UnavailableTelemetryClient()
    {
    }

    public static UnavailableTelemetryClient Instance { get; } = new();

    public Task<TelemetryOutcome> SetConsentAsync(TelemetryChoices choices) => Unavailable;

    public Task<TelemetryPreviewInfo?> PreviewAsync() => Task.FromResult<TelemetryPreviewInfo?>(null);

    public Task<TelemetryOutcome> ExportAsync(string path) => Unavailable;

    public Task<TelemetryOutcome> DeleteAsync() => Unavailable;

    public Task<TelemetryOutcome> NoteCleanExitAsync() => Unavailable;

    public Task RecordUiActionAsync(string key) => Task.CompletedTask;
}

/// <summary>The engine's telemetry commands. No member throws when the engine is gone: the answer is then <see cref="TelemetryOutcome.Unavailable"/>.</summary>
public interface ITelemetryClient
{
    Task<TelemetryOutcome> SetConsentAsync(TelemetryChoices choices);

    /// <summary>Null when telemetry is not available.</summary>
    Task<TelemetryPreviewInfo?> PreviewAsync();

    Task<TelemetryOutcome> ExportAsync(string path);

    Task<TelemetryOutcome> DeleteAsync();

    /// <summary>The app is ending as intended; without this the next launch counts an unexpected exit. Disposing the engine says it too.</summary>
    Task<TelemetryOutcome> NoteCleanExitAsync();

    /// <summary><paramref name="key"/> is a name on the engine's fixed list; it discards anything else.</summary>
    Task RecordUiActionAsync(string key);
}
