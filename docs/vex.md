# VEX statements

This project uses OpenVEX for vulnerability exploitability statements. The
machine-readable document is [`vex.json`](../vex.json).

## Current statements

As of 2026-12-29 there is one statement in [`vex.json`](../vex.json):

- **GHSA-rr9w-vmjp-9cg9 (Pillow 13.0.0, `not_affected`).** Pillow is used only
  by the maintainer-run icon generator (`scripts/ci/make-icons.py`) on trusted
  artwork input. It is not installed in CI, the app build or the shipped app.
  OSV-Scanner ignores this ID until 2027-03-31 through `osv-scanner.toml`.
  Recheck the statement before that date or when Pillow changes.

## Process

When a scanner reports a vulnerability that does not affect this project, the
maintainer adds an OpenVEX statement with:

- the vulnerability identifier and the affected product (`TimeTug for Windows`,
  package identity or component);
- the VEX status (`not_affected` or `affected`) and justification;
- a plain-language impact statement and any mitigation;
- the date and the version of the document.

The statement must be reviewed at least every 90 days and whenever the affected
component changes. Non-exploitable findings are still tracked in code scanning
until the VEX entry is merged. See
[docs/vulnerability-management.md](vulnerability-management.md).
