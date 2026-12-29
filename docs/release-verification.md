# Release verification

TimeTug for Windows is distributed through the Microsoft Store. This repository
does not publish public GitHub release assets. The release workflow builds
unsigned Microsoft Store packages and uploads them as internal workflow
artifacts; the owner uploads the package to Partner Center, and the Microsoft
Store signs the package before users receive it.

## What is released

- **Store package:** `TimeTug_<version>_x64_arm64.msixupload` from the `bundle`
  job of `.github/workflows/windows-release.yml`. It contains the x64 and ARM64
  packages and is the file the owner uploads to Partner Center.
- **Workflow artifacts:** `store-package-x64`, `store-package-ARM64`,
  `store-sbom-x64`, `store-sbom-ARM64` and `store-upload`. These are unsigned
  build artifacts for review, not user downloads. Do not install a workflow
  artifact as a release.
- **Direct (website) build:** the script supports a Direct flavour, but it is
  not part of the release workflow and no signing certificate exists yet. No
  Direct package is distributed.

## Verify an installed Store release

The expected author is the Microsoft Store signing process. The expected
publisher identity is the `Publisher` value and package identity `Name` from the
release's Store listing or package manifest. On Windows, open PowerShell and run:

```powershell
$pkg = Get-AppxPackage -Name '<Package Identity Name from the release>'
$pkg | Select-Object Name, Publisher, Version, SignatureKind, InstallLocation
```

Expected result:

- `SignatureKind` is `Store`.
- `Publisher` and `Name` match the identity shown for the release.
- `Version` matches the released version.

If `SignatureKind` is not `Store`, or the publisher or identity differs from the
release metadata, do not use the package: report it through
[SECURITY.md](../SECURITY.md).

The package manifest in the repository uses Partner Center placeholders for the
Store identity; the real values are filled in only during the approved release
build from the `release` environment variables.

## Verify a workflow artifact (maintainers)

Workflow artifacts are unsigned and are protected by the workflow run record.
Before uploading a package, the owner confirms:

1. The run is a `Windows release` run for the expected commit and version.
2. The `plan` job checked the commit on the default branch and the release
   environment approval was granted.
3. `scripts/ci/check-release-package.ps1` passed in both build jobs.
4. The `store-sbom-x64` and `store-sbom-ARM64` CycloneDX SBOM artifacts were
   generated for the same version and commit.

The release dry run (`.github/workflows/windows-release-dryrun.yml`) builds with
fake OAuth values and a throwaway certificate and uploads test packages under
`release-dryrun-*`; those are not releases and must not be redistributed.

## Future signed release assets

If a future process publishes GitHub release assets (for example a signed
Direct build), it must upload a `SHA256SUMS` file listing every asset and a
Sigstore bundle `SHA256SUMS.sigstore.json` signed keyless by the release
workflow through GitHub OIDC. Verification would use:

```sh
sha256sum -c SHA256SUMS
cosign verify-blob --bundle SHA256SUMS.sigstore.json \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com \
  --certificate-identity-regexp '^https://github\.com/binary-companion/timetug-windows/\.github/workflows/.*$' \
  SHA256SUMS
```

Those assets do not exist yet; this section records the required process when
they are introduced.
