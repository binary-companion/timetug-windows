using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;
using TimeTug.App.Chip;
using TimeTug.App.Flyout;
using TimeTug.App.JumpList;
using TimeTug.App.Settings;
using TimeTug.App.Theming;
using TimeTug.App.Tray;
using TimeTug.App.Tug;
using TimeTug.Engine;
using TimeTug.Platform;
using TimeTug.Platform.Auth;
using TimeTug.Platform.Broker;
using TimeTug.Platform.Chip;
using TimeTug.Platform.Clipboard;
using TimeTug.Platform.Diagnostics;
using TimeTug.Platform.Hotkey;
using TimeTug.Platform.Inference;
using TimeTug.Platform.JumpList;
using TimeTug.Platform.OsState;
using TimeTug.Platform.Settings;
using TimeTug.Platform.Startup;
using TimeTug.Platform.Telemetry;
using TimeTug.Platform.Tray;
using TimeTug.Platform.Tug;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Accounts;
using TimeTug.Presentation.Chip;
using TimeTug.Presentation.Diagnostics;
using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Flyout;
using TimeTug.Presentation.Inference;
using TimeTug.Presentation.JumpList;
using TimeTug.Presentation.Settings;
using TimeTug.Presentation.Startup;
using TimeTug.Presentation.Telemetry;
using TimeTug.Presentation.Tug;
using TimeTug.Presentation.Welcome;
using Pkg = TimeTug.Engine;

namespace TimeTug.App.Composition;

