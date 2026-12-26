<#
.SYNOPSIS
  Installs the TimeTug development MSIX and trusts its throwaway certificate.
.DESCRIPTION
  Works with the CI artifact (msix-x64 or msix-arm64: the .msix, Dependencies\<arch>\, dev.cer and this script side by
  side) and with a local build (scripts\ci\build-msix.ps1 calls this script). Windows PowerShell 5.1 and PowerShell 7.

  Two things are needed and they need different rights:
    Trust    puts the public certificate in LocalMachine\TrustedPeople. Needs an elevated session (or SYSTEM).
    Install  registers the package for the CURRENT user (Add-AppxPackage). Run it as the person who will use the app.
  On your own PC run this script once from an elevated PowerShell: Stage All does both. On the Parallels VM the helper
  scripts/vm/vm-selftest.sh runs Trust as SYSTEM and Install as the logged-in user.

  The certificate is a throwaway made by the CI job (valid two days); its private key was deleted there and is not in
  the artifact. Trusting it only lets Windows accept packages signed by it. Remove it again with -Stage Uninstall.
.PARAMETER Folder
  The artifact folder (or build\msix\layout). Default: the folder of this script.
.PARAMETER Package
  The .msix to install. Default: the one package under Folder (not counting Dependencies).
.PARAMETER Certificate
  The public .cer. Default: dev.cer in Folder or its parent, else the .cer next to the package.
.PARAMETER Platform
  x64, ARM64 or x86: which package and which Dependencies folder. Default: taken from the package name.
.PARAMETER Stage
  Trust, Install, All (default) or Uninstall (removes the package and the trusted throwaway certificates).
#>
[CmdletBinding()]
param(
    [string]$Folder = $PSScriptRoot,
    [string]$Package,
    [string]$Certificate,
    [string]$Platform,
    [ValidateSet('Trust', 'Install', 'All', 'Uninstall')]
    [string]$Stage = 'All'
)

$ErrorActionPreference = 'Stop'
$script:PackageName = 'BinaryCompanion.TimeTug.Dev'
$script:Publisher = 'CN=TimeTug Development'

function Get-PackagePlatform([string]$FileName) {
    if ($FileName -match '_(x64|arm64|x86)_') { return $Matches[1].ToLowerInvariant() }
    return $null
}

# Finds what to install under $Folder. Returns Package, Platform (lower case), Dependencies (full paths) and Certificate.
function Find-PackageFiles([string]$Folder, [string]$Package, [string]$Certificate, [string]$Platform) {
    if (-not (Test-Path -LiteralPath $Folder -PathType Container)) { throw "folder not found: $Folder" }
    $Folder = (Resolve-Path -LiteralPath $Folder).Path

    if ($Package) {
        if (-not (Test-Path -LiteralPath $Package -PathType Leaf)) { throw "package not found: $Package" }
        $msix = Get-Item -LiteralPath $Package
    }
    else {
        $found = @(Get-ChildItem -LiteralPath $Folder -Recurse -Filter '*.msix' -File |
            Where-Object { $_.FullName -notmatch '[\\/]Dependencies[\\/]' })
        if ($Platform -and $found.Count -gt 1) {
            $wanted = $Platform.ToLowerInvariant()
            $found = @($found | Where-Object { (Get-PackagePlatform $_.Name) -eq $wanted })
        }
        if ($found.Count -eq 0) { throw "no TimeTug .msix under $Folder (is this the artifact folder?)" }
        if ($found.Count -gt 1) { throw "more than one .msix under ${Folder}: $($found.Name -join ', '); pass -Package or -Platform" }
        $msix = $found[0]
    }

    $arch = Get-PackagePlatform $msix.Name
    if ($Platform) {
        if ($arch -and $arch -ne $Platform.ToLowerInvariant()) { throw "$($msix.Name) is a $arch package but -Platform $Platform was given" }
        $arch = $Platform.ToLowerInvariant()
    }
    if (-not $arch) { throw "cannot tell the architecture of $($msix.Name); pass -Platform" }

    $dependencies = @()
    $dependencyRoot = Join-Path $msix.DirectoryName 'Dependencies'
    if (Test-Path -LiteralPath $dependencyRoot) {
        $archFolder = Get-ChildItem -LiteralPath $dependencyRoot -Directory | Where-Object { $_.Name -ieq $arch } | Select-Object -First 1
        if ($archFolder) { $dependencies = @(Get-ChildItem -LiteralPath $archFolder.FullName -Filter '*.msix' -File | ForEach-Object { $_.FullName }) }
    }

    if ($Certificate) {
        if (-not (Test-Path -LiteralPath $Certificate -PathType Leaf)) { throw "certificate not found: $Certificate" }
        $cer = (Resolve-Path -LiteralPath $Certificate).Path
    }
    else {
        $candidates = @(
            (Join-Path $Folder 'dev.cer'),
            (Join-Path (Split-Path -Parent $Folder) 'dev.cer')
        ) + @(Get-ChildItem -LiteralPath $msix.DirectoryName -Filter '*.cer' -File | ForEach-Object { $_.FullName })
        $cer = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
        if (-not $cer) { throw "no public certificate (dev.cer) next to the package; pass -Certificate" }
    }

    return [pscustomobject]@{ Package = $msix.FullName; Platform = $arch; Dependencies = $dependencies; Certificate = $cer }
}

