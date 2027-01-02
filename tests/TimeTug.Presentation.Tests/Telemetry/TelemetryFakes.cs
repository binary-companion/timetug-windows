using TimeTug.Presentation.Telemetry;

namespace TimeTug.Presentation.Tests.Telemetry;

internal sealed class FakeTelemetryClient : ITelemetryClient
{
    public List<string> Sent { get; } = [];

    public TelemetryOutcome Outcome { get; set; } = TelemetryOutcome.Done;

    public TelemetryPreviewInfo? Preview { get; set; } = new([], "{}");

    public Task<TelemetryOutcome> SetConsentAsync(TelemetryChoices choices) => Record($"consent:{choices.Summaries},{choices.CrashReports}");

    public Task<TelemetryPreviewInfo?> PreviewAsync() => Task.FromResult(Preview);

    public Task<TelemetryOutcome> ExportAsync(string path) => Record("export:" + path);

    public Task<TelemetryOutcome> DeleteAsync() => Record("delete");

    public Task<TelemetryOutcome> NoteCleanExitAsync() => Record("cleanExit");

    public Task RecordUiActionAsync(string key)
    {
        Sent.Add("ui:" + key);
        return Task.CompletedTask;
    }

    private Task<TelemetryOutcome> Record(string command)
    {
        Sent.Add(command);
        return Task.FromResult(Outcome);
    }
}
