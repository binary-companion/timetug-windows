using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Engine;

namespace TimeTug.Presentation.Accounts;

/// <summary>
/// The rows of the accounts box (the offered Windows account first, then every connected account), the selected row, the removal question and
/// where keyboard focus goes after a confirmed removal.
/// </summary>
internal sealed class AccountListState : ObservableObject
{
    private readonly IEngineClient _engine;
    private readonly ILocalizer _text;
    private readonly AccountCatalog _catalog;
    private readonly WindowsAccountOffer _offer;
    private readonly AccountSignInFlow _flow;
    private string? _selectedAccountId;
    private string? _removingId;
    private string? _removingBaselineError;

    public AccountListState(IEngineClient engine, ILocalizer text, AccountCatalog catalog, WindowsAccountOffer offer, AccountSignInFlow flow)
    {
        _engine = engine;
        _text = text;
        _catalog = catalog;
        _offer = offer;
        _flow = flow;
    }

    /// <summary>
    /// The rows of the accounts box: first the Windows account's row while it is offered and not connected (<see cref="ConnectedAccount.IsPending"/>), then every
    /// connected account in the engine's order. It is updated in place, so a row whose content did not change is the same object (keyboard focus and selection
    /// survive the engine's frequent publications).
    /// </summary>
    public ObservableCollection<ConnectedAccount> ListAccounts { get; } = [];

    /// <summary>The selected row's connection id; null when nothing is selected (as at first). Setting an id that is not a list row is ignored.</summary>
    public string? SelectedAccountId
    {
        get => _selectedAccountId;
        set
        {
            if (value is not null && ListAccounts.All(a => a.ConnectionId != value))
            {
                return;
            }

            SetSelected(value);
        }
    }

    /// <summary>"-" and Delete are usable: a row is selected and no sign-in runs.</summary>
    public bool CanRemoveSelected => SelectedAccountId is not null && !_flow.IsBusy;

    /// <summary>"Remove {name}" when a row is selected, "Remove account" otherwise.</summary>
    public string RemoveSelectedAutomationName => ListAccounts.FirstOrDefault(a => a.ConnectionId == SelectedAccountId) is { } row
        ? _text.Format("Accounts_RemoveAutomation", row.Name)
        : _text.GetString("Accounts_Remove");

    /// <summary>The list has no rows (the pinned row, when shown, stays above the line).</summary>
    public bool ShowListEmptyText => _flow.State is not null && ListAccounts.Count == 0;

    /// <summary>Raised on the UI thread after a confirmed removal, naming where keyboard focus goes. Nothing else raises it.</summary>
    public event EventHandler<FocusTarget>? FocusRequested;

