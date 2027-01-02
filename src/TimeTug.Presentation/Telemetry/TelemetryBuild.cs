using TimeTug.Presentation.Startup;
using Pkg = TimeTug.Engine;

namespace TimeTug.Presentation.Telemetry;

/// <summary>What a crash or a weekly summary says about this build, and where the build keeps its telemetry. The crash file and the engine must be given the same values.</summary>
public sealed record TelemetryBuild(string Directory, string AppVersion, string OsVersion, Pkg.TelemetryChannel Channel)
{
    private const string NoVersion = "0.0.0.0";

    /// <param name="dataDirectory">The engine's folder; each distribution has its own, so each is asked separately.</param>
    /// <param name="version">The package's version. A build without one is a developer's, and the engine never sends from it.</param>
    public static TelemetryBuild Create(string dataDirectory, string version, Version system, Flavour flavour)
    {
        ArgumentNullException.ThrowIfNull(system);
        var hasVersion = Version.TryParse(version, out var parsed) && parsed != new Version(0, 0, 0, 0);
        var channel = !hasVersion ? Pkg.TelemetryChannel.Development : flavour switch
        {
            Flavour.Store => Pkg.TelemetryChannel.MicrosoftStore,
            Flavour.Direct => Pkg.TelemetryChannel.Direct,
            _ => Pkg.TelemetryChannel.Development,
        };
        return new TelemetryBuild(Path.Combine(dataDirectory, "telemetry"), hasVersion ? version : NoVersion, system.ToString(3), channel);
    }

    /// <summary>The build as the crash file names it.</summary>
    public Pkg.CrashAppInfo CrashApp => new(AppVersion, OsVersion, Channel);

    public Pkg.TelemetryOptions Options(TelemetryChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        return new Pkg.TelemetryOptions
        {
            Directory = Directory,
            AppVersion = AppVersion,
            OsVersion = OsVersion,
            Channel = Channel,
            SummariesConsent = choices.Summaries,
            CrashConsent = choices.CrashReports,
        };
    }
}
