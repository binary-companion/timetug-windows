# Architecture

TimeTug for Windows is a packaged WinUI 3 app (.NET 10, Windows App SDK, MSIX) over the shared `TimeTug.Engine` package. The engine decides "what and when"; this app decides how it looks and where it lives. This file records the layers, the dependency rules, who owns each feature and how the code is tested. `AGENTS.md` holds the contributing rules and points here.

## Layer map

```
src/TimeTug.Presentation/   plain net10.0: view models, the tug state machine, planning and wording, every interface to OS state and the engine
src/TimeTug.Platform/       net10.0-windows: engine host services, native helpers and the OS-state implementations
src/TimeTug.App/            WinUI 3 packaged app: views, tray, window management, composition and the SELFTEST-only self-test
tests/                      TimeTug.Presentation.Tests, TimeTug.Platform.Tests, TimeTug.Architecture.Tests, TimeTug.App.A11y
```

`TimeTug.App` references both libraries. `TimeTug.Platform` references `TimeTug.Presentation`, which has no dependency on either Windows project. `TimeTug.Platform.Tests` references Platform. `TimeTug.Presentation.Tests` and `TimeTug.Architecture.Tests` reference Presentation.

## Dependency rules

The project files, [architecture tests](../tests/TimeTug.Architecture.Tests/ArchitectureTests.cs) and [flavour tests](../tests/TimeTug.Architecture.Tests/FlavourContractTests.cs) enforce the build and dependency boundaries.

- **No Windows or native dependencies in Presentation.** Its project file names neither `windows` nor `WindowsAppSDK`. It targets plain `net10.0` and runs off Windows.
- **P/Invoke and the native engine belong only to Platform.** No `.cs` file under `src/TimeTug.Presentation` or `src/TimeTug.App` may contain `DllImport`, `LibraryImport` or `TimeTug.Engine.NativeMethods`. View models talk to `IEngineClient`, never to the engine directly.
- **MSAL and the WAM broker belong only to Platform**, behind `IBrokerClient`. Presentation, App and every test project except `TimeTug.Platform.Tests` must not mention `Microsoft.Identity`; Platform references `Microsoft.Identity.Client.Broker`.
- **No scheduling, dedup, rule or default logic in C#.** Lead time, snooze choices and dedup rules are the engine's. No file under `src/` may set a numeric `leadTime = ...`; timers are forbidden outside `src/TimeTug.Platform`. The tug state machine (`src/TimeTug.Presentation/Tug`) must use only the injected `TimeProvider` and must not read `DateTime.Now`, `Stopwatch`, `Environment.TickCount`, `TimeProvider.System`, `Task.Delay`, `Thread.Sleep` or call `.Delay()`.
- **No focus-stealing tricks.** `SignInForegroundRequester` uses only the ordinary activate call; the architecture test rejects `AttachThreadInput`, `keybd_event`, `SendInput`, `SendKeys`, `LockSetForegroundWindow`, `AllowSetForegroundWindow` and `SystemParametersInfo`. The app never runs elevated.
- **OS state sits behind injectable interfaces.** Platform implements the Presentation interfaces for session changes, notification state, monitors, UI settings and toasts. App adapts the WinUI dispatcher in `Services/DispatcherQueueDispatcher.cs`. Tests supply fakes and control time through `TimeProvider`.
- **Secrets, HTTP and logging.** All HTTP goes through `HttpClient`. Secrets stay in the Credential Locker. The app's own log entries must not carry a title, link, token, secret, password or similar (the architecture test scans the interpolation holes and operands of every `Record`/`Note` call).
- **Display strings live in `src/TimeTug.App/Strings/en-US/Resources.resw`.** The engine supplies no UI words.
- **SELFTEST is development-only.** `SELFTEST` is defined in `Debug` and `CI`, never `Release` or a Store/Direct build. Every `.cs` file under `src/TimeTug.App/SelfTest` must start with `#if SELFTEST`; self-test-only Platform helpers (`Capture/ScreenRegion`, `Capture/ScreenCapture`, `Capture/NoticeProbe`, `Capture/WindowAudit`, `Capture/KeyboardInput`, `Capture/MouseInput`, `Native/GdiScreenCopy`, and the test-only parts of `Tray/WindowsTaskbarProbe` and `Hotkey/HotkeyRegistrar`) are behind the same define. Store and Direct build only in `Release`; the flavour guard rejects any other combination. `FlavourContractTests` also checks the three manifests, their separate identities and toast COM class, and that release packages carry no alias or development files.
- **Test-only network and broker seams stay out of production paths.** `TimeTug.App.A11y` and the Windows self-test run only against development/CI builds.

## Ownership per feature

Each feature keeps its rule/state code in Presentation, its Windows implementation in Platform and its XAML and wiring in App. Tests follow the owner:

