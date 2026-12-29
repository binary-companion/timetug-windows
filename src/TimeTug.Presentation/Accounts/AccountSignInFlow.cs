using CommunityToolkit.Mvvm.ComponentModel;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Engine;

namespace TimeTug.Presentation.Accounts;

/// <summary>
/// One sign-in at a time: what can be connected, its progress, cancel and failure (in the list's one failure line, with the browser fallback),
/// and "Sign in again". It only mirrors the engine's state and sends commands.
/// </summary>
internal sealed class AccountSignInFlow : ObservableObject
{
    // What the library's brokered kind says (via the engine) when the host answers "unavailable": "Sign-in failed: Windows sign-in is not available."
    private const string WindowsUnavailableEngineText = "Windows sign-in is not available";

    private readonly IEngineClient _engine;
    private readonly ILocalizer _text;
    private readonly AccountCatalog _catalog;
    private readonly WindowsAccountOffer _offer;
    private readonly Action _refresh;
    private Attempt? _attempt;
    private string? _explainedError;
    private string? _brokeredReconnect;
    private bool _brokeredReconnectSawWorking;
    private bool _windowsStopping;

    /// <param name="refresh">The view model's refresh, which calls <see cref="RefreshState"/> and brings the rows up to date.</param>
    public AccountSignInFlow(IEngineClient engine, ILocalizer text, AccountCatalog catalog, WindowsAccountOffer offer, Action refresh)
    {
        _engine = engine;
        _text = text;
        _catalog = catalog;
        _offer = offer;
        _refresh = refresh;
    }

    /// <summary>Raised on the UI thread when the account being added shows up in the engine's state.</summary>
    public event EventHandler? Connected;

    /// <summary>The engine's latest state; null before the first one.</summary>
    public AppState? State { get; set; }

    /// <summary>
    /// Where the Windows dialog choice is handed to the broker host (set by the app's composition). Without one the brokered cards still add the account,
    /// and the host opens the Windows account dialog.
    /// </summary>
    public IBrokerSignInIntent? BrokerIntents { get; set; }

