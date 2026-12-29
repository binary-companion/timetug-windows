# TimeTug for Windows

[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/binary-companion/timetug-windows/badge)](https://scorecard.dev/viewer/?uri=github.com/binary-companion/timetug-windows)
[![OSPS Baseline](https://github.com/binary-companion/timetug-windows/actions/workflows/osps-baseline.yml/badge.svg?branch=main)](https://github.com/binary-companion/timetug-windows/actions/workflows/osps-baseline.yml)

TimeTug takes over your screen a minute before a meeting starts, so you never hyperfocus through one. This repository is the Windows app: a native Windows 11 application (WinUI 3, .NET 10, MSIX) on the same shared engine as the Mac app, so what and when are identical on both.

Status: under construction (phase 5 of the Windows program). `docs/parity.md` tracks every Mac capability.

- Requires Windows 11 22H2 (build 22621) or later, x64 or ARM64.
- Build and test: see `docs/development.md`.
- See [Architecture](docs/architecture.md) for layers, dependency rules, feature ownership and test strategy.
- Contributing and agent rules: `AGENTS.md`.

## License

Source code: MIT with the Commons Clause (`LICENSE`). The brand artwork in `artwork/` is all rights reserved (`artwork/LICENSE.md`).
