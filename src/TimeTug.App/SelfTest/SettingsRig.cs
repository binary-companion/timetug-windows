#if SELFTEST
using Microsoft.UI.Dispatching;
using TimeTug.App.Settings;
using TimeTug.App.Theming;
using TimeTug.Platform.Clipboard;
using TimeTug.Platform.Diagnostics;
using TimeTug.Platform.Inference;
using TimeTug.Platform.OsState;
using TimeTug.Platform.Settings;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Accounts;
using TimeTug.Presentation.Diagnostics;
using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Inference;
using TimeTug.Presentation.Settings;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.App.SelfTest;

/// <summary>
/// The real Settings window and its host over a tug rig's scripted engine, fake UI settings and an in-memory presentation store, on the
/// real monitors (the accessibility scenario). The settings-shell scenario uses the whole app shell instead.
/// </summary>
internal sealed class SettingsRig : IDisposable
{
    private readonly SettingsClient _client;
    private readonly RemoteInferenceController _remote;

    private SettingsRig(TugRig tug, IHotkeyControl? hotkeys)
    {
        Tug = tug;
        Hotkeys = hotkeys ?? new ScriptedHotkeys();
        var queue = DispatcherQueue.GetForCurrentThread();
        Text = new SettingsText(tug.Text);
        Store = new MemoryPresentationSettingsStore();
        var dispatcher = new DispatcherQueueDispatcher(queue);
        _client = new SettingsClient(tug.Engine);
        _remote = new RemoteInferenceController(tug.Engine, tug.Engine, new LocalSettingsRemoteInferencePreferences(new Dictionary<string, object>()),
            UnavailableRemoteInference.Instance, UnavailableRemoteInference.Instance, new RemoteConsentGuard());
        LogFolder = Path.Combine(tug.Run.Folder, "logs");
        Log = new RollingFileLog(LogFolder);
        Clipboard = new RecordingClipboard();
        Startup = new ScriptedStartupTask();
        Links = new RecordingSystemLauncher();
        Theme = new ThemeService(Store, tug.Settings, dispatcher);
        Factory = new SettingsWindowFactory(Text, tug.Text, Store, new StaticMonitors(MonitorService.Enumerate()), tug.Settings,
            new SettingsPaneModels(
                () => new TugRulesViewModel(tug.Engine, _client, dispatcher, tug.Text),
                () => new CalendarsViewModel(tug.Engine, _client, dispatcher, tug.Text),
                () => new AiViewModel(tug.Engine, _client, dispatcher, tug.Text, _remote),
                () => new AccountsViewModel(tug.Engine, dispatcher, tug.Text, TimeProvider.System),
                () => new DiagnosticsViewModel(tug.Engine, new DiagnosticsReader(LogFolder), Clipboard, dispatcher, tug.Text, TimeProvider.System, "1.0.0.0", "10.0.26100.0 (Test)"),
                () => new GeneralViewModel(
                    new LaunchAtLoginViewModel(Startup, Links, dispatcher, tug.Text), new HotkeyRecorderViewModel(Hotkeys, dispatcher, tug.Text),
                    new AboutViewModel("1.0.0.0", "8060ec0a1", isDevelopmentBuild: false, Links, dispatcher, tug.Text),
                    new TaskbarSettingsViewModel(Links, dispatcher, tug.Text, tug.Diagnostics)),
                () => new AppearanceViewModel(Store, tug.Settings, dispatcher, tug.Text),
                new TelemetryModel(UnavailableTelemetryClient.Instance, new MemoryTelemetryChoicesStore(), tug.Text)),
            Theme);
        Host = new SettingsHost(
            Factory, () => new SettingsShellViewModel(tug.Engine, Text, tug.Settings, dispatcher, TimeProvider.System), dispatcher, tug.Diagnostics);
    }

    public TugRig Tug { get; }

    public SettingsText Text { get; }

    public MemoryPresentationSettingsStore Store { get; }

    /// <summary>Applies the Appearance pane's theme to the windows this rig opens.</summary>
    public ThemeService Theme { get; }

    public SettingsWindowFactory Factory { get; }

    public SettingsHost Host { get; }

    /// <summary>The folder of the log Copy Diagnostics reads, and a writer for it (the app's own rolling log).</summary>
    public string LogFolder { get; }

    public RollingFileLog Log { get; }

    /// <summary>Takes what Copy Diagnostics copies (and tries the real clipboard too, to note whether it works on this machine).</summary>
    public RecordingClipboard Clipboard { get; }

