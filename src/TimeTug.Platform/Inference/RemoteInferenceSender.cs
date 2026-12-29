using System.Collections.Concurrent;
using System.Net;
using TimeTug.Engine;
using TimeTug.Presentation.Inference;

namespace TimeTug.Platform.Inference;

/// <summary>
/// Sends the engine's requests to an external AI service: only to the chosen provider's own HTTPS address, following no redirect, with
/// the key attached here and nowhere else. It logs nothing: a body holds two event titles.
/// </summary>
public sealed class RemoteInferenceSender(ICredentialStore credentials, RemoteUsageLimiter limiter, HttpClient client, TimeProvider time)
    : IRemoteSendLog, IRemoteConsentSource
{
    /// <summary>Inside the engine's 30 second deadline.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25);

    private const int LargestReply = 1_000_000;

    private static readonly Lazy<HttpClient> Shared = new(() => new HttpClient(CreateHandler(), disposeHandler: true)
    {
        Timeout = System.Threading.Timeout.InfiniteTimeSpan,   // each request has its own limit above
    });

    private readonly ConcurrentDictionary<string, RemoteSendIssue> _issues = new(StringComparer.Ordinal);

    /// <summary>The consent shared with the controller; checked for every request before it can be sent.</summary>
    public RemoteConsentGuard Consent { get; } = new();

    /// <summary>The process-wide client for external services.</summary>
    public static HttpClient SharedClient => Shared.Value;

    /// <summary>A redirect could carry the key to another host, so none is followed.</summary>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = true,
        DefaultProxyCredentials = CredentialCache.DefaultCredentials,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    public RemoteSendIssue? LastIssue(string providerId) => _issues.TryGetValue(providerId, out var issue) ? issue : null;

    public async ValueTask<InferenceResponse> SendAsync(InferenceRequest request, CancellationToken cancellationToken)
    {
        if (RemoteProvider.Find(request.ProviderID) is not { } provider || request.Url != provider.Endpoint)
        {
            throw Refused(request.ProviderID, RemoteSendIssue.ServerError);
        }

        var workKey = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(request.Body));
        var lease = Consent.TryAcquire(provider.Id, workKey, cancellationToken);
        if (lease is null)
        {
            throw new EngineServiceException(ServiceErrorKind.Cancelled, "The external service could not be asked.");
        }

        using (lease)
        {
            try
            {
                var token = lease.Token;
                var key = await CredentialRemoteKeys.ReadAsync(credentials, provider.Id, token).ConfigureAwait(false)
                          ?? throw Refused(provider.Id, RemoteSendIssue.NoKey);
                if (limiter.Refusal() is { } refusal)
                {
                    throw Refused(provider.Id, refusal);
                }

                token.ThrowIfCancellationRequested();

                if (!Consent.IsCurrent(lease))
                {
                    throw Stale();
                }

                using var timeout = new CancellationTokenSource(Timeout, time);
                using var either = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
                try
                {
                    using var message = Message(provider, request, key);
                    using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, either.Token).ConfigureAwait(false);
                    var body = await ReadAsync(response.Content, either.Token).ConfigureAwait(false)
                               ?? throw Refused(provider.Id, RemoteSendIssue.ServerError);
                    token.ThrowIfCancellationRequested();

                    if (!Consent.IsCurrent(lease))
                    {
                        throw Stale();
                    }

                    var status = (int)response.StatusCode;
                    Remember(provider.Id, status switch
                    {
                        >= 200 and < 300 => null,
                        401 or 403 => RemoteSendIssue.BadKey,
                        429 => RemoteSendIssue.RateLimited,
                        _ => RemoteSendIssue.ServerError,
                    });
                    return new InferenceResponse(status, body);
                }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
                {
                    throw Refused(provider.Id, RemoteSendIssue.TimedOut);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException)
                {
                    token.ThrowIfCancellationRequested();

                    Remember(provider.Id, RemoteSendIssue.Offline);
                    // The type only: the message can repeat what was sent.
                    throw new HttpRequestException($"The request to {provider.DisplayName} did not complete ({ex.GetType().Name}).");
                }
            }
            catch (OperationCanceledException) when (!Consent.IsCurrent(lease))
            {
                // The request belongs to a withdrawn grant. Tell the engine the exchange failed for good so it does not start
                // the same work again if consent is granted immediately afterwards; a real caller cancellation stays cancelled.
                throw Stale();
            }
        }
    }

    private static HttpRequestMessage Message(RemoteProvider provider, InferenceRequest request, string key)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, provider.Endpoint) { Content = new ByteArrayContent(request.Body) };
        foreach (var (name, value) in request.Headers)
        {
            if (!name.Equals(provider.KeyHeader, StringComparison.OrdinalIgnoreCase) && !message.Headers.TryAddWithoutValidation(name, value))
            {
                message.Content.Headers.TryAddWithoutValidation(name, value);
            }
        }

        message.Headers.TryAddWithoutValidation(provider.KeyHeader, provider.KeyPrefix + key);
        return message;
    }

    /// <summary>The body, or null when it is larger than any answer to one question could be.</summary>
    private static async Task<byte[]?> ReadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var body = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (body.Length + read > LargestReply)
            {
                return null;
            }

            body.Write(buffer, 0, read);
        }

        return body.ToArray();
    }

    private void Remember(string providerId, RemoteSendIssue? issue)
    {
        if (issue is { } value)
        {
            _issues[providerId] = value;
        }
        else
        {
            _issues.TryRemove(providerId, out _);
        }
    }

    private static EngineServiceException Stale() =>
        new(ServiceErrorKind.Cancelled, "The external service could not be asked.");

    private EngineServiceException Refused(string providerId, RemoteSendIssue issue)
    {
        Remember(providerId, issue);
        return new EngineServiceException(ServiceErrorKind.Failed, "The external service could not be asked.");
    }
}
