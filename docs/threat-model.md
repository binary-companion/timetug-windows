# Threat model

This threat model covers TimeTug for Windows: the WinUI 3 app, the shared
`TimeTug.Engine` package, account sign-in, calendar data, local storage and the
build and release pipeline.

## Assets

- Google and Microsoft OAuth tokens and the account configuration held by the
  Windows Credential Locker or Web Account Manager broker.
- Calendar event details, meeting links, attendee names and notes shown in the
  flyout, tug window, tray and settings.
- Local app settings, logs and the diagnostic bundle the user can copy.
- Release credentials and OAuth client values in the `release` environment.
- Package identity, release artifacts and the integrity of the update channel.

## Actors and trust boundaries

- **User:** signs in to accounts, grants consent, controls settings and can copy
  diagnostics.
- **Windows and the WAM broker:** hold and release account tokens and provide
  Credential Locker storage.
- **Calendar and identity providers:** Google and Microsoft services reachable
  over HTTPS through the engine host.
- **WinUI app (App), Presentation library and Platform library:** separated by
  the dependency rules in [architecture.md](architecture.md). Platform owns
  network, broker, credential and native-engine access.
- **Shared engine (`TimeTug.Engine`):** native Rust library loaded by Platform;
  decides schedule, dedup and takeover events.
- **Release pipeline and owner:** GitHub Actions with the protected `release`
  environment, the owner's approval, Partner Center upload and Microsoft Store
  signing.
- **Contributor and attacker:** untrusted pull requests, dependencies, calendar
  payloads, links and web content.

## Threats and mitigations

| Threat | Mitigation |
| --- | --- |
| Token theft from logs, disk or diagnostics | Tokens stay in the Credential Locker/broker. The architecture tests reject logging of titles, links, tokens, secrets, passwords and user identifiers. OAuth values are compiled only for release builds and are deleted after the build; package checks look for leaked values. |
| Malicious or malformed calendar data | The engine validates external responses and limits reply size and time; the app treats event text as data, not markup or commands. Provider types stay out of the app models. |
| Malicious dependency or build action | Dependencies are exact-pinned, restored from nuget.org, audited by NuGet and OSV-Scanner, and updated by Dependabot. Workflow actions are pinned to commit SHAs; repository contracts forbid unpinned actions. |
| Secret or credential exposure in CI | Secrets are limited to the protected `release` and `tracking` environments; workflow contracts allowlist names and block other secret references. Pull requests never receive secrets. |
| Unauthorized or modified release | Only merged default-branch commits build; the plan job pins the commit. The release environment requires owner approval. Partner Center upload is manual and Microsoft Store signs the package. |
| Privilege escalation on the user's PC | The app never runs elevated. Focus changes use the normal activation path; architecture tests reject focus-stealing APIs. The package requests only `runFullTrust` and `internetClient`. |
| Account sign-in phishing or broker misuse | Sign-in uses MSAL and the Windows broker behind `IBrokerClient`; only Platform may call them. OAuth client values come from the release environment. |
| Denial of service or runaway timing | Cancellation and deadline handling stay in the engine; the app injects the time source and architecture tests forbid timers outside Platform. |

## Dependencies on other projects

TimeTug for Windows consumes `calendar-connectors` and `timetug-shared`
(`TimeTug.Engine`). Their threats and security assessments are tracked in those
repositories; this model covers how the app uses them. `timetug-shared` is
moving to Apache-2.0 in its own repository; this app's pinned engine release is
tracked in `Directory.Packages.props`.

## Residual risks and review

- The project has a single maintainer. Review and release approvals depend on
  that account remaining secure.
- The Windows app trusts the released `TimeTug.Engine` package; a compromised
  engine release would affect it.
- The source licence is MIT with the Commons Clause, which is not an
  OSI-approved open source licence. This is a known licensing limitation, not a
  security control.
- Direct builds are not distributed yet and have no signing certificate.
- No independent penetration test has been performed.

This threat model is reviewed at least every 12 months or when a significant
component, network flow or trust boundary changes. Next review: 2027-12-29.