    /// <summary>The startup task the General pane shows (scripted: the machine's real task is not touched).</summary>
    public ScriptedStartupTask Startup { get; }

    /// <summary>Takes the links the General pane opens (Windows Settings and so on).</summary>
    public RecordingSystemLauncher Links { get; }

    /// <summary>The Settings window while it is open.</summary>
    public SettingsWindow? Window => Host.IsOpen ? Factory.Last?.Window : null;

    /// <summary>The shortcut the General pane's recorder works on: scripted unless the scenario gives the real service.</summary>
    public IHotkeyControl Hotkeys { get; }

    public static SettingsRig Over(TugRig tug, IHotkeyControl? hotkeys = null) => new(tug, hotkeys);

    /// <summary>Opens the Settings window and waits for it to be laid out; null when it did not open. <paramref name="large"/> sizes it to most of the work area, <paramref name="size"/> to this many pixels.</summary>
    public async Task<SettingsWindow?> OpenAsync(SettingsPane? pane = null, string? highlightId = null, bool large = false, (int Width, int Height)? size = null)
    {
        Host.Show(pane, highlightId);
        if (Window is not { } window)
        {
            return null;
        }

        if (size is { } wanted)
        {
            var area = Microsoft.UI.Windowing.DisplayArea.Primary.WorkArea;
            window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(area.X + 20, area.Y + 20, Math.Min(wanted.Width, area.Width - 40), Math.Min(wanted.Height, area.Height - 40)));
        }
        else if (large)
        {
            var work = Microsoft.UI.Windowing.DisplayArea.Primary.WorkArea;
            window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(work.X + 20, work.Y + 20, Math.Min(1700, work.Width - 40), Math.Min(1500, work.Height - 40)));
        }

        // A helper in the VM takes the keyboard whenever a script runs a command, which would end a recording under the scenario: real losses of the
        // active state are ignored here, and the scenario presses the "lost the active state" path itself (SettingsWindow.LoseActivation).
        window.IgnoreSystemDeactivation = true;
        await SelfTestRunner.WaitForFrameAsync(window, CancellationToken.None, 900).WaitAsync(TimeSpan.FromSeconds(10));
        return window;
    }

    public static AppState State(DateTimeOffset now, bool tugRequirements = false) => Scenes.Connected(now) with
    {
        Settings = EngineSettingsView.Defaults with { RequireConferenceLink = tugRequirements, RequireOtherAttendees = tugRequirements },
        CalendarGroups =
        [
            new CalendarGroup("you@example.com", "google-conn-1", "google", CalendarOrigin.Account, "you@example.com · connected directly", false,
            [
                new CalendarEntry("google-conn-1/work", "Work", "#2E7AF5", true, true, "standard", false, false, "you@example.com"),
                new CalendarEntry("google-conn-1/cafe", "Café Sync", "#34A853", true, false, "standard", false, false, "you@example.com"),
                new CalendarEntry("google-conn-1/family", "Family", "#E8710A", false, false, "standard", false, false, "you@example.com"),
            ]) { Title = "Google" },
        ],
        SystemCalendars = [new CalendarEntry("google-conn-1/holidays", "Holidays", null, false, false, "subscribed", true, true)],
    };

    /// <summary>Connected accounts in every status the pane can show, with the engine's kinds (Microsoft is not set up in this build) and one event title that must never reach a report.</summary>
    public static AppState AccountsState(DateTimeOffset now) => Scenes.Empty() with
    {
        Accounts =
        [
            new AccountInfo("conn-1", "google", "you@example.com", "ok", 3),
            new AccountInfo("conn-2", "microsoft", "work@example.com", "authExpired", 2),
            new AccountInfo("conn-3", "icloud", "family@example.com", "needsPermission", 1),
            new AccountInfo("conn-4", "caldav", "Team CalDAV", "failing", 4),
            new AccountInfo("conn-5", "caldav", "New CalDAV", "ok", 0) { StatusKnown = false },
            new AccountInfo("conn-6", "icalsub", "Team feed", "ok", 1) { UnreadableRecurrences = 3 },
            new AccountInfo("conn-7", "google", "old@example.com", "failing", 0) { BuildFailure = true },
        ],
        Events = [new EventSummary("evt-1", "Design review", now.AddHours(2), now.AddHours(3), false, true)],
        NextMeeting = new NextMeetingInfo("Design review", now.AddHours(2), true),
    };

    public void Dispose()
    {
        Host.Dispose();
        Theme.Dispose();
        _remote.Dispose();
        _client.Dispose();
        Tug.Settings.AnimationsEnabled = true;
    }
}
#endif
