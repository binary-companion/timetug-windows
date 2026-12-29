using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Engine;

namespace TimeTug.Presentation.Accounts;

/// <summary>What can be connected (the "+" menu) and the connected rows the Accounts pane and the accounts box show.</summary>
internal sealed class AccountCatalog : ObservableObject
{
    private readonly ILocalizer _text;
    private readonly Func<string, Task> _connect;
    private HashSet<string> _connectable = [];
    private string _kindSignature = string.Empty;

    public AccountCatalog(ILocalizer text, Func<string, Task> connect)
    {
        _text = text;
        _connect = connect;
    }

    public ObservableCollection<ProviderItem> MenuEntries { get; } = [];

    public ObservableCollection<ConnectedAccount> ConnectedAccounts { get; } = [];

    /// <summary>True while at least one Microsoft account is connected, whichever way it signs in (the pane shows the withdraw-consent text).</summary>
    public bool ShowWithdrawConsent => ConnectedAccounts.Any(a => a.IsMicrosoft);

    /// <summary>The Mac's warning under the tiles; null when every kind the engine lists can be added.</summary>
    public string? UnavailableNotice
    {
        get;
        private set => SetProperty(ref field, value);
    }

    // The same question the account menu asks: Continue can add the Windows account only where "+" could.
    public bool BrokeredConfigured => _connectable.Contains(BrokeredKinds.Brokered);

    public bool IsConnectable(string id) => _connectable.Contains(id);

    // What can be connected, and the "+" menu built from it. Rebuilt only when a kind appears, goes or changes whether the build can sign in to it.
    // Returns true when the connectable kinds changed.
    public bool RebuildProviders(AppState state)
    {
        var kinds = state.AvailableKinds.Where(k => k.Authorization != "system").ToList();
        var signature = string.Join('\n', kinds.Select(k => $"{k.Id}|{k.IsConfigured}|{k.Authorization}"));
        if (signature == _kindSignature)
        {
            return false;
        }

        _kindSignature = signature;
        var brokered = kinds.FirstOrDefault(k => k.Id == BrokeredKinds.Brokered);
        _connectable = kinds.Where(k => k.IsConfigured).Select(k => k.Id).ToHashSet(StringComparer.Ordinal);
        if (brokered is { IsConfigured: true })
        {
            _connectable.Add(BrokeredKinds.PickItem);
        }

        RebuildMenu(kinds, brokered);
        return true;
    }

    // The connected accounts as the Settings pane lists them, in the engine's order. The engine publishes often; the list (and whoever shows it)
    // only changes when an account's row does.
    public void RebuildConnected(AppState state)
    {
        var rows = new List<ConnectedAccount>();
        foreach (var account in state.Accounts)
        {
            var kindName = RowKindName(account.KindId, state.AvailableKinds.FirstOrDefault(k => k.Id == account.KindId)?.DisplayName ?? account.KindId);
            var needsAttention = account.BuildFailure || account.Status == "authExpired";
            var statusText = account.BuildFailure ? _text.GetString("Status_buildFailure")
                : !account.StatusKnown ? _text.GetString("Status_connecting")
                : account.Status == "ok" ? _text.GetString("Status_ok")
                : _text.TryGetString("Status_" + account.Status) ?? _text.GetString("Status_failing");
            var notice = account.UnreadableRecurrences switch
            {
                <= 0 => null,
                1 => _text.GetString("Accounts_NoticeOne"),
                var n => _text.Format("Accounts_NoticeMany", n),
            };
            rows.Add(new ConnectedAccount(
                account.ConnectionId, account.KindId, kindName, account.DisplayName, statusText, needsAttention, needsAttention, notice,
                _text.Format("Accounts_RowAutomation", kindName, account.DisplayName, statusText),
                _text.Format("Accounts_SignInAgainAutomation", account.DisplayName),
                _text.Format("Accounts_ActionsAutomation", account.DisplayName),
                _text.Format("Accounts_RemoveAutomation", account.DisplayName))
            {
                IsMicrosoft = account.KindId is BrokeredKinds.Brokered or BrokeredKinds.Browser,
                Email = account.DisplayName.Contains('@', StringComparison.Ordinal) ? account.DisplayName.Trim() : null,
                SignInText = _text.GetString("Accounts_SignInAgain"),
                Mark = ProviderMarks.Of(account.KindId),
                LogoAutomationName = ProviderMarks.Of(account.KindId) == ProviderMark.None ? "" : _text.Format("Accounts_LogoAutomation", kindName),
            });
        }

        if (!rows.SequenceEqual(ConnectedAccounts))
        {
            ConnectedAccounts.Clear();
            foreach (var row in rows)
            {
                ConnectedAccounts.Add(row);
            }

            OnPropertyChanged(nameof(ConnectedAccounts));
        }

        OnPropertyChanged(nameof(ShowWithdrawConsent));
    }

