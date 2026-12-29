# Sent over stdin by vm-smoke.sh. Starts a detached SYSTEM process that changes and restores
# the clock, so losing the Parallels connection cannot strand a changed clock.
param([string]$RunDir, [string]$HostUtc)
$ErrorActionPreference = 'Stop'

$helper = {
    $ErrorActionPreference = 'Stop'
    $sinceStart = [Diagnostics.Stopwatch]::StartNew()
    $work = Split-Path $dir
    # Exists only while the clock is changed. It survives a killed helper or a reboot.
    $zoneFile = Join-Path $work 'smoke-clock-zone.txt'
    $note = ''
    try {
        New-Item -ItemType Directory -Force -Path $work | Out-Null
        Set-Content -LiteralPath "$dir.clock" -Value "pid:$PID"

        # One helper at a time. Windows frees the mutex when its owner exits, however it exits.
        $mutex = New-Object Threading.Mutex($false, 'Global\TimeTug-Smoke-Clock')
        try {
            if (!$mutex.WaitOne(100000)) { throw 'Another run is still using the clock' }
        } catch [Threading.AbandonedMutexException] { }

        # A saved zone here means an earlier helper stopped with the clock changed.
        if (Test-Path -LiteralPath $zoneFile) {
            try {
                Set-TimeZone -Id (Get-Content -LiteralPath $zoneFile -TotalCount 1)
                $note = 'after restoring the clock and time zone left by an earlier run'
            } catch {
                $note = 'but the saved time zone was unreadable; check it by hand'
            }
            [TimeZoneInfo]::ClearCachedData()
            Set-Date -Date ([DateTimeOffset]::Parse($hostUtc).UtcDateTime.Add($sinceStart.Elapsed).ToLocalTime()) | Out-Null
            Remove-Item -LiteralPath $zoneFile -Force
        }

        # Remove what earlier runs left. DirectoryInfo.Delete does not follow junctions.
        Get-ChildItem -LiteralPath $work |
            Where-Object { $_.Name -match '^smoke-[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}(\.(tests|clock|log))?$' -and
                $_.LastWriteTimeUtc -lt [DateTime]::UtcNow.AddHours(-1) } |
            ForEach-Object { try { if ($_.PSIsContainer) { $_.Delete($true) } else { $_.Delete() } } catch { } }

        New-Item -ItemType Directory -Path $dir | Out-Null
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path "$dir\timetug-listening.txt")) {
            if ((Test-Path "$dir\done") -or $timer.Elapsed.TotalSeconds -gt 40) {
                Set-Content -LiteralPath "$dir.clock" -Value "unchanged $note".Trim()
                return
            }
            Start-Sleep -Milliseconds 200
        }

        $zone = (Get-TimeZone).Id
        $temporary = if ($zone -eq 'UTC') { 'Tokyo Standard Time' } else { 'UTC' }
        Set-Content -LiteralPath "$zoneFile.tmp" -Value $zone
        Move-Item -LiteralPath "$zoneFile.tmp" -Destination $zoneFile -Force
        $utc = [DateTime]::UtcNow
        $timer.Restart()
        try {
            Set-Date -Date (Get-Date).AddMinutes(5) | Out-Null
            Set-TimeZone -Id $temporary
            while (!(Test-Path "$dir\done") -and $timer.Elapsed.TotalSeconds -lt 15) {
                Start-Sleep -Milliseconds 200
            }
        } finally {
            try {
                Set-TimeZone -Id $zone
            } finally {
                [TimeZoneInfo]::ClearCachedData()
                Set-Date -Date ($utc.Add($timer.Elapsed).ToLocalTime()) | Out-Null
            }
        }
        if ((Get-TimeZone).Id -ne $zone -or
            [Math]::Abs(([DateTime]::UtcNow - $utc - $timer.Elapsed).TotalSeconds) -gt 2) {
            throw 'Clock or time zone restoration failed'
        }
        Remove-Item -LiteralPath $zoneFile -Force
        Set-Content -LiteralPath "$dir.clock" -Value "restored $note".Trim()
    } catch {
        Set-Content -LiteralPath "$dir.clock" -Value "failed: $_"
    } finally {
        # Test hosts can briefly retain handles after dotnet exits. A later run removes what stays.
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ((Test-Path -LiteralPath $dir) -and $timer.Elapsed.TotalSeconds -lt 15) {
            try { [IO.Directory]::Delete($dir, $true) } catch { Start-Sleep -Milliseconds 500 }
        }
    }
}

$body = "`$dir = '$RunDir'; `$hostUtc = '$HostUtc'; " + $helper.ToString()
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body))
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-NonInteractive', '-EncodedCommand', $encoded
