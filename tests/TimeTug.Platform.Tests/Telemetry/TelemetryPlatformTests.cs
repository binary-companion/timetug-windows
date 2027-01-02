using TimeTug.Engine;
using TimeTug.Platform.OsState;
using TimeTug.Platform.Settings;
using TimeTug.Platform.Telemetry;
using TimeTug.Platform.Tests.OsState;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.Platform.Tests.Telemetry;

public sealed class LocalSettingsTelemetryChoicesStoreTests
{
    private readonly Dictionary<string, object> _values = [];

    [Fact]
    public void Nothing_stored_means_not_asked() => new LocalSettingsTelemetryChoicesStore(_values).Load().Should().Be(TelemetryChoices.NotAsked);

    [Fact]
    public void The_answers_survive_a_restart()
    {
        var choices = new TelemetryChoices(TelemetryConsent.Granted, TelemetryConsent.Denied);

        new LocalSettingsTelemetryChoicesStore(_values).Save(choices);

        new LocalSettingsTelemetryChoicesStore(_values).Load().Should().Be(choices);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData(1)]
    public void Anything_but_a_stored_yes_or_no_means_not_asked(object stored)
    {
        _values[LocalSettingsTelemetryChoicesStore.SummariesKey] = stored;

        new LocalSettingsTelemetryChoicesStore(_values).Load().Summaries.Should().Be(TelemetryConsent.NotAsked);
    }
}

public sealed class CrashCaptureTests
{
    private readonly List<Exception> _written = [];
    private readonly CrashCapture _capture;

    public CrashCaptureTests() => _capture = new CrashCapture(_written.Add);

    [Fact]
    public void Work_that_throws_is_written_and_still_throws()
    {
        var crash = new InvalidOperationException();

        var run = () => _capture.Run(() => throw crash);

        run.Should().Throw<InvalidOperationException>();
        _written.Should().Equal(crash);
    }

    [Fact]
    public void An_async_void_handler_that_fails_after_an_await_is_written()
    {
        var inner = new QueueContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(_capture.Guard(inner));
        try
        {
            FailsAfterAnAwait();
            var drain = inner.Drain;
            drain.Should().Throw<FormatException>();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        _written.Should().ContainSingle().Which.Should().BeOfType<FormatException>();
    }

    [Fact]
    public void A_copy_of_the_context_captures_too()
    {
        var inner = new QueueContext();

        _capture.Guard(inner).CreateCopy().Post(_ => throw new FormatException(), null);

        var drain = inner.Drain;
        drain.Should().Throw<FormatException>();
        _written.Should().ContainSingle();
    }

    [Fact]
    public void A_writer_that_fails_does_not_replace_the_crash()
    {
        var capture = new CrashCapture(_ => throw new IOException());

        var run = () => capture.Run(() => throw new FormatException());

        run.Should().Throw<FormatException>();
    }

    private static async void FailsAfterAnAwait()
    {
        await Task.Yield();
        throw new FormatException();
    }

    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));

        public override SynchronizationContext CreateCopy() => this;

        public void Drain()
        {
            while (_queue.TryDequeue(out var work))
            {
                work.Callback(work.State);
            }
        }
    }
}

public sealed class SessionEndNoterTests
{
    private readonly FakeMessageSource _messages = new();
    private int _noted;

    private SessionEndNoter Noter(Func<Task>? note = null) => new(_messages, note ?? (() =>
    {
        _noted++;
        return Task.CompletedTask;
    }));

    [Fact]
    public void Signing_out_or_shutting_down_is_a_clean_exit()
    {
        using var noter = Noter();

        _messages.Raise(WindowMessage.EndSession, 1);

        _noted.Should().Be(1);
    }

    [Fact]
    public void A_sign_out_that_was_cancelled_is_not()
    {
        using var noter = Noter();

        _messages.Raise(WindowMessage.EndSession, 0);

        _noted.Should().Be(0);
    }

    [Fact]
    public void An_engine_that_does_not_answer_or_fails_does_not_hold_up_windows()
    {
        using (new SessionEndNoter(_messages, () => new TaskCompletionSource().Task, TimeSpan.FromMilliseconds(20)))
        {
            _messages.Raise(WindowMessage.EndSession, 1);
        }

        using (Noter(() => Task.FromException(new InvalidOperationException())))
        {
            var raise = () => _messages.Raise(WindowMessage.EndSession, 1);
            raise.Should().NotThrow();
        }
    }
}