# True for the shell hosts that hold the Windows App Runtime while the package installs (0x80073D02): the Widgets pack and its
# WebExperience host, the Start menu host, and the process of the Start experiences app (MicrosoftStartFeedProvider.exe, found by
# the package folder it runs from). All of them restart by themselves. $BlockerPackages are the package full names the
# deployment error itself named; a process running from one of those packages counts too, whatever its name.
function Test-InstallBlocker($Process, [string[]]$BlockerPackages = @()) {
    $names = 'Widgets', 'WidgetService', 'WidgetBoard', 'StartMenuExperienceHost', 'Microsoft.StartExperiencesApp', 'MicrosoftStartFeedProvider'
    if (($Process.Path -like '*WebExperience*') -or ($Process.Path -like '*\Microsoft.StartExperiencesApp_*') -or ($names -contains $Process.Name)) { return $true }
    foreach ($package in $BlockerPackages) {
        $familyName = ($package -split '_')[0]
        if ($familyName -and $Process.Path -like "*\${familyName}_*") { return $true }
    }
    return $false
}

# Reads the packages and the ActivityId out of a 0x80073D02 message ("... the following apps need to be closed <full names>
# NOTE: ... [ActivityId] <guid> ..."). Returns empty values when the text has another shape; it is only used to aim and to report.
function Get-InstallFailureDetail([string]$Message) {
    $packages = @()
    if ($Message -match '(?s)need to be closed\s+(.+?)(?:\s+NOTE:|$)') {
        $packages = @($Matches[1] -split '[\s,;]+' | ForEach-Object { $_.TrimEnd('.') } | Where-Object { $_ -match '^[\w.-]+_[\w.]+_\w+__\w+$' })
    }
    $activityId = if ($Message -match '\[ActivityId\]\s+([0-9a-fA-F-]{36})') { $Matches[1] } else { $null }
    return [pscustomobject]@{ Packages = $packages; ActivityId = $activityId }
}

# Stops the blocking processes; returns their names (with ids) so the log says what was stopped.
function Stop-InstallBlockers([string[]]$BlockerPackages = @()) {
    $blockers = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { Test-InstallBlocker $_ $BlockerPackages })
    $blockers | Stop-Process -Force -ErrorAction SilentlyContinue
    return @($blockers | ForEach-Object { "$($_.Name)#$($_.Id)" })
}

