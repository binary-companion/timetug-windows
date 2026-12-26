using TimeTug.Presentation.Inference;

namespace TimeTug.Platform.Inference;

/// <summary>For a host with no way to reach an external service (a test's scripted host): no key is kept and nothing has failed.</summary>
public sealed class UnavailableRemoteInference : IRemoteInferenceServices, IRemoteKeyStore, IRemoteSendLog
{
    public static readonly UnavailableRemoteInference Instance = new();

    public IRemoteKeyStore RemoteKeys => this;

    public IRemoteSendLog RemoteSends => this;

    public ValueTask<bool> HasKeyAsync(string providerId) => ValueTask.FromResult(false);

    public ValueTask SaveAsync(string providerId, string key) => ValueTask.FromException(new InvalidOperationException("No key can be kept here."));

    public ValueTask RemoveAsync(string providerId) => ValueTask.CompletedTask;

    public RemoteSendIssue? LastIssue(string providerId) => null;
}
