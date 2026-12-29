#if SELFTEST
using Microsoft.UI.Xaml;
using TimeTug.Platform.Broker;
using TimeTug.Presentation.Accounts;
using TimeTug.Presentation.Welcome;

namespace TimeTug.App.SelfTest.Scenarios;

/// <summary>
/// Scenario <c>welcome-brokered</c>: a first run over the real engine with a scripted Windows account broker and recorded Graph answers. The welcome window
/// opens by itself on "Welcome to TimeTug"; Get started shows "Connect your calendars": the box holds the Windows account as its first row (the Microsoft logo, the
/// email, "Ready to connect" and what Windows will do), and nothing but the listing has been asked of Windows. Continue asks for the Windows dialog. Closing it leaves
/// the window on step 2 with the row saying "Not connected. Choose Continue to try again.", no error words and "Use your browser instead"; allowing it connects the
/// account (an ordinary Microsoft row with the Microsoft logo) and moves to step 3, which lists the account's calendars (the real engine's, from the recorded Graph answers)
/// with their Tug switches; a switch is saved by the real engine, and Continue goes on to step 4 (start at sign-in and the taskbar card). A second pass shows that an account
/// added with "+" first lets Continue go on with no Windows dialog, and that Done on step 4 closes the window. Controls are pressed through UI Automation, so their names are exercised too.
/// </summary>
internal static class WelcomeBrokeredScenario
{
    public const string Name = "welcome-brokered";

