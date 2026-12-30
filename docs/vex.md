# VEX statements

This project uses OpenVEX for vulnerability exploitability statements. The
machine-readable document is `vex.json` at the repository root.

## Current statements

There are none. Add `vex.json` at the repository root with the first one.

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
