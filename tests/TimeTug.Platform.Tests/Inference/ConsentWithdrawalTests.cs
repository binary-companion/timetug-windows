#if SELFTEST
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using TimeTug.App.SelfTest;
using TimeTug.Engine;
using TimeTug.Platform.Inference;
using TimeTug.Platform.Settings;
using TimeTug.Platform.Tests.Hotkey;
using TimeTug.Platform.Tests.OsState;
using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Inference;
using TimeTug.Presentation.Settings;
using Xunit.Abstractions;

namespace TimeTug.Platform.Tests.Inference;

public sealed class ConsentWithdrawalTests(ITestOutputHelper output)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    public enum Scenario { KeepConsent, Withdraw, StorageFailure, RevokeFailure, RemoveFailure }
    public enum Timing { BeforeRefresh, Restart, ReadingKey, AwaitingReply }

    [Theory]
    [InlineData(Scenario.KeepConsent, Timing.BeforeRefresh)]
    [InlineData(Scenario.Withdraw, Timing.BeforeRefresh)]
    [InlineData(Scenario.StorageFailure, Timing.BeforeRefresh)]
    [InlineData(Scenario.RevokeFailure, Timing.BeforeRefresh)]
    [InlineData(Scenario.RemoveFailure, Timing.BeforeRefresh)]
    [InlineData(Scenario.Withdraw, Timing.Restart)]
    [InlineData(Scenario.Withdraw, Timing.ReadingKey)]
    [InlineData(Scenario.StorageFailure, Timing.ReadingKey)]
    [InlineData(Scenario.RevokeFailure, Timing.ReadingKey)]
    [InlineData(Scenario.Withdraw, Timing.AwaitingReply)]
    [InlineData(Scenario.StorageFailure, Timing.AwaitingReply)]
    [InlineData(Scenario.RevokeFailure, Timing.AwaitingReply)]
    public async Task Withdrawal_blocks_new_sends_and_cancels_outstanding_work(Scenario scenario, Timing timing)
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-");
        try
        {
            var stored = new ConsentStore();
            var initial = new LocalSettingsRemoteInferencePreferences(stored) { Choice = "openai" };
            initial.SetConsent("openai", true).Should().BeTrue();
            var calendars = NewCalendars(data.FullName);
            var outstanding = timing is Timing.ReadingKey or Timing.AwaitingReply;
            var session = await Session.OpenAsync(data.FullName, calendars, stored, scenario, saveKey: true,
                pauseReply: timing == Timing.AwaitingReply, pauseCredentials: timing == Timing.ReadingKey);
            try
            {
                await session.Pane.SetOnAsync(true).WaitAsync(Limit);
                await session.Providers.Selected.Task.WaitAsync(Limit);
                (await session.Controller.TestAsync().WaitAsync(Limit)).Should().Be(RemoteTestResult.Succeeded);
                session.Receiver.Posts.Should().Be(1);
                session.Pane.Consented.Should().BeTrue();
                stored.FailWrites = scenario == Scenario.StorageFailure;
                if (outstanding)
                {
                    session.Pause.Armed = true;
                }
                else if (scenario != Scenario.KeepConsent)
                {
                    await session.Pane.SetConsentAsync(false).WaitAsync(Limit);
                    AssertInjectedFailure(scenario, session.Providers, stored);
                }

                if (timing == Timing.Restart)
                {
                    output.WriteLine($"beforeRestart={scenario} consent={session.Pane.Consented} writeFailures={stored.Failures} revokeAttempts={session.Providers.Revocations}");
                }
                else
                {
                    // No calendar event could have been used by the pre-withdrawal connection test.
                    var baseline = session.Receiver.Posts;
                    session.SeedEventAnswers();
                    await session.Engine.SendAsync(new EngineCommand.Refresh());
                    await session.States.PairSeen.Task.WaitAsync(Limit);
                    if (outstanding)
                    {
                        await CheckOutstandingAsync(scenario, timing, session.Pane, session.Pause, session.Receiver, baseline);
                        AssertInjectedFailure(scenario, session.Providers, stored);
                    }
                    else
                    {
                        await Task.WhenAny(session.Receiver.CalendarPost.Task, Task.Delay(TimeSpan.FromSeconds(3)));
                        var after = session.Receiver.Posts - baseline;
                        var persisted = StoredConsent(stored);
                        output.WriteLine($"case={scenario}/{timing} consent={session.Pane.Consented} persisted={persisted} canTest={session.Pane.CanTest} " +
                            $"message={session.Pane.HasMessage} revokeAttempts={session.Providers.Revocations} removeAttempts={session.Providers.Removals} " +
                            $"baseline={baseline} after={after} calendarPayload={session.Receiver.CalendarPost.Task.IsCompleted}");
                        if (scenario == Scenario.KeepConsent)
                        {
                            session.Receiver.CalendarPost.Task.IsCompleted.Should().BeTrue("the synthetic pair must trigger automatic inference");
                        }
                        else
                        {
                            after.Should().Be(0, "the user withdrew consent before the engine received either calendar");
                            session.Pane.Consented.Should().BeFalse();
                        }
                    }
                }
            }
            finally
            {
                await session.DisposeAsync();
            }

            if (timing == Timing.Restart)
            {
                // Keep only the engine directory, saved preferences and scripted credential store.
                // The replacement engine can write settings again. No new consent or key is supplied.
                stored.FailWrites = false;
                var restarted = await Session.OpenAsync(data.FullName, calendars, stored, Scenario.Withdraw);
                try
                {
                    restarted.Pane.IsOn.Should().BeTrue("automatic duplicate detection was enabled before restart");
                    restarted.Pane.HasKey.Should().BeTrue("the saved key survives restart");
                    if (restarted.Pane.Consented)
                    {
                        await restarted.Providers.Selected.Task.WaitAsync(Limit);
                    }

                    var baseline = restarted.Receiver.Posts;
                    var after = await restarted.RefreshPairAsync();
                    output.WriteLine($"case={scenario}/{timing} consent={restarted.Pane.Consented} persisted={StoredConsent(stored)} canTest={restarted.Pane.CanTest} " +
                        $"message={restarted.Pane.HasMessage} revokeAttempts={restarted.Providers.Revocations} removeAttempts={restarted.Providers.Removals} " +
                        $"baseline={baseline} after={after} calendarPayload={restarted.Receiver.CalendarPost.Task.IsCompleted}");
                    after.Should().Be(0, "the user withdrew consent before the engine received either calendar");
                    restarted.Pane.Consented.Should().BeFalse();
                }
                finally
                {
                    await restarted.DisposeAsync();
                }
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    private async Task CheckOutstandingAsync(Scenario scenario, Timing timing, AiViewModel pane,
                                             RequestPause pause, LoopbackReceiver receiver, int baseline)
    {
        await pause.Entered.Task.WaitAsync(Limit);
        var before = receiver.Posts;
        before.Should().Be(baseline + (timing == Timing.AwaitingReply ? 1 : 0));
        await pane.SetConsentAsync(false).WaitAsync(Limit);
        // The engine sends its cancel on a separate stream. Observe it before disposing anything.
        await Task.WhenAny(pause.Cancelled.Task, Task.Delay(TimeSpan.FromSeconds(3)));
        pause.Release.TrySetResult();
        var cancelled = await pause.Outcome.Task.WaitAsync(Limit);
        if (!cancelled && timing == Timing.ReadingKey)
        {
            await Task.WhenAny(receiver.CalendarPost.Task, Task.Delay(TimeSpan.FromSeconds(3)));
        }

        var additional = receiver.Posts - before;
        output.WriteLine($"case={scenario}/{timing} consent={pane.Consented} cancelled={cancelled} " +
            $"calendarPostsBefore={before - baseline} after={additional} calendarPayload={receiver.CalendarPost.Task.IsCompleted}");
        additional.Should().Be(0, "a pending request must not start sending after withdrawal");
        cancelled.Should().BeTrue("withdrawal must cancel the exchange before the test releases it");
    }

    [Fact]
    public async Task Remembered_consent_is_not_used_when_the_startup_clear_fails()
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-startup-");
        try
        {
            var (calendars, stored) = await PreparedRememberedAsync(data.FullName);
            stored.FailWrites = true;
            var session = await Session.OpenAsync(data.FullName, calendars, stored);
            try
            {
                session.Pane.IsOn.Should().BeTrue("automatic duplicate detection stays enabled");
                var baseline = session.Receiver.Posts;
                var after = await session.RefreshPairAsync();
                stored.Failures.Should().BeGreaterThan(0, "the startup clear must try to write");
                output.WriteLine($"case=StartupClearFailure consent={session.Pane.Consented} persisted={StoredConsent(stored)} baseline={baseline} after={after}");
                after.Should().Be(0, "a remembered grant that cannot be cleared must not authorize sending");
                session.Pane.Consented.Should().BeFalse("the startup clear failed, so consent is not active");
                StoredConsent(stored).Should().BeTrue("the failed clear leaves the remembered grant stored");
                stored.FailWrites = false;
                await session.DisposeAsync();
                StoredConsent(stored).Should().BeFalse("a recovered write clears the stale grant on orderly shutdown");
            }
            finally
            {
                await session.DisposeAsync();
            }

            var restarted = await Session.OpenAsync(data.FullName, calendars, stored);
            try
            {
                var baseline = restarted.Receiver.Posts;
                var after = await restarted.RefreshPairAsync();
                output.WriteLine($"case=StartupClearRecovery consent={restarted.Pane.Consented} baseline={baseline} after={after}");
                after.Should().Be(0, "the cleared grant must not authorize sending after restart");
                restarted.Pane.Consented.Should().BeFalse();
            }
            finally
            {
                await restarted.DisposeAsync();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Crash_without_orderly_shutdown_requires_fresh_consent_after_restart()
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-crash-");
        try
        {
            var (calendars, stored) = await PreparedRememberedAsync(data.FullName);
            var running = await Session.OpenAsync(data.FullName, calendars, stored);
            ConsentStore crashStore;
            try
            {
                running.Pane.Consented.Should().BeTrue("remembered consent authorized the session before the crash");
                // This snapshot is the on-disk state at the moment of a crash, before any orderly shutdown save.
                crashStore = stored.Clone();
            }
            finally
            {
                await running.DisposeAsync();
            }

            var restarted = await Session.OpenAsync(data.FullName, calendars, crashStore);
            try
            {
                var baseline = restarted.Receiver.Posts;
                var after = await restarted.RefreshPairAsync();
                output.WriteLine($"case=CrashRestart consent={restarted.Pane.Consented} persisted={StoredConsent(crashStore)} baseline={baseline} after={after}");
                after.Should().Be(0, "a crash does not preserve remembered consent");
                restarted.Pane.Consented.Should().BeFalse();
            }
            finally
            {
                await restarted.DisposeAsync();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Orderly_shutdown_keeps_remembered_consent_across_restart()
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-orderly-");
        try
        {
            var (calendars, stored) = await PreparedRememberedAsync(data.FullName);
            var restarted = await Session.OpenAsync(data.FullName, calendars, stored.Clone());
            try
            {
                restarted.Pane.Consented.Should().BeTrue("an orderly shutdown keeps the remembered grant");
                var baseline = restarted.Receiver.Posts;
                var after = await restarted.RefreshPairAsync();
                output.WriteLine($"case=OrderlyRestart consent={restarted.Pane.Consented} baseline={baseline} after={after}");
                after.Should().Be(1, "automatic duplicate detection uses the remembered consent");
                restarted.Receiver.CalendarPost.Task.IsCompleted.Should().BeTrue();
            }
            finally
            {
                await restarted.DisposeAsync();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Withdrawal_during_orderly_shutdown_stays_withdrawn()
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-race-");
        try
        {
            var (calendars, stored) = await PreparedRememberedAsync(data.FullName);
            var session = await Session.OpenAsync(data.FullName, calendars, stored);
            try
            {
                session.Pane.Consented.Should().BeTrue();
                session.Providers.HoldRevoke = true;
                var withdraw = Task.Run(() => session.Pane.SetConsentAsync(false));
                await session.Providers.RevokeEntered.WaitAsync(Limit);
                // Withdrawal has cleared its in-memory choice and is waiting for the engine. Shutdown starts now.
                var shutdown = Task.Run(() => session.DisposeAsync().AsTask());
                await Task.Delay(150);
                session.Providers.ReleaseRevoke.TrySetResult();
                await Task.WhenAll(withdraw, shutdown).WaitAsync(Limit);
            }
            finally
            {
                await session.DisposeAsync();
            }

            var afterShutdown = stored.Clone();
            afterShutdown.FailWrites = false;
            StoredConsent(afterShutdown).Should().BeFalse("orderly shutdown must not restore consent after withdrawal began");
            var restarted = await Session.OpenAsync(data.FullName, calendars, afterShutdown);
            try
            {
                var baseline = restarted.Receiver.Posts;
                var after = await restarted.RefreshPairAsync();
                output.WriteLine($"case=WithdrawShutdownRace consent={restarted.Pane.Consented} baseline={baseline} after={after}");
                after.Should().Be(0, "the withdrawn consent must stay off after restart");
                restarted.Pane.Consented.Should().BeFalse();
            }
            finally
            {
                await restarted.DisposeAsync();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Failed_shutdown_save_requires_fresh_consent_after_restart()
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-shutdown-");
        try
        {
            var (calendars, stored) = await PreparedRememberedAsync(data.FullName);
            var session = await Session.OpenAsync(data.FullName, calendars, stored);
            try
            {
                session.Pane.Consented.Should().BeTrue();
                stored.FailWrites = true;
                var failures = stored.Failures;
                await session.DisposeAsync();
                stored.Failures.Should().BeGreaterThan(failures, "the injected shutdown write failure must be hit");
                StoredConsent(stored).Should().BeFalse("a failed shutdown save must not remember consent");
                output.WriteLine($"case=FailedShutdownSave writeFailures={stored.Failures} persisted={StoredConsent(stored)}");
            }
            finally
            {
                await session.DisposeAsync();
            }

            stored.FailWrites = false;
            var restarted = await Session.OpenAsync(data.FullName, calendars, stored);
            try
            {
                var baseline = restarted.Receiver.Posts;
                var after = await restarted.RefreshPairAsync();
                output.WriteLine($"case=FailedShutdownRestart consent={restarted.Pane.Consented} baseline={baseline} after={after}");
                after.Should().Be(0, "a failed shutdown save must require fresh consent after restart");
                restarted.Pane.Consented.Should().BeFalse();
            }
            finally
            {
                await restarted.DisposeAsync();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(Timing.ReadingKey)]
    [InlineData(Timing.AwaitingReply)]
    public async Task Immediate_reconsent_does_not_release_work_started_under_the_old_grant(Timing timing)
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-regrant-");
        try
        {
            var calendars = NewCalendars(data.FullName);
            var stored = new ConsentStore();
            var preferences = new LocalSettingsRemoteInferencePreferences(stored);
            preferences.Choice = "openai";
            var session = await Session.OpenAsync(data.FullName, calendars, stored, saveKey: true,
                pauseReply: timing == Timing.AwaitingReply, pauseCredentials: timing == Timing.ReadingKey);
            try
            {
                await session.Pane.SetOnAsync(true).WaitAsync(Limit);
                await session.Pane.SetConsentAsync(true).WaitAsync(Limit);
                await session.Providers.Selected.Task.WaitAsync(Limit);
                (await session.Controller.TestAsync().WaitAsync(Limit)).Should().Be(RemoteTestResult.Succeeded);
                var baseline = session.Receiver.Posts;
                session.Pause.Armed = true;
                session.SeedEventAnswers();
                await session.Engine.SendAsync(new EngineCommand.Refresh());
                await session.States.PairSeen.Task.WaitAsync(Limit);
                await session.Pause.Entered.Task.WaitAsync(Limit);
                var before = session.Receiver.Posts;
                before.Should().Be(baseline + (timing == Timing.AwaitingReply ? 1 : 0));

                await session.Pane.SetConsentAsync(false).WaitAsync(Limit);
                await session.Pane.SetConsentAsync(true).WaitAsync(Limit);
                session.Pane.Consented.Should().BeTrue("consent is granted again immediately");

                session.Pause.Release.TrySetResult();
                var cancelled = await session.Pause.Outcome.Task.WaitAsync(Limit);
                if (!cancelled && timing == Timing.ReadingKey)
                {
                    await Task.WhenAny(session.Receiver.CalendarPost.Task, Task.Delay(TimeSpan.FromSeconds(3)));
                }

                var additional = session.Receiver.Posts - before;
                output.WriteLine($"case=Reconsent/{timing} consent={session.Pane.Consented} cancelled={cancelled} " +
                    $"postsBefore={before - baseline} after={additional} calendarPayload={session.Receiver.CalendarPost.Task.IsCompleted}");
                additional.Should().Be(0, "old work must not be sent after withdrawal, even after immediate re-consent");
                cancelled.Should().BeTrue("withdrawal must cancel work that started under the old grant");

                var beforeTest = session.Receiver.Posts;
                (await session.Controller.TestAsync().WaitAsync(Limit)).Should().Be(RemoteTestResult.Succeeded);
                session.Receiver.Posts.Should().Be(beforeTest + 1, "work started under the new grant is allowed");
            }
            finally
            {
                await session.DisposeAsync();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Fresh_work_with_the_same_test_body_is_allowed_after_reconsent()
    {
        var data = Directory.CreateTempSubdirectory("timetug-consent-samebody-");
        try
        {
            var calendars = NewCalendars(data.FullName);
            var stored = new ConsentStore();
            var preferences = new LocalSettingsRemoteInferencePreferences(stored);
            preferences.Choice = "openai";
            var session = await Session.OpenAsync(data.FullName, calendars, stored, Scenario.Withdraw, saveKey: true, pauseReply: true);
            try
            {
                await session.Pane.SetOnAsync(true).WaitAsync(Limit);
                await session.Pane.SetConsentAsync(true).WaitAsync(Limit);
                await session.Providers.Selected.Task.WaitAsync(Limit);
                (await session.Controller.TestAsync().WaitAsync(Limit)).Should().Be(RemoteTestResult.Succeeded);
                var baseline = session.Receiver.Posts;

                session.Pause.Armed = true;
                var cancelledTest = session.Controller.TestAsync();
                await session.Pause.Entered.Task.WaitAsync(Limit);
                var cancelledBody = session.Receiver.Bodies.Last();
                await session.Pane.SetConsentAsync(false).WaitAsync(Limit);
                await Task.WhenAny(session.Pause.Cancelled.Task, Task.Delay(TimeSpan.FromSeconds(3)));
                session.Pause.Release.TrySetResult();
                var cancelled = await session.Pause.Outcome.Task.WaitAsync(Limit);
                cancelled.Should().BeTrue("withdrawal must cancel the outstanding connection test");
                await Task.WhenAny(cancelledTest, Task.Delay(TimeSpan.FromSeconds(3)));
                session.Pause.Armed = false;

                await session.Pane.SetConsentAsync(true).WaitAsync(Limit);
                session.Pane.Consented.Should().BeTrue();
                var result = await session.Controller.TestAsync().WaitAsync(Limit);
                if (result != RemoteTestResult.Succeeded)
                {
                    result = await session.Controller.TestAsync().WaitAsync(Limit);
                }

                output.WriteLine($"case=SameBodyAfterReconsent baseline={baseline} posts={session.Receiver.Posts} result={result}");
                result.Should().Be(RemoteTestResult.Succeeded, "fresh work with the same body is allowed after re-consent");
                session.Receiver.Posts.Should().BeGreaterThan(baseline + 1, "the new connection test reached the provider");
                session.Receiver.Bodies.Last().Should().Be(cancelledBody, "the new connection test used the same body as the cancelled test");
            }
            finally
            {
                await session.DisposeAsync();
            }
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    private static ScriptedCalendarHost NewCalendars(string folder)
    {
        var calendars = new ScriptedCalendarHost();
        SelfTestData.CopyTo("engine-accounts.json", folder, "accounts.json");
        calendars.Secrets.Seed("conn-1", "refresh_token", "test-refresh-token");
        return calendars;
    }

    private static bool StoredConsent(ConsentStore stored, string provider = "openai") =>
        stored.TryGetValue("RemoteInference.Consent." + provider, out var value) && value is true;

    private static void AssertInjectedFailure(Scenario scenario, ProviderCommands providers, ConsentStore stored)
    {
        switch (scenario)
        {
            case Scenario.StorageFailure:
                stored.Failures.Should().BeGreaterThan(0, "the injected write failure must be hit");
                break;
            case Scenario.RevokeFailure:
                providers.Revocations.Should().BeGreaterThan(0, "the injected revocation failure must be hit");
                break;
            case Scenario.RemoveFailure:
                providers.Removals.Should().BeGreaterThan(0, "the injected removal failure must be hit");
                break;
        }
    }

    private static async Task<(ScriptedCalendarHost Calendars, ConsentStore Stored)> PreparedRememberedAsync(string folder)
    {
        var calendars = NewCalendars(folder);
        var stored = new ConsentStore();
        var preferences = new LocalSettingsRemoteInferencePreferences(stored);
        preferences.Choice = "openai";
        var prep = await Session.OpenAsync(folder, calendars, stored, saveKey: true);
        try
        {
            await prep.Pane.SetOnAsync(true).WaitAsync(Limit);
            await prep.Pane.SetConsentAsync(true).WaitAsync(Limit);
            await prep.Providers.Selected.Task.WaitAsync(Limit);
            (await prep.Controller.TestAsync().WaitAsync(Limit)).Should().Be(RemoteTestResult.Succeeded);
        }
        finally
        {
            await prep.DisposeAsync();
        }

        StoredConsent(stored).Should().BeTrue("an orderly shutdown keeps the grant");
        return (calendars, stored);
    }

    private sealed class Session : IAsyncDisposable
    {
        private const string CalendarPrefix = "https://www.googleapis.com/calendar/v3/calendars/";
        private readonly ScriptedCalendarHost _calendars;
        private readonly HttpClient _http;
        private readonly WindowsEngineHost _host;
        private readonly EngineClient _client;
        private readonly IDisposable _subscription;
        private readonly SettingsClient _settings;
        private bool _disposed;

        private Session(ScriptedCalendarHost calendars, RequestPause pause, LoopbackReceiver receiver, HttpClient http,
                        WindowsEngineHost host, IEngine engine, EngineClient client, RemoteInferenceController controller,
                        SettingsClient settings, AiViewModel pane, ProviderCommands providers, StateProbe states,
                        IDisposable subscription)
        {
            _calendars = calendars;
            Pause = pause;
            Receiver = receiver;
            _http = http;
            _host = host;
            Engine = engine;
            _client = client;
            Controller = controller;
            _settings = settings;
            Pane = pane;
            Providers = providers;
            States = states;
            _subscription = subscription;
        }

        public RequestPause Pause { get; }
        public LoopbackReceiver Receiver { get; }
        public IEngine Engine { get; }
        public RemoteInferenceController Controller { get; }
        public AiViewModel Pane { get; }
        public ProviderCommands Providers { get; }
        public StateProbe States { get; }

        public static async Task<Session> OpenAsync(string folder, ScriptedCalendarHost calendars, ConsentStore stored,
                                                    Scenario providerScenario = Scenario.KeepConsent, bool saveKey = false,
                                                    bool pauseReply = false, bool pauseCredentials = false)
        {
            calendars.Answers.Answer("https://oauth2.googleapis.com/token", "google-token.json", "POST");
            calendars.Answers.Answer("https://www.googleapis.com/calendar/v3/users/me/calendarList", "google-calendar-list-many.json");
            calendars.Answers.Answer(CalendarPrefix, "google-events-empty.json");
            var log = new RecordingDiagnostics();
            var pause = new RequestPause();
            var receiver = new LoopbackReceiver(pauseReply ? pause : null);
            var http = new HttpClient(receiver);
            var limiter = new RemoteUsageLimiter(new Dictionary<string, object>(), TimeProvider.System);
            ICredentialStore credentials = pauseCredentials
                ? new DelayedCredentials(calendars.Credentials, pause)
                : calendars.Credentials;
            var sender = new RemoteInferenceSender(credentials, limiter, http, TimeProvider.System);
            var host = new WindowsEngineHost(calendars.Credentials, calendars.Http, calendars.Authorization, log, inference: sender);
            if (saveKey)
            {
                await host.RemoteKeys.SaveAsync("openai", "synthetic-key");
            }

            var engine = EngineFactory.Create(new EngineOptions
            {
                DataDirectory = folder,
                Testing = true,
                TestClockStart = new DateTimeOffset(2026, 10, 16, 13, 0, 0, TimeSpan.Zero),
                Platform = "windows",
                TimeZone = "America/Chicago",
                OAuthClients = new Dictionary<string, OAuthClient> { ["google"] = new("test-client", "test-secret") },
                Host = host,
            });
            var client = new EngineClient(engine, log);
            var preferences = new LocalSettingsRemoteInferencePreferences(stored, log);
            var providers = new ProviderCommands(client, providerScenario);
            var controller = new RemoteInferenceController(client, providers, preferences, host.RemoteKeys, sender, sender.Consent, diagnostics: log);
            var settings = new SettingsClient(client);
            var pane = new AiViewModel(client, settings, new ImmediateDispatcher(), new KeyLocalizer(), controller);
            var states = new StateProbe();
            var subscription = client.State.Subscribe(states);
            await client.StartAsync();
            await states.Started.Task.WaitAsync(Limit);
            var session = new Session(calendars, pause, receiver, http, host, engine, client, controller, settings, pane,
                                      providers, states, subscription);
            if (pane.Consented && pane.IsOn)
            {
                await providers.Selected.Task.WaitAsync(Limit);
            }

            return session;
        }

        public void SeedEventAnswers()
        {
            _calendars.Answers.Answer(CalendarPrefix + "me%40example.com/events", "google-events-merge-me.json");
            _calendars.Answers.Answer(CalendarPrefix + "team%40example.com/events", "google-events-merge-team.json");
        }

        public async Task<int> RefreshPairAsync()
        {
            SeedEventAnswers();
            var baseline = Receiver.Posts;
            await Engine.SendAsync(new EngineCommand.Refresh());
            await States.PairSeen.Task.WaitAsync(Limit);
            await Task.WhenAny(Receiver.CalendarPost.Task, Task.Delay(TimeSpan.FromSeconds(3)));
            return Receiver.Posts - baseline;
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Pane.Dispose();
            Controller.Dispose();
            _settings.Dispose();
            await _client.DisposeAsync();
            _host.Dispose();
            _subscription.Dispose();
            _http.Dispose();
        }
    }

    // The preferences adapter receives the same dictionary interface as Windows LocalSettings.
    private sealed class ConsentStore : Dictionary<string, object>, IDictionary<string, object>
    {
        private readonly object _gate = new();

        public bool FailWrites { get; set; }
        public int Failures { get; private set; }

        object IDictionary<string, object>.this[string key]
        {
            get
            {
                lock (_gate)
                {
                    return base[key];
                }
            }
            set
            {
                lock (_gate)
                {
                    if (FailWrites)
                    {
                        Failures++;
                        throw new NotSupportedException("Injected write failure");
                    }

                    base[key] = value;
                }
            }
        }

        public ConsentStore Clone()
        {
            lock (_gate)
            {
                var copy = new ConsentStore { FailWrites = FailWrites };
                foreach (var pair in this)
                {
                    copy[pair.Key] = pair.Value;
                }

                return copy;
            }
        }
    }

    private sealed class RequestPause
    {
        public volatile bool Armed;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Outcome { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task HoldAsync(CancellationToken token)
        {
            Entered.TrySetResult();
            try
            {
                await Release.Task.WaitAsync(Limit, token);
                Outcome.TrySetResult(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Cancelled.TrySetResult();
                Outcome.TrySetResult(true);
                throw;
            }
        }
    }

    private sealed class DelayedCredentials(ICredentialStore inner, RequestPause pause) : ICredentialStore
    {
        public async ValueTask<IReadOnlyDictionary<string, string>?> GetAsync(string connectionID, CancellationToken cancellationToken)
        {
            if (pause.Armed)
            {
                await pause.HoldAsync(cancellationToken);
            }

            return await inner.GetAsync(connectionID, cancellationToken);
        }

        public ValueTask SetAsync(string connectionID, IReadOnlyDictionary<string, string> secrets, CancellationToken cancellationToken) =>
            inner.SetAsync(connectionID, secrets, cancellationToken);

        public ValueTask RemoveAsync(string connectionID, CancellationToken cancellationToken) =>
            inner.RemoveAsync(connectionID, cancellationToken);

        public ValueTask<CredentialSnapshot?> SnapshotAsync(string connectionID, CancellationToken cancellationToken) =>
            inner.SnapshotAsync(connectionID, cancellationToken);

        public ValueTask<bool> UpdateRefreshTokenAsync(string connectionID, string token, string expectedRevision, CancellationToken cancellationToken) =>
            inner.UpdateRefreshTokenAsync(connectionID, token, expectedRevision, cancellationToken);
    }

    private sealed class StateProbe : IObserver<AppState>
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource PairSeen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnNext(AppState value)
        {
            Started.TrySetResult();
            if (value.Agenda.Any(a => a.Title == "Offsite prep") && value.Agenda.Any(a => a.Title == "Travel planning"))
            {
                PairSeen.TrySetResult();
            }
        }

        public void OnError(Exception error) => PairSeen.TrySetException(error);
        public void OnCompleted() { }
    }

    private sealed class ProviderCommands(IRemoteProviderClient inner, Scenario scenario) : IRemoteProviderClient
    {
        private readonly TaskCompletionSource _revokeEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Selected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool HoldRevoke { get; set; }
        public Task RevokeEntered => _revokeEntered.Task;
        public TaskCompletionSource ReleaseRevoke { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Revocations { get; private set; }
        public int Removals { get; private set; }
        public IObservable<ProviderTestResult> ProviderTests => inner.ProviderTests;
        public ValueTask TestProviderAsync(string providerId, string commandId) => inner.TestProviderAsync(providerId, commandId);

        public ValueTask RegisterProviderAsync(string providerId, string protocol, string endpoint, string modelId) =>
            inner.RegisterProviderAsync(providerId, protocol, endpoint, modelId);

        public async ValueTask SelectProviderAsync(string? providerId, string? modelId)
        {
            await inner.SelectProviderAsync(providerId, modelId);
            if (providerId == "openai")
            {
                Selected.TrySetResult();
            }
        }

        public async ValueTask SetProviderConsentAsync(string providerId, bool granted)
        {
            if (!granted)
            {
                Revocations++;
                if (scenario == Scenario.RevokeFailure)
                {
                    throw new InvalidOperationException("Injected revocation failure");
                }

                if (HoldRevoke)
                {
                    _revokeEntered.TrySetResult();
                    await ReleaseRevoke.Task.WaitAsync(Limit).ConfigureAwait(false);
                }
            }

            await inner.SetProviderConsentAsync(providerId, granted).ConfigureAwait(false);
        }

        public ValueTask RemoveProviderAsync(string providerId)
        {
            Removals++;
            if (scenario == Scenario.RemoveFailure)
            {
                throw new InvalidOperationException("Injected removal failure");
            }

            return inner.RemoveProviderAsync(providerId);
        }
    }

    // Redirect only at the network boundary. A separate loopback socket counts the complete POST body.
    private sealed class LoopbackReceiver : HttpClientHandler
    {
        private readonly RequestPause? _pause;
        private int _posts;
        public int Posts => Volatile.Read(ref _posts);
        public ConcurrentQueue<string> Bodies { get; } = new();
        public TaskCompletionSource CalendarPost { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public LoopbackReceiver(RequestPause? pause)
        {
            _pause = pause;
            AllowAutoRedirect = false;
            UseProxy = false;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            request.RequestUri = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
            var response = base.SendAsync(request, cancellationToken);
            using var socket = await listener.AcceptTcpClientAsync(cancellationToken);
            using var stream = socket.GetStream();
            using var reader = new StreamReader(stream, Encoding.Latin1);
            var first = await reader.ReadLineAsync(cancellationToken);
            if (first?.StartsWith("POST ", StringComparison.Ordinal) != true)
            {
                throw new InvalidDataException("Expected a POST");
            }

            while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 }) { }
            var body = new char[checked((int)request.Content!.Headers.ContentLength!.Value)];
            if (await reader.ReadBlockAsync(body, cancellationToken) != body.Length)
            {
                throw new EndOfStreamException();
            }

            Interlocked.Increment(ref _posts);
            var text = new string(body);
            Bodies.Enqueue(text);
            if (text.Contains("Offsite prep", StringComparison.Ordinal) && text.Contains("Travel planning", StringComparison.Ordinal))
            {
                CalendarPost.TrySetResult();
            }

            if (_pause is { Armed: true })
            {
                try
                {
                    await _pause.HoldAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // Observe the underlying HTTP operation too, while the server still holds the response.
                    return await response;
                }
            }

            const string reply = """{"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"{\"choice\":\"different\"}"}]}]}""";
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: {reply.Length}\r\n\r\n{reply}"), cancellationToken);
            return await response;
        }
    }
}
#endif
