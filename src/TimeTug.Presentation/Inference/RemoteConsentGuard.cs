using System.Collections.Concurrent;

namespace TimeTug.Presentation.Inference;

/// <summary>
/// The active consent for each external AI service in this session. Consent is held in memory: granting or withdrawing it
/// immediately changes the answer for new work and cancels every request acquired under the previous grant. Work cancelled
/// by withdrawal stays invalidated, so a later grant cannot revive it.
/// </summary>
public sealed class RemoteConsentGuard
{
    private readonly ConcurrentDictionary<string, ProviderState> _providers = new(StringComparer.Ordinal);

    public bool IsGranted(string providerId) =>
        _providers.TryGetValue(providerId, out var state) && IsGranted(state);

    public void Grant(string providerId)
    {
        var state = _providers.GetOrAdd(providerId, static _ => new ProviderState());
        lock (state)
        {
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
        if (!_providers.TryGetValue(providerId, out var state))
        {
            return;
        }

        CancellationTokenSource? revoke = null;
        lock (state)
        {
            if (!state.Granted)
            {
                return;
            }

            state.Granted = false;
            state.WasWithdrawn = true;
            state.Generation++;
            foreach (var workKey in state.ActiveWork.Keys)
            {
                state.InvalidatedWork.Add(workKey);
            }

            revoke = state.Revocation;
            state.Revocation = new CancellationTokenSource();
        }

        revoke?.Cancel();
    }

    /// <summary>A lease for one request, or null when the service is not consented now or the work was invalidated by withdrawal.</summary>
    public RemoteConsentLease? TryAcquire(string providerId, string workKey, CancellationToken cancellationToken)
    {
        var state = _providers.GetOrAdd(providerId, static _ => new ProviderState());
        lock (state)
        {
            if (!state.Granted || state.InvalidatedWork.Contains(workKey))
            {
                if (state.WasWithdrawn)
                {
                    // Work the engine offered while consent was withdrawn is invalidated too; a new grant must not revive it.
                    state.InvalidatedWork.Add(workKey);
                }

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
        if (!_providers.TryGetValue(lease.ProviderId, out var state))
        {
            return false;
        }

        lock (state)
        {
            return state.Granted && state.Generation == lease.Generation;
        }
    }

    private static void Release(ProviderState state, string workKey)
    {
        lock (state)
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

    private static bool IsGranted(ProviderState state)
    {
        lock (state)
        {
            return state.Granted;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
        Justification = "The guard owns the session's cancellation tokens and lives as long as the sender.")]
    private sealed class ProviderState
    {
        public bool Granted;
        public bool WasWithdrawn;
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
