# Security policy

## Reporting a vulnerability

Please report security problems privately. Use the **Report a vulnerability** button on the
[Security tab](https://github.com/binary-companion/timetug-windows/security/advisories/new)
to open a private security advisory. If you cannot use GitHub, email
[sobryan@binarycompanion.com](mailto:sobryan@binarycompanion.com).

Do not open a public issue for a security problem. Please include what you found, how to
reproduce it, and the impact you expect. You can expect an acknowledgement within a few days.

## In scope

- The WinUI app, MSIX packaging and release scripts
- Handling of calendar data, meeting links and account credentials
- Embedded web content and the local landing page

## Supported versions

Only the latest published release receives security fixes. Support starts on the
release date and ends when a newer release is published, or 12 months after
publication, whichever comes first. See [SUPPORT.md](SUPPORT.md).

## More security documents

- [docs/secrets-management.md](docs/secrets-management.md) - credential and secret handling.
- [docs/vulnerability-management.md](docs/vulnerability-management.md) - dependency and static analysis remediation, including pre-release rules.
- [docs/vex.md](docs/vex.md) - non-exploitable vulnerability statements.
- [docs/security-advisories.md](docs/security-advisories.md) - public vulnerability record.
- [docs/threat-model.md](docs/threat-model.md) and [docs/security-assessment.md](docs/security-assessment.md) - security design and self-assessment.
- [docs/release-verification.md](docs/release-verification.md) - how to verify a Store release.
- [GOVERNANCE.md](GOVERNANCE.md) - roles and collaborator access review.

## Bounty

TimeTug for Windows is maintained by Binary Companion LLC. There is no bug bounty.
