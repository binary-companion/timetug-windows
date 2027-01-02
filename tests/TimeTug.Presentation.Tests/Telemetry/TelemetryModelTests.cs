using TimeTug.Engine;
using TimeTug.Presentation.Telemetry;
using TimeTug.Presentation.Tests.Welcome;

namespace TimeTug.Presentation.Tests.Telemetry;

public sealed class TelemetryModelTests
{
    private readonly FakeTelemetryClient _client = new();
    private readonly MemoryTelemetryChoicesStore _store = new();

    private TelemetryModel Model() => new(_client, _store, new ReswLocalizer());

    [Fact]
    public void A_new_install_shares_nothing_and_still_has_to_be_asked()
    {
        var model = Model();

        model.SharesSummaries.Should().BeFalse();
        model.SharesCrashReports.Should().BeFalse();
        model.NeedsAnswer.Should().BeTrue();
        _client.Sent.Should().BeEmpty();
    }

    [Fact]
    public void An_answer_is_kept_and_told_to_the_engine()
    {
        Model().Answer(summaries: false, crashReports: true);

        _store.Load().Should().Be(new TelemetryChoices(TelemetryConsent.Denied, TelemetryConsent.Granted));
        _client.Sent.Should().Equal("consent:Denied,Granted");
        Model().NeedsAnswer.Should().BeFalse("the next launch does not ask again");
    }

    [Fact]
    public void Turning_one_switch_on_answers_no_for_the_other()
    {
        var model = Model();

        model.SharesSummaries = true;

        _store.Load().Should().Be(new TelemetryChoices(TelemetryConsent.Granted, TelemetryConsent.Denied));
        model.SharesSummaries = false;
        _client.Sent.Should().Equal("consent:Granted,Denied", "consent:Denied,Denied");
    }

    [Fact]
    public void Setting_a_switch_to_what_it_already_says_is_not_an_answer()
    {
        var model = Model();

        model.SharesCrashReports = false;

        model.NeedsAnswer.Should().BeTrue();
        _client.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task The_preview_shows_the_waiting_reports_and_this_week()
    {
        _client.Preview = new TelemetryPreviewInfo(["{\"a\":1}"], "{\"b\":\"c/d\"}");

        var text = await Model().PreviewTextAsync();

        text.ReplaceLineEndings("\n").Should().Be("Waiting to be sent\n\n{\n  \"a\": 1\n}\n\nThis week so far\n\n{\n  \"b\": \"c/d\"\n}");
    }

    [Fact]
    public async Task The_preview_says_when_nothing_waits_and_when_there_is_no_data()
    {
        (await Model().PreviewTextAsync()).ReplaceLineEndings("\n").Should().Be("Waiting to be sent\n\nNothing\n\nThis week so far\n\n{}");
        _client.Preview = null;
        (await Model().PreviewTextAsync()).Should().StartWith("Telemetry data is not available.");
    }

    [Theory]
    [InlineData(TelemetryOutcome.Done, "Exported.")]
    [InlineData(TelemetryOutcome.Failed, "The file could not be written.")]
    [InlineData(TelemetryOutcome.Unavailable, "Telemetry data is not available. Another copy of TimeTug may be using it.")]
    public async Task An_export_says_how_it_went(TelemetryOutcome outcome, string message)
    {
        _client.Outcome = outcome;
        var model = Model();

        await model.ExportAsync("C:\\facts.json");

        _client.Sent.Should().Equal("export:C:\\facts.json");
        model.Message.Should().Be(message);
    }

    [Theory]
    [InlineData(TelemetryOutcome.Done, "Deleted.")]
    [InlineData(TelemetryOutcome.Pending, "Some files could not be deleted yet. TimeTug will try again.")]
    [InlineData(TelemetryOutcome.Unavailable, "Telemetry data is not available. Another copy of TimeTug may be using it.")]
    public async Task A_deletion_says_how_it_went(TelemetryOutcome outcome, string message)
    {
        _client.Outcome = outcome;
        var model = Model();

        await model.DeleteAllAsync();

        _client.Sent.Should().Equal("delete");
        model.Message.Should().Be(message);
    }

    [Fact]
    public void Ui_actions_use_the_names_on_the_engines_list()
    {
        var model = Model();

        model.NoteFlyoutOpened();
        model.NoteSettingsOpened();

        _client.Sent.Should().Equal("ui:ui_menu_opened", "ui:ui_settings_opened");
    }
}

public sealed class SharingQuestionTests
{
    private readonly FakeTelemetryClient _client = new();
    private readonly MemoryTelemetryChoicesStore _store = new();
    private readonly SharingQuestion _question;

    public SharingQuestionTests() => _question = new SharingQuestion(new TelemetryModel(_client, _store, new ReswLocalizer()));

    [Fact]
    public void Both_switches_start_off_and_nothing_is_kept_before_the_answer()
    {
        _question.Summaries.Should().BeFalse();
        _question.CrashReports.Should().BeFalse();
        _question.Summaries = true;
        _client.Sent.Should().BeEmpty();
        _store.Load().Should().Be(TelemetryChoices.NotAsked);
    }

    [Fact]
    public void Continue_keeps_what_the_switches_say()
    {
        _question.Summaries = true;

        _question.Confirm();

        _client.Sent.Should().Equal("consent:Granted,Denied");
    }

    [Fact]
    public void Closing_the_window_means_no_even_with_a_switch_on()
    {
        _question.Summaries = true;

        _question.Decline();

        _client.Sent.Should().Equal("consent:Denied,Denied");
    }

    [Fact]
    public void Only_the_first_answer_counts()
    {
        _question.CrashReports = true;
        _question.Confirm();

        _question.Decline();

        _client.Sent.Should().Equal("consent:Denied,Granted");
    }
}
