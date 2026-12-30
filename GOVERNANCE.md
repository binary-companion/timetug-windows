# Governance

TimeTug for Windows is maintained by Binary Companion LLC.

## Roles and responsibilities

| Role | Who | Responsibilities |
| --- | --- | --- |
| Maintainer and owner | Scott O'Bryan, Binary Companion LLC | Reviews and merges pull requests, manages releases and repository settings, controls access, appoints collaborators, responds to security reports, and keeps the security and contribution documents current. |
| Contributors | Anyone who opens an issue or pull request | Follow `CONTRIBUTING.md`, sign off commits under the Developer Certificate of Origin, add tests for behaviour changes, and disclose security problems privately. |
| Users and security reporters | Anyone who uses the app or reports a problem | Use the support and private vulnerability reporting channels. Do not publish a security problem before a fix is available. |

The maintainer makes final decisions on scope, releases, licensing and access.
Decisions are recorded in issues, pull requests or the repository documents.

## Collaborator permission review

Collaborators are reviewed before they receive permissions beyond read access.

- The maintainer confirms the person's identity and contribution history before
  granting write, maintain or admin access.
- Access follows least privilege. Only the maintainer has admin access. Write
  access is limited to people who need it to merge changes or manage releases.
- Access to the `release` and `tracking` environments, repository secrets and
  publishing settings is limited to the maintainer.
- The maintainer reviews collaborator access at least every 12 months and
  removes access when it is no longer needed or when a collaborator leaves.
- A request for escalated access must be recorded in a repository issue or pull
  request and approved by the maintainer before the permission is granted.

## Security and licensing decisions

Security reports follow [SECURITY.md](SECURITY.md). Dependency and vulnerability
handling follow [docs/vulnerability-management.md](docs/vulnerability-management.md).
Licensing decisions require the owner's approval and are recorded in the
repository.

## Non-author approval

This project has a single maintainer, so non-author approval cannot currently be met: the maintainer bypasses
the one-approval ruleset rule to merge their own work. When a second maintainer joins, that bypass will be
removed and non-author approval will be enforced for every change to the primary branch.