    /// <summary>True while a sign-in runs (ours, or any other account work the engine reports).</summary>
    public bool IsBusy
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(WaitingText));
            }
        }
    }

    /// <summary>"Waiting for your browser…" or "Signing in…", empty when idle.</summary>
    public string WaitingText => !IsBusy
        ? ""
        : WaitingOnWindows ? _text.GetString("WaitingWindows")
        : State?.Activity?.WaitingStyle == "inApp" ? _text.GetString("WaitingInApp") : _text.GetString("WaitingBrowser");

    /// <summary>The sign-in in progress is the Windows account intent (the offered row shows it as connecting).</summary>
    public bool IsAttemptingWindowsAccount => _attempt is { Intent: BrokerIntent.WindowsAccount };

    /// <summary>"Use your browser instead" is shown under the box: a Windows sign-in was closed, failed or was unavailable, and no sign-in has started since.</summary>
    public bool ShowBrowserFallbackLink
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>"Windows sign-in isn't available here" after the host answered unavailable; null otherwise.</summary>
    public string? FallbackMessage
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The usual failure text ("Couldn't connect to Google. ...") after a sign-in failed; null otherwise.</summary>
    public string? SignInFailureText
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The engine's own words about that failure, shown smaller beneath <see cref="SignInFailureText"/>.</summary>
    public string? SignInFailureDetail
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The engine's own error text when no provider shows it beside itself (for example a failed "Sign in again"); null otherwise.</summary>
    public string? ErrorText
    {
        get;
        private set => SetProperty(ref field, value);
    }

    // The engine says "browser" for the brokered kind (its waiting style cannot know better), so the text follows the kind that was asked for.
    private bool WaitingOnWindows => _attempt?.KindId == BrokeredKinds.Brokered || _brokeredReconnect is not null || _windowsStopping;

    public Task ConnectAsync(string kindId) => kindId switch
    {
        BrokeredKinds.PickItem => ConnectBrokeredAsync(BrokerIntent.PickAccount),
        BrokeredKinds.Brokered => ConnectBrokeredAsync(BrokerIntent.WindowsAccount),
        _ => StartAsync(kindId, kindId),
    };

    /// <summary>
    /// "Microsoft account on this PC" (the Windows account) or "Another Microsoft account" (the account picker): arms the person's choice for the broker
    /// host, then asks the engine to add the brokered kind. The engine's command carries only the kind, so the intent travels beside it.
    /// </summary>
    public async Task ConnectBrokeredAsync(BrokerIntent intent)
    {
        var itemId = intent == BrokerIntent.PickAccount ? BrokeredKinds.PickItem : BrokeredKinds.Brokered;
        if (!_catalog.IsConnectable(itemId) || IsBusy)
        {
            return;
        }

        BrokerIntents?.Arm(intent);
        await StartAsync(itemId, BrokeredKinds.Brokered, intent);
    }

    private async Task StartAsync(string providerId, string kindId, BrokerIntent? intent = null)
    {
        if (!_catalog.IsConnectable(providerId) || IsBusy)
        {
            return;
        }

        ClearErrors();
        var baseline = (State?.Accounts ?? []).Select(a => a.ConnectionId).ToHashSet(StringComparer.Ordinal);
        var attempt = _attempt = new Attempt(providerId, kindId, baseline, State?.Activity?.ErrorMessage, intent);
        if (intent == BrokerIntent.WindowsAccount)
        {
            _offer.WindowsOfferDeclined = false;
        }

        _refresh();
        try
        {
            await _engine.AddAccountAsync(kindId);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Fail(attempt, null);
        }
    }

    /// <summary>Stops a sign-in in progress (the browser one or the form one). Shows no error.</summary>
    public async Task CancelAsync()
    {
        if (_attempt is null && State?.Activity?.IsWorking != true)
        {
            return;
        }

        // A Windows sign-in being cancelled is still "Waiting for Windows…" until the engine says it is done.
        _windowsStopping = _attempt?.KindId == BrokeredKinds.Brokered || _brokeredReconnect is not null;
        if (_attempt is { Intent: BrokerIntent.WindowsAccount })
        {
            _offer.WindowsOfferDeclined = true;
        }

        EndAttempt();
        _brokeredReconnect = null;
        _refresh();
        await _engine.CancelAuthorizationAsync();
    }

    /// <summary>
    /// "Sign in again": asks the engine to run its sign-in for the account. Only an account the pane shows as needing it is accepted (an expired
    /// sign-in or a build failure), and not while another sign-in runs, so a stale click sends nothing.
    /// </summary>
    public async Task ReauthorizeAsync(string connectionId)
    {
        if (IsBusy || _catalog.ConnectedAccounts.FirstOrDefault(a => a.ConnectionId == connectionId) is not { CanSignInAgain: true } account)
        {
            return;
        }

        ClearFallback();

        if (account.KindId == BrokeredKinds.Brokered)
        {
            // A picker attempt earlier must not decide this one: reconnect always opens the dialog for the account that needs the person.
            BrokerIntents?.Arm(BrokerIntent.WindowsAccount);
            _brokeredReconnect = connectionId;
            _brokeredReconnectSawWorking = false;
        }

        try
        {
            await _engine.ReconnectAccountAsync(connectionId);
        }
        catch
        {
            _brokeredReconnect = null;
            throw;
        }
    }

    /// <summary>Clears every provider's error (used when going back to the list).</summary>
    public void ClearErrors()
    {
        _explainedError = null;
        ClearFallback();
    }

    /// <summary>Follows the sign-in in progress through the engine's new state.</summary>
    public void Evaluate(AppState state)
    {
        EvaluateAttempt(state);
        EvaluateBrokeredReconnect(state);
    }

    /// <summary>Updates the busy state and the error line (part of the view model's refresh).</summary>
    public void RefreshState()
    {
        IsBusy = _attempt is not null || State?.Activity?.IsWorking == true;
        var engineError = State?.Activity?.ErrorMessage;
        var shown = engineError is null || engineError == _attempt?.BaselineError || engineError == _explainedError || engineError == SignInFailureDetail;
        ErrorText = shown ? null : engineError;
    }

    public void Diagnosed(EngineDiagnosticInfo info)
    {
        if (_attempt is { } attempt
            && info.Category == "accounts"
            && info.Level is "error" or "warning"
            && info.Message.Contains(attempt.KindId, StringComparison.OrdinalIgnoreCase))
        {
            Fail(attempt, null);
            _refresh();
        }
    }

    // "Waiting for Windows…" follows a brokered reconnect until the engine is done with it: it worked (the account no longer needs the person) or it stopped.
    private void EvaluateBrokeredReconnect(AppState state)
    {
        if (state.Activity?.IsWorking != true)
        {
            _windowsStopping = false;
        }

        if (_brokeredReconnect is not { } connectionId)
        {
            return;
        }

        if (state.Activity?.IsWorking == true)
        {
            _brokeredReconnectSawWorking = true;
        }
        else if (_brokeredReconnectSawWorking || !string.IsNullOrEmpty(state.Activity?.ErrorMessage)
            || state.Accounts.FirstOrDefault(a => a.ConnectionId == connectionId)?.Status != "authExpired")
        {
            _brokeredReconnect = null;
        }
    }

    private void EvaluateAttempt(AppState state)
    {
        if (_attempt is not { } attempt)
        {
            return;
        }

        var activity = state.Activity;
        if (activity?.IsWorking == true)
        {
            attempt.SawWorking = true;
        }

        if (state.Accounts.FirstOrDefault(a => !attempt.Baseline.Contains(a.ConnectionId)) is { } added)
        {
            if (added.Status == "failing")
            {
                Fail(attempt, null);
            }
            else
            {
                EndAttempt();
                ClearFallback();
                Connected?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        if (activity is { IsWorking: false })
        {
            if (!string.IsNullOrEmpty(activity.ErrorMessage) && (attempt.SawWorking || activity.ErrorMessage != attempt.BaselineError))
            {
                Fail(attempt, activity.ErrorMessage);
            }
            else if (attempt.SawWorking)
            {
                // The engine stopped without an account or a message: the person closed the form, the browser tab or the Windows dialog.
                EndAttempt();
                if (attempt.Intent == BrokerIntent.WindowsAccount)
                {
                    _offer.WindowsOfferDeclined = true;
                }

                if (attempt.KindId == BrokeredKinds.Brokered)
                {
                    OfferBrowserFallback();
                }
            }
        }
    }

    private void Fail(Attempt attempt, string? detail)
    {
        if (!ReferenceEquals(_attempt, attempt))
        {
            return;
        }

        EndAttempt();
        if (attempt.Intent == BrokerIntent.WindowsAccount)
        {
            _offer.WindowsOfferDeclined = true;
        }

        ExplainFailure(attempt, detail);
        _refresh();
    }

    // The list's failure line: one place under the box, not a card. "Windows sign-in isn't available here" replaces the usual text; every failed Windows sign-in
    // also offers the browser, because the person may want it and it is one press away.
    private void ExplainFailure(Attempt attempt, string? detail)
    {
        var viaWindows = attempt.KindId == BrokeredKinds.Brokered;
        if (viaWindows && detail?.Contains(WindowsUnavailableEngineText, StringComparison.OrdinalIgnoreCase) == true)
        {
            FallbackMessage = _text.GetString("Accounts_WindowsUnavailable");
            SignInFailureText = null;
            SignInFailureDetail = null;
            _explainedError = detail;   // the engine's own sentence is not repeated elsewhere
        }
        else
        {
            var name = viaWindows ? _catalog.KindName(BrokeredKinds.Browser, "Microsoft") : _catalog.MenuEntries.FirstOrDefault(p => p.Id == attempt.ProviderId)?.Name ?? _catalog.KindName(attempt.KindId, attempt.KindId);
            FallbackMessage = null;
            SignInFailureText = _text.Format("ConnectFailed", name);
            SignInFailureDetail = detail;
        }

        if (viaWindows)
        {
            OfferBrowserFallback();
        }
    }

    private void OfferBrowserFallback() => ShowBrowserFallbackLink = _catalog.IsConnectable(BrokeredKinds.Browser);

    private void ClearFallback()
    {
        ShowBrowserFallbackLink = false;
        FallbackMessage = null;
        SignInFailureText = null;
        SignInFailureDetail = null;
    }

    /// <summary>Ends the sign-in attempt in progress; a brokered one also puts the Windows account intent back, so a picker choice never outlives its attempt.</summary>
    private void EndAttempt()
    {
        var ended = _attempt;
        _attempt = null;
        if (ended?.KindId == BrokeredKinds.Brokered)
        {
            BrokerIntents?.Arm(BrokerIntent.WindowsAccount);
        }
    }

    private sealed class Attempt(string providerId, string kindId, HashSet<string> baseline, string? baselineError, BrokerIntent? intent)
    {
        /// <summary>For a brokered attempt, what the person chose: the Windows account (Continue) or the account picker ("+"); null for every other kind.</summary>
        public BrokerIntent? Intent { get; } = intent;

        /// <summary>The card the person pressed (shows the failure); for "Another Microsoft account" this is not the engine's kind.</summary>
        public string ProviderId { get; } = providerId;

        /// <summary>The engine's account kind that was added.</summary>
        public string KindId { get; } = kindId;

        public HashSet<string> Baseline { get; } = baseline;

        public string? BaselineError { get; } = baselineError;

        public bool SawWorking { get; set; }
    }
}
