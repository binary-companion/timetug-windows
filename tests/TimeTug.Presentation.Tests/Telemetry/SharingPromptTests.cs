using TimeTug.Presentation.Flyout;
using TimeTug.Presentation.Telemetry;
using TimeTug.Presentation.Tests.Welcome;

namespace TimeTug.Presentation.Tests.Telemetry;

public sealed class SharingPromptTests
{
    private readonly TelemetryModel _model = new(new FakeTelemetryClient(), new MemoryTelemetryChoicesStore(), new ReswLocalizer());
    private readonly Presence _tug = new();
    private int _shown;

    private SharingPrompt Prompt() => new(_model, _tug, new ImmediateDispatcher(), () => _shown++);

    [Fact]
    public void Someone_who_was_never_asked_is_asked_once()
    {
        using var prompt = Prompt();

        prompt.Start();
        _tug.Set(true);
        _tug.Set(false);

        _shown.Should().Be(1);
    }

    [Fact]
    public void Someone_who_answered_is_not_asked()
    {
        _model.Answer(false, false);
        using var prompt = Prompt();

        prompt.Start();

        _shown.Should().Be(0);
    }

    [Fact]
    public void A_takeover_on_screen_comes_first()
    {
        _tug.Set(true);
        using var prompt = Prompt();

        prompt.Start();
        _shown.Should().Be(0);

        _tug.Set(false);
        _shown.Should().Be(1);
    }

    [Fact]
    public void Nothing_opens_after_quitting()
    {
        _tug.Set(true);
        var prompt = Prompt();
        prompt.Start();

        prompt.Dispose();
        _tug.Set(false);

        _shown.Should().Be(0);
    }

    private sealed class Presence : ITugPresence
    {
        public bool IsTugShowing { get; private set; }

        public event Action? Changed;

        public void Set(bool showing)
        {
            IsTugShowing = showing;
            Changed?.Invoke();
        }
    }
}
