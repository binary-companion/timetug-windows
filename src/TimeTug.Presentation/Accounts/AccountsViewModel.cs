using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Engine;

namespace TimeTug.Presentation.Accounts;

/// <summary>
/// The accounts half of the welcome window and the Settings window's Accounts pane: what can be connected, what is (with the engine's status in
/// words, signing in again and removing with a question first), and one sign-in at a time with its progress, cancel and failure. It only
/// mirrors the engine's state and sends commands; removing an account is the engine's (it also removes the account's stored credentials).
/// <para>
/// This is the facade the views bind to. The work lives in <see cref="AccountCatalog"/> (the "+" menu and connected rows),
/// <see cref="AccountSignInFlow"/> (one sign-in at a time, its errors and "Sign in again"), <see cref="WindowsAccountOffer"/> (the first-run
/// Windows account offer and its remembered removal) and <see cref="AccountListState"/> (the rows of the box, selection and removal).
/// </para>
/// </summary>
public sealed class AccountsViewModel : ObservableObject, IDisposable
{
    private readonly IEngineClient _engine;
    private readonly IUiDispatcher _ui;
    private readonly ILocalizer _text;
    private readonly TimeProvider _clock;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly AccountCatalog _catalog;
    private readonly WindowsAccountOffer _offer;
    private readonly AccountSignInFlow _flow;
    private readonly AccountListState _list;

    /// <summary>The search catalog's ids for the Accounts pane (an account's highlight id is the prefix plus its connection id).</summary>
    public static class Ids
    {
        public const string Accounts = "accounts";
        public const string Diagnostics = "diagnostics";
        public const string AccountPrefix = "account:";
    }

    /// <summary>
    /// The id of the list row that stands for the Windows Microsoft account while it is offered but not connected (spec A2). It is not an engine connection id;
    /// removing that row with "-" drops it without a question and records the dismissal.
    /// </summary>
    public const string WindowsOfferRowId = "windows-account:offer";

    public AccountsViewModel(IEngineClient engine, IUiDispatcher ui, ILocalizer text, TimeProvider? clock = null)
    {
        _engine = engine;
        _ui = ui;
        _text = text;
        _clock = clock ?? TimeProvider.System;
        CancelCommand = new AsyncRelayCommand(CancelAsync);
        TestTugCommand = new AsyncRelayCommand(TestTugAsync);
        RemoveSelectedCommand = new RelayCommand(RemoveSelected, () => CanRemoveSelected);
        BrowserFallbackCommand = new AsyncRelayCommand(() => ConnectAsync(BrokeredKinds.Browser));
        _catalog = new AccountCatalog(text, ConnectAsync);
        _offer = new WindowsAccountOffer(text, _catalog, _ui.RunOnUi, OnListingUpdated);
        _flow = new AccountSignInFlow(engine, text, _catalog, _offer, Refresh);
        _list = new AccountListState(engine, text, _catalog, _offer, _flow);
        foreach (var part in new ObservableObject[] { _catalog, _offer, _flow, _list })
        {
            part.PropertyChanged += OnPartChanged;
        }

        _flow.Connected += (_, _) => Connected?.Invoke(this, EventArgs.Empty);
        _list.FocusRequested += (_, target) => FocusRequested?.Invoke(this, target);
        _subscriptions.Add(engine.State.Subscribe(new ActionObserver<AppState>(state => _ui.RunOnUi(() => Apply(state)))));
        _subscriptions.Add(engine.Diagnostics.Subscribe(new ActionObserver<EngineDiagnosticInfo>(info => _ui.RunOnUi(() => _flow.Diagnosed(info)))));
    }

    /// <summary>
    /// Where the Windows dialog choice is handed to the broker host (set by the app's composition). Without one the brokered cards still add the account,
    /// and the host opens the Windows account dialog.
    /// </summary>
    public IBrokerSignInIntent? BrokerIntents
    {
        get => _flow.BrokerIntents;
        set => _flow.BrokerIntents = value;
    }

    /// <summary>
    /// Remembers that the person removed the Windows account (spec A1.3). Set by the app's composition before <see cref="WindowsAccounts"/>; without one nothing is
    /// remembered and the listing is always asked.
    /// </summary>
    public IWindowsAccountDismissalStore? Dismissals
    {
        get => _offer.Dismissals;
        set => _offer.Dismissals = value;
    }

