using CommunityToolkit.Mvvm.ComponentModel;
using TimeTug.Presentation.Abstractions;

namespace TimeTug.Presentation.Accounts;

/// <summary>
/// The Windows account as the first-run offer: what Windows lists, whether Continue can add it (spec A1.2, A2), its row while it is not
/// connected, and the remembered removal (A1.3).
/// </summary>
internal sealed class WindowsAccountOffer : ObservableObject
{
    private readonly ILocalizer _text;
    private readonly AccountCatalog _catalog;
    private readonly Action<Action> _onUi;
    private readonly Action _onListingUpdated;
    private bool _windowsAccountRequested;
    private IWindowsAccountSource? _windowsAccounts;
    private WindowsAccountListing? _listing;
    private bool _listingRequested;
    private string? _offerEmail;
    private bool _offerRemoved;
    private string? _dismissOnRemoval;

    /// <param name="onUi">Runs an action on the UI thread.</param>
    /// <param name="onListingUpdated">Called on the UI thread when Windows has answered.</param>
    public WindowsAccountOffer(ILocalizer text, AccountCatalog catalog, Action<Action> onUi, Action onListingUpdated)
    {
        _text = text;
        _catalog = catalog;
        _onUi = onUi;
        _onListingUpdated = onListingUpdated;
    }

    /// <summary>
    /// Remembers that the person removed the Windows account (spec A1.3). Without one nothing is remembered and the listing is always asked.
    /// </summary>
    public IWindowsAccountDismissalStore? Dismissals { get; set; }

    /// <summary>What Windows lists, for the first-run offer (set by the app's composition when the broker is available).</summary>
    public IWindowsAccountSource? WindowsAccounts
    {
        get => _windowsAccounts;
        set
        {
            _windowsAccounts = value;
            _windowsAccountRequested = false;
            RequestWindowsAccount();
        }
    }

    /// <summary>
    /// Windows lists a Microsoft account, it is not connected yet (or refused as a duplicate) and the person has not removed it before: the welcome window's
    /// Continue adds it (spec A1.2). False while the listing is pending, for a local-only Windows account and after a recorded removal.
    /// </summary>
    public bool WindowsAccountOffered
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The Windows account listing was asked for and has not answered yet (at most five seconds).</summary>
    public bool ListingPending => _listingRequested && _listing is null;

    /// <summary>
    /// Windows was asked from this window (the Windows account intent) and the person declined, closed the dialog, cancelled the wait, or it failed: the offered row
    /// says so. Cleared when Windows is asked again and when nothing is offered any more.
    /// </summary>
    public bool WindowsOfferDeclined
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>"-" on the Windows account's row (spec A2): the row goes at once and the removal is remembered.</summary>
    public void MarkRemoved()
    {
        _offerRemoved = true;   // gone for this session even where nothing can remember it
        Dismissals?.Dismiss();
    }

    /// <summary>The person confirmed removing this account: if it can be the Windows account, the removal is remembered once the engine says it is gone.</summary>
    public void RememberDismissalFor(ConnectedAccount account) => _dismissOnRemoval = CouldBeTheWindowsAccount(account) ? account.ConnectionId : null;

    public void ForgetDismissal() => _dismissOnRemoval = null;

    /// <summary>Asks Windows for its accounts once, as soon as there is a source and the build can add the brokered kind.</summary>
    public void RequestWindowsAccount()
    {
        if (_windowsAccounts is null || _windowsAccountRequested || !_catalog.BrokeredConfigured)
        {
            return;
        }

        _windowsAccountRequested = true;
        _ = RefreshAsync();   // sets the pending flag before its first await
    }

    /// <summary>
    /// Asks the Windows account source which accounts Windows lists (no token, no dialog) and works out whether Continue has a Windows account to add. Makes no
    /// broker call after a recorded removal. Never throws: a broker that cannot say offers nothing. A late answer changes the offer in place and moves nothing.
    /// </summary>
    public async Task RefreshAsync()
    {
        if (_windowsAccounts is not { } source || Dismissals?.IsDismissed == true)
        {
            return;
        }

        _listingRequested = true;
        OnPropertyChanged(nameof(ListingPending));
        WindowsAccountListing listing;
        try
        {
            listing = await source.GetListingAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            // Offering the account is a courtesy (and this task is not awaited): whatever goes wrong, nothing is offered.
            listing = new WindowsAccountListing(WindowsListingKind.Unavailable);
        }

        _onUi(() =>
        {
            _listing = listing;
            OnPropertyChanged(nameof(ListingPending));
            _onListingUpdated();
        });
    }

