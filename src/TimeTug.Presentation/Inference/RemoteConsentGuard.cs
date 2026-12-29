namespace TimeTug.Presentation.Inference;

/// <summary>
/// The active consent for each external AI service in this session. Consent is held in memory: granting or withdrawing it
/// immediately changes the answer for new work and cancels every request acquired under the previous grant. After a new grant,
/// one retry of work cancelled by withdrawal is refused; a later request with the same body is new work and is allowed.
/// </summary>
public sealed class RemoteConsentGuard
{
    private readonly object _sync = new();
    private readonly Dictionary<string, ProviderState> _providers = new(StringComparer.Ordinal);

    public bool IsGranted(string providerId)
    {
        lock (_sync)
        {
            return _providers.TryGetValue(providerId, out var state) && state.Granted;
        }
    }

    public void Grant(string providerId)
    {
        lock (_sync)
        {
            var state = GetOrAdd(providerId);
            if (state.Granted)
            {
                return;
            }

            state.Granted = true;
            state.Generation++;
        }
    }

    public void Withdraw(string providerId)
    {
        CancellationTokenSource? revoke = null;
        lock (_sync)
        {
            if (!_providers.TryGetValue(providerId, out var state) || !state.Granted)
            {
                return;
            }

            state.Granted = false;
            foreach (var workKey in state.ActiveWork.Keys)
            {
                state.InvalidatedWork.Add(workKey);
            }

            revoke = state.Revocation;
            state.Revocation = new CancellationTokenSource();
        }

        revoke.Cancel();
    }

    /// <summary>A lease for one request, or null when consent is off or this retry of work cancelled by withdrawal is refused.</summary>
    public RemoteConsentLease? TryAcquire(string providerId, string workKey, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var state = GetOrAdd(providerId);
            if (!state.Granted)
            {
                // Work offered while consent is off must not run on a later grant.
                state.InvalidatedWork.Add(workKey);
                return null;
            }

            if (state.InvalidatedWork.Remove(workKey))
            {
                // Refuse one retry of work cancelled by withdrawal; a later request with the same body is new work.
                return null;
            }

            state.ActiveWork[workKey] = state.ActiveWork.GetValueOrDefault(workKey) + 1;
            var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, state.Revocation.Token);
            return new RemoteConsentLease(providerId, state.Generation, linked, () => Release(state, workKey));
        }
    }

    /// <summary>True while the lease still belongs to the active grant; a later re-consent has a new generation.</summary>
    public bool IsCurrent(RemoteConsentLease lease)
    {
        lock (_sync)
        {
            return _providers.TryGetValue(lease.ProviderId, out var state)
                   && state.Granted && state.Generation == lease.Generation;
        }
    }

    private ProviderState GetOrAdd(string providerId)
    {
        if (!_providers.TryGetValue(providerId, out var state))
        {
            state = new ProviderState();
            _providers[providerId] = state;
        }

        return state;
    }

    private void Release(ProviderState state, string workKey)
    {
        lock (_sync)
        {
            if (!state.ActiveWork.TryGetValue(workKey, out var count))
            {
                return;
            }

            if (count <= 1)
            {
                state.ActiveWork.Remove(workKey);
            }
            else
            {
                state.ActiveWork[workKey] = count - 1;
            }
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
        Justification = "The guard owns the session's cancellation tokens and lives as long as the sender.")]
    private sealed class ProviderState
    {
        public bool Granted;
        public long Generation;
        public CancellationTokenSource Revocation = new();
        public Dictionary<string, int> ActiveWork = new(StringComparer.Ordinal);
        public HashSet<string> InvalidatedWork = new(StringComparer.Ordinal);
    }
}

/// <summary>One request's consent generation, cancellation token and work identity.</summary>
public sealed class RemoteConsentLease(string providerId, long generation, CancellationTokenSource linked, Action release) : IDisposable
{
    private int _disposed;

    public string ProviderId { get; } = providerId;

    public long Generation { get; } = generation;

    public CancellationToken Token => linked.Token;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        linked.Dispose();
        release();
    }
}
