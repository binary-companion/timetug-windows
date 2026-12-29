# Secrets and credentials management

This policy covers secrets and credentials used by the TimeTug for Windows
project, both in the repository and in CI.

## What counts as a secret

- OAuth client secrets and tokens for Google and Microsoft accounts.
- Calendar account refresh tokens and access tokens.
- The GitHub App private key used by the tracking workflow.
- Future code-signing certificates and private keys.
- Any local certificate private key or password.

## Storage and access

- Secrets are never committed to the repository. `.gitignore` excludes
  `dev-oauth.json`, `ReleaseOAuthIds.g.cs`, certificate and key files, and local
  settings.
- GitHub Actions secrets live in the `release` environment (the three OAuth
  client values) or the `tracking` environment (`APP_PRIVATE_KEY`). Jobs that
  need them run in that environment and require the owner's approval.
- Repository workflow checks (`scripts/ci/check-repository-contracts.py`) allow
  only those secret names in those environments and reject any other secret
  reference.
- The release build writes OAuth client IDs into a generated, git-ignored source
  file for the build and deletes it afterwards. The build never prints or logs
  the values, and `scripts/ci/check-release-package.ps1` checks that the values
  do not leak into the package.
- User account tokens stay in the Windows Credential Locker (or the Web Account
  Manager broker). The app does not write tokens to logs, settings files or
  diagnostics.
- Local development uses `%LOCALAPPDATA%\TimeTug\dev-oauth.json`, copied by hand
  and ignored by git. It is never printed or attached to an issue.

## Rotation and removal

- Rotate OAuth client secrets and the GitHub App private key when a person with
  access leaves, when exposure is suspected, or at least once every 12 months.
- Revoke a compromised token, secret or certificate immediately, replace it in
  the owning environment, and record the incident in a private security advisory.
- Remove a secret from the environment when it is no longer used.
- For user credentials, the app removes the account's secrets from the Windows
  Credential Locker when the user removes the account.

## Incident response

If a secret is exposed, do not repeat it in an issue or commit. Report it through
[SECURITY.md](../SECURITY.md), rotate it, review workflow and repository audit
logs, and add a preventive check or test. The project uses GitHub secret scanning
and push protection on the public repository.
