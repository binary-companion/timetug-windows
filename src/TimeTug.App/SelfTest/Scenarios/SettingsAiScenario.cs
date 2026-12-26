#if SELFTEST
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using TimeTug.App.Settings;
using TimeTug.Presentation.Inference;
using TimeTug.Presentation.Settings;

namespace TimeTug.App.SelfTest.Scenarios;

/// <summary>
/// Scenario <c>settings-ai</c>: the real Settings window on the AI pane over the real app and the real native engine (testing mode). The
/// person turns the duplicate finder on, chooses a service and allows sending, and the engine's own published state is checked to echo
/// it. The scripted host offers no way out to a network and keeps no key, so nothing is sent anywhere and the rules still decide.
/// </summary>
internal static class SettingsAiScenario
{
    public const string Name = "settings-ai";

    public static async Task<SelfTestResult> RunAsync(SelfTestOptions options, CancellationToken cancellation)
    {
        await using var rig = await EngineRig.StartAsync(options, cancellation, "google-calendar-list-swatches.json");
        var run = rig.Run;
        if (!rig.Ready)
        {
            return rig.Finish();
        }

        var window = await rig.OpenSettingsAsync(SettingsPane.Ai);
        run.Check(window is not null, "the Settings window opens on AI");
        if (window?.CurrentPage is not AiPage page)
        {
            run.Check(false, "the AI page is shown");
            return rig.Finish();
        }

        page.DuplicatesToggle.IsOn = false;
        run.Check(await rig.WaitFor(() => rig.Latest is { Settings.InferenceEnabled: false }), "the duplicate finder is off");
        run.Check(await rig.WaitFor(() => page.Service.Visibility == Visibility.Collapsed), "and no service settings are shown");

        page.DuplicatesToggle.IsOn = true;
        run.Check(await rig.WaitFor(() => rig.Latest is { Settings.InferenceEnabled: true }), "turning it on reaches the engine");
        run.Check(await rig.WaitFor(() => page.Service.Visibility == Visibility.Visible), "and the service picker appears");
        page.Choices.SelectedIndex = 0;
        run.Check(await rig.WaitFor(() => page.Provider.Visibility == Visibility.Collapsed), "with no service chosen there is nothing to configure");
        await rig.Settle(1200);
        await run.ShotAsync(window, "ai-none");

        page.Choices.SelectedIndex = 1;
        run.Check(await rig.WaitFor(() => page.Provider.Visibility == Visibility.Visible), "choosing a service shows its consent, key and model");
        run.Check(page.Consent.IsChecked == false && !page.Test.IsEnabled, "sending is not allowed until the person says so, and there is nothing to test");
        run.Check((string)page.Consent.Content == "Send these details to OpenAI" && page.ModelName.Text == "gpt-6-luna", "named for the service: " + page.Consent.Content + ", model " + page.ModelName.Text);
        await rig.Settle(1200);
        await run.ShotAsync(window, "ai-openai");

        run.Check(ScenarioUi.Unnamed(window).Count == 0, "every control has a name: " + string.Join(", ", ScenarioUi.Unnamed(window)));

        page.Choices.SelectedIndex = 0;
        run.Check(await rig.WaitFor(() => rig.Shell.Services.GetRequiredService<IRemoteInferencePreferences>().Choice is null), "the choice is cleared again");
        page.DuplicatesToggle.IsOn = false;
        await rig.WaitFor(() => rig.Latest is { Settings.InferenceEnabled: false });
        return rig.Finish();
    }
}
#endif