    public void RefreshUnavailableNotice() =>
        UnavailableNotice = MenuEntries.Any(p => !p.IsConfigured) ? _text.GetString("Accounts_UnavailableNotice") : null;

    public string KindName(string id, string fallback) => _text.TryGetString("Provider_" + id) ?? fallback;

    // A connected row names the provider ("Microsoft") however it signs in: the brokered kind is not called "Microsoft account on this PC" there.
    public string RowKindName(string id, string fallback) => id == BrokeredKinds.Brokered ? KindName(BrokeredKinds.Browser, "Microsoft") : KindName(id, fallback);

    // ---- the "+" menu -----------------------------------------------------------------------------------------------------------------

    private void RebuildMenu(IReadOnlyList<AccountKindInfo> kinds, AccountKindInfo? brokered)
    {
        var entries = new List<ProviderItem>();
        var browser = kinds.FirstOrDefault(k => k.Id == BrokeredKinds.Browser);
        var microsoftName = KindName(BrokeredKinds.Browser, "Microsoft");
        if (brokered is { IsConfigured: true })
        {
            // Windows with a working broker: the account picker, no second line.
            entries.Add(MenuEntry(BrokeredKinds.PickItem, microsoftName, configured: true, opensBrowser: false, hint: "", BrokerIntent.PickAccount));
        }
        else if (browser is not null)
        {
            // No usable broker: the browser sign-in, saying so when the build is a Windows one (it lists the brokered kind) and the route is set up.
            var hint = !browser.IsConfigured ? _text.Format("ProviderUnavailable", microsoftName)
                : brokered is not null ? _text.GetString("Accounts_UseBrowserInstead")
                : _text.GetString("ProviderOpensBrowser");
            entries.Add(MenuEntry(BrokeredKinds.Browser, microsoftName, browser.IsConfigured, opensBrowser: true, hint, null));
        }
        else if (brokered is not null)
        {
            entries.Add(MenuEntry(BrokeredKinds.Browser, microsoftName, configured: false, opensBrowser: false, _text.Format("ProviderUnavailable", microsoftName), null));
        }

        var others = kinds.Where(k => k.Id is not (BrokeredKinds.Brokered or BrokeredKinds.Browser)).ToList();
        foreach (var kind in others.Where(k => k.Id == "google").Concat(others.Where(k => k.Id is not ("google" or "caldav"))).Concat(others.Where(k => k.Id == "caldav")))
        {
            var name = KindName(kind.Id, kind.DisplayName);
            var hint = kind.IsConfigured ? "" : _text.Format("ProviderUnavailable", name);
            entries.Add(MenuEntry(kind.Id, name, kind.IsConfigured, kind.Authorization == "oauth", hint, null));
        }

        MenuEntries.Clear();
        foreach (var entry in entries)
        {
            MenuEntries.Add(entry);
        }
    }

    private ProviderItem MenuEntry(string id, string name, bool configured, bool opensBrowser, string hint, BrokerIntent? intent)
    {
        var automation = configured ? _text.Format("ConnectProviderAutomation", name) : _text.Format("Accounts_UnavailableAutomation", name);
        return new ProviderItem(id, name, configured, opensBrowser, hint, automation, intent)
        {
            IsEnabled = configured,
            ConnectCommand = new AsyncRelayCommand(() => _connect(id)),
        };
    }
}
