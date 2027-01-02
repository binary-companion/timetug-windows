using TimeTug.Engine;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.Platform.Settings;

/// <summary>
/// Keeps the two answers about sharing in the package's local settings, each as one boolean. Never throws: anything but a stored yes or no
/// counts as not asked, and then nothing is sent.
/// </summary>
public sealed class LocalSettingsTelemetryChoicesStore(IDictionary<string, object> values, IDiagnostics? diagnostics = null) : ITelemetryChoicesStore
{
    public const string SummariesKey = "Telemetry.Summaries";
    public const string CrashReportsKey = "Telemetry.CrashReports";

    /// <summary>The store over the package's local settings. Needs package identity.</summary>
    public static LocalSettingsTelemetryChoicesStore ForCurrentPackage(IDiagnostics? diagnostics = null) =>
        new(Windows.Storage.ApplicationData.Current.LocalSettings.Values, diagnostics);

    public TelemetryChoices Load() => new(Read(SummariesKey), Read(CrashReportsKey));

    public void Save(TelemetryChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Write(SummariesKey, choices.Summaries);
        Write(CrashReportsKey, choices.CrashReports);
    }

    private TelemetryConsent Read(string key)
    {
        try
        {
            return values.TryGetValue(key, out var stored) && stored is bool shares ? (shares ? TelemetryConsent.Granted : TelemetryConsent.Denied) : TelemetryConsent.NotAsked;
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or KeyNotFoundException or NotSupportedException)
        {
            diagnostics?.Record("warning", "telemetry", $"a sharing choice could not be read ({e.GetType().Name})");
            return TelemetryConsent.NotAsked;
        }
    }

    private void Write(string key, TelemetryConsent consent)
    {
        try
        {
            if (consent == TelemetryConsent.NotAsked)
            {
                values.Remove(key);
            }
            else
            {
                values[key] = consent == TelemetryConsent.Granted;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or NotSupportedException)
        {
            diagnostics?.Record("warning", "telemetry", $"a sharing choice could not be stored ({e.GetType().Name})");
        }
    }
}
