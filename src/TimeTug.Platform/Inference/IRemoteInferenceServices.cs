using TimeTug.Presentation.Inference;

namespace TimeTug.Platform.Inference;

/// <summary>What the app's AI pane needs from the engine host: where keys are saved and why the last request failed.</summary>
public interface IRemoteInferenceServices
{
    IRemoteKeyStore RemoteKeys { get; }

    IRemoteSendLog RemoteSends { get; }
}