    /// <summary>
    /// The first-run window shows the offered Windows account as the box's first row (spec A2). Settings > Accounts leaves this off: it knows the listing (so that
    /// removing the Windows account there is remembered) but never offers or adds the account by itself.
    /// </summary>
    public bool ShowWindowsOfferRow { get; init; }

    /// <summary>What Windows lists, for the first-run offer (set by the app's composition when the broker is available).</summary>
    public IWindowsAccountSource? WindowsAccounts
    {
        get => _offer.WindowsAccounts;
        set => _offer.WindowsAccounts = value;
    }

    // ---- the accounts list (shared accounts list, spec "The shared control") ---------------------------------------------------------------

    /// <summary>
    /// Windows lists a Microsoft account, it is not connected yet (or refused as a duplicate) and the person has not removed it before: the welcome window's
    /// Continue adds it (spec A1.2). False while the listing is pending, for a local-only Windows account and after a recorded removal.
    /// </summary>
    public bool WindowsAccountOffered => _offer.WindowsAccountOffered;

    /// <summary>The Windows account listing was asked for and has not answered yet (at most five seconds).</summary>
    public bool ListingPending => _offer.ListingPending;

    /// <summary>
    /// Windows was asked from this window (the Windows account intent) and the person declined, closed the dialog, cancelled the wait, or it failed: the offered row
    /// says so. Cleared when Windows is asked again and when nothing is offered any more.
    /// </summary>
    public bool WindowsOfferDeclined => _offer.WindowsOfferDeclined;

    /// <summary>
    /// The rows of the accounts box: first the Windows account's row while it is offered and not connected (<see cref="ConnectedAccount.IsPending"/>), then every
    /// connected account in the engine's order. It is updated in place, so a row whose content did not change is the same object (keyboard focus and selection
    /// survive the engine's frequent publications).
    /// </summary>
    public ObservableCollection<ConnectedAccount> ListAccounts => _list.ListAccounts;

    /// <summary>The selected row's connection id; null when nothing is selected (as at first). Setting an id that is not a list row is ignored.</summary>
    public string? SelectedAccountId
    {
        get => _list.SelectedAccountId;
        set => _list.SelectedAccountId = value;
    }

    /// <summary>A string of this view model's own resources, for the window that hosts it.</summary>
    public string Text(string key) => _text.GetString(key);

    /// <summary>"-" and Delete are usable: a row is selected and no sign-in runs.</summary>
    public bool CanRemoveSelected => _list.CanRemoveSelected;

    /// <summary>"Remove {name}" when a row is selected, "Remove account" otherwise.</summary>
    public string RemoveSelectedAutomationName => _list.RemoveSelectedAutomationName;

    /// <summary>Asks the removal question for the selected row ("-" and Delete). Does nothing with no selection.</summary>
    public IRelayCommand RemoveSelectedCommand { get; }

    /// <summary>"No accounts yet. Choose + to add one." — the line inside the empty list.</summary>
    public string ListEmptyText => _text.GetString("Accounts_ListEmpty");

    /// <summary>The list has no rows (the pinned row, when shown, stays above the line).</summary>
    public bool ShowListEmptyText => _list.ShowListEmptyText;

    /// <summary>Raised on the UI thread after a confirmed removal, naming where keyboard focus goes. Nothing else raises it.</summary>
    public event EventHandler<FocusTarget>? FocusRequested;

    /// <summary>
    /// The entries of the "+" menu: Microsoft, Google, then the rest with Other (CalDAV) last. A kind the build cannot sign in to is a disabled entry whose
    /// <see cref="ProviderItem.Hint"/> is the reason. Entries are never removed while a sign-in runs (the "+" button is disabled instead).
    /// </summary>
    public ObservableCollection<ProviderItem> MenuEntries => _catalog.MenuEntries;

    /// <summary>"+" is usable: no sign-in runs.</summary>
    public bool IsAddEnabled => !IsBusy;

    /// <summary>"Use your browser instead" is shown under the box: a Windows sign-in was closed, failed or was unavailable, and no sign-in has started since.</summary>
    public bool ShowBrowserFallbackLink => _flow.ShowBrowserFallbackLink;

    /// <summary>"Windows sign-in isn't available here" after the host answered unavailable; null otherwise.</summary>
    public string? FallbackMessage => _flow.FallbackMessage;

    /// <summary>The usual failure text ("Couldn't connect to Google. ...") after a sign-in failed; null otherwise.</summary>
    public string? SignInFailureText => _flow.SignInFailureText;