function Test-Elevated {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    return ([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Invoke-Trust($Files) {
    if (-not (Test-Elevated)) { throw 'trusting the certificate needs an elevated PowerShell (Run as administrator), or SYSTEM' }
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $Files.Certificate
    if ($cert.HasPrivateKey) { throw "refusing to import $($Files.Certificate): it holds a private key; only the public .cer belongs here" }
    if ($cert.Subject -ne $script:Publisher) { throw "unexpected certificate subject '$($cert.Subject)', expected '$($script:Publisher)'" }
    Import-Certificate -FilePath $Files.Certificate -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
    Write-Host "Trusted $($cert.Subject) $($cert.Thumbprint) (valid until $($cert.NotAfter.ToString('yyyy-MM-dd HH:mm')))"

    # A package signed by another certificate would fail at install with a vague error; say so now when we can tell.
    $signature = $null
    try { $signature = Get-AuthenticodeSignature -FilePath $Files.Package } catch { $signature = $null }
    if ($signature -and $signature.SignerCertificate -and $signature.SignerCertificate.Thumbprint -ne $cert.Thumbprint) {
        throw "the package is signed by $($signature.SignerCertificate.Thumbprint), not by the certificate $($cert.Thumbprint); use the .cer from the same build"
    }
}

function Invoke-Install($Files) {
    $aliasPath = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\timetug-dev.exe'
    Get-AppxPackage -Name $script:PackageName | Remove-AppxPackage

    # 0x80073D02 (resources the package modifies are in use). On the windows-11-arm runner the first attempt fails every time:
    # the package brings a newer Windows App Runtime framework than the image has, and updating it needs the shell hosts that
    # use it (MicrosoftWindows.Client.WebExperience and friends) closed. Stopping their processes is a race, because Windows
    # starts them again within seconds. So: ask the deployment engine itself to shut down the processes that use the packages
    # (-ForceApplicationShutdown, which does it inside the operation, with no gap for a restart) on every attempt, including the
    # first, and also stop the named blockers. The bounded retry stays as a safety net for a runner that is still blocked after
    # the shutdown; a runner that is still blocked after the last attempt fails with
    # the packages, processes and ActivityId in the message. The final check that the package is installed is unchanged.
    $maxAttempts = 5
    $lastDetail = $null
    $installed = $false
    for ($attempt = 1; $attempt -le $maxAttempts -and -not $installed; $attempt++) {
        $parameters = @{ Path = $Files.Package }
        if ($Files.Dependencies.Count -gt 0) { $parameters.DependencyPath = $Files.Dependencies }
        # On every attempt, the first included: this is what closes the dependents inside the deployment operation.
        $parameters.ForceApplicationShutdown = $true
        try {
            Add-AppxPackage @parameters
            $installed = $true
        }
        catch {
            $message = $_.Exception.Message
            if ($message -match '0x80073D02') {
                $lastDetail = Get-InstallFailureDetail $message
                if ($attempt -lt $maxAttempts) {
                    $stopped = Stop-InstallBlockers $lastDetail.Packages
                    Write-Host "Install attempt $attempt of $maxAttempts blocked (0x80073D02) by: $($lastDetail.Packages -join ', '); ActivityId $($lastDetail.ActivityId); stopped: $($stopped -join ', '); retrying"
                    Start-Sleep -Seconds $attempt
                    continue
                }
                $running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { Test-InstallBlocker $_ $lastDetail.Packages } | ForEach-Object { "$($_.Name)#$($_.Id)" })
                if ($lastDetail.ActivityId) {
                    # Best effort: put the deployment log in the job log so nobody has to reproduce it.
                    try { Get-AppPackageLog -ActivityID $lastDetail.ActivityId -ErrorAction Stop | Select-Object -First 60 | ForEach-Object { Write-Host "  [deployment log] $_" } } catch { Write-Host "  (could not read the deployment log: $($_.Exception.Message))" }
                }
                throw ("the package could not be installed after $maxAttempts attempts: 0x80073D02, blocked by package(s) [$($lastDetail.Packages -join ', ')]; " +
                    "ActivityId [$($lastDetail.ActivityId)] (Get-AppPackageLog -ActivityID <id>); processes still running from them: [$($running -join ', ')]. $message")
            }
            if ($message -match '0x800B010A|0x800B0109|0x800B0100|certificate') {
                throw "Windows does not trust the package's certificate. Run this script (or -Stage Trust) from an elevated PowerShell first. $message"
            }
            throw
        }
    }
    $installed = Get-AppxPackage -Name $script:PackageName
    if (-not $installed) { throw 'the package did not install' }
    Write-Host "Installed $($installed.PackageFullName)"
    Write-Host "Start it from the Start menu (TimeTug Dev), or: $aliasPath --selftest hello --out <folder>"
}

function Invoke-Uninstall {
    Get-AppxPackage -Name $script:PackageName | Remove-AppxPackage
    Write-Host "Removed package $($script:PackageName) for this user"
    if (Test-Elevated) {
        $stale = @(Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object { $_.Subject -eq $script:Publisher })
        $stale | Remove-Item
        Write-Host "Removed $($stale.Count) trusted throwaway certificate(s)"
    }
    else { Write-Host 'Not elevated: the trusted certificates were left in place (run elevated to remove them)' }
}

if ($MyInvocation.InvocationName -ne '.') {
    if ($Stage -eq 'Uninstall') { Invoke-Uninstall; return }
    $files = Find-PackageFiles -Folder $Folder -Package $Package -Certificate $Certificate -Platform $Platform
    Write-Host "Package:      $($files.Package)"
    Write-Host "Platform:     $($files.Platform) ($($files.Dependencies.Count) dependency package(s))"
    Write-Host "Certificate:  $($files.Certificate)"
    if ($Stage -in 'Trust', 'All') {
        if ($Stage -eq 'Trust' -or (Test-Elevated)) { Invoke-Trust $files }
        else { Write-Host 'Not elevated: skipping the certificate (it must already be trusted, or run this script as administrator)' }
    }
    if ($Stage -in 'Install', 'All') { Invoke-Install $files }
}
