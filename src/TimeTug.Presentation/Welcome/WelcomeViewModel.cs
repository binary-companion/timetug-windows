using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Accounts;
using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Settings;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.Presentation.Welcome;

public enum WelcomeStep
{
    /// <summary>"Welcome to TimeTug": pick where to connect.</summary>
    Connect,

    /// <summary>"You're connected": the calendars that were found, each with its Tug switch, with Add another, Test tug and Continue.</summary>
    Connected,

    /// <summary>"Welcome to TimeTug" with Get started. The Windows account listing runs while it is up.</summary>
    Intro,

    /// <summary>"Keep TimeTug handy": start at sign-in and the taskbar card, with Done. Nothing for either runs before this step is shown.</summary>
    Handy,

    /// <summary>"Help improve TimeTug?": whether TimeTug may share, with Done. Only for someone who was never asked.</summary>
    Sharing,
}

/// <summary>
/// The first-run window, four steps: Welcome, Connect your calendars, You're connected (choose which calendars tug), Keep TimeTug handy (start at sign-in, the taskbar).
/// Someone who was never asked whether TimeTug may share gets a fifth, Help improve TimeTug?. Every choice is saved as it is made, so closing the window at any step loses nothing. Never shown when accounts exist.
/// </summary>
public sealed class WelcomeViewModel : ObservableObject, IDisposable
{
    private readonly Action? _openAccountsPane;
    private bool _continuing;

    /// <param name="openAccountsPane">
    /// Opens the Settings window on its Accounts pane. When the app gives one, "Add another" goes there (and this window closes) instead of
    /// showing the list of places to connect again; without one, "Add another" shows that list.
    /// </param>
    /// <param name="launchAtLogin">
    /// Launch at login, for the "Start TimeTug when I sign in" checkbox on the last step. Without one the step has no checkbox.
    /// </param>
    /// <param name="taskbar">
    /// Opens the Taskbar page of Windows Settings, for the "Show TimeTug in the taskbar" button on the last step. Without one the step keeps its
    /// instructions and the animated guide but has no button.
    /// </param>
    /// <param name="calendars">
    /// The Calendars pane's model (built with <c>showAccountProblems</c>), for the list on the "You're connected" step; the window owns it and disposes it.
    /// Without one that step lists no calendars.
    /// </param>
    /// <param name="telemetry">The sharing choices. Without them, or when the person answered before, the window ends with "Keep TimeTug handy".</param>
    public WelcomeViewModel(
        IEngineClient engine, IUiDispatcher ui, ILocalizer text, TimeProvider? clock = null, Action? openAccountsPane = null,
        LaunchAtLoginViewModel? launchAtLogin = null, TaskbarSettingsViewModel? taskbar = null, CalendarsViewModel? calendars = null, TelemetryModel? telemetry = null)
    {
        _openAccountsPane = openAccountsPane;
        LaunchAtLogin = launchAtLogin;
        Taskbar = taskbar;
        Calendars = calendars;
        Sharing = telemetry is { NeedsAnswer: true } ? new SharingQuestion(telemetry) : null;
        Accounts = new AccountsViewModel(engine, ui, text, clock) { ShowWindowsOfferRow = true };
        Accounts.Connected += (_, _) => OnAccountConnected();
        Accounts.PropertyChanged += OnAccountsChanged;
        Accounts.ListAccounts.CollectionChanged += (_, _) => RefreshContinue();
        GetStartedCommand = new RelayCommand(GetStarted, () => Step == WelcomeStep.Intro);
        ContinueCommand = new AsyncRelayCommand(ContinueAsync, () => CanContinue);
        AddAnotherCommand = new RelayCommand(AddAnother);
        ConnectedContinueCommand = new RelayCommand(ConnectedContinue, () => Step == WelcomeStep.Connected);
        DoneCommand = new RelayCommand(FinishStep);
        SkipCommand = new AsyncRelayCommand(SkipAsync);
    }

    /// <summary>Raised when the window should close (Done or Skip for now).</summary>
    public event EventHandler? CloseRequested;

    public AccountsViewModel Accounts { get; }

    /// <summary>The calendars found, each with its Tug switch, on the "You're connected" step (the Settings pane's list); null when the app gives none.</summary>
    public CalendarsViewModel? Calendars { get; }

