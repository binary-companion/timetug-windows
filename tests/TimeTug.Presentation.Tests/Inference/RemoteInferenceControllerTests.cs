using TimeTug.Presentation.Engine;
using TimeTug.Presentation.Inference;

namespace TimeTug.Presentation.Tests.Inference;

public class RemoteInferenceControllerTests
{
    private const string Register = "register openai openai https://api.openai.com/v1/responses gpt-6-luna";

    [Fact]
    public void The_providers_are_the_three_the_Mac_offers_with_the_same_addresses_and_default_models()
    {
        RemoteProvider.All.Select(p => (p.Id, p.DisplayName, p.Endpoint, p.DefaultModel)).Should().Equal(
            ("openai", "OpenAI", "https://api.openai.com/v1/responses", "gpt-6-luna"),
            ("anthropic", "Anthropic", "https://api.anthropic.com/v1/messages", "claude-haiku-5-5"),
            ("jev", "TypeSafe (Jev)", "https://api.typesafe.ai/v1/systemone", "jev-latest"));
    }

    [Fact]
    public void Nothing_is_sent_to_the_engine_without_a_choice_and_consent()
    {
        using var none = new RemoteRig(inferenceEnabled: true);
        none.Providers.Sent.Should().BeEmpty();

        using var unconsented = new RemoteRig(inferenceEnabled: true, p => p.Choice = "openai");
        unconsented.Providers.Sent.Should().BeEmpty();
    }

