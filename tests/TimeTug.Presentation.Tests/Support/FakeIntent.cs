using TimeTug.Presentation.Accounts;

namespace TimeTug.Presentation.Tests.Support;

internal sealed class FakeIntent(List<string> engineSent) : IBrokerSignInIntent
{
    public List<(BrokerIntent Intent, int EngineCommandsBefore)> Armed { get; } = [];

    public BrokerIntent Current { get; private set; } = BrokerIntent.WindowsAccount;

    public void Arm(BrokerIntent intent)
    {
        Armed.Add((intent, engineSent.Count));
        Current = intent;
    }

    public BrokerIntent Take()
    {
        var taken = Current;
        Current = BrokerIntent.WindowsAccount;
        return taken;
    }
}
