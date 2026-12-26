using TimeTug.Engine;
using TimeTug.Presentation.Inference;

namespace TimeTug.Platform.Inference;

/// <summary>API keys in the app's credential store (Credential Locker), under ids no calendar account can have.</summary>
public sealed class CredentialRemoteKeys(ICredentialStore credentials) : IRemoteKeyStore
{
    private const string Field = "apiKey";

    public async ValueTask<bool> HasKeyAsync(string providerId) => await ReadAsync(credentials, providerId, default).ConfigureAwait(false) is not null;

    public ValueTask SaveAsync(string providerId, string key) =>
        credentials.SetAsync(ConnectionId(providerId), new Dictionary<string, string> { [Field] = key }, default);

    public ValueTask RemoveAsync(string providerId) => credentials.RemoveAsync(ConnectionId(providerId), default);

    /// <summary>The saved key, or null. Only the sender uses the value.</summary>
    internal static async ValueTask<string?> ReadAsync(ICredentialStore credentials, string providerId, CancellationToken cancellationToken)
    {
        var secrets = await credentials.GetAsync(ConnectionId(providerId), cancellationToken).ConfigureAwait(false);
        return secrets is not null && secrets.TryGetValue(Field, out var key) && key.Length > 0 ? key : null;
    }

    private static string ConnectionId(string providerId) => "inference:" + providerId;
}