    /// <summary>Launch at login, shown as a checkbox on the last step; null when the app gives none.</summary>
    public LaunchAtLoginViewModel? LaunchAtLogin { get; }

    /// <summary>"Show TimeTug in the taskbar" on the last step; null when the app gives none.</summary>
    public TaskbarSettingsViewModel? Taskbar { get; }

    /// <summary>The sharing question of the last step; null when it is not asked.</summary>
    public SharingQuestion? Sharing { get; }

    /// <summary>The button is on screen: the app gave a model for it.</summary>
    public bool ShowTaskbarButton => Taskbar is not null;

    /// <summary>The checkbox is on screen: the last step, with a launch-at-login model.</summary>
    public bool ShowLaunchAtLogin => LaunchAtLogin is not null && IsHandyStep;

    /// <summary>The person ticked or unticked the checkbox. A tick asks Windows to enable the startup task; the checkbox then shows what Windows says.</summary>
    public Task SetLaunchAtLoginAsync(bool on) => LaunchAtLogin?.SetAsync(on) ?? Task.CompletedTask;

    public WelcomeStep Step
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(IsConnectStep));
                OnPropertyChanged(nameof(IsConnectedStep));
                OnPropertyChanged(nameof(IsIntroStep));
                OnPropertyChanged(nameof(IsHandyStep));
                OnPropertyChanged(nameof(IsSharingStep));
                OnPropertyChanged(nameof(ShowDone));
                OnPropertyChanged(nameof(DoneText));
                GetStartedCommand.NotifyCanExecuteChanged();
                ConnectedContinueCommand.NotifyCanExecuteChanged();
                RefreshContinue();
                OnPropertyChanged(nameof(ShowLaunchAtLogin));
                if (value == WelcomeStep.Handy && LaunchAtLogin is { } launch)
                {
                    // What Windows has right now, which is "off" on a first run: the checkbox is read here (not before this step is shown), not assumed.
                    _ = launch.RefreshAsync();
                }
            }
        }
    } = WelcomeStep.Intro;

    public bool IsConnectStep => Step == WelcomeStep.Connect;

    public bool IsConnectedStep => Step == WelcomeStep.Connected;

    public bool IsIntroStep => Step == WelcomeStep.Intro;

    public bool IsHandyStep => Step == WelcomeStep.Handy;

    public bool IsSharingStep => Step == WelcomeStep.Sharing;

    /// <summary>The button of the last two steps is on screen.</summary>
    public bool ShowDone => IsHandyStep || IsSharingStep;

    /// <summary>"Done", or "Continue" while the sharing question is still to come.</summary>
    public string DoneText => Accounts.Text(IsHandyStep && Sharing is not null ? "Welcome_ConnectedContinue" : "Welcome_Done");

    public string GetStartedText => Accounts.Text("Welcome_GetStarted");

    public string ContinueText => Accounts.Text("Welcome_Continue");

    /// <summary>The button on the "You're connected" step; it only moves on, so it does not say Windows will ask for anything.</summary>
    public string ConnectedContinueText => Accounts.Text("Welcome_ConnectedContinue");

    /// <summary>The line under "You're connected": what the switches below it do (the words the Settings pane uses).</summary>
    public string CalendarsIntroText => Accounts.Text("Calendars_Intro");

    /// <summary>"No calendars found yet" on the "You're connected" step while the engine lists none.</summary>
    public string CalendarsEmptyText => Accounts.Text("Welcome_CalendarsEmpty");

    /// <summary>"Get started": from the intro to the connect step.</summary>
    public IRelayCommand GetStartedCommand { get; }

    /// <summary>
    /// "Continue" on the connect step. When Windows lists a Microsoft account that is not connected and was not removed before (<see cref="AccountsViewModel.WindowsAccountOffered"/>)
    /// its row is already in the box; Continue connects it as an ordinary account: Windows' own consent dialog is the first and only request to Windows. Success goes to the connected step; declining,
    /// closing or failing the dialog stays here, and a second Continue with an account in the list goes on without asking again. With nothing offered it goes on and
    /// asks Windows for nothing.
    /// </summary>
    public IAsyncRelayCommand ContinueCommand { get; }

    /// <summary>
    /// Continue can be pressed: no sign-in runs, the Windows listing has answered, and an account is connected or the Windows account is offered (its row is in the
    /// box). False while the listing is pending, with nothing offered and nothing connected, and outside the connect step.
    /// </summary>
    public bool CanContinue => Step == WelcomeStep.Connect && !Accounts.IsBusy
        && !Accounts.ListingPending && (Accounts.WindowsAccountOffered || Accounts.ConnectedAccounts.Count > 0);

    public IRelayCommand AddAnotherCommand { get; }

    /// <summary>"Continue" on the "You're connected" step: on to "Keep TimeTug handy". The calendar choices are saved already.</summary>
    public IRelayCommand ConnectedContinueCommand { get; }

    /// <summary>The button of the last two steps: on to the sharing question, or keeps its answer and closes.</summary>
    public IRelayCommand DoneCommand { get; }

    public IAsyncRelayCommand SkipCommand { get; }

    /// <summary>True only when the engine's first state has no accounts. The window never appears for an existing install.</summary>
    public static bool ShouldShowAtStartup(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Accounts.Count == 0;
    }

    public Task ConnectAsync(string kindId) => Accounts.ConnectAsync(kindId);

    private void GetStarted()
    {
        if (Step == WelcomeStep.Intro)
        {
            Step = WelcomeStep.Connect;
        }
    }

    private async Task ContinueAsync()
    {
        if (!CanContinue)
        {
            return;
        }

        // With the Windows account's row still in the box, Continue asks Windows; after it was declined, closed or failed it asks again while nothing else is connected,
        // and goes on without it once another account is (the row says so).
        if (Accounts.WindowsAccountOffered && !(Accounts.WindowsOfferDeclined && Accounts.ConnectedAccounts.Count > 0))
        {
            _continuing = true;
            await Accounts.ConnectBrokeredAsync(BrokerIntent.WindowsAccount);
            if (!Accounts.IsBusy)
            {
                _continuing = false;   // nothing started, or it already ended without an account: the row carries the status
            }

            return;
        }

        Step = WelcomeStep.Connected;
    }

    private void OnAccountConnected()
    {
        // An account added with "+" never moves the window on; only Continue does.
        if (_continuing)
        {
            _continuing = false;
            Step = WelcomeStep.Connected;
        }
    }

    private void OnAccountsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountsViewModel.IsBusy))
        {
            if (_continuing && !Accounts.IsBusy)
            {
                _continuing = false;   // the Windows dialog was declined, closed or failed: stay on this step
            }

            RefreshContinue();
        }
        else if (e.PropertyName is nameof(AccountsViewModel.WindowsAccountOffered) or nameof(AccountsViewModel.ListingPending))
        {
            RefreshContinue();
        }
    }

    private void RefreshContinue()
    {
        OnPropertyChanged(nameof(CanContinue));
        ContinueCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Back to the list of places to connect, or to the Settings window's Accounts pane when the app provides one.</summary>
    public Task AddAnotherAsync()
    {
        AddAnother();
        return Task.CompletedTask;
    }

    public Task TestTugAsync() => Accounts.TestTugAsync();

    public void Done() => CloseRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The person closed the window with its own button. On the sharing step that means no; before it the question stays open.</summary>
    public void OnClosedByPerson()
    {
        if (IsSharingStep)
        {
            Sharing?.Decline();
        }
    }

    private void FinishStep()
    {
        if (IsHandyStep && Sharing is not null)
        {
            Step = WelcomeStep.Sharing;
            return;
        }

        if (IsSharingStep)
        {
            Sharing?.Confirm();
        }

        Done();
    }

    private void ConnectedContinue()
    {
        if (Step == WelcomeStep.Connected)
        {
            Step = WelcomeStep.Handy;
        }
    }

    public async Task SkipAsync()
    {
        await Accounts.CancelAsync();
        Done();
    }

    public void Dispose()
    {
        Calendars?.Dispose();
        Accounts.Dispose();
    }

    private void AddAnother()
    {
        if (_openAccountsPane is { } open)
        {
            open();
            Done();
            return;
        }

        Accounts.ClearErrors();
        Step = WelcomeStep.Connect;
    }
}
