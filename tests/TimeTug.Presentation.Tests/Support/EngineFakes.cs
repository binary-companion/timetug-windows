using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Tests.Welcome;

namespace TimeTug.Presentation.Tests.Support;

/// <summary>A scripted IEngineClient: tests push states and read the commands the view model sent.</summary>
internal sealed class FakeEngineClient : IEngineClient
{
    private readonly FakeSubject<AppState> _state = new(replay: true);
    private readonly FakeSubject<EngineDiagnosticInfo> _diagnostics = new(replay: false);

    public List<string> Sent { get; } = [];

    public List<(string Title, string Calendar)> TestTugs { get; } = [];

    public IObservable<AppState> State => _state;

    public IObservable<TakeoverRequest> TakeoversDue => new FakeSubject<TakeoverRequest>(false);

    public IObservable<string> TakeoversWithdrawn => new FakeSubject<string>(false);

    public IObservable<EngineDiagnosticInfo> Diagnostics => _diagnostics;

    public void Push(AppState state) => _state.Emit(state);

    public void Push(EngineDiagnosticInfo info) => _diagnostics.Emit(info);

    public ValueTask StartAsync() => ValueTask.CompletedTask;

    public ValueTask AddAccountAsync(string kindId) => Record("add:" + kindId);

    public ValueTask RemoveAccountAsync(string connectionId) => Record("remove:" + connectionId);

    public ValueTask ReconnectAccountAsync(string connectionId) => Record("reconnect:" + connectionId);

    public ValueTask CancelAuthorizationAsync() => Record("cancel");

    public ValueTask TakeoverPresentedAsync(string eventId, bool onScreen) => Record("presented:" + eventId);

    public ValueTask TakeoverClosedAsync(string eventId) => Record("closed:" + eventId);

    public ValueTask JoinAsync(string eventId) => Record("join:" + eventId);

    public ValueTask SnoozeAsync(string eventId, TimeSpan duration) => Record("snooze:" + eventId);

    public ValueTask DismissAsync(string eventId) => Record("dismiss:" + eventId);

    public ValueTask TestTugAsync(string title, string calendarTitle)
    {
        TestTugs.Add((title, calendarTitle));
        return Record("testTug");
    }

    public ValueTask SetEnabledAsync(bool enabled) => Record("enabled:" + enabled);

    /// <summary>Every settings patch sent, with the command id it carried.</summary>
    public List<(TimeTug.Presentation.Settings.EngineSettingsPatch Patch, string? Id)> Patches { get; } = [];

    /// <summary>Runs after a patch is recorded (a test publishes the engine's answer from here).</summary>
    public Action<TimeTug.Presentation.Settings.EngineSettingsPatch, string?>? OnApplySettings { get; set; }

    /// <summary>When set, sending a settings patch fails with this exception (the engine process is gone, the pipe is closed).</summary>
    public Exception? ApplySettingsFailure { get; set; }

    public ValueTask ApplySettingsAsync(TimeTug.Presentation.Settings.EngineSettingsPatch patch, string? commandId = null)
    {
        Patches.Add((patch, commandId));
        OnApplySettings?.Invoke(patch, commandId);
        if (ApplySettingsFailure is { } failure)
        {
            return ValueTask.FromException(failure);
        }

        return Record("settings");
    }

    public ValueTask ForgetCorrectionsAsync() => Record("forget");

    /// <summary>Every duplicate-management command sent, as "merge:a+b", "unmerge:a" or "separate:a:m1,m2", with the command id it carried.</summary>
    public List<(string Command, string? Id)> Dedup { get; } = [];

    /// <summary>Runs after a duplicate-management command is recorded (a test publishes the engine's answer from here).</summary>
    public Action<string, string?>? OnDedup { get; set; }

    public ValueTask MergeEventsAsync(string eventId, string otherEventId, string? commandId = null) => RecordDedup($"merge:{eventId}+{otherEventId}", commandId);

    public ValueTask UnmergeEventAsync(string eventId, string? commandId = null) => RecordDedup("unmerge:" + eventId, commandId);

    public ValueTask SeparateMembersAsync(string eventId, IReadOnlyList<string> memberIds, string? commandId = null) =>
        RecordDedup($"separate:{eventId}:{string.Join(",", memberIds)}", commandId);

    private ValueTask RecordDedup(string command, string? commandId)
    {
        Dedup.Add((command, commandId));
        OnDedup?.Invoke(command, commandId);
        return Record(command);
    }

    public ValueTask SystemEventAsync(string kind, string? timeZone = null) => Record("system:" + kind);

    private ValueTask Record(string command)
    {
        Sent.Add(command);
        return ValueTask.CompletedTask;
    }
}

internal static class States
{
    public static readonly DateTimeOffset Noon = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    public static readonly IReadOnlyList<AccountKindInfo> Kinds =
    [
        new("google", "Google", true, "oauth"),
        new("microsoft", "Microsoft", true, "oauth"),
        new("icloud", "iCloud", true, "password"),
        new("caldav", "Other (CalDAV)", true, "password"),
    ];

    public static AppState Empty(IReadOnlyList<AccountKindInfo>? kinds = null, AccountActivity? activity = null) =>
        new([], kinds ?? Kinds, [], null, null, false, true, activity ?? new AccountActivity(false, null, "browser"));

    public static AppState With(
        IReadOnlyList<AccountInfo> accounts,
        NextMeetingInfo? next = null,
        AccountActivity? activity = null,
        IReadOnlyList<AccountKindInfo>? kinds = null) =>
        new(accounts, kinds ?? Kinds, [], next, null, false, true, activity ?? new AccountActivity(false, null, "browser"));

    public static AccountInfo Google(string status = "ok", int calendars = 3) => new("conn-1", "google", "you@example.com", status, calendars);
}
