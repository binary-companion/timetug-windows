# Windows manual test checklist (slices 1 to 3, the countdown chip and the jump list)

Every check a person has to do for slices 1 to 3: real accounts, real monitors, how it feels. The self-test scenarios (`docs/development.md`) already cover everything that can be scripted; each check below says what automation covers and what is left for you. The list grows with each slice.

## Before you start

**Get a build.** CI builds the development package for both architectures on every pull request and every merge to `main` and uploads it as a workflow artifact for 14 days:

| Artifact | For |
|---|---|
| `msix-x64` | an Intel or AMD PC |
| `msix-arm64` | an ARM PC, and the Parallels Windows 11 VM |

Each holds the package, its dependencies, `dev.cer` (the public part of a throwaway certificate; the key was deleted by the build), `vm-install.ps1`, `commit.txt` (the commit it was built from) and a short `README.txt`.

```
gh run list --repo binary-companion/timetug-windows --branch main --limit 3          # pick a green run
gh run download <run-id> --repo binary-companion/timetug-windows --name msix-x64 --dir msix-x64
```

**Install it** from an elevated PowerShell (it trusts the certificate, then installs for you):

```
powershell -ExecutionPolicy Bypass -File .\msix-x64\vm-install.ps1
```

The PC needs the .NET 10 desktop runtime for its architecture. Start TimeTug from the Start menu (TimeTug Dev). `vm-install.ps1 -Stage Uninstall` removes the package and the trusted certificate; a clean uninstall deletes the app's data, so the next install starts with no accounts. The certificate is valid 15 days from the build, so an artifact stays installable for its whole 14-day retention.

**On the Parallels VM** (no real hardware needed for most of the VM-only checks): `scripts/vm/vm-selftest.sh --artifact msix-arm64` installs the artifact there and runs the self-test; `scripts/vm/vm-run.sh --user ...` and `scripts/vm/vm-screenshot.sh <file.png>` help to look around. The VM has one display and cannot be locked or unplugged by a script, so the checks that need real displays, a real lock screen, Narrator or a real tray click are marked for a real PC.