    /// <summary>The engine's own words about that failure, shown smaller beneath <see cref="SignInFailureText"/>.</summary>
    public string? SignInFailureDetail => _flow.SignInFailureDetail;

    /// <summary>Starts the browser sign-in for Microsoft ("Use your browser instead").</summary>
    public IAsyncRelayCommand BrowserFallbackCommand { get; }

    public string BrowserFallbackText => _text.GetString("Accounts_UseBrowserInstead");

    public string BrowserFallbackAutomationName => _text.GetString("Accounts_UseBrowserInsteadAutomation");

    /// <summary>Raised on the UI thread when the account being added shows up in the engine's state.</summary>
    public event EventHandler? Connected;

    /// <summary>The connected accounts as the Settings pane lists them, in the engine's order.</summary>
    public ObservableCollection<ConnectedAccount> ConnectedAccounts => _catalog.ConnectedAccounts;

    public string IntroText => _text.GetString("Accounts_Intro");

    public string SignInAgainText => _text.GetString("Accounts_SignInAgain");

    public string CancelText => _text.GetString("Accounts_Cancel");

    public string CancelAutomationName => _text.GetString("Accounts_CancelAutomation");

    /// <summary>How to stop TimeTug reading a Microsoft account's calendars, which Windows (not TimeTug) holds the consent for.</summary>
    public string WithdrawConsentText => _text.GetString("Accounts_WithdrawConsent");

    /// <summary>True while at least one Microsoft account is connected, whichever way it signs in (the pane shows <see cref="WithdrawConsentText"/>).</summary>
    public bool ShowWithdrawConsent => _catalog.ShowWithdrawConsent;

    /// <summary>The Mac's warning under the tiles; null when every kind the engine lists can be added.</summary>
    public string? UnavailableNotice => _catalog.UnavailableNotice;

    /// <summary>The engine's own error text when no provider shows it beside itself (for example a failed "Sign in again"); null otherwise.</summary>
    public string? ErrorText => _flow.ErrorText;

    /// <summary>The account the person asked to remove and has not yet confirmed; null when no question is open.</summary>
    public ConnectedAccount? PendingRemoval => _list.PendingRemoval;

    /// <summary>For a Microsoft account the removal question adds how to withdraw the consent Microsoft holds; null for every other account.</summary>
    public string? RemovalWithdrawText => _list.RemovalWithdrawText;

    public string RemovalTitle => _list.RemovalTitle;

    public string RemovalBody => _text.GetString("Accounts_RemoveBody");

    public string RemovalConfirmText => _text.GetString("Accounts_RemoveConfirm");

    public string RemovalCancelText => _text.GetString("Accounts_RemoveCancel");

    public IAsyncRelayCommand CancelCommand { get; }

    public IAsyncRelayCommand TestTugCommand { get; }

    /// <summary>True while a sign-in runs (ours, or any other account work the engine reports).</summary>
    public bool IsBusy => _flow.IsBusy;

    /// <summary>"Waiting for your browser…" or "Signing in…", empty when idle.</summary>
    public string WaitingText => _flow.WaitingText;

    public string NextMeetingText
    {
        get;
        private set => SetProperty(ref field, value);
    } = "";

    /// <summary>True once the first engine state has arrived.</summary>
    public bool HasState => _flow.State is not null;

    public Task ConnectAsync(string kindId) => _flow.ConnectAsync(kindId);

    /// <summary>
    /// "Microsoft account on this PC" (the Windows account) or "Another Microsoft account" (the account picker): arms the person's choice for the broker
    /// host, then asks the engine to add the brokered kind. The engine's command carries only the kind, so the intent travels beside it.
    /// </summary>
    public Task ConnectBrokeredAsync(BrokerIntent intent) => _flow.ConnectBrokeredAsync(intent);

    /// <summary>Stops a sign-in in progress (the browser one or the form one). Shows no error.</summary>
    public Task CancelAsync() => _flow.CancelAsync();

    /// <summary>
    /// "Sign in again": asks the engine to run its sign-in for the account. Only an account the pane shows as needing it is accepted (an expired
    /// sign-in or a build failure), and not while another sign-in runs, so a stale click sends nothing.
    /// </summary>
    public Task ReauthorizeAsync(string connectionId) => _flow.ReauthorizeAsync(connectionId);

    /// <summary>Opens the question "Remove this account?" for a listed account (not while a sign-in runs).</summary>
    public void BeginRemove(string connectionId)
    {
        if (connectionId == WindowsOfferRowId)
        {
            RemoveWindowsOffer();
        }
        else
        {
            _list.BeginRemove(connectionId);
        }
    }

