using Pkg = TimeTug.Engine;

namespace TimeTug.Presentation.Telemetry;

/// <summary>The person's two answers about sharing. Nothing is sent for a kind of report that is not <see cref="Pkg.TelemetryConsent.Granted"/>.</summary>
public sealed record TelemetryChoices(Pkg.TelemetryConsent Summaries, Pkg.TelemetryConsent CrashReports)
{
    public static TelemetryChoices NotAsked { get; } = new(Pkg.TelemetryConsent.NotAsked, Pkg.TelemetryConsent.NotAsked);

    public bool NeedsAnswer => Summaries == Pkg.TelemetryConsent.NotAsked || CrashReports == Pkg.TelemetryConsent.NotAsked;
}

/// <summary>Where the answers are kept between runs. Neither member throws: an answer that cannot be read counts as not asked.</summary>
public interface ITelemetryChoicesStore
{
    TelemetryChoices Load();

    void Save(TelemetryChoices choices);
}

/// <summary>A store that lives only as long as the process (the self-test, and tests).</summary>
public sealed class MemoryTelemetryChoicesStore : ITelemetryChoicesStore
{
    private TelemetryChoices _choices = TelemetryChoices.NotAsked;

    public TelemetryChoices Load() => _choices;

    public void Save(TelemetryChoices choices) => _choices = choices;
}
