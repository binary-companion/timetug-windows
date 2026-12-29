# Security assessment

**Project:** TimeTug for Windows  
**Assessment date:** 2026-12-29  
**Assessor:** Scott O'Bryan, Binary Companion LLC (self-assessment)  
**Scope:** the Windows app repository, its build and release workflows, and its
use of the shared `TimeTug.Engine` package.

## Result

The self-assessment found no open critical or high security issue in the
repository at this date. The project has a small attack surface: a packaged
Windows app with two account providers, local calendar data and an
owner-approved release pipeline. The main risks are the single-maintainer
model, reliance on the shared engine and dependencies, and the fact that the
Direct build has no signing certificate yet.

## Controls reviewed

| Area | Status | Evidence |
| --- | --- | --- |
| Authentication and repository access | Present | Organization 2FA, protected `main` ruleset, owner-only admin, Dependabot and secret scanning. |
| Code review and contributor authorization | Partial | PRs and required checks are enforced; branch rules currently require no non-author approval because there is one maintainer. A DCO check now requires per-commit sign-off. See [CONTRIBUTING.md](../CONTRIBUTING.md). |
| Secrets and credentials | Present | [secrets-management.md](secrets-management.md); protected environments; package leak checks; `dev-oauth.json` ignored. |
| Dependency security | Present | Exact versions in `Directory.Packages.props`; NuGet audit; OSV-Scanner; Dependabot; [dependency-management.md](dependency-management.md). |
| Static analysis | Present | CodeQL C# analysis in `.github/workflows/security.yml`; architecture tests and repository contract checks. |
| Release integrity | Present | Owner-approved `release` environment; commit pinned by the plan job; package checks; Microsoft Store signing; [release-verification.md](release-verification.md). |
| Vulnerability disclosure | Present | Private GitHub advisories and email in [SECURITY.md](../SECURITY.md); public advisory record in [security-advisories.md](security-advisories.md). |
| Threat model | Present | [threat-model.md](threat-model.md), reviewed with this assessment. |

## Findings and actions

1. **Single-maintainer review.** Only one collaborator can approve changes. The
   repository uses a protected branch and required checks, but cannot require a
   second human reviewer until another maintainer is added. Accepted risk for
   now; revisit if a second maintainer joins.
2. **Direct build signing.** The Direct flavour is not distributed. A signing
   certificate and verification process must exist before any Direct package is
   released.
3. **Shared engine trust.** The app pins `TimeTug.Engine` and carries its licence
   notices. Engine security depends on the `timetug-shared` review and release
   process; updates are reviewed and tested here.
4. **Licence.** The source is MIT with the Commons Clause. This is not a security
   defect, but it fails the OSPS open-source licence controls and is recorded as
   an accepted limitation.

## Review schedule

The assessment and the threat model are reviewed at least every 12 months and
after a significant change to authentication, data storage, network access,
dependencies or release automation. Next review: 2027-12-29.