    /// <summary>
    /// "-" on the Windows account's row (spec A2): nothing is connected, so there is nothing to confirm or to withdraw. The row goes at once, the removal is remembered
    /// (A1.3) and selection and focus move as after any removal. Not while a sign-in runs.
    /// </summary>
    private void RemoveWindowsOffer()
    {
        if (IsBusy || !ShowWindowsOfferRow || !_offer.WindowsAccountOffered)
        {
            return;
        }

        _offer.MarkRemoved();
        _list.StartOfferRemoval();
        RecomputeList();
    }

    public void CancelRemove() => _list.CancelRemove();

    /// <summary>Removes the account the question was about. The list changes when the engine says it did, not before.</summary>
    public Task ConfirmRemoveAsync() => _list.ConfirmRemoveAsync();

    public Task TestTugAsync() => _engine.TestTugAsync(_text.GetString("TestTugTitle"), _text.GetString("TestTugCalendar")).AsTask();

    /// <summary>Clears every provider's error (used when going back to the list).</summary>
    public void ClearErrors() => _flow.ClearErrors();

    /// <summary>
    /// Asks the Windows account source which accounts Windows lists (no token, no dialog) and works out whether Continue has a Windows account to add. Makes no
    /// broker call after a recorded removal. Never throws: a broker that cannot say offers nothing. A late answer changes the offer in place and moves nothing.
    /// </summary>
    public Task RefreshWindowsAccountAsync() => _offer.RefreshAsync();

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
    }

    // The parts name their properties as this class does, so a change of one is passed on as it is.
    private void OnPartChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsBusy))
        {
            OnPropertyChanged(nameof(IsAddEnabled));
            OnPropertyChanged(nameof(CanRemoveSelected));
        }

        if (e.PropertyName is nameof(IsBusy) or nameof(CanRemoveSelected))
        {
            RemoveSelectedCommand.NotifyCanExecuteChanged();
        }
    }

    private void OnListingUpdated()
    {
        RecomputeList();
        Refresh();
    }

    private void Apply(AppState state)
    {
        _flow.State = state;
        OnPropertyChanged(nameof(HasState));
        if (_catalog.RebuildProviders(state))
        {
            _offer.RequestWindowsAccount();
        }

        _catalog.RebuildConnected(state);
        _list.ClearPendingIfGone();
        RecomputeList();
        NextMeetingText = DescribeNextMeeting(state);
        _flow.Evaluate(state);
        Refresh();
    }

    private void Refresh()
    {
        _flow.RefreshState();
        _catalog.RefreshUnavailableNotice();
        _list.SyncRows(DesiredRows());   // the offered row's status follows the attempt
    }

    // Works out whether Continue has a Windows account to add (A1.2), shows it as the first row (A2) and keeps the list rows in step with the engine's accounts.
    private void RecomputeList()
    {
        var previousIds = _list.ListAccounts.Select(a => a.ConnectionId).ToList();
        var removalRefused = _list.DetectRefusedRemoval();
        _offer.ApplyRemovalOutcome(removalRefused);
        _offer.Recompute();
        _list.Reconcile(DesiredRows(), previousIds);
    }

    // The box's rows: the offered Windows account first (it was there before anything else), then every connected account.
    private List<ConnectedAccount> DesiredRows()
    {
        var rows = new List<ConnectedAccount>(_catalog.ConnectedAccounts.Count + 1);
        if (ShowWindowsOfferRow && _offer.WindowsAccountOffered)
        {
            rows.Add(_offer.OfferRow(_flow.IsAttemptingWindowsAccount));
        }

        rows.AddRange(_catalog.ConnectedAccounts);
        return rows;
    }

    private void RemoveSelected()
    {
        if (SelectedAccountId is { } id)
        {
            BeginRemove(id);
        }
    }

    private string DescribeNextMeeting(AppState state)
    {
        if (state.NextMeeting is not { } next)
        {
            return _text.GetString("NextNone");
        }

        var zone = _clock.LocalTimeZone;
        var start = TimeZoneInfo.ConvertTime(next.Start, zone);
        var today = TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), zone).Date;
        var time = start.ToString("t", CultureInfo.CurrentCulture);
        return start.Date == today
            ? _text.Format("NextToday", next.Title, time)
            : _text.Format("NextLater", next.Title, start.ToString("dddd", CultureInfo.CurrentCulture), time);
    }
}
