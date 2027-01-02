#if SELFTEST
using Microsoft.Extensions.DependencyInjection;
using TimeTug.App.Settings;
using TimeTug.App.Theming;
using TimeTug.App.Views;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Settings;
using TimeTug.Presentation.Telemetry;
using Pkg = TimeTug.Engine;

namespace TimeTug.App.SelfTest.Scenarios;

/// <summary>
/// Scenario <c>settings-privacy</c>: the question whether TimeTug may share and the Privacy pane, over the real app and the real native engine (testing mode).
/// The answers are kept in memory, and the scripted host offers no way out to a network, so nothing is sent.
/// </summary>
internal static class SettingsPrivacyScenario
{
    public const string Name = "settings-privacy";

    public static async Task<SelfTestResult> RunAsync(SelfTestOptions options, CancellationToken cancellation)
    {
        await using var rig = await EngineRig.StartAsync(options, cancellation);
        var run = rig.Run;
        if (!rig.Ready)
        {
            return rig.Finish();
        }

        var model = rig.Shell.Services.GetRequiredService<TelemetryModel>();
        run.Check(model.NeedsAnswer && !model.SharesSummaries && !model.SharesCrashReports, "before the question nothing is shared");

        // The question, as someone who already uses TimeTug sees it.
        var closed = false;
        var question = new SharingWindow(new SharingQuestion(model), rig.Shell.Services.GetRequiredService<ILocalizer>(), rig.Shell.Services.GetRequiredService<ThemeService>());
        question.Closed += (_, _) => closed = true;
        question.Activate();
        await rig.Settle(1200);
        run.Check(!question.View.Summaries.IsOn && !question.View.CrashReports.IsOn, "both switches of the question start off");
        run.Check(ScenarioUi.Unnamed(question).Count == 0, "every control of the question has a name: " + string.Join(", ", ScenarioUi.Unnamed(question)));
        await run.ShotAsync(question, "question");
        question.View.CrashReports.IsOn = true;
        run.Check(model.NeedsAnswer, "moving a switch is not an answer yet");
        run.Check(ScenarioUi.Invoke(question, "Continue"), "Continue is pressed");
        run.Check(await rig.WaitFor(() => closed), "and closes the question");
        run.Check(model.Choices == new TelemetryChoices(Pkg.TelemetryConsent.Denied, Pkg.TelemetryConsent.Granted), "the answer is what the switches said");

        // Settings > Privacy shows the same answer.
        var window = await rig.OpenSettingsAsync(SettingsPane.Privacy);
        if (window?.CurrentPage is not PrivacyPage page)
        {
            run.Check(false, "the Privacy page is shown");
            return rig.Finish();
        }

        run.Check(!page.Summaries.IsOn && page.CrashReports.IsOn, "the pane shows the answer");
        await rig.Settle(1200);
        run.Check(ScenarioUi.Unnamed(window).Count == 0, "every control of the pane has a name: " + string.Join(", ", ScenarioUi.Unnamed(window)));
        await run.ShotAsync(window, "pane");
        page.Summaries.IsOn = true;
        run.Check(model.SharesSummaries && model.SharesCrashReports, "a switch changes its own answer only");

        // The real engine answers: what it holds, an export and a deletion.
        var preview = await model.PreviewTextAsync();
        run.Check(preview.Contains('{', StringComparison.Ordinal), "the engine shows what would be sent");
        run.Check(!preview.Contains("conn-1", StringComparison.Ordinal) && !preview.Contains('@', StringComparison.Ordinal), "without an account or an address in it");
        var path = Path.Combine(run.Folder, "telemetry-export.json");
        await model.ExportAsync(path);
        run.Check(File.Exists(path) && model.Message == "Exported.", "the export is written: " + model.Message);
        await model.DeleteAllAsync();
        run.Check(model.Message == "Deleted.", "the data is deleted: " + model.Message);
        page.Summaries.IsOn = false;
        page.CrashReports.IsOn = false;
        run.Check(!model.NeedsAnswer && !model.SharesSummaries && !model.SharesCrashReports, "both can be turned off again");
        return rig.Finish();
    }
}
#endif
