using System.Text.Encodings.Web;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using TimeTug.Presentation.Abstractions;
using Pkg = TimeTug.Engine;

namespace TimeTug.Presentation.Telemetry;

/// <summary>The sharing choices and the data on this PC: one model for the question and for Settings > Privacy.</summary>
public sealed class TelemetryModel : ObservableObject
{
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly ITelemetryClient _client;
    private readonly ITelemetryChoicesStore _store;
    private readonly ILocalizer _text;

    public TelemetryModel(ITelemetryClient client, ITelemetryChoicesStore store, ILocalizer text)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(text);
        _client = client;
        _store = store;
        _text = text;
        Choices = store.Load();
    }

    /// <summary>The search catalog's ids for the controls of the Privacy pane.</summary>
    public static class Ids
    {
        public const string Summaries = "share-summaries";
        public const string CrashReports = "share-crash-reports";
        public const string Data = "telemetry-data";
    }

    public TelemetryChoices Choices
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(NeedsAnswer));
                OnPropertyChanged(nameof(SharesSummaries));
                OnPropertyChanged(nameof(SharesCrashReports));
            }
        }
    }

    public bool NeedsAnswer => Choices.NeedsAnswer;

    /// <summary>Changing one switch answers for both: the other keeps what it shows, which is off when nobody was asked.</summary>
    public bool SharesSummaries
    {
        get => Choices.Summaries == Pkg.TelemetryConsent.Granted;
        set
        {
            if (value != SharesSummaries)
            {
                Answer(value, SharesCrashReports);
            }
        }
    }

    public bool SharesCrashReports
    {
        get => Choices.CrashReports == Pkg.TelemetryConsent.Granted;
        set
        {
            if (value != SharesCrashReports)
            {
                Answer(SharesSummaries, value);
            }
        }
    }

    /// <summary>How the last export or deletion went, or null.</summary>
    public string? Message
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>Keeps both answers and tells the engine, which deletes what is waiting when an answer turns to no.</summary>
    public void Answer(bool summaries, bool crashReports)
    {
        Choices = new TelemetryChoices(Consent(summaries), Consent(crashReports));
        _store.Save(Choices);
        _ = _client.SetConsentAsync(Choices);
    }

    /// <summary>What waits to be sent and this week so far, as the JSON that would leave this PC.</summary>
    public async Task<string> PreviewTextAsync()
    {
        if (await _client.PreviewAsync() is not { } preview)
        {
            return _text.GetString("Telemetry_Unavailable");
        }

        IEnumerable<string> waiting = preview.Waiting.Count == 0 ? [_text.GetString("Telemetry_NothingWaiting")] : preview.Waiting.Select(Indented);
        return string.Join("\n\n", [_text.GetString("Telemetry_WaitingHeading"), .. waiting, _text.GetString("Telemetry_ThisWeekHeading"), Indented(preview.CurrentWeekSoFar)]);
    }

    public async Task ExportAsync(string path)
    {
        Message = null;
        Message = _text.GetString(await _client.ExportAsync(path) switch
        {
            TelemetryOutcome.Done => "Telemetry_Exported",
            TelemetryOutcome.Unavailable => "Telemetry_Unavailable",
            _ => "Telemetry_ExportFailed",
        });
    }

    public async Task DeleteAllAsync()
    {
        Message = null;
        Message = _text.GetString(await _client.DeleteAsync() switch
        {
            TelemetryOutcome.Done => "Telemetry_Deleted",
            TelemetryOutcome.Unavailable => "Telemetry_Unavailable",
            _ => "Telemetry_DeletionPending",
        });
    }

    public void NoteFlyoutOpened() => _ = _client.RecordUiActionAsync("ui_menu_opened");

    public void NoteSettingsOpened() => _ = _client.RecordUiActionAsync("ui_settings_opened");

    /// <summary>The session is ending; quitting says it by disposing the engine.</summary>
    public Task NoteCleanExitAsync() => _client.NoteCleanExitAsync();

    private static Pkg.TelemetryConsent Consent(bool shares) => shares ? Pkg.TelemetryConsent.Granted : Pkg.TelemetryConsent.Denied;

    private static string Indented(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(document.RootElement, Readable);
        }
        catch (JsonException)
        {
            return json;
        }
    }
}