    /// <summary>The account the person asked to remove and has not yet confirmed; null when no question is open.</summary>
    public ConnectedAccount? PendingRemoval
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(RemovalTitle));
                OnPropertyChanged(nameof(RemovalWithdrawText));
            }
        }
    }

    /// <summary>For a Microsoft account the removal question adds how to withdraw the consent Microsoft holds; null for every other account.</summary>
    public string? RemovalWithdrawText => PendingRemoval is { IsMicrosoft: true } ? _text.GetString("Accounts_WithdrawConsent") : null;

    public string RemovalTitle => _text.Format("Accounts_RemoveTitle", PendingRemoval?.Name ?? "");

    // Updates the rows in place: a row that did not change is not touched, a changed row is replaced where it stands.
    public void SyncRows(List<ConnectedAccount> desired)
    {
        var before = ListAccounts.Count;
        ReconcileListAccounts(desired);
        if (ListAccounts.Count != before)
        {
            OnPropertyChanged(nameof(ShowListEmptyText));
        }
    }

    /// <summary>Updates the rows after the accounts or the offer changed, then moves selection and focus off a row that went (<paramref name="previousIds"/>: the rows before).</summary>
    public void Reconcile(List<ConnectedAccount> desired, IReadOnlyList<string> previousIds)
    {
        ReconcileListAccounts(desired);
        ReconcileSelection(previousIds);
        OnPropertyChanged(nameof(ShowListEmptyText));
        OnPropertyChanged(nameof(RemoveSelectedAutomationName));
    }

    /// <summary>Opens the question "Remove this account?" for a listed account (not while a sign-in runs).</summary>
    public void BeginRemove(string connectionId)
    {
        if (!_flow.IsBusy && _catalog.ConnectedAccounts.FirstOrDefault(a => a.ConnectionId == connectionId) is { } account)
        {
            PendingRemoval = account;
        }
    }

    /// <summary>Starts the in-place removal of the offered Windows account's row (no question: nothing is connected).</summary>
    public void StartOfferRemoval() => _removingId = AccountsViewModel.WindowsOfferRowId;

    public void CancelRemove() => PendingRemoval = null;

    /// <summary>Closes a question whose account the engine no longer lists.</summary>
    public void ClearPendingIfGone()
    {
        if (PendingRemoval is { } pending && _catalog.ConnectedAccounts.All(a => a.ConnectionId != pending.ConnectionId))
        {
            PendingRemoval = null;
        }
    }

    /// <summary>Removes the account the question was about. The list changes when the engine says it did, not before.</summary>
    public async Task ConfirmRemoveAsync()
    {
        if (PendingRemoval is not { } pending)
        {
            return;
        }

        PendingRemoval = null;
        if (_catalog.ConnectedAccounts.Any(a => a.ConnectionId == pending.ConnectionId))
        {
            _removingId = pending.ConnectionId;
            _removingBaselineError = _flow.State?.Activity?.ErrorMessage;
            // Remembered once the engine says the account is gone (never for a refused removal).
            _offer.RememberDismissalFor(pending);
            try
            {
                await _engine.RemoveAccountAsync(pending.ConnectionId);
            }
            catch
            {
                _removingId = null;
                _offer.ForgetDismissal();
                throw;
            }
        }
    }

    // Returns true when the engine refused a removal in this publication (the row is still there and it reported an error).
    public bool DetectRefusedRemoval()
    {
        var connected = _catalog.ConnectedAccounts;
        var refused = false;
        if (_removingId is { } gone && connected.All(a => a.ConnectionId != gone) && SelectedAccountId != gone)
        {
            _removingId = null;   // the removed account was not the selected row: nothing to move
        }

        if (_removingId is { } removing && connected.Any(a => a.ConnectionId == removing) && _flow.State?.Activity?.ErrorMessage is { Length: > 0 } error && error != _removingBaselineError)
        {
            _removingId = null;   // the engine refused: the row stays, the message shows
            refused = true;
        }

        return refused;
    }

    private void ReconcileListAccounts(List<ConnectedAccount> desired)
    {
        var wanted = desired.Select(a => a.ConnectionId).ToHashSet(StringComparer.Ordinal);
        for (var i = ListAccounts.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(ListAccounts[i].ConnectionId))
            {
                ListAccounts.RemoveAt(i);
            }
        }

        for (var i = 0; i < desired.Count; i++)
        {
            if (i < ListAccounts.Count && ListAccounts[i].ConnectionId == desired[i].ConnectionId)
            {
                if (ListAccounts[i] != desired[i])
                {
                    ListAccounts[i] = desired[i];
                }

                continue;
            }

            var from = FindListAccount(desired[i].ConnectionId, i + 1);
            if (from >= 0)
            {
                ListAccounts.Move(from, i);
                if (ListAccounts[i] != desired[i])
                {
                    ListAccounts[i] = desired[i];
                }
            }
            else
            {
                ListAccounts.Insert(i, desired[i]);
            }
        }
    }

    private int FindListAccount(string connectionId, int from)
    {
        for (var i = from; i < ListAccounts.Count; i++)
        {
            if (ListAccounts[i].ConnectionId == connectionId)
            {
                return i;
            }
        }

        return -1;
    }

    // After a removal the engine confirmed (or the offered row's removal), selection and focus go to the row now in its place, else the previous one, else the "+"
    // button. A selection whose row vanished for any other reason is simply cleared: nothing the engine publishes moves focus.
    private void ReconcileSelection(IReadOnlyList<string> previousIds)
    {
        if (SelectedAccountId is not { } selected || ListAccounts.Any(a => a.ConnectionId == selected))
        {
            return;
        }

        if (selected != _removingId)
        {
            SetSelected(null);
            return;
        }

        _removingId = null;
        var index = previousIds.ToList().IndexOf(selected);
        var next = index >= 0 && index < ListAccounts.Count ? ListAccounts[index] : index > 0 && index - 1 < ListAccounts.Count ? ListAccounts[index - 1] : null;
        SetSelected(next?.ConnectionId);
        FocusRequested?.Invoke(this, next is null ? new FocusTarget(FocusKind.AddButton, null) : new FocusTarget(FocusKind.Row, next.ConnectionId));
    }

    private void SetSelected(string? id)
    {
        if (SetProperty(ref _selectedAccountId, id, nameof(SelectedAccountId)))
        {
            OnPropertyChanged(nameof(CanRemoveSelected));
            OnPropertyChanged(nameof(RemoveSelectedAutomationName));
        }
    }
}