    /// <summary>Works out whether Continue has a Windows account to add (A1.2).</summary>
    public void Recompute()
    {
        var connected = _catalog.ConnectedAccounts;
        var listed = _listing is { Kind: WindowsListingKind.OneNamed or WindowsListingKind.Unnamed } && _catalog.BrokeredConfigured && Dismissals?.IsDismissed != true && !_offerRemoved;
        var email = listed && _listing is { Kind: WindowsListingKind.OneNamed, Email: { } named } ? named.Trim() : null;
        var isConnected = email is null
            ? connected.Any(a => a.KindId == BrokeredKinds.Brokered)
            : connected.Any(a => a.KindId == BrokeredKinds.Brokered && SameEmail(a.Email, email));
        var browserHoldsIt = email is not null && connected.Any(a => a.KindId == BrokeredKinds.Browser && SameEmail(a.Email, email));
        _offerEmail = email;
        WindowsAccountOffered = listed && !isConnected && !browserHoldsIt;
        if (!WindowsAccountOffered)
        {
            WindowsOfferDeclined = false;
        }
    }

    /// <summary>Remembers the removal once the engine no longer lists the account, and forgets it when the engine refused.</summary>
    public void ApplyRemovalOutcome(bool refused)
    {
        if (refused)
        {
            _dismissOnRemoval = null;
        }
        else if (_dismissOnRemoval is { } removed && _catalog.ConnectedAccounts.All(a => a.ConnectionId != removed))
        {
            _dismissOnRemoval = null;
            Dismissals?.Dismiss();
        }
    }

    // The Windows account as a row that is not connected yet: its status follows what Continue has done (ready, asking Windows, declined). Its words are decided here.
    public ConnectedAccount OfferRow(bool attemptingWindowsAccount)
    {
        var kindName = _catalog.RowKindName(BrokeredKinds.Brokered, BrokeredKinds.Brokered);
        var name = _offerEmail ?? _text.GetString("Welcome_WindowsRowName");
        string status;
        string? hint = null;
        var needsAttention = false;
        if (attemptingWindowsAccount)
        {
            status = _text.GetString("Status_connecting");
        }
        else if (WindowsOfferDeclined)
        {
            needsAttention = true;   // the warning colour comes with a mark and with words: never colour alone
            status = _text.GetString(_catalog.ConnectedAccounts.Count > 0 ? "Welcome_WindowsRowDeclinedGoesOn" : "Welcome_WindowsRowDeclined");
        }
        else
        {
            status = _text.GetString("Welcome_WindowsRowReady");
            hint = _text.GetString("Welcome_WindowsRowReadyHint");
        }

        return new ConnectedAccount(
            AccountsViewModel.WindowsOfferRowId, BrokeredKinds.Brokered, kindName, name, status, needsAttention, false, null,
            _text.Format("Accounts_RowAutomation", kindName, name, hint is null ? status : status + ". " + hint),
            string.Empty,
            string.Empty,
            _text.Format("Accounts_RemoveAutomation", name))
        {
            IsMicrosoft = true,
            IsPending = true,
            Email = _offerEmail,
            HintText = hint,
            Mark = ProviderMark.Microsoft,
            LogoAutomationName = _text.Format("Accounts_LogoAutomation", kindName),
        };
    }

    // Removing this account is remembered (A1.3): it can be the Windows account unless Windows lists none, or names a different email.
    private bool CouldBeTheWindowsAccount(ConnectedAccount account) => account.KindId == BrokeredKinds.Brokered && _listing switch
    {
        { Kind: WindowsListingKind.None } => false,
        { Kind: WindowsListingKind.OneNamed, Email: { } named } => SameEmail(account.Email, named),
        _ => true,
    };

    private static bool SameEmail(string? a, string? b) => a is not null && b is not null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
