using CommunityToolkit.Mvvm.ComponentModel;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Inference;

namespace TimeTug.Presentation.Settings;

/// <summary>
/// The AI pane (the Mac's <c>AIPane</c>): whether duplicates are judged by a model, which external service does it (with its consent, key,
/// model and connection test) and forgetting what was learned. Windows has no on-device model, so without a chosen service the rules
/// decide alone. A key goes in through <see cref="SaveKeyAsync"/> and is never held or shown here.
/// </summary>
public sealed class AiViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsClient _settings;
    private readonly IUiDispatcher _ui;
    private readonly ILocalizer _text;
    private readonly RemoteInferenceController _remote;
    private readonly IDisposable _subscription;
    private EngineSettingsView _view = EngineSettingsView.Defaults;
    private InferenceAvailability _inference = InferenceAvailability.Disabled;
    private string? _inferenceReason;
    private bool _disposed;

    public AiViewModel(IEngineClient engine, ISettingsClient settings, IUiDispatcher ui, ILocalizer text, RemoteInferenceController remote)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(remote);
        _settings = settings;
        _ui = ui;
        _text = text;
        _remote = remote;
        _subscription = engine.State.Subscribe(new ActionObserver<AppState>(state => OnUi(() => Apply(state))));
        _ = RefreshKeyAsync();
    }

    /// <summary>The search catalog's ids.</summary>
    public static class Ids
    {
        public const string Inference = "dedup-inference";
    }

    public string IntroText => _text.GetString("Ai_Intro");

    public string DuplicatesTitle => _text.GetString("Ai_Duplicates");

    public string BetaText => _text.GetString("Ai_Beta");

    public string BetaAutomationName => _text.GetString("Ai_BetaAutomation");

    public string UseTitle => _text.GetString("Ai_Use");

    public string KeyTitle => _text.GetString("Ai_Key");

    public string SaveKeyText => _text.GetString("Ai_SaveKey");

    public string RemoveKeyText => _text.GetString("Ai_RemoveKey");

    public string ModelTitle => _text.GetString("Ai_Model");

    public string TestText => _text.GetString("Ai_Test");

    public string ForgetText => _text.GetString("Ai_Forget");

    public bool IsOn => _view.InferenceEnabled;

    /// <summary>The picker: nothing first, then the services.</summary>
    public IReadOnlyList<string> ChoiceNames => [_text.GetString("Ai_ChoiceNone"), .. RemoteProvider.All.Select(p => p.DisplayName)];

    public int ChoiceIndex => _remote.Provider is { } provider ? RemoteProvider.All.ToList().IndexOf(provider) + 1 : 0;

    public bool HasProvider => _remote.Provider is not null;

    public string Explanation => Named("Ai_Explanation");

    public string ConsentLabel => Named("Ai_Consent");

    public bool Consented => _remote.Consented;

    public string ModelName => _remote.Model;

    public string DefaultModelName => _remote.Provider?.DefaultModel ?? string.Empty;

    public bool HasKey
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(KeyPlaceholder));
                OnPropertyChanged(nameof(CanTest));
                OnPropertyChanged(nameof(Hint));
            }
        }
    }

    public string KeyPlaceholder => _text.GetString(HasKey ? "Ai_KeySaved" : "Ai_Key");

    public bool IsTesting
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(CanTest));
            }
        }
    }

    public bool CanTest => Consented && HasKey && !IsTesting;

    /// <summary>Why the rules decide alone, or null when a service is being asked.</summary>
    public string? Hint
    {
        get
        {
            if (_remote.Provider is null)
            {
                return _text.GetString("Ai_NoChoice");
            }

            if (!Consented || !HasKey)
            {
                return _text.GetString("Ai_RulesOnly");
            }

            return _inference == InferenceAvailability.Unavailable ? _text.Format("Ai_Unavailable", _inferenceReason ?? string.Empty) : null;
        }
    }

    /// <summary>The last thing that went wrong, or what a connection test found.</summary>
    public string? Message
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => Message is not null;

    /// <summary>True while the confirmation question is open.</summary>
    public bool ConfirmForget
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public async Task SetOnAsync(bool value)
    {
        var result = await _settings.ApplyAsync(p => p with { InferenceEnabled = value }).ConfigureAwait(false);
        OnUi(() =>
        {
            Message = result.IsApplied ? null : _text.GetString("Settings_ChangeNotSaved");
            OnPropertyChanged(nameof(IsOn));
        });
    }

    public async Task ChooseAsync(int index)
    {
        var id = index > 0 && index <= RemoteProvider.All.Count ? RemoteProvider.All[index - 1].Id : null;
        if (id == _remote.Provider?.Id)
        {
            return;
        }

        var applying = _remote.ChooseAsync(id);
        OnUi(() =>
        {
            Message = null;
            HasKey = false;
            RaiseRemote();
        });
        await applying.ConfigureAwait(false);
        await RefreshKeyAsync().ConfigureAwait(false);
    }

    public Task SetConsentAsync(bool granted) => ChangeRemoteAsync(() => _remote.SetConsentAsync(granted));

    public Task SetModelAsync(string model) => model.Trim() == ModelName ? Task.CompletedTask : ChangeRemoteAsync(() => _remote.SetModelAsync(model));

    /// <summary>True when the key was stored.</summary>
    public async Task<bool> SaveKeyAsync(string key) =>
        !string.IsNullOrWhiteSpace(key) && await ChangeKeyAsync(() => _remote.SaveKeyAsync(key), "Ai_KeyNotSaved").ConfigureAwait(false);

    public Task RemoveKeyAsync() => ChangeKeyAsync(_remote.RemoveKeyAsync, "Ai_KeyNotRemoved");

    /// <summary>Uses the model as typed, then asks the service one made-up question.</summary>
    public async Task TestAsync(string model)
    {
        if (IsTesting || _remote.Provider is not { } provider)
        {
            return;
        }

        await SetModelAsync(model).ConfigureAwait(false);
        OnUi(() =>
        {
            Message = null;
            IsTesting = true;
        });
        var found = "Ai_TestFailed";
        try
        {
            found = "Ai_Result_" + await _remote.TestAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The words only: an exception's text could repeat the key.
        }
        finally
        {
            OnUi(() =>
            {
                IsTesting = false;
                if (_remote.Provider == provider)
                {
                    Message = _text.Format(found, provider.DisplayName);
                }
            });
        }
    }

    public void BeginForget() => ConfirmForget = true;

    public void CancelForget() => ConfirmForget = false;

    /// <summary>Forgets what the duplicate finder learned (<c>dedup.forget</c>), once the question was confirmed.</summary>
    public async Task ForgetLearnedCorrectionsAsync()
    {
        if (!ConfirmForget)
        {
            return;
        }

        ConfirmForget = false;
        await _settings.ForgetLearnedCorrectionsAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
    }

    private string Named(string key) => _remote.Provider is { } provider ? _text.Format(key, provider.DisplayName) : string.Empty;

    private async Task ChangeRemoteAsync(Func<Task> change)
    {
        var applying = change();
        OnUi(() =>
        {
            Message = null;
            RaiseRemote();
        });
        await applying.ConfigureAwait(false);
    }

    private async Task<bool> ChangeKeyAsync(Func<Task> change, string failed)
    {
        string? message = null;
        try
        {
            await change().ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The words only: an exception's text could repeat what was typed.
            message = _text.GetString(failed);
        }

        await RefreshKeyAsync().ConfigureAwait(false);
        OnUi(() => Message = message);
        return message is null;
    }

    /// <summary>Looks up whether a key is saved; the key itself is never read back.</summary>
    private async Task RefreshKeyAsync()
    {
        var provider = _remote.Provider;
        bool has;
        try
        {
            has = await _remote.HasKeyAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            has = false;
        }

        OnUi(() =>
        {
            if (_remote.Provider == provider)
            {
                HasKey = has;
            }
        });
    }

    private void RaiseRemote()
    {
        foreach (var name in new[]
        {
            nameof(ChoiceIndex), nameof(HasProvider), nameof(Explanation), nameof(ConsentLabel), nameof(Consented), nameof(ModelName),
            nameof(DefaultModelName), nameof(KeyPlaceholder), nameof(CanTest), nameof(Hint),
        })
        {
            OnPropertyChanged(name);
        }
    }

    private void Apply(AppState state)
    {
        if (_disposed)
        {
            return;
        }

        var before = (IsOn, _inference, _inferenceReason);
        _view = state.Settings;
        _inference = state.Inference;
        _inferenceReason = state.InferenceReason;
        if (before != (IsOn, _inference, _inferenceReason))
        {
            OnPropertyChanged(nameof(IsOn));
            OnPropertyChanged(nameof(Hint));
        }
    }

    private void OnUi(Action action)
    {
        void Run()
        {
            if (!_disposed)
            {
                action();
            }
        }

        if (_ui.HasThreadAccess)
        {
            Run();
        }
        else
        {
            _ui.Post(Run);
        }
    }
}
