using Microsoft.Extensions.Time.Testing;
using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Inference;
using TimeTug.Presentation.Settings;
using TimeTug.Presentation.Tests.Settings;
using TimeTug.Presentation.Tests.Welcome;

namespace TimeTug.Presentation.Tests.Inference;

internal sealed class FakeRemoteProviders : IRemoteProviderClient
{
    private readonly FakeSubject<ProviderTestResult> _tests = new(false);

    public List<string> Sent { get; } = [];

    /// <summary>What the engine answers to a test; null answers nothing.</summary>
    public string? TestOutcome { get; set; } = "succeeded";

    public Action<string?>? OnTest { get; set; }

    /// <summary>The command that throws instead of being taken.</summary>
    public string? FailOn { get; set; }

    /// <summary>A registration does not finish until this does.</summary>
    public TaskCompletionSource? HoldRegister { get; set; }

    public IObservable<ProviderTestResult> ProviderTests => _tests;

    public async ValueTask RegisterProviderAsync(string providerId, string protocol, string endpoint, string modelId)
    {
        await Record($"register {providerId} {protocol} {endpoint} {modelId}");
        if (HoldRegister is { } hold)
        {
            HoldRegister = null;
            await hold.Task;
        }
    }

    public ValueTask SetProviderConsentAsync(string providerId, bool granted) => Record($"consent {providerId} {granted}");

    public ValueTask SelectProviderAsync(string? providerId, string? modelId) => Record($"select {providerId ?? "-"} {modelId ?? "-"}");

    public ValueTask RemoveProviderAsync(string providerId) => Record($"remove {providerId}");

    public ValueTask TestProviderAsync(string providerId, string commandId)
    {
        Sent.Add($"test {providerId}");
        if (OnTest is not null)
        {
            OnTest(commandId);
        }
        else if (TestOutcome is not null)
        {
            _tests.Emit(new ProviderTestResult(providerId, TestOutcome));
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask Record(string what)
    {
        if (what == FailOn)
        {
            throw new InvalidOperationException("the engine did not take it");
        }

        Sent.Add(what);
        return ValueTask.CompletedTask;
    }
}

internal sealed class MemoryInferencePreferences : IRemoteInferencePreferences
{
    private readonly HashSet<string> _consented = [];
    private readonly Dictionary<string, string> _models = [];

    public string? Choice { get; set; }

    public bool IsConsented(string providerId) => _consented.Contains(providerId);

    public bool SetConsent(string providerId, bool granted)
    {
        if (granted)
        {
            _consented.Add(providerId);
        }
        else
        {
            _consented.Remove(providerId);
        }

        return true;
    }

    public RemoteConsentTake TakeConsent(string providerId) =>
        _consented.Remove(providerId) ? RemoteConsentTake.Granted : RemoteConsentTake.None;

    public string? Model(string providerId) => _models.GetValueOrDefault(providerId);

    public void SetModel(string providerId, string model) => _models[providerId] = model;
}

internal sealed class MemoryRemoteKeys : IRemoteKeyStore
{
    public Dictionary<string, string> Keys { get; } = [];

    public bool Broken { get; set; }

    public bool BrokenReads { get; set; }

    public ValueTask<bool> HasKeyAsync(string providerId) => BrokenReads
        ? ValueTask.FromException<bool>(new InvalidDataException("vault is off: sk-secret"))
        : ValueTask.FromResult(Keys.ContainsKey(providerId));

    public ValueTask SaveAsync(string providerId, string key)
    {
        Fail();
        Keys[providerId] = key;
        return ValueTask.CompletedTask;
    }

    public ValueTask RemoveAsync(string providerId)
    {
        Fail();
        Keys.Remove(providerId);
        return ValueTask.CompletedTask;
    }

    private void Fail()
    {
        if (Broken)
        {
            throw new InvalidOperationException("vault is off: sk-secret");
        }
    }
}

internal sealed class FakeSendLog : IRemoteSendLog
{
    public RemoteSendIssue? Issue { get; set; }

    public RemoteSendIssue? LastIssue(string providerId) => Issue;
}

/// <summary>The controller over a scripted engine: <see cref="SettingsPaneRig"/> publishes states, the fakes record commands.</summary>
internal sealed class RemoteRig : IDisposable
{
    public RemoteRig(bool inferenceEnabled = false, Action<MemoryInferencePreferences>? before = null, string? failOn = null)
    {
        Providers.FailOn = failOn;
        Pane = new SettingsPaneRig(EngineSettingsView.Defaults with { InferenceEnabled = inferenceEnabled });
        before?.Invoke(Preferences);
        Controller = new RemoteInferenceController(Pane.Engine, Providers, Preferences, Keys, Log, Consent, Time);
    }

    public SettingsPaneRig Pane { get; }

    public FakeRemoteProviders Providers { get; } = new();

    public MemoryInferencePreferences Preferences { get; } = new();

    public MemoryRemoteKeys Keys { get; } = new();

    public FakeSendLog Log { get; } = new();

    public RemoteConsentGuard Consent { get; } = new();

    public FakeTimeProvider Time { get; } = new();

    public RemoteInferenceController Controller { get; }

    public void SetEnabled(bool enabled) => Pane.Set(Pane.Settings with { InferenceEnabled = enabled });

    public static void Consented(MemoryInferencePreferences preferences)
    {
        preferences.Choice = "openai";
        preferences.SetConsent("openai", true);
    }

    public void Dispose()
    {
        Controller.Dispose();
        Pane.Dispose();
    }
}