| Feature | Presentation | Platform | App |
|---|---|---|---|
| Engine boundary and state | `Engine/` (`IEngineClient`, `EngineClient`, `EngineStateModel`, `ReplaySubject`) | `WindowsEngineHost.cs`, `Native/` | composition root, `Services/` |
| Accounts and welcome | `Accounts/`, `Welcome/`, `AccountSignInFlow`, `WindowsAccountOffer`, `AccountListState` | `Auth/`, `Broker/`, `Credentials/`, `Settings/LocalSettingsWindowsAccountDismissalStore`, broker tests | `Views/WelcomeWindow*`, `Controls/AccountsListBox`, `Settings/AccountsPage` |
| Flyout and meeting list | `Flyout/` (`FlyoutViewModel`, `FlyoutText`, `FlyoutHost`, `FlyoutRow`, `MergeInfo`), `Wording/MeetingText` | `Flyout/FlyoutWindowChrome`, `FlyoutComposition` | `Flyout/FlyoutWindow.xaml*`, `Flyout/EventCard.xaml*` |
| Tug takeover | `Tug/` (`TugController`, `TugState`, `TugPlan`, `TugViewModel`, `TugAppearance`) | `Tug/TugWindowChrome`, `Tug/SecondTicker` | `Tug/` windows, setup and backdrop |
| Tray, icon and jump list | `Tray/` (`TrayViewModel`, `TrayIconPlan`, `TextCut`), `JumpList/` | `Tray/` (renderer, ticker, anchor), `JumpList/WindowsJumpListPlatform` | `Tray/`, `JumpList/` |
| Settings | `Settings/` (`SettingsShellViewModel`, pane view models including `EngineSettingsPaneViewModel`, `SettingsClient`, `SettingsHost`, `SettingsSearch`, stores) | `Settings/` (presentation and inference stores), `Hotkey/`, `OsState/` | `Settings/` pages, `Controls/`, `Services/UiHandler` |
| Chip and appearance | `Chip/`, `Settings/AppearanceResolver`, `Theming/` (`CalendarSwatch`, `NativeMenuTheme`) | `Chip/ChipWindowChrome`, `Native/WindowChrome`, `Tray/UxThemeNativeMenuTheme` | `Chip/`, `Theming/` |
| Diagnostics and remote inference | `Diagnostics/`, `Inference/` | `Diagnostics/`, `Inference/` | `Settings/` pages and composition |
| OS state and startup | `Abstractions/`, `Startup/` (`AppRuntime`, `BuildFlavour`, `QuitSequence`, `OAuthIdProvider`) | `OsState/`, `Startup/`, `Http/`, `Instance/`, `Clipboard/` | `Composition/`, `Services/` |

Presentation owns `UiDispatcherExtensions.RunOnUi`, the engine-settings pane base and shared meeting wording. App owns `UiHandler.RunAsync`. Platform provides screenshot capture under `#if SELFTEST`.

## Test strategy

- **Unit tests — `TimeTug.Presentation.Tests`.** Drive view models and state machines against shared fakes in `tests/TimeTug.Presentation.Tests/Support/` (`FakeEngineClient`, `States`, `FakeIntent`) and `Welcome/Fakes.cs` (`FakeSubject`, `ImmediateDispatcher`, `ReswLocalizer`); the tests run off Windows. They cover account and welcome flows, flyout/tug/tray wording, settings panes and patches, jump lists, diagnostics, inference and source generation behavior. Tests run with `-p:Platform=ARM64` or `x64`; the libraries and tests are AnyCPU.
- **Platform tests — `TimeTug.Platform.Tests`.** Cover the Windows services behind the interfaces, the engine host, native wrappers and the tray icon renderer. `tests/TimeTug.Platform.Tests/data/tray-digit-*.png` are golden images for the minute digit (compared within 2 of 255 per channel and never rewritten by a normal test run); the tray digit goldens are the regression net for tray glyph work. The OS smoke tests run only with `TIMETUG_OS_SMOKE=1` on a signed-in desktop.
- **Architecture tests — `TimeTug.Architecture.Tests`.** Enforce the dependency and flavour contracts listed above, the SELFTEST guards, provider-logo provenance and the log-scrubbing rule. They are plain text/project scans, so they run on any platform. The repository's PowerShell and shell script tests (`scripts/vm/tests`, `scripts/ci/tests`, `scripts/release/tests`) run alongside them in the architecture CI job.
- **App self-tests — `TimeTug.App/SelfTest` (SELFTEST builds only).** Each scenario in `SelfTest/Scenarios` drives the real app composition (`TugRig` or `EngineRig`) through UI Automation, the real native engine on its manual clock, or scripted fakes, and records named checks, notes and screenshots in `result.json`. `ScenarioUi` holds the UI-Automation helpers (including `Unnamed`, which also walks open popups), `ScenarioWait.UntilAsync` is the shared wall-clock condition poll used by rigs and scenarios, and `scripts/ci/selftest-scenarios.txt` lists every scenario name, minimum screenshot count and timeout (the contracts check keeps the list and scenario classes in sync). Run them on Windows with `scripts/vm/vm-selftest.sh <scenario>|all`, or `scripts/ci/run-selftest.ps1`; `docs/development.md` describes the VM workflow and the screenshot/check conventions. `tests/TimeTug.App.A11y` holds the axe-windows accessibility scenario.
- **Build gates.** `scripts/verify.ps1 -Platform <x64|ARM64>` builds and runs the solution tests for one architecture; release flavours are built and checked by `scripts/release/build-release-msix.ps1` and `scripts/ci/check-release-package.ps1`. Keep `scripts/ci/selftest-scenarios.txt` unchanged when working on refactors that must preserve behaviour.
