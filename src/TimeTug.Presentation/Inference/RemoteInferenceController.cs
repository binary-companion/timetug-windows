using System.Globalization;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Engine;

namespace TimeTug.Presentation.Inference;

/// <summary>
/// Keeps the engine in step with the person's choice of external AI service (the Mac's <c>RemoteInferenceRuntime</c>): a provider is
/// registered and consented only while consent for it is on, withdrawing consent or choosing another removes it at once, and it is
/// selected only while the duplicate finder is on. Nothing is sent to the engine before its first state.
/// </summary>
public sealed class RemoteInferenceController : IDisposable
{
    /// <summary>A little longer than the engine's own deadline for a test.</summary>
    public static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(35);

    private readonly IEngineClient _engine;
    private readonly IRemoteProviderClient _providers;
    private readonly IRemoteInferencePreferences _preferences;
    private readonly IRemoteKeyStore _keys;
    private readonly IRemoteSendLog _log;
    private readonly TimeProvider _time;
    private readonly IDiagnostics? _diagnostics;
    private readonly RemoteConsentGuard _consent;
    private readonly HashSet<string> _staleConsent = new(StringComparer.Ordinal);
    private readonly object _consentSync = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IDisposable _subscription;
    private (RemoteProvider Provider, string Model)? _registered;
    private volatile bool _started;
    private volatile bool _enabled;
    private bool _consented;
    private bool _selected;
    private int _tests;
    private int _disposed;

    public RemoteInferenceController(IEngineClient engine, IRemoteProviderClient providers, IRemoteInferencePreferences preferences,
                                     IRemoteKeyStore keys, IRemoteSendLog log, TimeProvider? time = null, IDiagnostics? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(log);
        _engine = engine;
        _providers = providers;
        _preferences = preferences;
        _keys = keys;
        _log = log;
        _time = time ?? TimeProvider.System;
        _diagnostics = diagnostics;
        _consent = (log as IRemoteConsentSource)?.Consent ?? new RemoteConsentGuard();
        if (preferences is IRemoteConsentStore store)
        {
            foreach (var provider in RemoteProvider.All)
            {
                switch (store.TakeConsent(provider.Id))
                {
                    case RemoteConsentTake.Granted:
                        _consent.Grant(provider.Id);
                        break;
                    case RemoteConsentTake.Failed:
                        _staleConsent.Add(provider.Id);
                        _diagnostics?.Record("warning", "inference", "a remembered consent could not be cleared");
                        break;
                }
            }
        }
        else
        {
            foreach (var provider in RemoteProvider.All)
            {
                if (preferences.IsConsented(provider.Id))
                {
                    _consent.Grant(provider.Id);
                }
            }
        }

        _subscription = engine.State.Subscribe(new ActionObserver<AppState>(OnState));
    }

    /// <summary>The chosen provider, or null.</summary>
    public RemoteProvider? Provider => RemoteProvider.Find(_preferences.Choice);

    public bool Consented => Provider is { } provider && _consent.IsGranted(provider.Id);

    /// <summary>The model the chosen provider is asked for; empty without a provider.</summary>
    public string Model => Provider is { } provider ? ModelOf(provider) : string.Empty;

    public Task ChooseAsync(string? providerId)
    {
        var next = RemoteProvider.Find(providerId);
        var previous = Provider;
        _preferences.Choice = next?.Id;
        if (previous is { } old && old.Id != next?.Id)
        {
            lock (_consentSync)
            {
                _consent.Withdraw(old.Id);
            }

            if (_preferences is not IRemoteConsentStore)
            {
                _preferences.SetConsent(old.Id, false);
            }
        }

        return ApplyAsync();
    }

    public Task SetConsentAsync(bool granted)
    {
        if (Provider is not { } provider)
        {
            return Task.CompletedTask;
        }

        lock (_consentSync)
        {
            if (granted)
            {
                _consent.Grant(provider.Id);
                if (_preferences is not IRemoteConsentStore)
                {
                    _preferences.SetConsent(provider.Id, true);
                }
            }
            else
            {
                _consent.Withdraw(provider.Id);
                if (_preferences is IRemoteConsentStore store)
                {
                    _ = store.ForgetConsent(provider.Id);
                }
                else
                {
                    _preferences.SetConsent(provider.Id, false);
                }
            }
        }

        return ApplyAsync();
    }

    public Task SetModelAsync(string model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (Provider is not { } provider)
        {
            return Task.CompletedTask;
        }

        _preferences.SetModel(provider.Id, model.Trim());
        return ApplyAsync();
    }

    public async Task<bool> HasKeyAsync() => Provider is { } provider && await _keys.HasKeyAsync(provider.Id).ConfigureAwait(false);

    public async Task SaveKeyAsync(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (Provider is { } provider && key.Trim() is { Length: > 0 } trimmed)
        {
            await _keys.SaveAsync(provider.Id, trimmed).ConfigureAwait(false);
        }
    }

    public async Task RemoveKeyAsync()
    {
        if (Provider is { } provider)
        {
            await _keys.RemoveAsync(provider.Id).ConfigureAwait(false);
        }
    }