    public static async Task<SelfTestResult> RunAsync(SelfTestOptions options, CancellationToken cancellation)
    {
        await using var rig = await EngineRig.StartBrokeredAsync(options, cancellation);
        if (!rig.Ready)
        {
            return rig.Finish();
        }

        var run = rig.Run;
        run.Check(await rig.WaitFor(() => rig.Shell.Welcome is not null), "the welcome window opens by itself on a first run");
        if (rig.Shell.Welcome is not { } window)
        {
            return rig.Finish();
        }

        await SelfTestRunner.WaitForFrameAsync(window, cancellation);
        var model = window.ViewModel;
        var box = window.AccountsList;

        // ---- step 1: the listing runs while it is up ------------------------------------------------------------------------------------
        run.Check(model.Step == WelcomeStep.Intro, "the window starts on \"Welcome to TimeTug\"");
        run.Check(await rig.WaitFor(() => rig.Broker.Calls.Contains("list")), "Windows was asked which accounts it lists: " + string.Join(", ", rig.Broker.Calls));
        run.Check(rig.Broker.Calls.All(c => c == "list"), "and nothing else: no token, no dialog: " + string.Join(", ", rig.Broker.Calls));
        run.Check(ScenarioUi.Unnamed(window).Count == 0, "every control has an automation name: " + string.Join(", ", ScenarioUi.Unnamed(window)));
        await rig.Settle(600);
        await run.ShotAsync(window, "intro");

        // ---- step 2: the Windows account is the box's first row ---------------------------------------------------------------------------
        run.Check(ScenarioUi.Invoke(window, "Get started"), "Get started is pressed");
        run.Check(await rig.WaitFor(() => model.Step == WelcomeStep.Connect), "the window shows \"Connect your calendars\"");
        run.Check(await rig.WaitFor(() => model.Accounts.WindowsAccountOffered), "the Windows account is offered: Windows listed one");
        run.Check(model.CanContinue && window.Continue.IsEnabled, "Continue is enabled");
        run.Check(box.EmptyLineText.Visibility == Visibility.Collapsed, "the box is not empty: the Windows account is its first row");
        run.Check(await rig.WaitFor(() => AccountsListUi.Container(box, AccountsViewModel.WindowsOfferRowId) is not null && AccountsListUi.ItemPeer(box, AccountsViewModel.WindowsOfferRowId) is not null),
            "the row is on screen");
        run.Check(AccountsListUi.RowNames(box).SequenceEqual(["Microsoft, me@example.com, Ready to connect. Windows will ask you to allow TimeTug when you continue."]),
            "the row reads as provider, name and status: " + string.Join(" | ", AccountsListUi.RowNames(box)));
        run.Check(AccountsListUi.RowLogo(box, AccountsViewModel.WindowsOfferRowId) is { Name: "Microsoft logo", Drawn: true }, "the row shows the Microsoft logo");
        run.Check(AccountsListUi.ExposesListPatterns(box), "the list exposes the Selection pattern and the row the SelectionItem pattern: " + AccountsListUi.ListPatternReport(box).Detail);
        run.Check(rig.Latest is { Accounts.Count: 0 }, "nothing is connected yet: the row is not an account");
        run.Check(rig.Broker.Calls.All(c => c == "list"), "still nothing but the listing has gone to Windows: " + string.Join(", ", rig.Broker.Calls));
        run.Check(ScenarioUi.Unnamed(window).Count == 0, "every control has an automation name: " + string.Join(", ", ScenarioUi.Unnamed(window)));
        await rig.Settle(900);
        await run.ShotAsync(window, "connect");

        // ---- Continue, and the person closes the Windows dialog ------------------------------------------------------------------------------
        rig.Broker.Interactive = new BrokerOutcome.Cancelled();
        run.Check(ScenarioUi.Invoke(window, "Continue"), "Continue is pressed");
        run.Check(await rig.WaitFor(() => rig.Broker.Calls.Contains("interactive:WindowsAccount")), "the broker was asked for the Windows account dialog: " + string.Join(", ", rig.Broker.Calls));
        run.Check(await rig.WaitFor(() => !model.Accounts.IsBusy), "the attempt ends when the dialog is closed");
        await rig.Settle(600);
        run.Check(model.Step == WelcomeStep.Connect, "the window stays on step 2");
        run.Check(model.Accounts.ErrorText is null && model.Accounts.SignInFailureText is null && box.ErrorLine.Text.Length == 0, "no error words");
        run.Check(model.CanContinue && window.Continue.IsEnabled, "Continue can be pressed again");
        run.Check(box.BrowserFallbackLink.Visibility == Visibility.Visible && box.BrowserFallbackLink.Content is "Use your browser instead", "\"Use your browser instead\" is offered");
        run.Check(rig.Latest is { Accounts.Count: 0 }, "no account was added");
        run.Check(AccountsListUi.RowNames(box).SequenceEqual(["Microsoft, me@example.com, Not connected. Choose Continue to try again."]),
            "the row stays and says so: " + string.Join(" | ", AccountsListUi.RowNames(box)));
        await rig.Settle(900);
        await run.ShotAsync(window, "declined");

        // ---- Continue again, and the person allows -----------------------------------------------------------------------------------------
        rig.Broker.Interactive = null;
        run.Check(ScenarioUi.Invoke(window, "Continue"), "Continue is pressed again");
        run.Check(await rig.WaitFor(() => model.Step == WelcomeStep.Connected), "the window moves to step 3");
        run.Check(await rig.WaitFor(() => rig.Latest is { Accounts: [{ CalendarCount: 3 }] }), "the brokered account has three calendars");
        run.Check(await rig.WaitFor(() => model.Accounts.ConnectedAccounts is [{ KindName: "Microsoft", Name: "me@example.com", StatusText: "Connected" }]),
            "step 3 lists the account: " + string.Join(" | ", model.Accounts.ConnectedAccounts.Select(a => a.KindName + " " + a.Name + " " + a.StatusText)));
        run.Check(model.Accounts.ListAccounts is [{ Mark: TimeTug.Presentation.Accounts.ProviderMark.Microsoft, LogoAutomationName: "Microsoft logo", AutomationName: "Microsoft, me@example.com, Connected" }],
            "it is an ordinary Microsoft row with the Microsoft logo and no tag: " + string.Join(" | ", model.Accounts.ListAccounts.Select(a => a.AutomationName)));
        run.Check(await rig.WaitFor(() => model.Accounts.NextMeetingText.Contains("Design review", StringComparison.Ordinal) && model.Accounts.NextMeetingText.Contains("2:30", StringComparison.Ordinal)),
            "and the next meeting: " + model.Accounts.NextMeetingText);
        run.Check(rig.Latest is { Accounts: [{ KindId: "microsoft-brokered", Status: "ok" }] }, "the engine holds one brokered account that is connected");
        // Step 3 lists the calendars the real engine found for the account, with the switches Settings > Calendars has.
        var list = window.CalendarsList;
        run.Check(await rig.WaitFor(() => model.Calendars is { IsEmpty: false }), "the engine lists the account's calendars");
        var section = model.Calendars!.Sections is [var first, ..] ? first : null;
        run.Check(section is { Title: "Microsoft", SubtitleText: "· me@example.com · connected directly", Problem: null }, "under a Microsoft header with the account's address and no problem line: " + section?.Title + " " + section?.SubtitleText);
        var team = model.Calendars.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Rows).FirstOrDefault(r => r.Title == "Team");
        run.Check(team is { Tugs: false, IsShown: true } && model.Calendars.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Rows).All(r => !r.Tugs), "nothing is preset to tug, and the calendars are shown");
        run.Check(team is not null && list.ControlsOf(team.Key) is not null && list.Visibility == Visibility.Visible, "each calendar has its check box and Tug switch on screen");
        run.Check(window.ConnectedContinue.Visibility == Visibility.Visible && window.Done.Visibility == Visibility.Collapsed && !model.ShowLaunchAtLogin, "the button is Continue and the last step's controls are not shown yet");
        run.Check(ScenarioUi.Unnamed(window).Count == 0, "every control has an automation name: " + string.Join(", ", ScenarioUi.Unnamed(window)));
        await rig.Settle(900);
        await run.ShotAsync(window, "connected");
        run.Check(team is not null && list.ControlsOf(team.Key) is { } teamControls && ScenarioUi.Toggle(teamControls.Tug), "Team's Tug switch is turned on through UI Automation");
        run.Check(await rig.WaitFor(() => team is not null && rig.Latest is { } state && state.Settings.TakeoverCalendarKeys.Contains(team.Key)), "the real engine stored it: " + string.Join(", ", rig.Latest?.Settings.TakeoverCalendarKeys ?? new HashSet<string>()));
        run.Check(team is not null && list.ControlsOf(team.Key) is { Tug.IsOn: true }, "and the switch shows it");

        // Step 4: Continue goes on. The app's own welcome window (not a scripted one) offers the recommended taskbar card, and Windows is asked about the startup task now.
        run.Check(ScenarioUi.Invoke(window.ConnectedContinue), "Continue is pressed on step 3");
        run.Check(await rig.WaitFor(() => model.Step == WelcomeStep.Handy), "the window moves to step 4, Keep TimeTug handy");
        window.TaskbarStepCard.StartBringIntoView();
        run.Check(window.TaskbarStepCard.Visibility == Visibility.Visible && window.TaskbarSettingsButton.Visibility == Visibility.Visible, "step 4 shows the keep-TimeTug-in-view card with its button");
        run.Check(window.GuideAsset == "Assets/taskbar-guide.gif" && window.TaskbarGuidePicture.Source is Microsoft.UI.Xaml.Media.Imaging.BitmapImage, "and the animated guide");
        run.Check(window.Done.Visibility == Visibility.Visible && model.ShowLaunchAtLogin, "with Done and the start-at-sign-in checkbox");
        run.Check(ScenarioUi.Unnamed(window).Count == 0, "every control on step 4 has an automation name: " + string.Join(", ", ScenarioUi.Unnamed(window)));
        run.Check(rig.Host.Secrets.Calls.Count == 0, "no credential was stored for it: " + string.Join(", ", rig.Host.Secrets.Calls));
        run.Check(rig.Broker.Calls.Count(c => c == "interactive:WindowsAccount") == 2, "the broker saw exactly the two dialogs: " + string.Join(", ", rig.Broker.Calls));
        await rig.Settle(900);
        await run.ShotAsync(window, "handy");

        // ---- a second first run: an account added with + first, then Continue asks Windows for nothing ------------------------------------
        var second = await SecondPassAsync(rig, window, cancellation);
        run.Check(second, "(second pass) Continue with the Windows account already added goes on without a Windows dialog");
        return rig.Finish();
    }

    // Removes the account and opens the first-run window again, the way the tray does when there is no account.
    private static async Task<bool> SecondPassAsync(EngineRig rig, TimeTug.App.Views.WelcomeWindow first, CancellationToken cancellation)
    {
        var run = rig.Run;
        var dialogsBefore = rig.Broker.Calls.Count(c => c.StartsWith("interactive", StringComparison.Ordinal));

        first.Close();
        await rig.Client.RemoveAccountAsync(rig.Latest!.Accounts[0].ConnectionId);
        if (!run.Check(await rig.WaitFor(() => rig.Latest is { Accounts.Count: 0 }), "(second pass) the engine removed the account"))
        {
            return false;
        }

        rig.Shell.ShowWelcome();
        if (!run.Check(await rig.WaitFor(() => rig.Shell.Welcome is not null), "(second pass) the welcome window opens again"))
        {
            return false;
        }

        var window = rig.Shell.Welcome!;
        await SelfTestRunner.WaitForFrameAsync(window, cancellation);
        var model = window.ViewModel;
        var box = window.AccountsList;
        run.Check(ScenarioUi.Invoke(window, "Get started"), "(second pass) Get started");
        run.Check(await rig.WaitFor(() => model.Accounts.WindowsAccountOffered), "(second pass) the Windows account is offered again (removing it from the engine is not a dismissal)");
        run.Check(model.Accounts.ListAccounts is [{ IsPending: true, StatusText: "Ready to connect" }], "(second pass) its row is in the box again, ready to connect");
        run.Check(await rig.WaitFor(() => window.Continue.IsEnabled), "(second pass) Continue is enabled");
        await rig.Settle(900);
        await run.ShotAsync(window, "second-connect");

        // An account is added with + (the Microsoft picker, answered by the scripted broker): it is the Windows account, so nothing is offered any more.
        run.Check(await AccountsListUi.ChooseAsync((c, ms) => rig.WaitFor(c, ms), box, "Connect Microsoft"), "(second pass) Microsoft is chosen from the + menu");
        run.Check(await rig.WaitFor(() => rig.Broker.Calls.Contains("interactive:PickAccount")), "(second pass) the broker was asked for the account picker: " + string.Join(", ", rig.Broker.Calls));
        run.Check(await rig.WaitFor(() => rig.Latest is { Accounts.Count: 1 }), "(second pass) the account is added");
        run.Check(await rig.WaitFor(() => model.Accounts.ListAccounts is [{ StatusText: "Connected" }] && !model.Accounts.WindowsAccountOffered), "(second pass) the row shows it connected and nothing is offered");
        run.Check(model.Step == WelcomeStep.Connect, "(second pass) the window stays on step 2");
        var calls = rig.Broker.Calls.Count;

        run.Check(await rig.WaitFor(() => window.Continue.IsEnabled), "(second pass) Continue is enabled");
        run.Check(ScenarioUi.Invoke(window, "Continue"), "(second pass) Continue is pressed");
        run.Check(await rig.WaitFor(() => model.Step == WelcomeStep.Connected), "(second pass) the window moves to step 3");
        await rig.Settle(600);
        run.Check(rig.Broker.Calls.Count == calls, "(second pass) Continue asked Windows for nothing: " + string.Join(", ", rig.Broker.Calls.Skip(calls)));
        run.Check(rig.Broker.Calls.Count(c => c.StartsWith("interactive", StringComparison.Ordinal)) == dialogsBefore + 1, "(second pass) the only new dialog was the picker");
        return await WelcomeWalk.FromConnectedToDoneAsync(rig, window, "second");
    }
}
#endif