/// <summary>
/// The composition root: the generic host that owns every service, registered over the interfaces the rest of the app depends
/// on. Nothing else in the app creates a service; a self-test replaces registrations (the last one wins) to script the engine
/// host and the OS state while the real graph is still resolved.
/// </summary>
internal static class AppComposition
{
    public static IHost CreateHost(DispatcherQueue queue, IDiagnostics diagnostics, Action<IServiceCollection>? replace = null)
    {
        // No configuration files, console logging or environment variables: the app has none of them.
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true, ContentRootPath = AppContext.BaseDirectory });
        Register(builder.Services, queue, diagnostics);
        replace?.Invoke(builder.Services);
        return builder.Build();
    }

    private static void Register(IServiceCollection services, DispatcherQueue queue, IDiagnostics diagnostics)
    {
        // ---- basics ---------------------------------------------------------------------------------------------
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(diagnostics);
        services.AddSingleton<IUiDispatcher>(new DispatcherQueueDispatcher(queue));
        services.AddSingleton<ILocalizer, ResourceLoaderLocalizer>();
        services.AddSingleton<ISecondTicker>(sp => new SecondTicker(sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IMinuteTicker>(sp => new MinuteTicker(sp.GetRequiredService<TimeProvider>()));

        // ---- the engine -----------------------------------------------------------------------------------------
        services.AddSingleton<RemoteConsentGuard>();
        services.AddSingleton(sp => new AccountFormService(queue, sp.GetRequiredService<ILocalizer>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<IAccountFormService>(sp => sp.GetRequiredService<AccountFormService>());
        services.AddSingleton(sp => DefaultEngineStartup(sp.GetRequiredService<IDiagnostics>()));
        // Sign-in through the Windows account broker (phase 6): the intent is what the person chose, the parent window is what the Windows dialog opens in front of.
        services.AddSingleton<IBrokerSignInIntent, BrokerSignInIntent>();
        services.AddSingleton(sp => new BrokerParentWindow(() => sp.GetRequiredService<IWindowMessageSource>().Handle));
        services.AddSingleton<IBrokerParentWindow>(sp => sp.GetRequiredService<BrokerParentWindow>());
        // A browser sign-in that comes back brings the window the person last used forward (best effort; Windows may refuse).
        services.AddSingleton<ISignInReturnNotifier>(sp => new SignInForegroundRequester(sp.GetRequiredService<BrokerParentWindow>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<IEngineHost>(sp => WindowsEngineHost.Create(
            new SystemBrowserLauncher(), sp.GetRequiredService<IAccountFormService>(), sp.GetRequiredService<IDiagnostics>(),
            MicrosoftClientId(sp.GetRequiredService<EngineStartup>()), sp.GetRequiredService<IBrokerParentWindow>(), sp.GetRequiredService<IBrokerSignInIntent>(),
            localizer: sp.GetRequiredService<ILocalizer>(), returnNotifier: sp.GetRequiredService<ISignInReturnNotifier>(),
            // The count of requests to an external AI service today survives a restart.
            usage: Windows.Storage.ApplicationData.Current.LocalSettings.Values, consent: sp.GetRequiredService<RemoteConsentGuard>()));
        services.AddSingleton<Pkg.IEngine>(sp =>
        {
            var startup = sp.GetRequiredService<EngineStartup>();
            return EngineFactory.Create(new EngineOptions
            {
                DataDirectory = startup.DataDirectory,
                Platform = "windows",
                OAuthClients = startup.OAuthClients,
                TimeZone = SystemEventsBridge.ReadWindowsTimeZoneAsIana(),
                Testing = startup.Testing,
                TestClockStart = startup.TestClockStart,
                Host = sp.GetRequiredService<IEngineHost>(),
                Telemetry = EngineStartup.TelemetryBuildFor(startup.DataDirectory).Options(sp.GetRequiredService<ITelemetryChoicesStore>().Load()),
            });
        });
        services.AddSingleton(sp => new EngineClient(sp.GetRequiredService<Pkg.IEngine>(), sp.GetRequiredService<IDiagnostics>(), sp.GetRequiredService<ILocalizer>()));
        services.AddSingleton<IEngineClient>(sp => sp.GetRequiredService<EngineClient>());

        // ---- telemetry: the person's answers, the data on this PC and the clean exit when the session ends ---------------------
        services.AddSingleton<ITelemetryChoicesStore>(sp => LocalSettingsTelemetryChoicesStore.ForCurrentPackage(sp.GetRequiredService<IDiagnostics>()));
        // A self-test replaces the engine client with a scripted one that has no telemetry.
        services.AddSingleton(sp => new TelemetryModel(
            sp.GetRequiredService<IEngineClient>() as ITelemetryClient ?? UnavailableTelemetryClient.Instance,
            sp.GetRequiredService<ITelemetryChoicesStore>(), sp.GetRequiredService<ILocalizer>()));
        services.AddSingleton(sp => new SessionEndNoter(
            sp.GetRequiredService<IWindowMessageSource>(), sp.GetRequiredService<TelemetryModel>().NoteCleanExitAsync));

        // ---- an external AI service for duplicate meetings (the person's choice, key and consent) ----------------------------
        services.AddSingleton<IRemoteProviderClient>(sp => (IRemoteProviderClient)sp.GetRequiredService<IEngineClient>());
        services.AddSingleton<IRemoteInferencePreferences>(sp => LocalSettingsRemoteInferencePreferences.ForCurrentPackage(sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton(sp =>
        {
            var remote = sp.GetRequiredService<IEngineHost>() as IRemoteInferenceServices ?? UnavailableRemoteInference.Instance;
            return new RemoteInferenceController(
                sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IRemoteProviderClient>(), sp.GetRequiredService<IRemoteInferencePreferences>(),
                remote.RemoteKeys, remote.RemoteSends, sp.GetRequiredService<RemoteConsentGuard>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IDiagnostics>());
        });

        // ---- settings: the engine's (patches the engine persists) and the app's own presentation preferences -----------------
        services.AddSingleton<ISettingsClient>(sp => new SettingsClient(sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IPresentationSettingsStore>(sp => LocalSettingsPresentationStore.ForCurrentPackage(sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton(sp => new SettingsText(sp.GetRequiredService<ILocalizer>()));
        // The person removed the Windows account: the first-run Continue never adds it automatically again (spec A1.3).
        services.AddSingleton<IWindowsAccountDismissalStore>(sp => LocalSettingsWindowsAccountDismissalStore.ForCurrentPackage(sp.GetRequiredService<IDiagnostics>()));

        // ---- OS state -------------------------------------------------------------------------------------------
        services.AddSingleton<MessageWindow>();
        services.AddSingleton<IWindowMessageSource>(sp => sp.GetRequiredService<MessageWindow>());
        services.AddSingleton<ISessionState>(sp => new SessionState(sp.GetRequiredService<IWindowMessageSource>(), diagnostics: sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<IMonitorService>(sp => new MonitorService(sp.GetRequiredService<IWindowMessageSource>()));
        services.AddSingleton<IUiSettings>(sp => new UiSettings(sp.GetRequiredService<IWindowMessageSource>(), diagnostics: sp.GetRequiredService<IDiagnostics>()));
        // The notification state asks the toast service whether Windows lets the app show toasts; the toast service needs
        // the controller (for its buttons) and the controller needs both, so the controller is looked up only when a button is pressed.
        services.AddSingleton(sp => new ToastService(
            () => sp.GetRequiredService<TugController>(), sp.GetRequiredService<ILocalizer>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<IToastService>(sp => sp.GetRequiredService<ToastService>());
        services.AddSingleton<INotificationState>(sp => new NotificationState(
            sp.GetRequiredService<TimeProvider>(), toastsEnabled: () => sp.GetRequiredService<ToastService>().IsEnabled));
        services.AddSingleton<IUrlLauncher>(_ => new UrlLauncher());
        // The links the app chooses itself (Windows Settings, the Store, the website): not the meeting-link launcher above.
        services.AddSingleton<ISystemLauncher>(_ => new AppLinkLauncher());
        services.AddSingleton<IStartupTaskService>(_ => new StartupTaskService());
        services.AddTransient(sp => new TaskbarSettingsViewModel(
            sp.GetRequiredService<ISystemLauncher>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddTransient(sp => new LaunchAtLoginViewModel(
            sp.GetRequiredService<IStartupTaskService>(), sp.GetRequiredService<ISystemLauncher>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>()));

        // ---- the popup shortcut (nothing starts it yet: the shell calls HotkeyService.StartAsync once the engine's first state is in) ----
        services.AddSingleton<IHotkeyStore>(sp =>
        {
            IHotkeyStore store = LocalSettingsHotkeyStore.ForCurrentPackage(sp.GetRequiredService<IDiagnostics>());
#if SELFTEST
            // Development and CI builds only: dev-hotkey.txt sets a shortcut without the Settings recorder (the VM scripts and the checklist use it).
            store = new DevHotkeyStore(
                store, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimeTug", DevHotkeyStore.FileName), sp.GetRequiredService<TimeProvider>());
#endif
            return store;
        });
        services.AddSingleton(sp => new HotkeyRegistrar(sp.GetRequiredService<MessageWindow>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<IHotkeyRegistrar>(sp => sp.GetRequiredService<HotkeyRegistrar>());
        services.AddSingleton<IHotkeyControl>(sp => sp.GetRequiredService<HotkeyService>());
        services.AddSingleton(sp => new HotkeyService(
            sp.GetRequiredService<IHotkeyRegistrar>(), sp.GetRequiredService<IHotkeyStore>(), sp.GetRequiredService<ITugPresence>(),
            sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<INetworkAvailability, NetworkAvailability>();
        services.AddSingleton(sp => new SystemEventsBridge(
            sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IWindowMessageSource>(), sp.GetRequiredService<INetworkAvailability>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IDiagnostics>()));

        // ---- the tug and the app flow ---------------------------------------------------------------------------
        services.AddSingleton(sp => new TugController(
            sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<ISessionState>(), sp.GetRequiredService<INotificationState>(),
            sp.GetRequiredService<IMonitorService>(), sp.GetRequiredService<IToastService>(), sp.GetRequiredService<IUrlLauncher>(),
            sp.GetRequiredService<IDiagnostics>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ITugActions>(sp => sp.GetRequiredService<TugController>());
        services.AddSingleton(sp => new TugPresence(sp.GetRequiredService<TugController>()));
        services.AddSingleton<ITugPresence>(sp => sp.GetRequiredService<TugPresence>());
        // ---- the flyout (the shell opens it from the tray, a second launch and the shortcut; see FlyoutComposition) ------------
        services.AddSingleton<TrayIconIdSource>();
        services.AddSingleton<ITaskbarProbe>(_ => new WindowsTaskbarProbe());
        services.AddSingleton<ITrayAnchor>(sp => new TrayAnchor(
            () => sp.GetRequiredService<TrayIconIdSource>().Id, sp.GetRequiredService<ITaskbarProbe>(),
            sp.GetRequiredService<IMonitorService>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton(sp => new FlyoutViewModel(
            sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IUrlLauncher>(), sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IMinuteTicker>(), sp.GetRequiredService<ILocalizer>()));
        services.AddSingleton<IFlyoutSurfaceFactory>(sp => new FlyoutSurfaceFactory(
            sp.GetRequiredService<FlyoutViewModel>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>(),
            sp.GetRequiredService<IUiSettings>()));
        services.AddSingleton(sp => new FlyoutHost(
            sp.GetRequiredService<IFlyoutSurfaceFactory>(), sp.GetRequiredService<ITugPresence>(), sp.GetRequiredService<IUiSettings>(),
            sp.GetRequiredService<ITrayAnchor>(), sp.GetRequiredService<IMonitorService>(), sp.GetRequiredService<IUiDispatcher>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IDiagnostics>(), sp.GetRequiredService<IPresentationSettingsStore>()));
        // ---- the countdown chip (the shell starts it once the engine's first state is in; Off by default) ----------------------------
        services.AddSingleton<IPollTicker>(sp => new PollTicker(sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new ChipViewModel(
            sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IPresentationSettingsStore>(), sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IMinuteTicker>(), sp.GetRequiredService<ILocalizer>(), diagnostics: sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton(sp => new ChipWindowFactory(
            sp.GetRequiredService<IUiSettings>(), sp.GetRequiredService<IPresentationSettingsStore>(), sp.GetRequiredService<ILocalizer>(),
            sp.GetRequiredService<IUiDispatcher>()));
        services.AddSingleton<IChipWindowFactory>(sp => sp.GetRequiredService<ChipWindowFactory>());
        services.AddSingleton<IChipActions>(sp => new ChipActions(
            sp.GetRequiredService<FlyoutHost>().Toggle,
            JoinThroughFlyout(sp),
            () => sp.GetRequiredService<SettingsHost>().Show(SettingsPane.Appearance, AppearanceViewModel.Ids.Chip)));
        services.AddSingleton(sp => new ChipHost(
            sp.GetRequiredService<ChipViewModel>(), sp.GetRequiredService<IChipWindowFactory>(), sp.GetRequiredService<IChipActions>(),
            sp.GetRequiredService<ITugPresence>(), sp.GetRequiredService<INotificationState>(), sp.GetRequiredService<IPollTicker>(),
            sp.GetRequiredService<IMonitorService>(), sp.GetRequiredService<ITrayAnchor>(), sp.GetRequiredService<IPresentationSettingsStore>(),
            sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<IDiagnostics>()));
        // ---- the jump list (the taskbar button's right-click menu; the hosted service saves it at startup and on quit, see JumpListHostedService) ----
        services.AddSingleton<IJumpListPlatform>(_ => new WindowsJumpListPlatform());
        services.AddSingleton(sp => new JumpListService(
            sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IJumpListPlatform>(), sp.GetRequiredService<ILocalizer>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<IJumpActions>(sp => new JumpActions(
            () => sp.GetRequiredService<FlyoutHost>().Show(),
            JoinThroughFlyout(sp),
            () => sp.GetRequiredService<AppRuntime>().TestTugAsync(),
            () => sp.GetRequiredService<SettingsHost>().Show()));
        services.AddSingleton(sp => new JumpActionHandler(
            sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IJumpActions>(), sp.GetRequiredService<ITugPresence>(), sp.GetRequiredService<IDiagnostics>()));
        // ---- the Settings window (the tray's Settings row and the flyout's gear call SettingsHost.Show) ------------------------
        services.AddSingleton(sp => new SettingsPaneModels(
            tugRules: () => new TugRulesViewModel(
                sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<ISettingsClient>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>()),
            calendars: () => new CalendarsViewModel(
                sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<ISettingsClient>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>()),
            ai: () => new AiViewModel(
                sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<ISettingsClient>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>(),
                sp.GetRequiredService<RemoteInferenceController>()),
            accounts: () => new AccountsViewModel(
                sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>(), sp.GetRequiredService<TimeProvider>())
            {
                // The Windows account broker, when this build has one: the person's choice reaches the broker host, and a removal of the Windows account is remembered.
                BrokerIntents = sp.GetRequiredService<IBrokerSignInIntent>(),
                Dismissals = sp.GetRequiredService<IWindowsAccountDismissalStore>(),
                WindowsAccounts = sp.GetRequiredService<IEngineHost>() is BrokeredEngineHost brokered ? brokered.WindowsAccounts : null,
            },
            diagnostics: () => new DiagnosticsViewModel(
                sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<IDiagnosticsReader>(), sp.GetRequiredService<IClipboardService>(),
                sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>(), sp.GetRequiredService<TimeProvider>(),
                AppIdentity.For(BuildFlavour.Current).Label(AppVersion.Current()), AppVersion.WindowsVersion()),
            general: () => new GeneralViewModel(
                sp.GetRequiredService<LaunchAtLoginViewModel>(),
                new HotkeyRecorderViewModel(sp.GetRequiredService<IHotkeyControl>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>()),
                new AboutViewModel(
                    AppVersion.Current(), AppVersion.BuildCommit(), BuildFlavour.Current != Flavour.Store, sp.GetRequiredService<ISystemLauncher>(),
                    sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILocalizer>()),
                sp.GetRequiredService<TaskbarSettingsViewModel>()),
            appearance: () => new AppearanceViewModel(
                sp.GetRequiredService<IPresentationSettingsStore>(), sp.GetRequiredService<IUiSettings>(), sp.GetRequiredService<IUiDispatcher>(),
                sp.GetRequiredService<ILocalizer>()),
            telemetry: sp.GetRequiredService<TelemetryModel>()));
        // The person's theme, applied to the Settings and welcome windows while they are open (the flyout takes it from its host's look).
        services.AddSingleton(sp => new ThemeService(
            sp.GetRequiredService<IPresentationSettingsStore>(), sp.GetRequiredService<IUiSettings>(), sp.GetRequiredService<IUiDispatcher>()));
        services.AddSingleton<IClipboardService>(sp => new ClipboardService(sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton<IDiagnosticsReader>(_ => new DiagnosticsReader(RollingFileLog.DefaultDirectory()));
        services.AddSingleton(sp => new SettingsWindowFactory(
            sp.GetRequiredService<SettingsText>(), sp.GetRequiredService<ILocalizer>(), sp.GetRequiredService<IPresentationSettingsStore>(),
            sp.GetRequiredService<IMonitorService>(), sp.GetRequiredService<IUiSettings>(), sp.GetRequiredService<SettingsPaneModels>(),
            sp.GetRequiredService<ThemeService>(), sp.GetRequiredService<BrokerParentWindow>(), sp.GetRequiredService<AccountFormService>()));
        services.AddSingleton<ISettingsWindowFactory>(sp => sp.GetRequiredService<SettingsWindowFactory>());
        services.AddSingleton(sp => new SettingsHost(
            sp.GetRequiredService<ISettingsWindowFactory>(),
            () =>
            {
                sp.GetRequiredService<TelemetryModel>().NoteSettingsOpened();
                return new SettingsShellViewModel(
                    sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<SettingsText>(), sp.GetRequiredService<IUiSettings>(),
                    sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<TimeProvider>());
            },
            sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<IDiagnostics>()));
        services.AddSingleton(sp => new TugWindowHost(
            sp.GetRequiredService<TugController>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<IUiSettings>(),
            sp.GetRequiredService<ILocalizer>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ISecondTicker>()));
        services.AddSingleton(sp => new AppRuntime(
            sp.GetRequiredService<IEngineClient>(), sp.GetRequiredService<TugController>(), sp.GetRequiredService<ISessionState>(),
            sp.GetRequiredService<INotificationState>(), sp.GetRequiredService<IMonitorService>(), sp.GetRequiredService<ILocalizer>(),
            sp.GetRequiredService<IDiagnostics>(), sp.GetRequiredService<TimeProvider>()));
        services.AddHostedService<AppRuntimeService>();
        services.AddHostedService<JumpListHostedService>();
    }

    /// <summary>
    /// Opens a meeting's link the way the flyout's Join button does. A link that could not be opened is kept on the flyout's card so the
    /// person can copy it, so the flyout is shown then. The result is false when the link failed.
    /// </summary>
    private static Func<string, ValueTask<bool>> JoinThroughFlyout(IServiceProvider sp) => async eventId =>
    {
        var flyout = sp.GetRequiredService<FlyoutHost>();
        var flyoutModel = sp.GetRequiredService<FlyoutViewModel>();
        await flyoutModel.JoinAsync(eventId);
        var failed = flyoutModel.Rows.Any(r => r.EventId == eventId && r.HasJoinFailed);
        if (failed)
        {
            flyout.Show();
        }

        return !failed;
    };

    /// <summary>The Microsoft client id this build was given (null when none): the Windows account broker is offered only with one.</summary>
    private static string? MicrosoftClientId(EngineStartup startup) =>
        startup.OAuthClients.TryGetValue("microsoft", out var client) ? client.ClientID : null;

    private static EngineStartup DefaultEngineStartup(IDiagnostics diagnostics)
    {
        // Dev: the git-ignored file on this machine. Store and Direct: the ids the release job generated into the build (none in pull-request and
        // merge builds, so Google and Microsoft then show as not set up). A release build never looks at the file.
#if DEVFLAVOUR
        var devFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimeTug", DevOAuthFile.FileName);
#else
        var devFile = string.Empty;
#endif
        var provider = OAuthIdProviders.Create(BuildFlavour.Current, devFile, ReleaseOAuthIds.Values(), diagnostics);
        return new EngineStartup(EngineStartup.DefaultDataDirectory(), Testing: false, OAuthIdProviders.ToClients(provider));
    }
}
