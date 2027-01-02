using TimeTug.Engine;
using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.Presentation.Tests.Telemetry;

public sealed class EngineClientTelemetryTests : IAsyncDisposable
{
    private readonly FakeEngine _engine = new();
    private readonly EngineClient _client;

    public EngineClientTelemetryTests() => _client = new EngineClient(_engine);

    private ITelemetryClient Telemetry => _client;

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _engine.DisposeAsync();
    }

    [Theory]
    [InlineData(null, TelemetryOutcome.Done)]
    [InlineData("pending", TelemetryOutcome.Pending)]
    [InlineData("unavailable", TelemetryOutcome.Unavailable)]
    [InlineData("failed", TelemetryOutcome.Failed)]
    [InlineData("something new", TelemetryOutcome.Failed)]
    public async Task A_command_waits_for_its_own_answer(string? error, TelemetryOutcome outcome)
    {
        await _client.StartAsync();
        var deletion = Telemetry.DeleteAsync();
        var export = Telemetry.ExportAsync("facts.json");

        _engine.Push(new EngineEvent.TelemetryResult(error) { CommandId = _engine.Ids[^1] });

        (await export.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be(outcome);
        deletion.IsCompleted.Should().BeFalse();
        _engine.Commands.TakeLast(2).Should().Equal(new EngineCommand.DeleteTelemetry(), new EngineCommand.ExportTelemetry("facts.json"));
        _engine.Ids.TakeLast(2).Should().OnlyHaveUniqueItems().And.NotContainNulls();
        await _client.DisposeAsync();
        (await deletion.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be(TelemetryOutcome.Unavailable, "an engine that is gone never answers");
    }

    [Fact]
    public async Task The_answers_go_out_as_the_engines_consent()
    {
        await _client.StartAsync();

        _ = Telemetry.SetConsentAsync(new TelemetryChoices(TelemetryConsent.Granted, TelemetryConsent.Denied));
        _ = Telemetry.NoteCleanExitAsync();
        await Telemetry.RecordUiActionAsync("ui_menu_opened");

        _engine.Commands.TakeLast(3).Should().Equal(
            new EngineCommand.SetTelemetryConsent(TelemetryConsent.Granted, TelemetryConsent.Denied), new EngineCommand.NoteCleanExit(), new EngineCommand.RecordUiAction("ui_menu_opened"));
        await _client.DisposeAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unavailable")]
    public async Task A_preview_is_absent_when_telemetry_is(string? error)
    {
        await _client.StartAsync();
        var preview = Telemetry.PreviewAsync();

        _engine.Push(new EngineEvent.TelemetryPreview(["{}"], "{\"a\":1}", error) { CommandId = _engine.Ids[^1] });

        var answer = await preview.WaitAsync(TimeSpan.FromSeconds(5));
        if (error is null)
        {
            answer!.Waiting.Should().Equal("{}");
            answer.CurrentWeekSoFar.Should().Be("{\"a\":1}");
        }
        else
        {
            answer.Should().BeNull();
        }

        await _client.DisposeAsync();
        (await Telemetry.PreviewAsync()).Should().BeNull("after disposing nothing waits");
    }
}
