using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Inference;

namespace TimeTug.Platform.Settings;

/// <summary>
/// The person's choice of external AI service, consent per provider and model names, in the app's local settings. No key is kept here.
/// Never throws: what cannot be read is "not chosen" and "not consented", and what cannot be written is dropped and logged.
/// </summary>
public sealed class LocalSettingsRemoteInferencePreferences(IDictionary<string, object> values, IDiagnostics? diagnostics = null) : IRemoteInferencePreferences
{
    private const string ChoiceKey = "RemoteInference.Provider";

    public static LocalSettingsRemoteInferencePreferences ForCurrentPackage(IDiagnostics diagnostics) =>
        new(Windows.Storage.ApplicationData.Current.LocalSettings.Values, diagnostics);

    public string? Choice
    {
        get => Read(ChoiceKey) as string;
        set => Write(ChoiceKey, value);
    }

    public bool IsConsented(string providerId) => Read(ConsentKey(providerId)) is true;

    public void SetConsent(string providerId, bool granted) => Write(ConsentKey(providerId), granted);

    public string? Model(string providerId) => Read(ModelKey(providerId)) as string;

    public void SetModel(string providerId, string model) => Write(ModelKey(providerId), model);

    private static string ConsentKey(string providerId) => "RemoteInference.Consent." + providerId;

    private static string ModelKey(string providerId) => "RemoteInference.Model." + providerId;

    private object? Read(string key)
    {
        try
        {
            return values.TryGetValue(key, out var stored) ? stored : null;
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or KeyNotFoundException or NotSupportedException)
        {
            diagnostics?.Record("warning", "inference", $"a stored choice could not be read ({e.GetType().Name})");
            return null;
        }
    }

    private void Write(string key, object? value)
    {
        try
        {
            if (value is null)
            {
                values.Remove(key);
            }
            else
            {
                values[key] = value;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or NotSupportedException)
        {
            diagnostics?.Record("warning", "inference", $"a choice could not be stored ({e.GetType().Name})");
        }
    }
}
