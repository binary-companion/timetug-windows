using TimeTug.Presentation.Inference;
using TimeTug.Presentation.Settings;
using TimeTug.Presentation.Tests.Inference;
using TimeTug.Presentation.Tests.Welcome;

namespace TimeTug.Presentation.Tests.Settings;

public class AiViewModelTests
{
    private const string Secret = "sk-test-secret";

    private static AiViewModel Model(RemoteRig rig) => new(rig.Pane.Engine, rig.Pane.Client, rig.Pane.Ui, rig.Pane.Text, rig.Controller);

    [Fact]
    public async Task The_switch_patches_one_field()
    {
        using var rig = new RemoteRig();
        using var model = Model(rig);
        model.IsOn.Should().BeFalse();

        await model.SetOnAsync(true);

        var patch = rig.Pane.Received.Should().ContainSingle().Subject;
        (patch.InferenceEnabled, patch.SkipAllDayEvents).Should().Be((true, null));
        model.IsOn.Should().BeTrue();
        AiViewModel.Ids.Inference.Should().Be("dedup-inference");
    }

    [Fact]
    public async Task A_refused_patch_puts_the_switch_back_and_says_so()
    {
        using var rig = new RemoteRig();
        rig.Pane.Mode = SettingsPaneRig.AnswerMode.Reject;
        using var model = Model(rig);

        await model.SetOnAsync(true);

        model.IsOn.Should().BeFalse();
        model.Message.Should().Be("That change wasn’t saved. The setting is back to what TimeTug is using.");
    }

    [Fact]
    public void With_no_service_chosen_it_says_the_rules_are_used()
    {
        using var rig = new RemoteRig(inferenceEnabled: true);
        using var model = Model(rig);

        model.ChoiceNames.Should().Equal("None (rules only)", "OpenAI", "Anthropic", "TypeSafe (Jev)");
        model.ChoiceIndex.Should().Be(0);
        model.HasProvider.Should().BeFalse();
        model.Hint.Should().Be("Choose a service for TimeTug to ask. Until then it uses its rules only.");
    }

    [Fact]
    public async Task A_chosen_service_says_what_is_sent_and_needs_consent_and_a_key()
    {
        using var rig = new RemoteRig(inferenceEnabled: true);
        using var model = Model(rig);

        await model.ChooseAsync(1);

        model.ChoiceIndex.Should().Be(1);
        model.Explanation.Should().Contain("the two titles").And.Contain("OpenAI").And.Contain("No notes, attendees or calendar names.");
        model.ConsentLabel.Should().Be("Send these details to OpenAI");
        model.ModelName.Should().Be("gpt-6-luna");
        model.KeyPlaceholder.Should().Be("API key");
        model.Hint.Should().Be("Using rules only until sending is on and a key is saved.");
        model.CanTest.Should().BeFalse();

        await model.SetConsentAsync(true);
        (await model.SaveKeyAsync(" " + Secret + " ")).Should().BeTrue();

        rig.Keys.Keys["openai"].Should().Be(Secret);
        model.Consented.Should().BeTrue();
        model.HasKey.Should().BeTrue();
        model.KeyPlaceholder.Should().Be("A key is saved");
        model.Hint.Should().BeNull();
        model.CanTest.Should().BeTrue();

        await model.RemoveKeyAsync();

        model.HasKey.Should().BeFalse();
        model.CanTest.Should().BeFalse();
    }

    [Fact]
    public void A_stored_choice_and_key_show_when_the_pane_opens()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Keys.Keys["openai"] = Secret;

        using var model = Model(rig);

        (model.ChoiceIndex, model.Consented, model.HasKey).Should().Be((1, true, true));
    }

    [Fact]
    public async Task A_key_that_cannot_be_stored_is_reported_without_repeating_it()
    {
        using var rig = new RemoteRig();
        using var model = Model(rig);
        await model.ChooseAsync(2);
        rig.Keys.Broken = true;

        (await model.SaveKeyAsync(Secret)).Should().BeFalse("the page keeps what was typed");

        model.Message.Should().Be("The key couldn’t be saved on this PC.");
        model.HasKey.Should().BeFalse();
    }

    [Fact]
    public async Task A_test_that_cannot_read_the_key_says_so_and_can_be_tried_again()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Keys.Keys["openai"] = Secret;
        using var model = Model(rig);
        rig.Keys.BrokenReads = true;

        await model.TestAsync("my-model");

        model.IsTesting.Should().BeFalse();
        model.Message.Should().Be("OpenAI couldn’t be tested on this PC.");
    }

    [Fact]
    public async Task Testing_saves_the_typed_model_and_says_how_it_went()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Keys.Keys["openai"] = Secret;
        using var model = Model(rig);

        await model.TestAsync("my-model");

        rig.Preferences.Model("openai").Should().Be("my-model");
        model.Message.Should().Be("Connected to OpenAI.");
        model.IsTesting.Should().BeFalse();

        rig.Providers.TestOutcome = "providerError";
        rig.Log.Issue = RemoteSendIssue.BadKey;
        await model.TestAsync("my-model");

        model.Message.Should().Be("OpenAI rejected the API key.");
    }

    [Fact]
    public async Task A_test_in_progress_blocks_another_and_its_answer_is_dropped_for_another_service()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Keys.Keys["openai"] = Secret;
        rig.Providers.OnTest = _ => { };
        using var model = Model(rig);

        var pending = model.TestAsync("gpt-6-luna");
        model.IsTesting.Should().BeTrue();
        model.CanTest.Should().BeFalse();

        await model.ChooseAsync(2);
        rig.Time.Advance(TimeSpan.FromSeconds(40));
        await pending;

        model.IsTesting.Should().BeFalse();
        model.Message.Should().BeNull();
    }

    [Theory]
    [InlineData(RemoteTestResult.Succeeded)]
    [InlineData(RemoteTestResult.NotConsented)]
    [InlineData(RemoteTestResult.NoKey)]
    [InlineData(RemoteTestResult.BadKey)]
    [InlineData(RemoteTestResult.RateLimited)]
    [InlineData(RemoteTestResult.DailyLimit)]
    [InlineData(RemoteTestResult.Offline)]
    [InlineData(RemoteTestResult.TimedOut)]
    [InlineData(RemoteTestResult.BadReply)]
    [InlineData(RemoteTestResult.ProviderError)]
    public void Every_test_result_has_words(RemoteTestResult result)
    {
        new ReswLocalizer().TryGetString("Ai_Result_" + result).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Forgetting_asks_first_and_sends_only_after_the_confirmation()
    {
        using var rig = new RemoteRig(inferenceEnabled: true);
        using var model = Model(rig);

        model.BeginForget();
        model.CancelForget();
        await model.ForgetLearnedCorrectionsAsync();
        rig.Pane.Engine.Sent.Should().BeEmpty();

        model.BeginForget();
        model.ConfirmForget.Should().BeTrue();
        await model.ForgetLearnedCorrectionsAsync();

        rig.Pane.Engine.Sent.Should().Equal("forget");
        model.ConfirmForget.Should().BeFalse();
    }

    [Fact]
    public void A_service_the_engine_cannot_use_says_why()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Keys.Keys["openai"] = Secret;
        rig.Pane.Inference = InferenceAvailability.Unavailable;
        rig.Pane.InferenceReason = "no model";
        rig.Pane.Publish();

        using var model = Model(rig);

        model.Hint.Should().Be("The service isn’t available (no model). Using rules only.");
    }
}
