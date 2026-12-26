using TimeTug.Presentation.Inference;

namespace TimeTug.Platform.Inference;

/// <summary>A local ceiling on requests, so a busy calendar cannot run up a bill. The daily count survives a restart.</summary>
public sealed class RemoteUsageLimiter(IDictionary<string, object> values, TimeProvider time, int perMinute = 20, int perDay = 200)
{
    private const string DayKey = "RemoteInference.UsageDay";
    private const string CountKey = "RemoteInference.UsageCount";

    private readonly object _gate = new();
    private readonly Queue<DateTimeOffset> _recent = new();

    /// <summary>Counts one request, or says why it may not be sent.</summary>
    public RemoteSendIssue? Refusal()
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            while (_recent.TryPeek(out var oldest) && now - oldest >= TimeSpan.FromMinutes(1))
            {
                _recent.Dequeue();
            }

            var day = (int)(now.ToUnixTimeSeconds() / 86_400);
            var used = values.TryGetValue(DayKey, out var storedDay) && storedDay is int d && d == day
                       && values.TryGetValue(CountKey, out var storedCount) && storedCount is int c ? c : 0;
            if (used >= perDay)
            {
                return RemoteSendIssue.DailyLimit;
            }

            if (_recent.Count >= perMinute)
            {
                return RemoteSendIssue.RateLimited;
            }

            _recent.Enqueue(now);
            values[DayKey] = day;
            values[CountKey] = used + 1;
            return null;
        }
    }
}