**Accounts you need:** a Google account and a Microsoft account (any, ideally with a calendar that has events), and an iCloud account with an app-specific password (create one at <https://account.apple.com> under Sign-In and Security, App-Specific Passwords). Google and Microsoft sign-in also need the OAuth ids in `%LOCALAPPDATA%\TimeTug\dev-oauth.json` (`docs/development.md`, "OAuth client ids for local builds"; copy the file onto the PC, never paste or print it). Without it those two rows show "isn’t set up in this build".

**A meeting that is due soon.** The tug appears 60 seconds before a meeting starts. Create an event on a connected calendar that starts about 3 minutes from now (not all-day), and put a conferencing link in its location or description: a Zoom (`https://zoom.us/j/...`), Google Meet (`https://meet.google.com/...`) or Teams (`https://teams.microsoft.com/l/meetup-join/...`) link. For quick checks of the screen itself use Test tug (tray menu or the welcome window) instead.

**Recording.** Tick one box per check, write the date and the commit from `commit.txt` of the artifact you used, and note anything odd. Commit the filled-in file to a branch so the results are kept; a failed check becomes an issue.

Legend for **Automated**: the scenario name is the `--selftest` scenario in `src/TimeTug.App/SelfTest/Scenarios` (listed in `scripts/ci/selftest-scenarios.txt`); it runs in CI on x64 and ARM64 and on the VM with `scripts/vm/vm-selftest.sh <scenario>`. "Partly" says what a person still has to look at. "Not automated" means no script can do it.

---

## 1. First run

### 1.1 The welcome window appears with no accounts

- **Build:** `msix-x64` (or `msix-arm64`), fresh install (uninstall first if you had it).
- **Do:** start TimeTug from the Start menu. Press Get started.
- **Expect:** a normal window titled TimeTug opens in the middle of the screen, with a taskbar button, on "Welcome to TimeTug" with the line about connecting a calendar and one button, Get started. Get started shows "Connect your calendars" (step 2 of 4; the four steps are Welcome, Connect your calendars, You’re connected and Keep TimeTug handy, with no back button): the accounts box and its `+ -` bar (on a PC signed in to Windows with a Microsoft account the box already holds that account as its first row, "Microsoft", the email, "Ready to connect" and "Windows will ask you to allow TimeTug when you continue.", see 2.6; otherwise it shows the empty line "No accounts yet. Choose + to add one."; there is no switch and no explanation line under the box), a Continue button (enabled when the box has that row, because Continue connects it; disabled with nothing to continue to otherwise) and the Skip for now link. `+` opens a menu: Microsoft, Google, iCloud, iCal link, Other (CalDAV). Microsoft and Google are greyed "isn’t set up in this build" when `dev-oauth.json` is absent, and enabled when it exists.
- **Automated:** partly. `welcome` (all four steps, an account added through a scripted provider, screenshots), `welcome-local-only`, `welcome-brokered`, `welcome-dismissed` and `startup` (the real composition root and the real engine, welcome window with no account) pass in CI. Left for you: the real Start-menu launch on a real desktop, and the look.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 1.2 Closing the window keeps TimeTug running; a second start does nothing

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** from 1.1 select "Skip for now" (or close the window). Look for the tray icon. Start TimeTug again from the Start menu.
- **Expect:** the process keeps running and the icon stays near the clock. The second start shows no window and its process ends by itself (Task Manager shows one TimeTug).
- **Automated:** partly. `AppInstanceService` has unit tests over a fake registry, and the `second-launch` self-test starts the packaged app again through its alias (exit code 0 in about a second, one process left, held until startup finished, ignored while a tug shows). Left for you: the real Start-menu launch and the tray.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 1.3 An account is already configured: the window does not appear

- **Build:** `msix-x64` (or `msix-arm64`), after one of the sign-ins in section 2 succeeded.
- **Do:** quit TimeTug from the tray menu (check 5.4), then start it again from the Start menu.
- **Expect:** no welcome window. The tray icon appears and its tooltip names the next meeting. Left-click on the icon opens the flyout (see 5.6); with no account it opens the welcome window instead.
- **Automated:** partly. `AppRuntimeTests` cover "welcome only when the first state has no accounts"; the `startup` scenario covers the no-account case. Not automated: a restart with a real stored account.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

---

### 1.4 You’re connected: choose which calendars tug

- **Build:** `msix-x64` (or `msix-arm64`), fresh install, a real account with several calendars (ideally one shared or secondary calendar besides the main one).
- **Do:** (a) go through the welcome window, connect the account and press Continue on "Connect your calendars". (b) Turn one calendar's Tug switch on, clear another calendar's check box, turn the account's All switch on. Open Settings > Calendars from the tray while the welcome window is still open and compare. (c) Close the window with the X (do not press Continue) and open Settings > Calendars again. (d) Start again from a fresh install, reach the same step and press "Add another". (e) With a second account whose sign-in has expired (see 5.9), look at the step. (f) Make the window as narrow as it goes, then switch Windows to light mode, to dark mode and to a contrast theme. (g) Use only the keyboard, then Narrator.
- **Expect:** (a) the heading "You’re connected", the line "Choose which calendars are allowed to tug you away from your work.", then one card per account: a header (the provider’s icon, its name and the address), an "All calendars" row with an All switch, and each calendar with a check box in its own colour, its name and a Tug switch; every Tug switch is off (nothing is preset); under the list the next meeting, Add another, Test tug and the Continue button (not Done). (b) each change is kept at once, there is no Save: Settings > Calendars shows the same switches; turning Tug on for a calendar that was hidden shows it; clearing a check box turns that calendar’s Tug off and greys its switch (the same rules as Settings). The subscribed and system calendars are not listed here (they are in Settings > Calendars). (c) both choices are still there. (d) Settings opens on Accounts and the window closes; the new account’s calendars are in Settings > Calendars. (e) the account that needs the person has "Sign in again" under its header. (f) the list shrinks to the window, nothing scrolls sideways; text, switches and the colour boxes are readable in every theme (under a contrast theme the boxes use the system colours, not the calendars’). (g) Tab reaches every check box and switch; each has a name Narrator reads ("Tug for Work", "Show Work in list", "Tug for every calendar in you@example.com"); the account headers are headings; Continue is where focus lands when the step appears. Nothing about starting at sign-in or the taskbar has happened yet (Task Manager > Startup apps does not list TimeTug until step 4).
- **Automated:** partly. `welcome` (the scripted list: texts, names, the switches changed through UI Automation and saved as engine settings patches, the All switch, hiding a calendar, an account that needs signing in again, an account that appears while the step is open, a narrow window), `welcome-brokered` (the real engine’s calendars from recorded Microsoft Graph answers, a Tug switch stored by the real engine), `welcome-dismissed`, `welcome-local-only`, `settings-appearance` (the step in light, dark and a contrast theme) and `CalendarsViewModelTests` / `WelcomeFourStepsTests` pass in CI; axe round 2 scans the step. Left for you: a real account’s calendars, the look in every theme, the keyboard walk and Narrator.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 1.5 Keep TimeTug handy: start at sign-in and show TimeTug in the taskbar

- **Build:** `msix-x64` (or `msix-arm64`), fresh install, a PC where TimeTug has never been turned on in Settings > Personalization > Taskbar > Other system tray icons (a new install is off, the icon sits behind the `^` arrow).
- **Do:** (a) go through the welcome window, press Continue on "You’re connected" and, on "Keep TimeTug handy", scroll to the card "Recommended: keep TimeTug in view". (b) Watch the picture for one full loop, then press "Show TimeTug in the taskbar". (c) In the page that opens, open Other system tray icons and turn TimeTug On. (d) Look at the taskbar corner. (e) Turn TimeTug Off again, then in TimeTug open Settings > General and press "Taskbar settings" under App. (f) Turn Windows animations off (Settings > Accessibility > Visual effects > Animation effects) and open the welcome window again (tray icon with no account, or a fresh install). (g) Make the welcome window as narrow as it goes, then switch Windows to light mode, to dark mode and to a contrast theme.
- **Expect:** (a) the card has two numbered steps ("Select Show TimeTug in the taskbar to open the setting." and "Under Other system tray icons, turn TimeTug on."), the line about dragging the icon out of the arrow, the button and a picture of Windows Settings. (b) the picture loops by itself (about 8 seconds: the list opens, TimeTug goes from Off to On); the button opens Windows Settings straight on Personalization > Taskbar. (c) the toggle works and (d) the TimeTug icon is now shown on the taskbar, not behind the arrow. (e) the same page opens from Settings > General. (f) the picture is still and shows TimeTug On. (g) the card and picture shrink to the window with no sideways scrolling; text and the button are readable in every theme (the picture is a recording of the dark Settings page in every theme). If Windows Settings cannot be opened nothing crashes: the card says "Couldn’t open Windows Settings. Open Settings, then Personalization, then Taskbar." and `timetug.log` has a `taskbar` warning without content. Narrator reads the card’s heading, the steps, the button and the picture’s description ("Guide. In Windows Settings, open Personalization, then Taskbar...").
- **Automated:** partly. `welcome` (the step, the card, its texts and names, the button opening `ms-settings:taskbar` through a recording launcher, a refused launch and its log entry, the looping bitmap, the still with animations off, a narrow window), `welcome-brokered` (the app’s own window) and `settings-general` (the Taskbar settings button, its error, search) pass in CI; axe round 14 scans the step. The recording itself was made on the Windows 11 ARM VM (`docs/development.md`). Left for you: Windows really opening the page on a real PC, the icon moving to the taskbar, the contrast themes, and watching the loop.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

## 2. Real accounts

### 2.1 Google sign-in

- **Build:** `msix-x64` (or `msix-arm64`) with `dev-oauth.json` containing a Google client.
- **Do:** welcome window, Get started, `+` > Google. Your default browser opens; sign in and allow calendar access. Come back to TimeTug.
- **Expect:** while waiting the window says "Waiting for your browser…" under the box and offers Cancel, and `+` and `-` are disabled. When the browser has finished the account is a row in the box ("Google, you@example.com, Connected") and the window stays on "Connect your calendars"; Continue is enabled. Continue moves to "You’re connected" with a line like "Google · you@example.com · 3 calendars" and "Next: <meeting> at <time>". A Google event you create for later today shows up as the next meeting within about a minute.
- **Automated:** partly. `welcome` drives the whole window with a scripted provider; the recorded Google responses run through the real engine in `tug-late-return`. Not automated: the real browser sign-in and the loopback redirect.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.2 Cancelling or failing a browser sign-in

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** start Google sign-in, then either press Cancel in TimeTug, or close the browser tab, or deny access.
- **Expect:** TimeTug returns to the provider list with a clear message ("Couldn’t connect to Google. Check your details and try again." when it failed); nothing hangs; you can start again; the diagnostics log (`%LOCALAPPDATA%\Packages\BinaryCompanion.TimeTug.Dev_68z4tsj3tx7ew\LocalState\logs\timetug.log`) names the step that failed and holds no tokens or event titles.
- **Automated:** partly. `welcome` and the view-model tests cover cancel and a failing provider. Not automated: a real denial in a browser.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.3 Microsoft sign-in

- **Build:** `msix-x64` (or `msix-arm64`) with `dev-oauth.json` containing a Microsoft client.
- **Do:** welcome window (or "Add another" on the third step), Microsoft; sign in with a personal or work account and allow calendar access.
- **Expect:** same as 2.1 with "Microsoft" in the summary line; events from that calendar appear as the next meeting.
- **Automated:** partly, as 2.1 (no Microsoft HTTP scenario). Not automated: the real sign-in.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.4 iCloud with an app-specific password

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** welcome window, iCloud. A "Sign in" dialog asks for the details the engine needs (your Apple ID and a password). First enter your normal Apple ID password and press Sign in. Then repeat with an app-specific password.
- **Expect:** the normal password is refused with "Couldn’t connect to iCloud. Check your details and try again." and the dialog or list stays usable; the app-specific password connects and the summary shows "iCloud · <calendars> · ..." with the next meeting. The password is not written to the log.
- **Automated:** partly. The credential form logic and the failure path have tests; no scenario talks to iCloud. Not automated: a real iCloud login.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.5 Credentials survive a restart

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** with one account connected, quit TimeTug (5.4), start it, wait a minute.
- **Expect:** the account is still connected and the next meeting shows in the tray tooltip without signing in again.
- **Automated:** partly. `startup` uses the real engine with a recorded store; `CredentialLockerStore` tests cover the revision rule that once broke this. Not automated: a real Credential Locker across a real restart.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.6 Personal Microsoft account through the Windows account

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI. Windows is signed in with the personal test account.
- **Do:** No account yet: the welcome window opens. Press Get started, then press Continue. Windows shows its own dialog (allow, or on a PC that has consented before, no dialog at all). You type nothing into TimeTug.
- **Expect:** Step 2 shows the Windows account as the first row of the box before you press anything: the Microsoft four-square logo, your email, "Ready to connect" and the second line "Windows will ask you to allow TimeTug when you continue.", and Continue is enabled; there is no switch and no explanation line under the box; nothing has gone to Windows before Continue except the account listing (no dialog appeared earlier). After Continue the row reads "Connecting…" and the window says "Waiting for Windows…" with Cancel; no browser opens; step 3 shows "Microsoft · <email> · <n> calendars" and the next meeting. Settings > Accounts shows the account as an ordinary row: the Microsoft four-square logo, the email, "Connected", no tag, and the note about account.live.com/consent/Manage under the box. `%LOCALAPPDATA%\Packages\BinaryCompanion.TimeTug.Dev_68z4tsj3tx7ew\LocalState\logs\timetug.log` holds steps and outcomes only: no email, no token, no id. **This is also the real-account listing that settles open question Q6:** write down which row step 2 shows (the email, or "The account you sign in to Windows with") and which account Continue adds, with a second account added under Email & accounts and with a work account.
- **Automated:** partly. `welcome-brokered` and `accounts-brokered` drive the real engine with a scripted broker and recorded Graph answers; `broker-probe` loads the real broker. Not automated: the real Windows dialog and the real consent. **Agent prepared:** the build, this list and the expected text; the owner presses and approves.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.7 The account picker (`+` > Microsoft)

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI.
- **Do:** Settings > Accounts > `+` > Microsoft (the only Microsoft entry, with no second line). In the Windows picker choose an account added under Settings > Accounts > Email & accounts (not the Windows sign-in), or add one there.
- **Expect:** Windows lists every account on the PC and can add one; after choosing, the account is connected as in 2.6 and appears as an ordinary Microsoft row, with no tag (note whether the account stays connected after a restart of TimeTug: this is the open question of spike S2/S4 for accounts that are not the Windows sign-in). Closing the picker adds nothing and shows no error words; the link "Use your browser instead" appears under the box.
- **Automated:** partly: the picker intent reaching the broker is asserted by `accounts-brokered`, `welcome-local-only` and the view-model tests. Not automated: the real picker.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.8 A work account with MFA

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI. Work test account.
- **Do:** Add the work account under Email & accounts (you type the password and approve MFA), then "Another Microsoft account" in TimeTug and choose it.
- **Expect:** Connected as in 2.6, with the work calendars. Write down whether Windows showed a consent page and what its first line said.
- **Automated:** not automated; **owner only** (passwords and MFA).
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.9 Declining the Windows dialog

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI. An account that has never used TimeTug (or after 2.11 (b)).
- **Do:** In the welcome window press Continue and close the Windows dialog with its X, Esc or Cancel. Then press Continue again and allow.
- **Expect:** After closing the dialog nothing is connected, no error is shown, the window stays on "Connect your calendars", the Windows account's row stays in the box and now reads "Not connected. Choose Continue to try again." (with a warning mark, not colour alone), the link "Use your browser instead" appears under the box, and Continue can be pressed again. With another account added under `+` first, the row reads "Not connected. Continue goes on without it." and Continue goes on to step 3 without asking again. Pressing the link starts the browser sign-in for Microsoft. The second Continue asks Windows again and, on Allow, moves to "You’re connected".
- **Automated:** partly: `welcome-brokered` closes the dialog through the scripted broker and then allows. Not automated: the real dialog.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.10 Consent withdrawn, then Sign in again

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI.
- **Do:** With an account connected, withdraw TimeTug's access at account.live.com/consent/Manage (personal) or the organization's My Apps page (work). Wait for the next refresh or restart TimeTug.
- **Expect:** The account says "Sign in again" in Settings > Accounts and its row in the flyout says "Open Accounts" (not "Sign in again"); other accounts keep working; Sign in again in Settings opens the Windows dialog for that account (consent is asked again) and the account recovers without a restart.
- **Automated:** partly. `brokered-reconnect` runs this path with a scripted broker. Not automated: the real withdrawal.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.11 The Windows account goes away or changes

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI.
- **Do:** (a) Remove the account under Settings > Accounts > Email & accounts. (b) Change the account's password at account.microsoft.com and sign in to Windows again. Wait for the next refresh after each.
- **Expect:** The account becomes "Sign in again" (never "Can't reach this calendar", never a crash); the tug for other accounts still appears; Sign in again recovers it once the account is back.
- **Automated:** partly, as 2.10. **Owner only** for the password change.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.12 No network during sign-in

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI.
- **Do:** Turn the VM's network adapter off, press Continue (or `+` > Microsoft in Settings) and wait about 15 seconds, press Cancel, then turn the network on.
- **Expect:** No dialog appears; Cancel returns to the list with no error. With an account already connected and the network off, the account says it cannot reach the calendar and recovers by itself when the network returns (never "Sign in again").
- **Automated:** not automated.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.13 A tenant that blocks user consent

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI. An account of a tenant that limits user consent, if one is available.
- **Do:** Add the account and sign in to TimeTug with it.
- **Expect:** The area under the box shows the usual failure with the engine's sentence "Sign-in failed: admin approval is required." under it, and the link "Use your browser instead" is shown. Copy the text the Windows dialog showed into the notes (the mapper recognises only the AADSTS90094 text so far).
- **Automated:** not automated (the mapping is unit-tested; the real text is not known). **Owner only.**
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.14 A local-only Windows account

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI. A PC or a second Windows user with no Microsoft account (optional: the hosted runners already show the empty listing).
- **Do:** Open the welcome window and press Get started.
- **Expect:** No row is offered: the box shows only "No accounts yet. Choose + to add one." and Continue is disabled (Skip for now is the way out); `+` > Microsoft shows the Windows account picker.
- **Automated:** partly: `welcome-local-only` covers this with a scripted broker that lists no account, and `BrokerWindowsAccountSourceTests` the listing rule.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.15 Windows sign-in blocked or unavailable

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI. A PC where the broker is disabled by policy, if one is available.
- **Do:** In the welcome window press Continue (or, in Settings, `+` > Microsoft). On a build with no client id or no loadable broker, open `+`.
- **Expect:** After Continue the area under the box says "Windows sign-in isn't available here" and shows the link "Use your browser instead"; pressing it opens the browser sign-in as in 2.3. Without a usable broker the `+` menu's Microsoft entry reads "Microsoft" with "Use your browser instead" under it and signs in by browser directly.
- **Automated:** partly. `brokered-unavailable` covers the message and the link with a scripted broker; the entry for a build without the broker is covered by the view-model tests.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.16 Narrator, contrast and the other architecture

- **Build:** `msix-arm64` of the latest `main` run (the Windows 11 ARM64 VM), with `dev-oauth.json` containing the Microsoft client; the Entra registration has the broker redirect URI.
- **Do:** First by keyboard only, then with Narrator: go through the whole welcome window (Get started, the box, `+` and its menu with the arrow keys and Enter, Esc to close it, `-`, Delete on a selected row, the question's buttons, Continue) and Settings > Accounts. Then repeat with a contrast theme. If a second PC is available, repeat 2.6 with `msix-x64`.
- **Expect:** Tab reaches, in order, the list (one stop; the arrows move the selection), `+`, `-` and then the controls under the box; Enter, Space or Alt+Down open the `+` menu and Esc closes it with focus back on `+`; Delete on a selected row and Enter on `-` open the question, whose default button is Cancel; after a removal focus lands on the next row, else the previous, else `+`; nothing the engine publishes moves focus; Esc never closes Settings or removes anything. Narrator says: the list "Connected accounts" with each row as "Provider, name, status" (a Windows-signed-in Microsoft account reads like any other, with no tag), the logo of Microsoft and Google rows as "Microsoft logo" or "Google logo", `+` "Add account" (with a menu), `-` "Remove <name>" (and "Remove account", dimmed, with nothing selected), "Waiting for Windows…" or "Waiting for your browser…" when a sign-in starts, the error line when it fails, "<name> removed" after a removal. The rows and the warning mark stay readable under contrast themes (the warning is never colour alone) and the Microsoft and Google logos stay on their white tile, unchanged; x64 behaves as ARM64. If "Sign in again" inside a row cannot be reached with Tab, say so: the fallback is a button under the box for the selected row.
- **Automated:** partly: axe covers the structure of the welcome window and the Accounts pane (rounds 1, 2, 7 and 14); every control has an automation name and the list and its rows expose the Selection patterns (`accounts-list`, `welcome`, `welcome-brokered`, `accounts-brokered`). Not automated: Narrator, the keyboard walk and the contrast themes.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.17 Google lands on the TimeTug page and TimeTug comes forward

- **Build:** `msix-x64` (or `msix-arm64`) with `dev-oauth.json` containing a Google client. Repeat with Edge, Chrome and Firefox as the default browser (Settings > Apps > Default apps), and on one PC besides the VM.
- **Do:** in the welcome window or Settings > Accounts, press Google and sign in. Run it three ways: TimeTug in front when the browser opens, TimeTug behind other windows, and TimeTug minimized (use the taskbar). Do not touch TimeTug after the browser opens until the browser has redirected.
- **Expect:** the browser tab shows a page titled "TimeTug" with the mark, the heading "You're connected" and the line "Return to TimeTug." (nothing else, no button, no "close this tab"). TimeTug comes to the front (restored first when it was minimized), or, when Windows refuses, its taskbar button flashes; the window says "Waiting for your browser..." until the account appears either way. If you deny access instead, the page says "Sign-in didn't finish" and "Return to TimeTug and try again." and TimeTug comes forward the same way.
- **Record per browser and case** in `docs/spikes/2026-11-foreground-on-signin-return.md` (spike S-FG): came forward, flashed, or nothing. This settles Q7 of the shared accounts list spec; the design stands either way.
- **Automated:** partly. `LoopbackAuthorizationTests` cover the page, the headers, the stray-request rule and the notifier exactly once per redirect; `SignInForegroundRequesterTests` cover restore, activate, refusal and no open window with a fake window API. Not automated: what Windows really does with the request.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.18 The landing page in light, dark, a contrast theme, at 200 percent and with Narrator

- **Build:** as 2.17. The page is the one a Google sign-in leaves in the browser tab.
- **Do:** after a Google sign-in, with the tab still open: switch Windows between light and dark mode, then to a contrast theme (Settings > Accessibility > Contrast themes, e.g. "Night sky"), and zoom the tab to 200 percent. Then read the tab with Narrator in browse mode (Caps Lock + Space).
- **Expect:** the text is readable in every case (light, dark, high contrast; in a contrast theme the page uses the theme's colours). At 200 percent zoom the heading and line wrap and nothing is cut off or scrolls sideways. Narrator reads "TimeTug" for the tab, then the mark ("TimeTug, image"), the heading level 1 "You're connected" and the line "Return to TimeTug.".
- **Automated:** partly. The page colours' contrast (at least 4.5 to 1 in light, dark and high-contrast) and the rules for dark and forced colours are asserted in `SignInLandingPageTests`. Not automated: how a real browser renders it, and Narrator.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.19 A stray request does not burn a Google sign-in

- **Build:** as 2.17.
- **Do:** start Google sign-in, leave the browser's consent page open, then in a second browser tab open `http://127.0.0.1:<port>/` where `<port>` is the port in the address bar of the consent tab's `redirect_uri` parameter (read it from the consent page's address; it is not a secret). Reload it twice. Then finish the Google sign-in in the first tab.
- **Expect:** the extra tab shows nothing (a blank page, status 404); TimeTug keeps saying "Waiting for your browser..."; finishing the Google sign-in in the first tab completes it and shows the "You're connected" page.
- **Automated:** yes for the rule (`Stray_requests_do_not_end_the_wait`, `A_bare_get_answers_404_and_the_sign_in_keeps_waiting`). This is the by-hand confirmation with a real browser.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 2.20 The shared accounts list: the owner-attended items (spec "Test strategy", Windows 1 to 8)

`docs/superpowers/specs/2026-11-02-shared-accounts-list-design.md` lists eight owner-attended checks (A1.6 changes items 1 to 4 and 6); items 9 and 10 are added by A1. Each has its steps here; the agent prepared the builds and the expected text, and nobody types a credential for you. Record them with the commit of the artifact you used.

1. **First run on a PC signed in with a Microsoft account.** Do: 2.6. Expect: step 2 already shows the Windows account as the box's first row ("Ready to connect", no switch, no line under the box) and Continue is enabled; Continue opens the real consent dialog and the row reads "Connecting…"; Allow connects it as an ordinary Microsoft row and reaches step 3. ☐ pass ☐ fail · Date: ________ · Commit: ________
2. **Decline and close the dialog.** Do: 2.9. Expect: you stay on step 2 with no error, the row stays and says "Not connected. Choose Continue to try again.", "Use your browser instead" is there and works. ☐ pass ☐ fail · Date: ________ · Commit: ________
3. **A local-only Windows account (a second Windows user).** Do: 2.14. Expect: the empty line, Continue disabled, `+` > Microsoft opens the account picker. ☐ pass ☐ fail · Date: ________ · Commit: ________
4. **Add Google with `+`, then Continue.** Do: on step 2 add Google (`+` > Google, as 2.1; it appears below the Windows account's row), then press Continue. Expect: Windows' dialog still appears (Continue connects the Windows account); close it (the row says "Not connected. Continue goes on without it."), press Continue again: step 3 with the Google account, and nothing was added for Windows. ☐ pass ☐ fail · Date: ________ · Commit: ________
5. **Google in a real browser (Edge, Chrome, Firefox).** Do: 2.17 and 2.18. Expect: TimeTug comes forward or its taskbar button flashes; the tab shows the branded page in light, dark and a contrast theme; it reads correctly at 200 percent zoom and with Narrator in browse mode; fill in the S-FG table in the spike note. ☐ pass ☐ fail · Date: ________ · Commit: ________
6. **Settings > Accounts.** Do: select the Windows account's row and press `-` (the question names the account and shows the consent-withdrawal text), confirm; `-` and Delete on a Google account; Sign in again after revoking consent at the provider (2.10); a browser-connected Microsoft account with the Windows account's email. Expect: each as described; the Windows account's row is removed like any other and `+` > Microsoft adds it back; a browser-connected Microsoft account with that email is an ordinary Microsoft row and Continue does not try to add the same mailbox again. ☐ pass ☐ fail · Date: ________ · Commit: ________
7. **Keyboard only, then Narrator.** Do: 2.16. Expect: as there. ☐ pass ☐ fail · Date: ________ · Commit: ________
8. **The broker disabled or missing (a build without the client id).** Do: 2.15. Expect: the Microsoft entry reads "Microsoft" with "Use your browser instead" and signs in by browser. ☐ pass ☐ fail · Date: ________ · Commit: ________
9. **Removal is remembered (spec A1.3, A2.3).** Do: (a) on a first run, before pressing Continue, select the Windows account's row and press `-` (or Delete): the row goes at once with no question and Narrator says "<email> removed"; the box now shows the empty line and Continue is disabled. (b) Or, after 2.6, remove the connected Windows account with `-` in Settings. Either way: quit and start TimeTug again (no accounts, so the welcome window opens); press Get started. Expect: Continue is disabled with the empty box (the Windows account is not added again, and no Windows dialog appears); `+` > Microsoft opens the account picker, which lists the Windows account; adding it works. ☐ pass ☐ fail · Date: ________ · Commit: ________
10. **The service logos in light, dark and a contrast theme.** Do: with a Google and a Microsoft account connected, open Settings > Accounts and the `+` menu in the light theme, the dark theme and a contrast theme (Settings > Accessibility > Contrast themes), and at 200 percent text size. Expect: Microsoft rows and menu entries show the four-colour Microsoft logo and Google rows the four-colour "G", each on a white tile, unchanged in every theme (a contrast theme does not recolour them); iCloud, CalDAV and iCal link show their plain glyphs; Narrator reads "Microsoft logo" or "Google logo" on a row's logo and nothing extra in the menu. ☐ pass ☐ fail · Date: ________ · Commit: ________

---

## 3. The tug screen

### 3.1 A real meeting takes over the screen

- **Build:** `msix-x64` (or `msix-arm64`), one account connected.
- **Do:** create an event starting in about 3 minutes with a conferencing link (see "A meeting that is due soon"). Keep working in another app.
- **Expect:** 60 seconds before the start the tug covers the whole screen including the taskbar: hero picture, a large countdown that ticks every second ("Starts in 0:59"), the title, a details line ("12:21 – 12:51 PM · Work · 6 people"), Join, Snooze and Dismiss, and the hints "Return joins · Esc dismisses · 1, 5 or 0 snoozes".
- **Automated:** partly. `tug-basic` (two faked monitors, primary and mirror) and `startup` (real engine test takeover) with screenshots; `tug-late-return` and `tug-meeting-gone` run the real engine on a manual clock. Not automated: the real wall clock, a real calendar.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.2 Join opens a real conferencing link

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** repeat 3.1 once per link kind you use (Zoom, Meet, Teams). Press Join with the mouse; then repeat with the Return key.
- **Expect:** the meeting opens in the browser or the app you have registered for that link; the tug closes; Return does the same as Join when no button has keyboard focus. No second tug follows for that meeting.
- **Automated:** partly. `tug-join` (exactly one join command, link handed to the launcher), `tug-join-fails`. Not automated: Windows actually opening a real link with the real default handler.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.3 A link that cannot be opened is shown to copy

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** make an event whose location holds a link with a scheme Windows cannot open, or temporarily remove your default browser association; press Join.
- **Expect:** "TimeTug couldn’t open the meeting link. Copy it and open it yourself." with the link in a text box and a Copy link button; after Copy, "Link copied".
- **Automated:** `tug-join-fails` (injected launcher failure, screenshot). Left for you: a real failing link, if you can make one.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.4 Snooze and Dismiss

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** with a real tug up: open Snooze and pick 1 minute; wait for the tug to come back; press key 5; later press Dismiss, and on another tug press Esc.
- **Expect:** each action closes the tug at once. A snoozed tug comes back after the chosen time. Dismiss and Esc do not bring it back for that meeting. Nothing else changes in your calendar.
- **Automated:** partly. `tug-snooze` and `tug-dismiss` assert exactly one terminal command each through the real controller; `tug-basic` covers the keys. Not automated: the real return of a snoozed tug on the real clock.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.5 Test tug from the tray

- **Build:** `msix-x64` (or `msix-arm64`), one account connected.
- **Do:** right-click the tray icon, choose Test tug. Also try the Test tug button on the welcome window’s third step ("You’re connected").
- **Expect:** a "Test meeting" tug appears on every monitor; Dismiss closes it; the engine does not keep a stuck request (choose Test tug again and it works again).
- **Automated:** `startup` (the tray’s Test tug through the real engine) and `tray`. Left for you: the real right-click and the real second monitor.

### 3.6 Minute digit in the tray icon

- **Do:** with an account connected, create an event that starts in about 12 minutes. Watch the notification area (pin the TimeTug icon to the taskbar corner first: Settings > Personalization > Taskbar > Other system tray icons). Try display scaling 100, 125, 150 and 200 percent, and a light and a dark taskbar theme.
- **Expect:** at 10 minutes the icon turns to the colour puppy; from 9 minutes it shows a white digit with a dark outline (9, then 8 ... 1) that changes on each whole minute; the tooltip counts the same minutes. In the last minute the digit goes and the icon stays colour. The digit is legible at every scaling.
- **Automated:** `tray-states` (real tray service, tooltip text and icon pixels at each step, pictures in `docs/screenshots/tray-states-enlarged.png`) and the golden pictures in the Platform tests. Left for you: how it looks on the real taskbar.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.6 The tug on a real second monitor

- **Build:** `msix-x64` (or `msix-arm64`) on a PC with two displays.
- **Do:** Test tug with both displays on, with different resolutions or scaling if you can.
- **Expect:** the main display has hero, countdown, title, details, Join, Snooze and Dismiss; the other display shows the countdown, the title and "Dismiss on your main display" with no controls. Both cover their whole monitor with no frame or edge line, including the taskbar. Dismissing on the main display closes both.
- **Automated:** partly. `tug-basic` and `tug-monitors` use faked monitors and check window sizes against monitor bounds. The VM has one display. Left for you: real hardware.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.7 The tug over a borderless full-screen app

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** run a game or video player in borderless full-screen (windowed full-screen), and separately a maximized browser, and let a real tug become due on top of each (create an event 3 minutes out as in "A meeting that is due soon"). For a quick look, show Test tug first, then start the full-screen app and press Snooze 1 minute.
- **Expect:** the tug appears above both, including above the borderless full-screen app. For an exclusive full-screen game or a presentation, a toast appears instead (see 4.1).
- **Automated:** partly. `tug-toast` covers the refusal path with fake OS state and the real controller; the topmost placement is checked against a maximized Notepad on the VM (not in CI). Not automated: a real borderless full-screen app.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.8 Unplugging a display while the tug shows

- **Build:** `msix-x64` (or `msix-arm64`) with two displays.
- **Do:** show the tug (Test tug), then unplug the second display (or turn it off at its cable, or disconnect it in Settings > System > Display), and plug it back in.
- **Expect:** the tug stays on the remaining display with its controls, no crash; the mirror is gone; when the display returns the tug does not duplicate or leave a stale window; Dismiss still works.
- **Automated:** partly. `tug-monitors` replaces the monitor list while the tug shows and checks the windows. Not automated: a real unplug.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 3.9 No keyboard focus: "Click anywhere to respond"

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** type in another app and let a real tug appear (or Test tug while typing).
- **Expect:** if Windows does not give the tug the keyboard, the pill "Click anywhere to respond" shows at the top; Join works by mouse at once; a click on any empty part takes the keyboard and the pill goes away; then Return and Esc work.
- **Automated:** `tug-no-focus` (real mouse click). It is skipped on the ARM64 runner and passes on x64 and the VM. Left for you: whether it really happens on your PC while typing.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

---

## 4. Toasts, Do Not Disturb, lock and unlock

### 4.1 Toast with Do Not Disturb off and on

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** with notifications allowed for TimeTug (Settings > System > Notifications > TimeTug Dev), run an exclusive full-screen game or PowerPoint presenting (the cases Windows will not let a window cover), and let a real tug become due (3.1). Do it once with Do Not Disturb off and once with it on (Settings > System > Notifications > Do not disturb). Then once more with no full-screen app and Do Not Disturb on.
- **Expect:** Do Not Disturb off: a toast with the title, the times and Join, Snooze and Dismiss appears. Do Not Disturb on: Windows suppresses or queues the toast in the notification centre, and the tray icon shows the red attention dot until the tug is dealt with. In both cases, when the full-screen app or presentation ends, the full tug appears. With no full-screen app the full tug appears even under Do Not Disturb, and no toast.
- **Automated:** partly. `toast` (the packaged app registers and Windows accepts a toast) and `tug-toast` (refusal then promotion to the full tug when the screen is free). Not automated: Do Not Disturb, a real full-screen app, how the toast looks.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 4.2 Buttons on a real toast

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** get a toast as in 4.1; press Join on one, choose a snooze time and Snooze on another, and Dismiss on a third.
- **Expect:** Join opens the link and closes the request; Snooze brings the tug back after the chosen time; Dismiss ends it; none opens a second TimeTug (the click is handled by the running app).
- **Automated:** partly. `ITugActions` tests cover that a stale button cannot answer a newer request. Not automated: pressing a real toast button.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 4.3 Lock and unlock during a meeting (late return)

- **Build:** `msix-x64` (or `msix-arm64`) on a real PC.
- **Do:** create an event starting in 4 minutes. Lock the PC (Win+L) before the tug is due. Wait until the meeting has started (say 3 minutes after the start). Unlock.
- **Expect:** nothing appears on the lock screen; right after you unlock, the tug appears with a late countdown in red-orange ("Started 3 min ago") and Join as the primary button. Dismiss it. Repeat, but delete the event from the calendar app on another device while locked: after unlocking no tug appears, and the log says the meeting is no longer on the calendar.
- **Automated:** partly. `tug-late-return` (real engine, clock advanced 10 minutes, unlock: late by exactly 10 minutes, one tug) and `tug-meeting-gone` (deleted while locked). Not automated: a real lock screen and unlock (an unattended session cannot be unlocked).
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 4.4 Sleep and wake

- **Build:** `msix-x64` (or `msix-arm64`) on a real PC.
- **Do:** create an event 10 minutes out, put the PC to sleep for 5 minutes, wake it.
- **Expect:** the app is still running, the tooltip is correct, and the tug appears at the right time (60 seconds before the start) as if nothing happened.
- **Automated:** no. `SystemEventsBridge` tests cover the wake message; the VM cannot sleep.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

---

## 5. The tray

### 5.1 The icon in the notification area and in the overflow

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** start TimeTug. Look near the clock, including the overflow flyout (the up arrow). Drag the icon out to the taskbar (or turn it on in Settings > Personalization > Taskbar > Other system tray icons; see 1.4). Then switch Settings > Personalization > Colors > "Choose your mode" and the Windows taskbar theme (light and dark) independently.
- **Expect:** a puppy icon appears (in the overflow until you pin it). It stays readable on a light and on a dark taskbar: dark puppy on a light taskbar, light puppy on a dark one. At 100, 125, 150 and 200 percent display scaling it is sharp.
- **Automated:** partly. `tray` (icons exist at 16, 20, 24 and 32 px in every variant, the tray view model, the clicks), `startup` (the icon is created or the failure is recorded). The VM hides its taskbar, so no picture of the icon exists. Left for you: seeing it.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.2 Tooltip, icon states and attention dot

- **Build:** `msix-x64` (or `msix-arm64`), one account connected.
- **Do:** hover the icon with a meeting later today, again with a meeting less than 10 minutes away, again just after turning Enable Tug off, and again while a toast was refused (4.1).
- **Expect:** the tooltip reads like "Design review in 4 min" and updates each minute ("starts now", "has started", "· Tug is off"); within 10 minutes of a meeting the icon is the colour puppy; with a refused toast or a held tug it shows the red attention dot until dealt with.
- **Automated:** partly. `tray` asserts the tooltip texts, icon choice and attention state from the view model. Left for you: that Windows shows them.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.3 Clicking each tray menu row

- **Build:** `msix-x64` (or `msix-arm64`), one account connected.
- **Do:** right-click the icon. Click each row once, reopening the menu between clicks: the first row (Next or "No upcoming meetings"), Enable Tug (twice), Test tug, Settings…, and click elsewhere to close the menu.
- **Expect:** rows in this order: Next (greyed, information), Enable Tug (checked), Test tug, Settings…, Quit TimeTug, with separators between groups. Clicking Next does nothing. Settings… opens the Settings window on General; a second click brings that window forward and never opens another. Enable Tug toggles its check, and with it off no tug appears for a meeting (turn it back on). Test tug shows the tug. A left click with no account opens the welcome window, with an account it opens the flyout (and closes it when it is open).
- **Automated:** partly. `tray` and the tray view-model tests invoke every row’s command and check the engine commands and the check mark. The menu rows could not be clicked by a script (a real right click opens the menu in the VM, which `menu-theme` uses to read its colours, but a click on a row is not delivered to it). Not automated: the real clicks. The menu's colours are check 5.31.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.4 Quit from the tray menu

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** right-click the icon, choose Quit TimeTug. With a test tug showing, quit again from the menu if the menu is reachable.
- **Expect:** the icon disappears at once (no ghost icon left when you hover the notification area), any open tug or welcome window closes, and no TimeTug process remains in Task Manager.
- **Automated:** partly. `startup` quits through the same path (`AppShell.QuitAsync` with an outstanding test takeover: closed first, tray removed, windows closed, no error). Not automated: the real menu click.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.5 Explorer restart and an update

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** Task Manager, Windows Explorer, Restart. Later install a newer artifact over the old one.
- **Expect:** after the Explorer restart the icon comes back by itself. After an update the notification-area "Always show" choice may need to be switched on again (Windows ties it to the package path); note whether it did.
- **Automated:** no (H.NotifyIcon recreates the icon on TaskbarCreated; not exercised on CI, which has no taskbar).
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.6 The flyout next to the icon

- **Build:** `msix-x64` (or `msix-arm64`), one account connected and a calendar with a few meetings today.
- **Do:** left-click the tray icon with the icon in the overflow, then pinned to the taskbar; again with the taskbar at 100, 150 and 200 percent scaling, with the taskbar set to hide itself, and (if you have two monitors) with the icon's monitor not the main one. Press Esc, click elsewhere, and click the icon twice in a row. Press Tab and Enter on a Join button. Open a maximized window first.
- **Expect:** the flyout opens above the icon (or the overflow button) on that monitor with an even gap, 360 DIP wide and never taller than 520 DIP (a long day scrolls under a fixed header), over the maximized window and not behind it. Esc, clicking elsewhere and a second click on the icon close it (the second click does not close it and open it again). It has no taskbar button and is not in Alt+Tab. With transparency effects off or a contrast theme it is a solid fill; with animations off it appears without sliding. When a tug appears it closes and cannot be opened over the tug.
- **Automated:** partly. `flyout-empty`, `flyout-day`, `flyout-problems`, `flyout-tug-wins` and `flyout-anchor` open the real window and check text, placement, keyboard focus, Join and the screenshots; `FlyoutPlacementTests` cover every taskbar edge, several monitors and scales; the axe-windows scan reads the flyout. Not automated: clicking the real icon, pinned versus overflow on other machines, a second monitor.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### Slice 2 at a glance (slice 3 has its own table after 5.19)

| Human check | Where |
|---|---|
| Flyout from a tray icon in the overflow and when pinned | 5.6 |
| Flyout beside a side taskbar and on a second monitor | 5.7 |
| Join from a card | 5.8 |
| Auth-expired row and Reconnect | 5.9 |
| The minute digit in the real tray icon in the last ten minutes | 3.6 |
| Hotkey set through the dev store, and a conflict with another program's key | 5.10 |
| Second launch while a tug shows | 5.11 |
| Flyout with Narrator | 5.12 |
| Clock changed backwards while the app runs, then second launch and tray click | 5.13 |

### 5.7 The flyout beside a side or top taskbar, and on a second monitor

- **Build:** `msix-x64` (or `msix-arm64`), one account connected and a calendar with a few meetings today.
- **Do:** (a) Windows 10, or Windows 11 with a tool that moves the taskbar (stock Windows 11 keeps it at the bottom, so skip this part there): put the taskbar on the left, then the right, then the top (right-click the taskbar > Taskbar settings > Taskbar location on screen). Left-click the TimeTug icon each time, with the icon in the overflow and pinned. (b) With two monitors, pin the icon on the secondary monitor's taskbar (Settings > Personalization > Taskbar > Taskbar behaviors > Show my taskbar on all displays), set that monitor to a different scaling than the main one, and left-click the icon there. Put the taskbar back at the bottom afterwards.
- **Expect:** (a) the flyout sits beside the icon on the side the taskbar is on (to the right of a left taskbar, to the left of a right taskbar, below a top taskbar), 8 DIP from it, fully inside the work area, never under the taskbar. (b) it opens on the monitor holding the icon, at that monitor's scaling (360 DIP wide in that monitor's pixels), not on the main monitor.
- **Automated:** partly. `FlyoutPlacementTests` cover every edge, several monitors, mixed scales and negative coordinates; `flyout-day` checks the real window's position against the real work area on the VM. Not automated: a real moved taskbar and a real second monitor.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.8 Join from a card

- **Build:** `msix-x64` (or `msix-arm64`), a Google, Microsoft or iCloud calendar.
- **Do:** create two events starting within the next hour, one with a Google Meet or Zoom link in its description or location, one without. Left-click the tray icon. Click Join on the first card. Open the flyout again; for a failure case, set a default app for `https` links that cannot open (or block the browser) and click Join again.
- **Expect:** only the current meeting and the next meeting show a Join button, and only when they have a link; the card with no link has none. Join opens the link in the default browser or conferencing app and closes the flyout. When Windows cannot open the link the flyout stays open and the card shows "TimeTug couldn't open the meeting link. Copy it and open it yourself." with the link in a box and a Copy link button that puts the link on the clipboard ("Link copied"). Pressing Tab then Enter on the Join button does the same as the click.
- **Automated:** partly. `FlyoutViewModelTests` (Join, failure, no engine command sent), `flyout-day` and `flyout-problems` (the real window's Join and the failure card). Not automated: a real link opening in a real browser or app.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.9 An expired sign-in: the problem row and Reconnect

- **Build:** `msix-x64` (or `msix-arm64`) with Google or Microsoft configured (`dev-oauth.json` on the PC, see `docs/development.md`).
- **Do:** connect the account. In the provider's account page remove TimeTug's access (Google: myaccount.google.com/permissions > TimeTug > Delete all connections; Microsoft: account.live.com/consent/Manage). Restart TimeTug and wait for its next calendar refresh (up to a few minutes), then left-click the tray icon. Press "Sign in again" and finish the browser sign-in.
- **Expect:** an amber row above the header reads "<account> needs you to sign in again" with a "Sign in again" button (a failing source without that cause shows "<account> failed" and no button). The button opens the browser sign-in for that account; after it succeeds the row disappears and the day's meetings come back without restarting. The row is a group named "Calendar problems" for Narrator.
- **Automated:** partly. `FlyoutViewModelTests` (a row for each problem kind, Reconnect calls the engine), `flyout-problems` (two rows, screenshot, `docs/screenshots/flyout-problems.png`). Not automated: a real revoked token and the real browser round trip.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.10 The popup hotkey: set through the dev store, and a conflict with another program

- **Build:** `msix-x64` (or `msix-arm64`); the CI development package reads the dev store, and the Settings recorder (5.16) is the way a person sets it.
- **Do:** (a) quit TimeTug from its tray menu; create `%LOCALAPPDATA%\TimeTug\dev-hotkey.txt` containing one line, `Ctrl+Alt+T`; start TimeTug; press Ctrl+Alt+T twice, with another window focused. (b) Quit TimeTug; start another program that already uses Ctrl+Alt+T (AutoHotkey with `^!t::MsgBox`, or a text expander); start TimeTug; press Ctrl+Alt+T. (c) Quit both, delete `dev-hotkey.txt`, start TimeTug and press Ctrl+Alt+T.
- **Expect:** (a) the first press opens the flyout (near the icon, even with the icon in the overflow), the second closes it; while a tug shows the press does nothing. (b) TimeTug starts normally and the other program keeps the key; TimeTug's log (`%LOCALAPPDATA%\Packages\BinaryCompanion.TimeTug.Dev_68z4tsj3tx7ew\LocalState\logs\timetug.log`) has a warning "the shortcut Ctrl+Alt+T is used by another program, so it is inactive" and no other message names that program; the state is kept, and Settings > General > Shortcut shows it as a conflict (5.16). (c) nothing happens, as on the Mac (no default shortcut).
- **Automated:** partly. `HotkeyServiceTests` and `DevHotkeyStoreTests`; the `hotkey` scenario registers a real chord, takes the conflict path when another process holds it (forced once on the VM), and `compose` presses it in the real shell; on the VM the dev file registers the chord (a second process then cannot). Not automated: real key presses with a real keyboard layout, and a real other program's key.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.11 A second launch while a tug shows

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** right-click the tray icon > Test tug. While the tug is on screen start TimeTug again from the Start menu (or run `timetug-dev.exe`). Dismiss the tug. Start TimeTug again.
- **Expect:** the second start shows nothing and its process ends by itself within a couple of seconds (Task Manager: still one TimeTug); the tug stays exactly as it was (same window, still counting, keyboard still working) and no flyout opens. After the tug is gone the next start opens the flyout. The log has "a second launch was ignored because the tug is showing".
- **Automated:** yes for the logic and the real launches: `second-launch` (starts the packaged app through its alias during a tug: exit code 0, one process, no flyout, the tug unaffected, nothing sent to the engine) and `AppInstanceServiceTests`. Left for you: the real Start-menu launch.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.12 The flyout with Narrator

- **Build:** `msix-x64` (or `msix-arm64`), an account with a current meeting, a next meeting with a link, and one problem row (see 5.9).
- **Do:** turn Narrator on (Win+Ctrl+Enter). Open the flyout from the tray icon. Move with Tab and Shift+Tab, with Narrator's item navigation (Caps Lock+Right arrow), then press Enter on Join and Esc.
- **Expect:** Narrator says the window opened and reads the header (weekday and "N meetings left"); each card is read as one item: title, time range, how soon ("starts in 12 minutes" or "now"), state, calendar and attendees; Join reads "Join <title>" and works with Enter; the problem group is read as "Calendar problems" with its Sign in again button; the Settings button is read as "Settings" and opens the Settings window (the flyout closes first); Esc closes the flyout and focus returns to the previous window. Nothing is read twice or as "unlabelled".
- **Automated:** partly. `a11y-hold` round 3 runs axe-windows over the flyout (a problem row and a long day) with no error-level violation; `FlyoutViewModelTests` assert each row's spoken description. Not automated: what Narrator actually says and where focus goes.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.13 The clock changed backwards while the app runs

- **Build:** `msix-x64` (or `msix-arm64`), an account connected, a hotkey set as in 5.10 (a).
- **Do:** with TimeTug running, turn off Settings > Time & language > Date & time > Set time automatically, and set the clock back one hour (Change date and time). Within a minute: click the tray icon, close it by clicking elsewhere, click the icon again; press the hotkey; start TimeTug again from the Start menu. Then set the clock back to the right time and turn automatic time on again.
- **Expect:** every click, hotkey press and second start still works at once: the flyout opens each time (a click right after the flyout closed by clicking elsewhere is still treated as that same click and does not reopen it, within about half a second), and no launch is lost. The tooltip and the flyout rows follow the engine's new state, not a stale one.
- **Automated:** partly. `FlyoutHostTests` and `AppInstanceServiceTests` step the wall clock backwards and forwards while real time passes (the click grace and the launch coalescing now use a monotonic timer). Not automated: a real clock change reaching the engine.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.14 The Accounts pane: remove an account, Credential Locker, Copy Diagnostics

- **Build:** `msix-x64` (or `msix-arm64`), signed in to a real account you can add again.
- **Do:** (a) Open Settings > Accounts from the tray. Read each account's status. Let a token expire if you can (revoke TimeTug's access in the provider's account page) and look for "Sign in again" on that account only. (b) From the menu (the three dots) choose Remove account, then Cancel; again, then Remove. Open Control Panel > Credential Manager > Windows Credentials and look for entries named `TimeTug` before and after. Remove the last account: the pane shows "No internet accounts yet. Add one below." (c) Add the account again from the Add an Account cards and finish the browser sign-in; then start another sign-in and press Cancel while the browser waits. Open Calendars and look at the re-added account's calendars. (d) Press Copy Diagnostics and paste into Notepad; press Clear and copy again. (e) With one account that cannot be reached (turn the network off), open the flyout and press "Open Accounts" on its row.
- **Expect:** (a) "Sign in again" only on an expired account (or one that cannot start). (b) the question names the account and says its calendars no longer appear and their Tug and visibility choices are forgotten; Cancel changes nothing; after Remove the account's `TimeTug` credential entries are gone from Credential Manager and the list follows the engine. (c) no second sign-in can start while one waits; Cancel stops the wait without an error; after a completed sign-in the account is listed again with its calendars, and the choices made for it before (Tug, hidden) are back to their defaults (nothing is hidden, no calendar has Tug on), because removing forgot them. (d) the pasted text starts with "TimeTug diagnostics", the app version and the Windows version, followed by recent log lines with no link that has a `?`, no token and no event or calendar name; after Clear the next copy holds only the header. (e) the flyout closes and the Accounts pane opens with that account tinted for a moment.
- **Automated:** partly. `settings-accounts` drives every part of this on scripted data, and against the real engine it removes the account and asserts that the engine asked the host's credential store to remove it. Left for you: the real Credential Locker entries, the real clipboard and the real provider sign-in.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.15 Launch at login: a real sign-in, and turning it off in Windows

- **Build:** `msix-x64` (or `msix-arm64`), a PC where you can sign out and in. Note the state of Settings > Apps > Startup > TimeTug (development) before you begin: it is off for a new install.
- **Do:** (a) Open Settings (tray > Settings) > General and turn on Launch at login. Look at Windows Settings > Apps > Startup and Task Manager > Startup apps: TimeTug is listed as Enabled. Sign out and sign in again. (b) After signing in, look at the tray. (c) In Task Manager > Startup apps right-click TimeTug > Disable, then bring TimeTug's Settings window to the front again (click another window, then it). (d) Click "Open Startup apps". Turn it on in Windows Settings, come back to TimeTug's Settings window. (e) Turn Launch at login off again in TimeTug's Settings (or in Windows).
- **Expect:** (a) the switch stays on and Windows lists TimeTug as Enabled. (b) TimeTug is running in the tray after sign-in with no window opened (no welcome window if an account exists). (c) the switch goes to off and is disabled, with "Windows is blocking TimeTug from starting when you sign in. Turn it on in Windows Settings under Startup apps." and the link. (d) the link opens Windows Settings on Startup apps; after you turn TimeTug on there and return, the switch shows on and can be used again. (e) off, and Windows lists it as Disabled.
- **Automated:** partly. `settings-general` draws the page against a scripted startup task in every state Windows reports and writes the machine's real task state to `result.json`; when that is Disabled it enables it through the app's own `StartupTask` call, reads it back and the package's registry key (`HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\<package family>\TimeTugStartup`, value `State`: 0 off, 2 on), and turns it off again. `welcome` ticks the checkbox on the last step of the welcome window ("Keep TimeTug handy"; also the app’s own window in `welcome-brokered`, `welcome-dismissed` and `welcome-local-only`). Not automated: an actual sign-out and sign-in (no VM reboot was done), Task Manager's own Startup tab and a real policy.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.16 The shortcut recorder with a real keyboard

- **Build:** `msix-x64` (or `msix-arm64`), no `dev-hotkey.txt` (delete `%LOCALAPPDATA%\TimeTug\dev-hotkey.txt` if it exists). Another program that can hold a key (AutoHotkey with `^!m::MsgBox`) for step (d).
- **Do:** (a) Settings > General > Shortcut: click the button that says "Record shortcut", press only Ctrl, then press a bare letter, then press Ctrl+Alt+T. (b) Press Ctrl+Alt+T in another window: the flyout opens; again: it closes. Back in Settings click the button and press Ctrl+Alt+T again (the chord that is registered); click it and press Esc; click it and click elsewhere in the window. Check the flyout still opens on Ctrl+Alt+T. (c) Click the button and press Backspace; then record a shortcut again and click the ✕ button. (d) Start the other program holding Ctrl+Alt+M, record Ctrl+Alt+M in TimeTug. Quit TimeTug and start it again with the other program still running, and record Ctrl+Alt+T, quit, let the other program hold Ctrl+Alt+T, start TimeTug and open Settings > General.
- **Expect:** (a) the button reads "Ctrl+…" while only Ctrl is down, a bare letter says a shortcut needs Ctrl, Alt, Shift or the Windows key, and Ctrl+Alt+T is accepted ("Shortcut is active."). (b) the flyout toggles on Ctrl+Alt+T from any window; recording the same chord works and the shortcut keeps working afterwards; Esc and clicking away leave it as it was and working. (c) Backspace and ✕ remove it ("Shortcut cleared."), the key no longer opens the flyout. (d) "Ctrl+Alt+M is already used by another program. Ctrl+Alt+T still works." and the old shortcut keeps working; after the restart with the other program holding the stored chord the row says "Ctrl+Alt+T is already used by another program, so it is inactive. Record a different shortcut." and the key does nothing.
- **Automated:** partly. `HotkeyRecorderViewModelTests` (30), `HotkeyServiceTests` (suspend and resume), the `hotkey` and `settings-general` scenarios (a second registrar proves the registration is released while recording and held again after every way out; a real `RegisterHotKey` conflict; one real `SendInput` chord reached the recorder on the VM). Not automated: a real keyboard layout, the Windows key (the shell keeps some Win chords), and another program's real key.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.17 About and Software Update

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** open Settings > General. Open About (read it, press Website and Licences), go back, open Software Update and press "Open Microsoft Store updates". Turn off the network and press Website again.
- **Expect:** About shows the hero picture, the icon and "TimeTug", the tagline, the version of the installed package (Settings > Apps > Installed apps shows the same number), the credit, the copyright and the licence line; Website opens https://binarycompanion.com/, Licences the LICENSE file on GitHub and Third-party notices the engine's THIRD-PARTY-NOTICES.md on GitHub, each in the default browser (the same notices are in the install folder under `Assets\Licenses`); Software Update says "TimeTug <version>" and, for this development build, "Development build <commit>. Updates are installed by hand, not from the Store." with no Store button (a Store build says updates come from the Microsoft Store and the button opens the Store's Downloads page); with no network the browser, not TimeTug, shows the error. Every control reads sensibly with Narrator.
- **Automated:** partly. `AboutViewModelTests`, `settings-general` (the texts, the links through a recording launcher, a link that fails, the development and Store variants) and axe round 9 on the About page. Not automated: the real browser and Store opening, and what Narrator says.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.18 The Appearance pane against real Windows settings

- **Build:** `msix-x64` (or `msix-arm64`). Windows 11.
- **Do:** (a) Open Settings > Appearance with Theme on "Use system". In Windows Settings > Personalization > Colors change "Choose your mode" between Light and Dark while TimeTug's Settings window and the flyout (open it from the tray) stay open. (b) Choose Dark in TimeTug while Windows is Light, close and open the Settings window and the welcome window (tray icon with no account), and restart TimeTug. (c) Turn on a contrast theme (Settings > Accessibility > Contrast themes), look at the Settings window and the flyout, turn it off. (d) Turn Transparency effects off (Settings > Accessibility > Visual effects) with Acrylic chosen and open the flyout. (e) Choose "Icon only", then add a meeting that starts in 6 minutes and watch the tray icon; choose "Icon with minute digit".
- **Expect:** (a) the windows follow at once, caption included (a dark caption bar with light caption buttons in dark, a light one in light); (b) Dark is kept, the caption of every TimeTug window is dark from the moment it opens, nothing flashes light; (c) every window uses the contrast theme's own colours, caption included, and the flyout is solid; the pane says a high-contrast theme overrides the backdrop; (d) the flyout is solid and the pane says so; (e) with Icon only the colour puppy shows without a digit and the tooltip still counts the minutes; with the digit style the whole minutes (6, then 5...) are on the icon.
- **Automated:** partly. `settings-appearance` (a fake system theme, scripted settings: each choice applied to the open windows, caption colours read from the window and from a screenshot, overrides), `tray-states`, `AppearanceViewModelTests`, `AppearanceResolverTests`, axe rounds 10 and 11. Not automated: a real change of the Windows theme, a real contrast theme, and the look of Mica and acrylic (PrintWindow cannot capture them).
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.19 Merge actions on a real duplicate meeting

- **Build:** `msix-x64` (or `msix-arm64`), with a Google, Microsoft or CalDAV account that has the same meeting on two calendars (for example a shared invitation that also sits on your own calendar), and a second pair of meetings that overlap but are not copies.
- **Do:** (a) Open the flyout from the tray. The doubled meeting shows once with "N events merged" (or "Merged with ..." when on-device intelligence merged it) and the calendars it is on. (b) Press the "..." button on it (or right-click it, or Tab to the button and press Enter) and open "Not the same meeting": pick one calendar's copy. (c) On the overlapping pair press "..." > "Merge with..." and pick the other meeting. (d) On the merged card press "..." > "Unmerge". (e) With the menu open, click another window, then reopen the flyout and open a menu again. (f) Open the menu on a card, then let the minute change (or wait for the clock to tick) before choosing.
- **Expect:** (b) the picked copy becomes its own card and the rest stay merged (or all separate when only two); (c) one card, "Merged manually · 2 events"; (d) the copies are separate again and stay separate; (e) opening a menu does not close the flyout; clicking another window closes the flyout and the menu together; (f) the menu stays open until it is closed, then the list refreshes. Every item reads sensibly with Narrator (the button says "Merge actions for <title>"; items name the calendars and times). When a meeting changed on another device while the menu was open, choosing it shows "That meeting has changed. The list is up to date." and nothing else happens.
- **Automated:** partly. `MergeManagementTests` (members, candidates, badge text, commands with ids only, a stale card, the engine's refusal), `flyout-merge` (the real engine merging, splitting and re-merging; the stale message; the engine's refusals) and axe round 12 with the menu open. Not automated: a real mouse (hover opening the submenu, click choosing an item, Esc), a real click-away with a menu open, and Narrator.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### Slice 3 at a glance

Everything in the Settings window and the flyout's merge menu. Build for all of them: `msix-x64` on an Intel or AMD PC, `msix-arm64` on an ARM PC or the Parallels VM (see "Before you start"). "Scenario" is the self-test scenario (`scripts/ci/selftest-scenarios.txt`) that covers the scriptable part; "axe" is the round of `a11y-hold` that scans that window.

| Human check | Where | Scenario | axe round |
|---|---|---|---|
| Remove an account and add it again; Credential Locker entries; Copy Diagnostics; the flyout's "Open Accounts" | 5.14 | `settings-accounts`, `flyout-problems`, `settings-shell` | 7 |
| Launch at login across a real sign-out and sign-in, and a task turned off in Task Manager | 5.15 | `settings-general`, `welcome` | 8 |
| The shortcut recorder with a real keyboard, and a shortcut another program holds | 5.16 (and 5.10) | `settings-general`, `hotkey` | 8 |
| About and Software Update: the picture, the version, the links, the Store button | 5.17 | `settings-general` | 9 |
| The Appearance pane against real Windows settings: app mode switched while the app runs, a real contrast theme, transparency effects off, the minute digit in the real tray | 5.18 | `settings-appearance`, `tray-states` | 10, 11 |
| Merge actions on a real duplicate meeting | 5.19 | `flyout-merge` | 12 |
| Tug Rules against a real meeting: lead time, requirements, Enable Tug off, Test tug | 5.20 | `settings-tugrules` | 5 |
| Real Google calendars: show, hide, Tug, All, skip all-day, and the flyout following | 5.21 | `settings-calendars` | 6 |
| Settings with Narrator | 5.22 | `settings-shell` (names on every control) and every Settings round | 4 to 11 |
| Settings with a high-contrast theme | 5.23 | `settings-appearance` | 10, 11 |
| The clock stepped backwards while Settings is open | 5.24 | `settings-shell`, `settings-tugrules` | |
| The Settings window across displays: remembered place, a display unplugged, search with the keyboard | 5.25 | `settings-shell` | 4 |
| The taskbar: a button only while Settings or the welcome window is open | 5.26 | `taskbar-buttons` | |
| The countdown chip: modes, over windows and full-screen apps, click and menu, drag and place, monitors, Narrator | 5.27 | `chip-modes`, `chip-interaction`, `compose` | 13 |
| The jump list: right-click the taskbar button, each item, Join next meeting only while there is a link, Start and the pinned icon, nothing stale after a quit | 5.28 | `jump-list` | |
| Two distributions at once: the second one shows the collision notice and exits | 5.29 | `cross-flavour-instance` (VM) | |
| The release package and the Store listing: identity values, the release environment, a trial run, a flight | 5.30 | the dry run on every pull request | |
| Every right-click menu follows the app's theme: the tray icon's, the chip's, a flyout card's, the Snooze menu, the Accounts `+` menu and the drop-downs, in Light, Dark, Use system and a contrast theme | 5.31 | `menu-theme`, `chip-interaction`, `flyout-merge`, `startup` | |

### 5.20 Tug Rules against a real meeting

- **Build:** `msix-x64` (or `msix-arm64`), one real account connected, Enable Tug on.
- **Do:** (a) Settings > Tug Rules. Set Lead time to 5 minutes. Create an event with a Zoom, Meet or Teams link that starts about 12 minutes from now, with at least one other attendee, and open the flyout from the tray. (b) Wait for the tug (7 minutes before the start). Dismiss it. (c) Turn on "Require a video link", then create a second event about 12 minutes out with no link and no attendees; turn on "Require other attendees". Read the two warnings. (d) Turn Enable Tug off, press Test tug, dismiss it, and wait past the time a real tug would have come for a third event; turn Enable Tug back on. (e) Change Lead time to "At start" while a tug is not showing; look at the flyout footer.
- **Expect:** (a) the flyout footer reads "Tugs you 5 min before" and the tray tooltip names the meeting. (b) the tug appears 5 minutes before the start, not 1. (c) the no-link event does not tug while the link requirement is on (and one with a link but nobody else does not while the attendees requirement is on); each switch shows its warning ("Meetings without a link won’t tug you." and "Meetings without other attendees won’t tug you.") and the warning goes when the switch is off. (d) with Enable Tug off nothing tugs on its own, the agenda and tray icon keep working, the hero text says so, and Test tug still shows the sample tug; turning it back on restores normal behaviour. (e) the footer follows ("Tugs you at start") within a second, and an outstanding tug is not re-timed by a change made after it fired. A change that does not take (the engine refuses or is busy) puts the control back and shows "That change wasn’t saved. The setting is back to what TimeTug is using."
- **Automated:** partly. `settings-tugrules` changes every control the way a person does against the real native engine and asserts the engine’s published state (lead time re-times the next tug to the minute, the footer follows, requirements and warnings, Enable Tug off then Test tug); `TugRulesViewModelTests` and `SettingsClientTests` cover a refused, unanswered or unreachable engine; axe round 5. Not automated: a real calendar, the real wall clock and a tug that really fires.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.21 Real Google calendars: show, hide, Tug, All and skip all-day

- **Build:** `msix-x64` (or `msix-arm64`) with `dev-oauth.json` containing a Google client, signed in to a Google account that has at least three calendars (your own, one shared with you, and ideally the birthdays and holidays calendars Google adds). Do not use an account whose calendar names you cannot show on screen.
- **Do:** (a) Settings > Calendars. Read the groups and the per-calendar checkbox (show) and Tug switch. (b) Untick Show on one calendar that has a meeting today; open the flyout. Tick it again. (c) Turn Tug on for one calendar only, and create an event on that calendar and one on another with a link, 12 minutes out each. (d) With Tug on for a calendar, untick Show for it: look at its Tug switch. (e) Press "All" on the account group twice. (f) Open the disclosure with the subscribed and system calendars (Birthdays, Holidays). (g) Turn "Skip all-day events" off and on again with an all-day event on one calendar. (h) Restart TimeTug from the tray (Quit, then start it) and open Calendars again.
- **Expect:** (a) calendars are grouped under the account with the Mac’s section titles; colour swatches match the calendar’s colour in Google, and a very dark or very light calendar still shows its check mark and a visible box edge, in the Light and the Dark theme (Settings > Appearance > Theme) and under a high-contrast theme (where Windows’ colours are used instead). (b) the calendar’s meeting leaves the flyout while hidden and returns when shown again, with no restart. (c) only the event on the Tug calendar tugs. (d) hiding turns its Tug switch off and disables it (a hidden calendar never tugs); showing it again leaves Tug off. (e) "All" turns Tug on for every shown calendar of the group in one step (hidden ones stay off), and the second press turns them off. (f) subscribed calendars are set apart with their count and do not tug unless you turn Tug on for them. (g) the all-day event leaves the flyout list while skipped and returns when not; it never tugs either way. (h) every choice is still as you left it (the engine keeps them; the app keeps no copy).
- **Automated:** partly. `settings-calendars` drives show, Tug, All, skip all-day and Forget corrections over the real native engine with invented calendars (`tests/data/google-calendar-list-swatches.json`, including a very dark, a dark-grey and a very light colour) and checks the engine’s published lists, and renders every calendar’s check box in the Light and the Dark theme and measures the check mark (4.5 to 1 against the fill) and the box edge (3 to 1 against the card); `CalendarsViewModelTests` and `CalendarSectionsTests` cover the Mac’s ordering and list rules; axe round 6. Not automated: the real Google calendar list and colours, a restart with real stored settings, and what the flyout shows for real events.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.22 Settings with Narrator

- **Build:** `msix-x64` (or `msix-arm64`), one account connected, an account with an expired sign-in if you can (see 5.9).
- **Do:** turn Narrator on (Win+Ctrl+Enter). Open Settings from the tray. Move through the navigation with the arrow keys, then Tab into each pane in turn (General, Appearance, Accounts, Calendars, Tug Rules). In the search box type "lead" and press Down and Enter. On General open About and go back, then the shortcut button: press Enter, then a chord. On Accounts open an account’s menu and choose Remove account, then Cancel. On Calendars read one calendar row. On Appearance move through the theme, tray and backdrop tiles.
- **Expect:** Narrator says "Settings" for the window and names each pane in the navigation with its position; every switch, button, tile and card is read with its name and state (for example "Enable Tug, toggle switch, on", "Lead time, 1 minute, combo box", "Tug for Work, toggle switch, off") and never "unlabelled" or the bare word "button"; the search result is read with its pane ("Lead time, Tug Rules") and after Enter the Tug Rules pane opens with focus on the page and the control tinted; tiles say whether they are selected ("Dark theme, selected"); the shortcut recorder says it is recording and then the shortcut; the Remove account question is read in full and Cancel returns focus to the menu button; status changes (Copied, Shortcut cleared, That change wasn’t saved) are announced without moving focus; Esc does not close the window.
- **Automated:** partly. `settings-shell`, `settings-appearance`, `settings-tugrules`, `settings-calendars`, `settings-accounts` and `settings-general` assert that no control in the window has an empty automation name and the names of the key controls; axe-windows scans the search results, all five panes, About and the Appearance pane in light and dark (rounds 4 to 11) with no error-level violation. Not automated: what Narrator actually says, reading order, focus moves and live announcements.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.23 Settings with a high-contrast theme

- **Build:** `msix-x64` (or `msix-arm64`). Windows 11.
- **Do:** open Settings > Appearance and the flyout. Turn on a contrast theme (Settings > Accessibility > Contrast themes: Aquatic, then Night sky, then Desert), and walk through all five panes and About in the Settings window each time; open the flyout and the welcome window. Turn it off while Settings is open.
- **Expect:** the Settings window, its caption, and every pane use the theme’s own colours: text, switches, the selected tile’s outline, the highlight tint (shown as an outline or the theme’s highlight, never an unreadable colour), links and disabled controls (greyed with the theme’s disabled text colour); nothing is invisible, clipped or light grey on white; the Appearance pane says a high-contrast theme overrides the flyout backdrop and the flyout is solid; the tug and welcome window follow too. Turning the theme off while the window is open restores the chosen theme at once, caption included.
- **Automated:** partly. `settings-appearance` (a scripted contrast theme: the root is left to Windows, caption colours are cleared, the flyout is solid, the notice names the cause, colours come back when it ends) and `tug-contrast-and-motion`; axe rounds 10 and 11. Not automated: the real contrast themes on a real display and the look of every control in them.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.24 The clock stepped backwards while Settings is open

- **Build:** `msix-x64` (or `msix-arm64`), one account connected and a meeting later today; an elevated session to change the clock.
- **Do:** open Settings > Tug Rules and keep it open. Turn off Settings > Time & language > Date & time > Set time automatically and set the clock back one hour. Within a minute: change Lead time to 3 minutes, switch Require a video link on and off, press Test tug and dismiss it, use the search box to jump to Lead time (tinted control), and open Copy Diagnostics on the Accounts pane. Also open the flyout from the tray. Then set the clock to the right time and turn automatic time on again.
- **Expect:** every control keeps working and each change is taken (no "That change wasn’t saved"); the search jump tints the control for about a second and a half and the tint ends by itself (it is timed on a monotonic clock, not on the date); Test tug opens and closes; the flyout and tray tooltip follow the engine’s new state; the Settings window stays where it was; the pasted diagnostics header and the log lines look sane (a log line may show the earlier time). Nothing hangs, and after the clock is corrected the footer and tooltip show the correct next meeting.
- **Automated:** partly. `SettingsClientTests` and the view-model tests run on a fake clock; `settings-shell` and `settings-tugrules` run the highlight and the patches against the real engine; `FlyoutHostTests` and `AppInstanceServiceTests` cover the clock moving backwards for the flyout (5.13). Not automated: a real change of the system clock reaching the engine while the Settings window is open.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.25 The Settings window across displays

- **Build:** `msix-x64` (or `msix-arm64`) on a PC with two displays.
- **Do:** (a) Open Settings, drag it to the second display, resize it, close it and open it again from the tray. (b) Quit TimeTug, start it, open Settings. (c) With the window on the second display, close it, unplug the second display (or turn it off at its cable), then open Settings. Plug the display back in and open Settings again. (d) Press Win+Up and Win+Down on the window, minimise and restore it, and press Esc with the window focused. (e) Click the search box, type "tray", press Down and Enter, then Tab through the page without the mouse.
- **Expect:** (a) and (b) it reopens where and how big you left it, also after a restart. (c) with the display gone it opens fully on a connected display (its title bar reachable); after the display returns it opens where the window was last put (the remembered place is replaced when the window is moved, and discarded when its display is gone). (d) it maximises, restores and minimises like a normal window; Esc does not close it; its minimum size keeps the navigation and a pane usable. (e) the search result opens Appearance with the tray tiles tinted; Tab moves in reading order through the tiles with a visible focus outline.
- **Automated:** partly. `settings-shell` (a remembered place is kept and restored, a place on a display that is gone is discarded, the window is resizable and minimisable, Esc does nothing, search shows its results and tints the control) and `SettingsWindowPlacementTests` (multiple displays, negative coordinates, scales). The VM has one display. Left for you: real displays and a real unplug.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.26 The taskbar: no button except for Settings and the welcome window

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** (a) Start TimeTug and look at the taskbar. (b) Open Settings from the tray menu, then close it. (c) Open the flyout from the tray icon and close it. (d) Show a tug (Test tug), then dismiss it, and press Alt+Tab while it shows. (e) Restart Explorer (Task Manager > Windows Explorer > Restart) while a tug shows.
- **Expect:** (a) only the tray icon (in the notification area or its overflow), no button. (b) a TimeTug button appears while Settings is open and goes when it closes. (c) no button. (d) no button on any monitor and no TimeTug entry in Alt+Tab. (e) still no button.
- **Automated:** partly. `taskbar-buttons` lists the process’s windows in each of these states and asserts that exactly the open Settings or welcome window would get a taskbar button and an Alt+Tab entry (by Windows’ rule and by the window styles alone); where UI Automation can see the taskbar it also counts TimeTug’s buttons. Not automated: the real taskbar (the VM’s is hidden from UI Automation), Explorer restarting, Alt+Tab.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.27 The countdown chip

- **Build:** `msix-x64` (or `msix-arm64`), one real account with a meeting later today (create one that starts in about 20 minutes, with a Zoom, Meet or Teams link and one that has no link). The chip is Off until you turn it on.
- **Do:** (a) Settings > Appearance > Countdown chip. Choose Before meetings with 15 minutes and wait until the meeting is 15 minutes away; then choose Always and Off. (b) With the chip showing, open a maximized window (a browser), then play a video in true full screen (F11 is not exclusive full screen: use a game, or presentation mode with Win+P) and leave it. (c) Click the chip. Click elsewhere. Right-click the chip and try Join, Hide until the next meeting and Open Settings (turn the chip back on if it hides). (d) Drag the chip to another corner, Quit and start TimeTug from the tray; then double-click the chip. (e) With a second monitor: drag the chip onto it, unplug that monitor, plug it back. Change the display scaling (Settings > System > Display) while the chip shows. Move the taskbar to the top and back (Settings > Personalization > Taskbar > Taskbar behaviors). (f) Press Test tug, and let a real tug fire. (g) Turn Narrator on (Win+Ctrl+Enter) and watch the meeting approach 30, 15, 5 and 1 minute away and the start. (h) Turn on a contrast theme, then Transparency effects off. (i) Alt+Tab, and look at the taskbar buttons.
- **Expect:** (a) nothing shows until the meeting is 15 minutes away; then a small box above the notification area reads the title and "in 15 min", counting down each minute and saying "now · ends 3:30 PM" while the meeting runs; Always shows it all day while there is a meeting to come or running; Off closes it. (b) the chip stays above the maximized window and is never in the way of a true full-screen app: it disappears within a couple of seconds of the game starting and returns after it ends. (c) a click opens the flyout (the same flyout as the tray icon), another click elsewhere closes it; the keyboard stays in the window you were typing in after every click, right click and drag (the title bar of your window stays active); Join opens the link (the menu has no Join for a meeting without one), Hide makes the chip go until a different meeting becomes the next, Open Settings shows the Appearance pane with the chip's setting tinted. (d) the chip is where you left it after the restart, and a double click puts it back above the notification area. (e) the chip follows the monitor you left it on, falls back to a visible place when that monitor goes, never ends off-screen after a scaling or taskbar change, and keeps its place relative to the monitor when scaling changes. (f) the chip is hidden while the tug shows and returns when it is dismissed. (g) Narrator announces the meeting at 30, 15, 5 and 1 minute and at the start, once each, never every minute; the chip has one element named with the whole sentence. (h) the chip is solid and in the contrast theme's own colours; with transparency off it is solid. (i) the chip is not in Alt+Tab and has no taskbar button.
- **Automated:** partly. `ChipViewModelTests` (modes, boundaries, text, announcements, a clock stepped back, privacy), `ChipPlacementTests` (every taskbar side, negative monitors, scaling, restored places), `ChipHostTests` (tug, full-screen polling, monitors, drag, reset), `chip-modes` (the real window over scripted days, Light, Dark, solid, contrast, screenshots), `chip-interaction` (real mouse click, right click, menu, drag, double click; the foreground window sampled every few milliseconds), `compose`, axe round 13. Not automated: a real exclusive full-screen app, a real monitor unplugged, a real scaling change, Narrator's speech, and the look over real windows.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.28 The jump list

- **Build:** `msix-x64` (or `msix-arm64`), one real account with a meeting that has a Zoom, Meet or Teams link starting within the next hour and a second meeting without a link. The jump list is the menu Windows shows when you right-click the TimeTug button on the taskbar (the button exists while Settings or the welcome window is open, or when you pin TimeTug there).
- **Do:** (a) Open Settings from the tray menu so TimeTug has a taskbar button, then right-click the button. (b) Choose each item in turn: Open today's meetings, Join next meeting, Test tug, Settings (close what each opened between items). (c) Pin TimeTug to the taskbar (right-click the button > Pin to taskbar), Quit TimeTug from the tray, and right-click the pinned icon; then choose Join next meeting while TimeTug is not running. (d) Wait until no meeting in progress or next has a link (or turn the account off), and look at the menu again; choose Join next meeting if it is still there. (e) Right-click the TimeTug entry in the Start menu (Start > All apps) and say whether a jump list shows. (f) While a tug shows (Test tug), right-click the button and choose an item. (g) Try to remove an item (Windows shows no remove command on a task; say what you see). (h) Look at the menu with Narrator on and with a high-contrast theme.
- **Expect:** (a) a menu with Open today's meetings, Join next meeting (only while the meeting in progress or the next one has a link), Test tug and Settings, and no meeting title, link or calendar name anywhere in it. (b) each item does its one job: the flyout opens, the meeting's link opens in the browser or the meeting app, a test tug appears, the Settings window opens. (c) the pinned icon shows the same menu while TimeTug is not running; the item starts TimeTug, which does the action once it is ready (Join next meeting opens the link, the other items open their window) without a second copy running. (d) no Join next meeting once the link is gone; if the menu still shows it (Windows keeps the list until TimeTug saves it again), choosing it opens the flyout and no link. (e) Record what the Start menu shows; the app does not promise it. (f) nothing happens while the tug shows, and the tug stays. (g) record whether Windows allows it; the list is rebuilt from scratch at the next change so a removed task would only come back if it is part of the current plan. (h) every item is announced by name and readable in the contrast theme (the menu is drawn by Windows).
- **Automated:** partly. `JumpListTests` and `ActivationParserTests` (the plan from the engine's flags, nothing from the calendar in items or log, rebuild only on a change, the base list at startup and on quit, a failing platform, the arguments), `AppInstanceServiceTests` (held until ready, ignored while a tug shows, bursts, the first copy's own arguments), `FlyoutCompositionTests`, and the `jump-list` scenario: the real list is saved and read back from Windows as tasks, the file Windows keeps names nothing from the calendar, each item is started the way the shell starts one (`ActivateApplication` with the item's arguments, and the execution alias) and does its one thing in this copy, a stale Join next meeting opens the flyout, an item while the tug shows is ignored and logged, quitting leaves the base list. Not automated: seeing the menu (the VM's taskbar is invisible to UI Automation), the pinned icon, the Start menu, removing an item, Narrator.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.29 Two distributions at once

- **Build:** the development package (`msix-x64` or `msix-arm64`) and, from the release dry run or a Direct package signed for testing (`scripts/release/build-release-msix.ps1 -Flavour Direct -LocalSign`), a second distribution with a different identity. A Store package from a flight works too once there is one. They install side by side.
- **Do:** (a) Start TimeTug from the first distribution and leave it running (tray icon visible). (b) Start the other distribution from the Start menu. (c) Close the message, then Quit the first one from its tray menu and start the other again. (d) Start the other distribution first, leave it running, and start the first. (e) Start the same distribution twice. (f) Start both at almost the same moment (two Start menu clicks).
- **Expect:** (b) a message box titled TimeTug that says "TimeTug is already running from a different installation. Close it to use this copy.", no second tray icon, and the process is gone after the box is closed. (c) the second distribution starts normally once the first has quit. (d) the same message, the other way round. (e) the second launch opens the flyout of the first (the usual behaviour), no message. (f) at most one runs; if both show the message, start one again.
- **Automated:** partly. `DistributionGuardTests` (markers, the decision to run, redirect or show the notice, the real named marker), `InstanceNoticeTests` (the wording), and the `cross-flavour-instance` scenario on the VM (`scripts/vm/vm-cross-flavour.sh`: the other distribution shows exactly that notice, closes, exits and writes nothing to its data folder). Not automated: the look of the message box, the exit code of the other process, two starts at the same instant.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.30 The release package and the Store listing (owner, before the first submission)

- **Build:** the `release-dryrun-x64` or `release-dryrun-arm64` artifact of a recent pull request (a Dev-signed Store package with fake ids), then, for the real thing, the `store-upload` artifact of a release run you approved (`docs/release.md`).
- **Do:** (a) Reserve the app name in Partner Center ([Partner Center > Apps and games > New product > MSIX or PWA app](https://partner.microsoft.com/dashboard)); under Product management > Product identity copy the Package/Identity/Name, Package/Identity/Publisher, Package/Properties/PublisherDisplayName and the reserved name into the four variables of the `release` environment (`PARTNER_CENTER_PACKAGE_NAME`, `PARTNER_CENTER_PUBLISHER`, `PARTNER_CENTER_PUBLISHER_DISPLAY_NAME`, `PARTNER_CENTER_APP_NAME`). (b) Create the `release` environment with yourself as the required reviewer, the deployment branches `main` and `v*` tags, and the three secrets. (c) Run "Windows release" by hand with `ref` = `main`, approve it, download `store-upload`. (d) On a clean Windows user profile install the dry-run package (trust its `dryrun.cer` first), start it, connect one real account, wait for a tug. (e) Fill the listing from `docs/store/` (text, keywords, URLs, age rating, capabilities, screenshots from the scenarios). (f) Confirm the website's privacy page covers Windows: done, the page covers both the Mac and Windows apps since December 30, 2026. (g) Upload `store-upload` as a package flight to your own tester group first.
- **Expect:** (a) the four values are in the environment (the build stops and names any `__PARTNER_CENTER_*__` placeholder that is still open). (c) the run waits for your approval, then produces `store-package-x64`, `store-package-ARM64` and `store-upload`; the log shows no client id or secret. (d) the dry-run package runs, the first sign-in works and a tug appears on time. (e) every field has a value that matches what the app does today (`docs/store/listing.md` ends with what must not be promised). (g) Partner Center accepts the bundle, certification passes, the flight installs from the Store and the Windows App Runtime framework package installs with it (the assumption in `docs/spikes/2026-10-store-packaging.md`; if it does not, build with `-p:ReleaseWindowsAppSdkSelfContained=true`).
- **Automated:** partly. `check-release-package.ps1` and its tests (alias, publisher, placeholders, version, capabilities, logos, self-test and developer-file strings, a leaked id), the architecture and repository contracts, and the dry run on every pull request (build, check, install, start, Windows App Certification Kit on x64, bundle). Not automated: Partner Center, certification, the Store install, the first sign-in with real accounts and the Google and Microsoft consent screens.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.31 Right-click menus follow the app's theme

- **Build:** `msix-x64` (or `msix-arm64`). Windows in dark mode first (Settings > Personalization > Colors > Choose your mode), one account connected, the countdown chip on (Settings > Appearance > Countdown chip > Always). The tray icon should be visible in the taskbar corner (Settings > Personalization > Taskbar > Other system tray icons > TimeTug on), not in the overflow.
- **Do:** with Settings > Appearance > Theme on "Use system" and Windows in dark mode, open each of these and look at its colours: (a) right-click the tray icon; (b) right-click the countdown chip; (c) open the flyout and press "..." on a merged or overlapping meeting (the Settings window's "Add account" `+` menu in Settings > Accounts, and the drop-downs in Settings > Appearance and Tug Rules, count too); (d) press Test tug and open the Snooze menu on the tug. Then choose Light in TimeTug while Windows stays dark and repeat (a) to (c) without restarting TimeTug, then Dark in TimeTug with Windows in light mode and repeat, then "Use system" and flip Windows between Light and Dark while TimeTug runs and open the tray menu again each time. Last, turn on a high-contrast theme (Settings > Accessibility > Contrast themes) and open the tray menu and one more.
- **Expect:** every menu is dark when TimeTug is dark (the choice, or Windows' mode under "Use system") and light when TimeTug is light, with legible text: the tray menu (drawn by Windows itself) changes at the next time it is opened, no restart. The Snooze menu is dark with the tug (the tug is always dark navy). With Light chosen on a dark PC the tray menu is Windows' light menu over the dark desktop and may look grey; the text must still read. Under a contrast theme every menu uses the theme's colours.
- **Automated:** partly. `menu-theme` right-clicks the real tray icon with real input and reads the menu Windows draws off the screen: dark under Dark and light under Light whatever the PC's theme is, following a live change of the choice and of Windows' mode, the contrast theme left to Windows; and the XAML menus (menu, menu in its own window, drop-down) in a window forced to Light and to Dark. `chip-interaction` and `flyout-merge` check the chip's menu and the merge menu against their window's theme, `startup` that the real shell sets the mode, and `NativeMenuThemeTests` the decision (which mode for which choice, the follower following live changes). Not automated: a real change of Windows' mode, a real contrast theme (the scenario uses a fake), the Snooze and `+` menus on screen, and how the tray menu looks under Light on a dark PC.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 5.32 The question about sharing and the Privacy pane

- **Build:** `msix-x64` (or `msix-arm64`). Once on a PC without TimeTug, once as an update of a version that did not ask.
- **Do:** (a) New PC: walk through the first-run window to the end. (b) Update: start TimeTug with an account connected. Close the small window with its X, quit and start again. (c) Settings > Privacy: turn both switches on, press "Show what would be sent…", "Export…" and "Delete telemetry data…". (d) Restart TimeTug and open Settings > Privacy again.
- **Expect:** (a) after "Keep TimeTug handy" the window asks "Help improve TimeTug?" with both switches off. (b) the same question appears once, never over a tug; closing it means no, and it does not come back. (c) the preview holds only codes and rough counts, with no title, calendar name or address; the export opens the Windows save dialog and writes that file; the deletion asks first. (d) the switches are as you left them.
- **Automated:** partly. `settings-privacy` drives the question and the pane over the real engine (the answers, the preview, an export and a deletion); `TelemetryModelTests`, `SharingPromptTests` and the welcome tests cover when it asks. Not automated: the save dialog, and the update itself.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

---

## 6. Accessibility and appearance

### 6.1 Narrator reads the tug

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** turn Narrator on (Win+Ctrl+Enter), show a tug (Test tug or a real meeting). Use Tab, Return, Esc and the keys 1, 5, 0.
- **Expect:** Narrator announces the tug as it appears ("Test meeting starts in 4 minutes" or the real title and time), reads every control by its name (Join meeting, Snooze this reminder, Dismiss this reminder) and the hints; the keys work as on screen.
- **Automated:** partly. `a11y-hold` runs axe-windows over the welcome window and the tug (canary round, then fourteen rounds, no error-level violation; the welcome window’s steps are rounds 1, 2 and 14); the announcement and automation names are asserted in `tug-basic`. Not automated: what Narrator actually says.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 6.2 High contrast

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** Settings > Accessibility > Contrast themes: turn on Aquatic, then Night sky, then a light one (Desert). Show the tug and open the welcome window each time.
- **Expect:** the tug uses the system colours (Window and WindowText, outlined buttons, a filled Join), every word and control readable, no navy or acrylic left; the welcome window follows the theme; turning the theme off and on while a tug is up restyles it.
- **Automated:** partly. `tug-contrast-and-motion` (contrast theme screenshots and checks). Left for you: the real themes on a real display.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 6.3 Transparency effects off

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** Settings > Personalization > Colors > Transparency effects off; show the tug. Then on again.
- **Expect:** off: a solid navy backdrop with no blur; on: navy tinted acrylic with the desktop blurred behind it.
- **Automated:** partly. `tug-contrast-and-motion` (solid backdrop chosen and screenshot). Acrylic cannot be told apart in CI captures. Left for you: the look.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 6.4 Reduce motion

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** Settings > Accessibility > Visual effects > Animation effects off; show a tug in its last minute.
- **Expect:** the countdown does not pulse and nothing animates; with animation effects on, the last-minute countdown pulses gently.
- **Automated:** partly. `tug-contrast-and-motion` asserts the pulse flag follows the setting. Left for you: seeing it.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 6.5 Scaling and keyboard-only use

- **Build:** `msix-x64` (or `msix-arm64`).
- **Do:** set display scaling to 150 and 200 percent and text size to 150 percent (Settings > Accessibility > Text size); open the welcome window and show a tug. Then use only the keyboard: Tab through the welcome window, Return on a provider, Esc and Return on the tug.
- **Expect:** nothing is cut off or overlapping; focus is always visible; every action is reachable without the mouse (Join by Return, Dismiss by Esc, snooze by 1, 5, 0).
- **Automated:** partly. axe-windows (`a11y-hold`) checks names, roles and keyboard focus rules. Left for you: the look at large scaling.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

---

## 7. Failure cases on a managed PC

### 7.1 Credential Locker or the loopback address blocked

- **Build:** `msix-x64` (or `msix-arm64`) on a work PC with policies, if you have one.
- **Do:** try Google or Microsoft sign-in and an iCloud login.
- **Expect:** if the browser cannot reach the local redirect or Credential Locker is blocked, the accounts UI says so clearly and the log names the step; other accounts keep working; the app does not crash.
- **Automated:** partly. Platform tests simulate a blocked store and a failing loopback. Not automated: a real locked-down PC.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

---

## 8. Rust engine cutover

The engine inside the app is changing from the Swift library (`TimeTug.Engine` 1.x) to the Rust library (`TimeTug.Engine` 2.x). Nothing a person sees should change. The automated side (the full self-test on both architectures, the upgrade-in-place check with synthetic data, the clean-machine check) is done by CI and by the scripts in `scripts/vm`; this section is what only a person with real accounts, a real lock screen, a real sleep and a real clock can check. Run it once on the trial build before the Windows app adopts `TimeTug.Engine` 2.0.0, and once more on the release candidate.

**Which build.** The trial build is the development package that CI builds from the `rust-engine-trial` branch (draft pull request "Trial: Rust engine prerelease (do not merge)"); the artifacts are `msix-x64` and `msix-arm64` as for every other section, kept 14 days:

```
gh run list --repo binary-companion/timetug-windows --branch rust-engine-trial --workflow CI --limit 3   # newest green run
gh run download <run-id> --repo binary-companion/timetug-windows --name msix-arm64 --dir msix-trial-arm64   # or msix-x64
```

Read `commit.txt` in the artifact and write it in the Record line. The last Swift-engine build is the same download from a green `main` run made before the engine change landed (`--branch main`); items 8.2 and 8.13 need both.

**It must be a build with the OAuth client ids.** The CI package has none: CI holds no OAuth secret, and a development package reads the Google and Microsoft client ids at run time from `%LOCALAPPDATA%\TimeTug\dev-oauth.json` (`docs/development.md`, "OAuth client ids for local builds"). With the file absent the Accounts pane shows "This build is missing configuration for some account types, so they can’t be added right now.", Google and Microsoft are greyed in the `+` menu, and every item below that needs a real Google or Microsoft account is impossible. So: install the CI `msix-x64` or `msix-arm64` artifact **and** copy `dev-oauth.json` onto the PC by hand (the same Google desktop client and Microsoft client the Mac app uses; copy the file, never paste or print its contents). The Store and Direct packages that `windows-release.yml` builds carry the ids themselves, but that workflow builds only the default branch or a version tag, so it cannot build the trial; use it only for the release-candidate pass. The Windows account kind (item 8.9) also needs the Microsoft client id, because `BrokeredEngineHost` is offered only when the build has one.

**The unexplained start failure.** One earlier run on the owner’s PC showed the dialog "TimeTug couldn’t start". Its cause is not known. Item 8.1 is how it is caught if it comes back.

Recording is as in the rest of this file: one box per item, the date, the commit from `commit.txt` and notes. A failed item becomes an issue on `timetug-windows`; do not merge the engine cutover while one is open.

### 8.1 Start: no "TimeTug couldn’t start" dialog

- **Build:** the trial `msix-x64` or `msix-arm64`, installed with `vm-install.ps1`, with `dev-oauth.json` in place.
- **Do:** start TimeTug from the Start menu. Quit it from the tray and start it again, ten times in a row; once also right after signing in to Windows (with launch at sign-in on) and once after the PC has been asleep. Watch for a window titled "TimeTug couldn’t start".
- **Expect:** it never appears. Each start reaches the tray icon (and the welcome window when there is no account) within a few seconds. **If the dialog appears, leave it open** (do not click Close), and before anything else: copy the text of the dialog (select it, or screenshot it), then read `%LOCALAPPDATA%\Packages\BinaryCompanion.TimeTug.Dev_68z4tsj3tx7ew\LocalState\logs\timetug.log` and find the line **`TimeTug could not start. <reason>`**: the reason is the exception type and message, which is the whole diagnosis. Keep the log (the lines carry steps and outcomes, never an email or token), note which of the starts failed, what ran just before (a restart, an install over the old package, sleep, sign-in) and the time, and file it. Do not reinstall first: the failing state is the evidence.
- **Automated:** partly. `startup` starts the real composition root and the real native engine once per CI run, with a scripted host; the clean-machine check started the installed development package on an ARM64 VM with no Visual C++ runtime. Neither repeats starts, so a rare failure like the owner’s needs this item. Not automated: the owner’s PC, its policies and its antivirus.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.2 Add each account kind

- **Build:** the trial package with `dev-oauth.json`.
- **Do:** from the welcome window or Settings > Accounts add, one after the other: a Google account (browser sign-in), a Microsoft account (browser sign-in), iCloud with an app-specific password, an iCal link (an https calendar link), and Other (CalDAV) if you have one. Choose which calendars tug for each. Then check each row again after quitting and restarting.
- **Expect:** each kind signs in as in sections 2.1 to 2.5, shows "Connected" and its calendars, and the next meetings of each appear in the flyout. Nothing differs from the same steps on the last Swift-engine build (install that build on a second PC or earlier in the day to compare the wording and the calendar lists).
- **Automated:** partly. The engine’s conformance scenarios and the .NET suite run against the Rust library, and the self-test covers the accounts UI over a scripted engine and over the real engine. Not automated: the real providers.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.3 Refresh

- **Build:** the trial package, after 8.2.
- **Do:** change a meeting on each calendar from another device (new title, a time moved, one added, one deleted). Wait for the next refresh, or press refresh in the flyout.
- **Expect:** the flyout and the tooltip show the change within the usual refresh time, a moved meeting’s tug moves with it, a deleted meeting’s tug is gone, and no account turns to "Sign in again" or "Can’t reach this calendar" without cause.
- **Automated:** partly. The engine’s scenarios replay recorded provider answers. Not automated: real provider changes and timing.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.4 A takeover fires at the lead time

- **Build:** the trial package.
- **Do:** create a meeting that starts 4 minutes from now with a conferencing link; leave the PC alone.
- **Expect:** the tug takes over the screen 60 seconds before the start, with the right title, the countdown and Join; not earlier, not later, and once.
- **Automated:** partly (`tug-basic`, and the engine’s scenarios on a manual clock). Not automated: the real clock and the real calendar.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.5 Join, snooze (it fires again), dismiss

- **Build:** the trial package.
- **Do:** on three real tugs: press Join; press Snooze and pick 1 minute; press Dismiss.
- **Expect:** Join opens the conferencing link in the default app or browser and closes the tug. The snoozed tug comes back after a minute, once. A dismissed tug does not come back for that meeting, also not after you quit and start TimeTug. Nothing changes in your calendar.
- **Automated:** partly (`tug-snooze`, `tug-dismiss`; sections 3.2 and 3.4). Not automated: the real return of a snoozed tug.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.6 A takeover while the screen is locked

- **Build:** the trial package, on a real PC.
- **Do:** create a meeting that starts 4 minutes from now. Lock the PC (Win+L) before the tug is due and wait until 2 minutes after the start. Unlock. Repeat once with a meeting that you delete from another device while locked.
- **Expect:** as 4.3: nothing on the lock screen; right after the unlock one tug with "Started 2 min ago" and Join; for the deleted meeting, no tug.
- **Automated:** partly (`tug-late-return`, `tug-meeting-gone`). Not automated: a real lock screen.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.7 Resume from sleep across a meeting start

- **Build:** the trial package, on a real PC with sleep available.
- **Do:** create a meeting that starts 6 minutes from now. Put the PC to sleep (Start > Power > Sleep) at once and wake it 2 minutes after the meeting’s start time. Repeat with the lid closed if it is a laptop.
- **Expect:** after the wake **one** late takeover ("Started 2 min ago", Join as the primary button): not zero and not two. TimeTug is still running, the tooltip is right, the CPU is not busy (Task Manager, a minute after the wake), no "TimeTug couldn’t start" and no repeat of a tug you already dismissed.
- **Automated:** no. On the Parallels VM `scripts/vm/vm-suspend.sh` followed by a resume was used to check that the app and its engine survive a suspend (process alive, window responding, memory and CPU unchanged; recorded in `docs/rust-port/baselines.md` of `timetug-shared`), but a scheduled takeover needs a calendar account, which the VM does not have. This item is owner-attended.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.8 Time-zone change while the app runs

- **Build:** the trial package, with a meeting later today.
- **Do:** with TimeTug running, change the time zone in Settings > Time & language > Date & time (for example 3 hours east), without restarting TimeTug. Look at the flyout and the tooltip. Change it back. Then create a meeting that starts 4 minutes from now in the new zone and wait for its tug.
- **Expect:** the same meeting shows at its new local clock time (3 hours later), the countdown is unchanged, the tug for a meeting fires 60 seconds before its real start in either zone, and nothing fires twice or is dropped at the moment of the change.
- **Automated:** no scenario changes the Windows time zone while the app runs.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.9 The Windows account kind: sign out and back in

- **Build:** the trial `msix-arm64` or `msix-x64` with `dev-oauth.json` containing the Microsoft client, on a PC signed in to Windows with a Microsoft account (sections 2.6 and 2.11).
- **Do:** add the Windows account (Continue in the welcome window, or `+` > Microsoft). Then sign out of Windows and in again, and start TimeTug. Then remove the account under Settings > Accounts and add it again.
- **Expect:** the account is an ordinary Microsoft row, "Connected", with its calendars; after the sign-out and in again it is still connected and refreshes without a Windows dialog; after the removal and re-adding it is back as in 2.6. The account kind is the same as on the Swift-engine build (`microsoft-brokered`; the upgrade check proves this on synthetic data).
- **Automated:** partly (`welcome-brokered`, `accounts-brokered`, the upgrade check). Not automated: the real Windows dialog and a real sign-out.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.10 Duplicate merge, unmerge, separate, forget

- **Build:** the trial package, with a meeting that sits on two calendars (for example a shared invitation also on your own calendar) and two overlapping meetings that are not copies.
- **Do:** as 5.19: open the flyout; merge the overlapping pair by hand; unmerge it; mark a doubled meeting "Not the same meeting"; then turn on Settings > AI > Duplicate meetings and choose Forget learned corrections (confirm); quit and restart TimeTug between the steps.
- **Expect:** the doubled meeting shows once, "N events merged"; unmerge and "Not the same meeting" keep their result after a restart; after Forget learned corrections the engine decides again by itself (the doubled meeting is merged again). The same cards and wording as on the Swift-engine build for the same calendars.
- **Automated:** partly (`flyout-merge`, the engine’s dedup vectors and the dedup benchmark). Not automated: your real calendars.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.11 Remove an account

- **Build:** the trial package, with two or more accounts.
- **Do:** remove one account (Settings > Accounts > the `-` or the three dots > Remove account) and confirm; look in Control Panel > Credential Manager > Windows Credentials before and after.
- **Expect:** as 5.14: the question names the account; after Remove its meetings are gone from the flyout, its `TimeTug` credential entries are gone, the other accounts are untouched and still refresh.
- **Automated:** partly (`settings-accounts`). Not automated: the real Credential Locker.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.12 Quit and restart: state persists

- **Build:** the trial package, after 8.2 to 8.11 with settings changed (lead time, a calendar’s Tug switch, a dismissed meeting, a manual merge).
- **Do:** quit TimeTug from the tray and start it again; then end the process in Task Manager (not a clean quit) and start it again; then restart Windows.
- **Expect:** after each: the same accounts, calendars, settings, dismissed and merged state; no welcome window; a meeting you dismissed before stays dismissed; no "TimeTug couldn’t start" (item 8.1).
- **Automated:** partly (the upgrade check compares accounts, settings, ledger and lessons before and after an install). Not automated: the real accounts and a real Windows restart.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.13 Upgrade a PC that has real accounts (Swift engine to Rust engine)

- **Build:** first the last Swift-engine build (a green `main` run from before the engine change; the same `msix-x64` or `msix-arm64` download), then a Rust-engine build of the same architecture **with a higher package version**, with `dev-oauth.json` in place for both. Since `TimeTug.Engine` 2.0.0 the `main` builds are package version `0.2.0.0` (Swift-engine `main` builds were `0.1.0.0`; the trial branch used `0.1.1.0`, commit `dbfdfff`), so any green `main` run on 2.0.0 or later installs over a Swift-engine build: Windows refuses to replace a package by another of the same identity and version (error `0x80073CFB`), and an older trial artifact (`0.1.0.0`) cannot be installed over a `main` build. Removing the old package first is not an option: a removal deletes the app’s data, which is what this item checks.
- **Do:** on the PC that has real **Google, Microsoft (browser), Microsoft through the Windows account, iCloud and iCal-link** accounts on the Swift-engine build: change two settings, mark one meeting dismissed, and note what each account shows (Settings > Accounts, and the flyout). Quit TimeTug from the tray. From an elevated PowerShell trust the trial certificate (`vm-install.ps1 -Stage Trust` from the trial artifact), then install the trial package over the old one from a normal PowerShell: `Add-AppxPackage -Path <trial>.msix -DependencyPath (Get-ChildItem <trial>\Dependencies\<arch>\*.msix).FullName`. **Do not use `vm-install.ps1 -Stage Install` or `-Stage All` for this step**: it removes the installed package first. Start TimeTug.
- **Expect:** all five accounts are still there with the same names and calendars, none asks to sign in again, the two settings and the dismissed meeting are as you left them, and every account refreshes (change a meeting on each calendar and see it arrive). No welcome window, no "TimeTug couldn’t start". If an account asks to sign in again, note which kind and what the row says: that is a persisted-format or credential-store break and blocks the cutover.
- **Helper:** `scripts/vm/owner-upgrade-check.ps1` does the install step and the data comparison for you, without removing anything: `powershell -ExecutionPolicy Bypass -File <repo>\scripts\vm\owner-upgrade-check.ps1 -TrialFolder <trial folder> -Step Before` (normal PowerShell: architecture check and a snapshot of the app's data folder, file names, sizes and hashes only), then `-Step Trust` (elevated), then `-Step Upgrade` (normal PowerShell, TimeTug quit first). It prints a before/after comparison and never reads `dev-oauth.json`, tokens or calendar content; the "Expect" checks of real accounts stay yours.
- **Automated:** partly. `scripts/vm/vm-upgrade-check.sh` installs the Swift-engine build, seeds synthetic engine data, installs the Rust-engine build (one higher in the third part of the package version, for example `0.2.1.0`) over it and compares accounts by kind and name, settings, ledger entries and lessons, and that no data file was deleted or emptied; the account kinds include `microsoft-brokered`. Not automated: real accounts, real tokens in the Credential Locker, a real PC. **Owner only**, and it needs a build with OAuth client ids (see "Which build" above).
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________

### 8.14 Footprint on a real PC

- **Build:** the Swift-engine and the trial build of the PC’s architecture.
- **Do:** on one PC and one account set, note for each build: the folder size of the install location (`(Get-AppxPackage BinaryCompanion.TimeTug.Dev).InstallLocation`), Task Manager’s Memory and CPU for TimeTug ten minutes after the start with nothing happening, and the seconds from starting TimeTug to the tray icon. `scripts/vm/vm-measure.ps1` records the same numbers.
- **Expect:** the trial package is smaller; memory, idle CPU and start time are no worse than the Swift-engine build (10% tolerance on time and CPU). The VM numbers are in `docs/rust-port/baselines.md` of `timetug-shared`, "Windows app, Swift engine versus Rust engine".
- **Automated:** yes for the VM (`vm-measure.ps1`). Not automated: your PC.
- **Record:** ☐ pass ☐ fail · Date: ________ · Commit: ________ · Notes: ________
