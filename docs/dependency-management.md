# Dependency management

This document describes how TimeTug for Windows selects, obtains and tracks its
dependencies.

## Selection

- Every direct dependency is pinned to an exact version in
  `Directory.Packages.props`. Versions do not float. Comments record the reason
  for a pin when a security or compatibility constraint requires it.
- Packages come from nuget.org only; `nuget.config` clears other sources.
- The shared engine is the pinned `TimeTug.Engine` package from the
  `timetug-shared` repository. Engine updates arrive through version bumps.
- Adding a dependency or changing a pin requires a pull request that explains
  the reason and passes CI, dependency review and security checks.
- Copyleft or otherwise restrictive licences are reviewed by the owner before a
  dependency is added. [docs/third-party.md](third-party.md) records the licence
  notices that ship with the app.

## Obtaining and tracking

- NuGet restores packages with the .NET SDK pinned by `global.json` and the
  versions in `Directory.Packages.props`.
- The build enables NuGet audit and treats warnings as errors, so a known
  vulnerability reported by NuGet fails restore and CI.
- Dependabot checks NuGet packages and GitHub Actions weekly and opens pull
  requests for updates (`.github/dependabot.yml`).
- The security workflow runs OSV-Scanner on every pull request, push to `main`
  and weekly schedule, and fails on known vulnerabilities. The `sca` job
  restores the solution with temporary NuGet lock files, then scans those lock
  files with the pinned OSV-Scanner release binary (checksum verified).
- The icon-generation build tool pins Pillow to a fixed version and is scanned
  by OSV-Scanner with the other pinned requirement files.
- The release workflow generates a CycloneDX SBOM for each Store package and
  uploads it as a workflow artifact.
- Dependency changes are reviewed like code changes. Release notes record
  notable dependency and engine updates.

The remediation thresholds and pre-release rules are in
[docs/vulnerability-management.md](vulnerability-management.md).