    /// <summary>Sends made-up events, never calendar data, to the consented provider.</summary>
    public async Task<RemoteTestResult> TestAsync()
    {
        if (_registered is not var (provider, _) || provider != Provider || !_consent.IsGranted(provider.Id))
        {
            return RemoteTestResult.NotConsented;
        }

        if (!await _keys.HasKeyAsync(provider.Id).ConfigureAwait(false))
        {
            return RemoteTestResult.NoKey;
        }

        var commandId = "inference-test-" + Interlocked.Increment(ref _tests).ToString(CultureInfo.InvariantCulture);
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var answered = _providers.ProviderTests.Subscribe(new ActionObserver<ProviderTestResult>(result =>
        {
            if (result.ProviderId == provider.Id)
            {
                answer.TrySetResult(result.Outcome);
            }
        }));
        using var refused = _engine.Diagnostics.Subscribe(new ActionObserver<EngineDiagnosticInfo>(info =>
        {
            if (info.CommandId == commandId)
            {
                answer.TrySetResult(null);
            }
        }));
        await _providers.TestProviderAsync(provider.Id, commandId).ConfigureAwait(false);
        string? outcome;
        try
        {
            outcome = await answer.Task.WaitAsync(TestTimeout, _time).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            outcome = null;
        }

        return outcome == "succeeded" ? RemoteTestResult.Succeeded : Explain(outcome, _log.LastIssue(provider.Id));
    }

    /// <summary>Writes only the consent that is still active; withdrawal and this final save are serialized.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            if (_preferences is IRemoteConsentStore store)
            {
                lock (_consentSync)
                {
                    foreach (var provider in RemoteProvider.All)
                    {
                        if (_consent.IsGranted(provider.Id))
                        {
                            if (!store.RememberConsent(provider.Id))
                            {
                                _diagnostics?.Record("warning", "inference", "a consent could not be stored");
                            }
                        }
                        else if (_staleConsent.Contains(provider.Id))
                        {
                            _ = store.ForgetConsent(provider.Id);
                        }
                    }
                }
            }
        }
        finally
        {
            _subscription.Dispose();
        }
    }

    private static RemoteTestResult Explain(string? outcome, RemoteSendIssue? issue) => issue switch
    {
        RemoteSendIssue.NoKey => RemoteTestResult.NoKey,
        RemoteSendIssue.BadKey => RemoteTestResult.BadKey,
        RemoteSendIssue.RateLimited => RemoteTestResult.RateLimited,
        RemoteSendIssue.DailyLimit => RemoteTestResult.DailyLimit,
        RemoteSendIssue.Offline => RemoteTestResult.Offline,
        RemoteSendIssue.TimedOut => RemoteTestResult.TimedOut,
        RemoteSendIssue.ServerError => RemoteTestResult.ProviderError,
        _ => outcome switch
        {
            "badReply" => RemoteTestResult.BadReply,
            "timedOut" => RemoteTestResult.TimedOut,
            "unreachable" => RemoteTestResult.Offline,
            "notAllowed" => RemoteTestResult.NotConsented,
            _ => RemoteTestResult.ProviderError,
        },
    };

    private string ModelOf(RemoteProvider provider) =>
        _preferences.Model(provider.Id)?.Trim() is { Length: > 0 } model ? model : provider.DefaultModel;

    /// <summary>The provider and model the person wants the engine to have now, or null.</summary>
    private (RemoteProvider Provider, string Model)? Wanted() =>
        Provider is { } provider && _consent.IsGranted(provider.Id) ? (provider, ModelOf(provider)) : null;

    private void OnState(AppState state)
    {
        var enabled = state.Settings.InferenceEnabled;
        if (_started && enabled == _enabled)
        {
            return;
        }

        _enabled = enabled;
        _started = true;
        _ = ApplyAsync();
    }

    private async Task ApplyAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_started)
            {
                return;
            }

            // What the engine has changes only after it took the command, so a command that fails is sent again next time. After
            // each wait the person's choice is read again: a later apply is already queued behind this one for whatever it is now.
            var wanted = Wanted();
            if (_registered is var (old, _) && _registered != wanted)
            {
                // Consent goes first: that alone stops anything being sent, whatever the removal does.
                await _providers.SetProviderConsentAsync(old.Id, false).ConfigureAwait(false);
                _consented = false;
                await _providers.RemoveProviderAsync(old.Id).ConfigureAwait(false);
                _registered = null;
                _selected = false;
            }

            if (wanted is var (next, model) && Wanted() == wanted)
            {
                if (_registered is null)
                {
                    await _providers.RegisterProviderAsync(next.Id, next.Protocol, next.Endpoint, model).ConfigureAwait(false);
                    _registered = wanted;
                }

                if (!_consented && Wanted() == wanted)
                {
                    await _providers.SetProviderConsentAsync(next.Id, true).ConfigureAwait(false);
                    _consented = true;
                }
            }

            if (_enabled && _consented && !_selected && _registered is var (current, currentModel) && _registered == Wanted())
            {
                await _providers.SelectProviderAsync(current.Id, currentModel).ConfigureAwait(false);
                _selected = true;
            }
            else if (!_enabled && _selected)
            {
                await _providers.SelectProviderAsync(null, null).ConfigureAwait(false);
                _selected = false;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The engine stays with its rules. The type only: a message could name what was sent.
            _diagnostics?.Record("warning", "inference", $"the external provider was not applied ({e.GetType().Name})");
        }
        finally
        {
            _gate.Release();
        }
    }
}