    [Fact]
    public void A_stored_consented_choice_is_registered_consented_and_selected_at_start()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);

        rig.Providers.Sent.Should().Equal(Register, "consent openai True", "select openai gpt-6-luna");
    }

    [Fact]
    public void Nothing_is_sent_again_when_the_engine_publishes_for_another_reason()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Providers.Sent.Clear();

        rig.Pane.Publish();

        rig.Providers.Sent.Should().BeEmpty();
    }

    [Fact]
    public void A_provider_is_selected_only_while_the_duplicate_finder_is_on()
    {
        using var rig = new RemoteRig(inferenceEnabled: false, RemoteRig.Consented);
        rig.Providers.Sent.Should().Equal(Register, "consent openai True");

        rig.Providers.Sent.Clear();
        rig.SetEnabled(true);
        rig.SetEnabled(false);

        rig.Providers.Sent.Should().Equal("select openai gpt-6-luna", "select - -");
    }

    [Fact]
    public async Task Choosing_another_provider_withdraws_and_removes_the_old_one_first()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, p =>
        {
            RemoteRig.Consented(p);
            p.SetConsent("jev", true);
        });
        rig.Providers.Sent.Clear();

        await rig.Controller.ChooseAsync("jev");

        rig.Providers.Sent.Should().Equal(
            "consent openai False", "remove openai",
            "register jev jev https://api.typesafe.ai/v1/systemone jev-latest", "consent jev True", "select jev jev-latest");
    }

    [Fact]
    public async Task A_withdrawal_the_engine_did_not_take_is_sent_again()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Providers.FailOn = "consent openai False";
        await rig.Controller.SetConsentAsync(false);
        rig.Providers.FailOn = null;
        rig.Providers.Sent.Clear();

        rig.SetEnabled(false);

        rig.Providers.Sent.Take(2).Should().Equal("consent openai False", "remove openai");
    }

    [Fact]
    public void Nothing_is_selected_until_the_engine_has_taken_the_consent_and_it_is_sent_again()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented, failOn: "consent openai True");
        rig.Providers.Sent.Should().Equal(Register);
        rig.Providers.FailOn = null;
        rig.Providers.Sent.Clear();

        rig.SetEnabled(false);
        rig.SetEnabled(true);

        rig.Providers.Sent.Should().Equal("consent openai True", "select openai gpt-6-luna");
    }

    [Fact]
    public async Task A_provider_left_while_it_was_being_registered_is_neither_consented_nor_selected()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, p => p.SetConsent("openai", true));
        var hold = new TaskCompletionSource();
        rig.Providers.HoldRegister = hold;
        var first = rig.Controller.ChooseAsync("openai");
        var second = rig.Controller.ChooseAsync(null);

        hold.SetResult();
        await first;
        await second;

        rig.Providers.Sent.Should().Equal(Register, "consent openai False", "remove openai");
    }

    [Fact]
    public async Task Withdrawing_consent_removes_the_provider_at_once()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Providers.Sent.Clear();

        await rig.Controller.SetConsentAsync(false);

        rig.Preferences.IsConsented("openai").Should().BeFalse();
        rig.Providers.Sent.Should().Equal("consent openai False", "remove openai");
    }

    [Fact]
    public async Task Another_model_name_registers_the_provider_again()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        rig.Providers.Sent.Clear();

        await rig.Controller.SetModelAsync("  my-model  ");

        rig.Providers.Sent.Should().Equal(
            "consent openai False", "remove openai",
            "register openai openai https://api.openai.com/v1/responses my-model", "consent openai True", "select openai my-model");
    }

    [Fact]
    public async Task A_blank_model_name_means_the_default()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, RemoteRig.Consented);
        await rig.Controller.SetModelAsync("x");

        await rig.Controller.SetModelAsync(" ");

        rig.Controller.Model.Should().Be("gpt-6-luna");
    }

    [Fact]
    public async Task An_unknown_stored_choice_is_treated_as_none()
    {
        using var rig = new RemoteRig(inferenceEnabled: true, p => p.Choice = "nobody");

        rig.Controller.Provider.Should().BeNull();
        rig.Providers.Sent.Should().BeEmpty();
        await rig.Controller.SetConsentAsync(true);
        rig.Providers.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_test_needs_consent_and_a_key_before_anything_is_sent()
    {
        using var unconsented = new RemoteRig(before: p => p.Choice = "openai");
        (await unconsented.Controller.TestAsync()).Should().Be(RemoteTestResult.NotConsented);

        using var keyless = new RemoteRig(before: RemoteRig.Consented);
        (await keyless.Controller.TestAsync()).Should().Be(RemoteTestResult.NoKey);
        keyless.Providers.Sent.Should().NotContain("test openai");
    }

    [Theory]
    [InlineData("succeeded", null, RemoteTestResult.Succeeded)]
    [InlineData("unreachable", null, RemoteTestResult.Offline)]
    [InlineData("timedOut", null, RemoteTestResult.TimedOut)]
    [InlineData("badReply", null, RemoteTestResult.BadReply)]
    [InlineData("providerError", null, RemoteTestResult.ProviderError)]
    [InlineData("notAllowed", null, RemoteTestResult.NotConsented)]
    [InlineData("providerError", RemoteSendIssue.BadKey, RemoteTestResult.BadKey)]
    [InlineData("providerError", RemoteSendIssue.RateLimited, RemoteTestResult.RateLimited)]
    [InlineData("providerError", RemoteSendIssue.DailyLimit, RemoteTestResult.DailyLimit)]
    [InlineData("unreachable", RemoteSendIssue.Offline, RemoteTestResult.Offline)]
    [InlineData("providerError", RemoteSendIssue.TimedOut, RemoteTestResult.TimedOut)]
    public async Task A_test_reports_what_the_engine_and_the_sender_saw(string outcome, RemoteSendIssue? issue, RemoteTestResult expected)
    {
        using var rig = new RemoteRig(before: RemoteRig.Consented);
        rig.Keys.Keys["openai"] = "sk-test";
        rig.Providers.TestOutcome = outcome;
        rig.Log.Issue = issue;

        (await rig.Controller.TestAsync()).Should().Be(expected);
    }

    [Fact]
    public async Task A_test_the_engine_refuses_or_never_answers_ends_as_a_provider_error()
    {
        using var rig = new RemoteRig(before: RemoteRig.Consented);
        rig.Keys.Keys["openai"] = "sk-test";
        rig.Providers.OnTest = id => rig.Pane.Engine.Push(new EngineDiagnosticInfo("warning", "command", "refused") { CommandId = id });
        (await rig.Controller.TestAsync()).Should().Be(RemoteTestResult.ProviderError);

        rig.Providers.OnTest = _ => { };
        var pending = rig.Controller.TestAsync();
        rig.Time.Advance(TimeSpan.FromSeconds(40));
        (await pending).Should().Be(RemoteTestResult.ProviderError);
    }
}
