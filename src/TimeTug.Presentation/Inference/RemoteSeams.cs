namespace TimeTug.Presentation.Inference;

/// <summary>What a connection test ended with (<c>event.providerTest</c>).</summary>
public sealed record ProviderTestResult(string ProviderId, string Outcome);

/// <summary>The engine's remote provider commands. The engine refuses one with a diagnostic; nothing here decides a rule.</summary>
public interface IRemoteProviderClient
{
    IObservable<ProviderTestResult> ProviderTests { get; }

    /// <summary>Adds a provider without consent.</summary>
    ValueTask RegisterProviderAsync(string providerId, string protocol, string endpoint, string modelId);

    /// <summary>The engine does not keep consent: it is sent again after every registration. Withdrawing cancels work in flight.</summary>
    ValueTask SetProviderConsentAsync(string providerId, bool granted);

    /// <summary>Chooses the duplicate finder; both null selects nothing.</summary>
    ValueTask SelectProviderAsync(string? providerId, string? modelId);

    ValueTask RemoveProviderAsync(string providerId);

    /// <summary>Asks one made-up question; the answer arrives on <see cref="ProviderTests"/>.</summary>
    ValueTask TestProviderAsync(string providerId, string commandId);
}

/// <summary>What the person chose. No secret is kept here: keys are in <see cref="IRemoteKeyStore"/>.</summary>
public interface IRemoteInferencePreferences
{
    /// <summary>The chosen provider's id, or null for none.</summary>
    string? Choice { get; set; }

    /// <summary>Off until the person turns it on, separately for each provider.</summary>
    bool IsConsented(string providerId);

    void SetConsent(string providerId, bool granted);

    /// <summary>The model the person typed, or null.</summary>
    string? Model(string providerId);

    void SetModel(string providerId, string model);
}

/// <summary>What happened to a remembered consent when it was read at startup.</summary>
public enum RemoteConsentTake
{
    None,
    Granted,
    Failed,
}

/// <summary>
/// The remembered consent kept between runs. A grant is consumed at startup before it is used, and written again only on
/// an orderly shutdown while it is still active.
/// </summary>
public interface IRemoteConsentStore
{
    /// <summary>Reads a remembered grant and clears it. Failed means it was remembered but the clear could not be written.</summary>
    RemoteConsentTake TakeConsent(string providerId);

    /// <summary>Writes an active grant and verifies it was stored.</summary>
    bool RememberConsent(string providerId);

    /// <summary>Clears a grant and verifies it is off.</summary>
    bool ForgetConsent(string providerId);
}

/// <summary>A sender whose request consent guard is shared with the controller that owns the person's choices.</summary>
public interface IRemoteConsentSource
{
    RemoteConsentGuard Consent { get; }
}

/// <summary>API keys, in the credential store. A key goes in and is never read back by the app's screens.</summary>
public interface IRemoteKeyStore
{
    ValueTask<bool> HasKeyAsync(string providerId);

    ValueTask SaveAsync(string providerId, string key);

    ValueTask RemoveAsync(string providerId);
}

/// <summary>Why the last request did not get an answer. Never carries a key or a body.</summary>
public enum RemoteSendIssue
{
    NoKey,
    BadKey,
    RateLimited,
    DailyLimit,
    Offline,
    TimedOut,
    ServerError,
}

public interface IRemoteSendLog
{
    RemoteSendIssue? LastIssue(string providerId);
}

/// <summary>What the connection test found, as the person needs to hear it.</summary>
public enum RemoteTestResult
{
    Succeeded,
    NotConsented,
    NoKey,
    BadKey,
    RateLimited,
    DailyLimit,
    Offline,
    TimedOut,
    BadReply,
    ProviderError,
}
