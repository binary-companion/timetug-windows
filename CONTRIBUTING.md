# Contributing to TimeTug for Windows

Thanks for helping build the Windows app. Read [`AGENTS.md`](AGENTS.md) first, then
[`docs/architecture.md`](docs/architecture.md) for the layers and test strategy.

## Build and test

Build and test steps for Windows 11 x64 and ARM64 are in
[`docs/development.md`](docs/development.md). The app uses WinUI 3, .NET 10 and MSIX on
top of the shared engine.

## Pull requests

- Open pull requests against `main`; do not push directly to `main`.
- Keep each pull request focused, and explain the reason for the change.
- Add or update tests for behaviour changes, and update `docs/parity.md` when a Mac
  capability changes status.
- Keep engine changes in `timetug-shared` unless the change is Windows-specific.
- All required CI checks must pass before merge.
- Follow [GOVERNANCE.md](GOVERNANCE.md) for roles, responsibilities and access review.
- Follow [SUPPORT.md](SUPPORT.md) for support scope and duration.

## Developer Certificate of Origin

Every commit must assert that you are legally authorized to contribute it. Add a
`Signed-off-by` line that matches the commit author name and email:

```sh
git commit --signoff
```

All non-merge commits in a pull request are checked by `.github/workflows/dco.yml`.
A commit without a matching sign-off fails the `DCO` check. Do not add a sign-off
for another person. For Dependabot pull requests the check also accepts
Dependabot's fixed `Signed-off-by: dependabot[bot] <support@github.com>` line, but
only when GitHub verifies the commit as GitHub-signed and attributed to the
official Dependabot account. See the
[Developer Certificate of Origin](https://developercertificate.org/) for the full
assertion.

## Security and dependencies

- Report security problems privately as described in [SECURITY.md](SECURITY.md).
- Dependency and static analysis rules are in
  [docs/vulnerability-management.md](docs/vulnerability-management.md).
- Secrets must never be committed; see
  [docs/secrets-management.md](docs/secrets-management.md).

Source code is licensed under MIT with the Commons Clause (`LICENSE`). The brand artwork
in `artwork/` is all rights reserved (`artwork/LICENSE.md`).
