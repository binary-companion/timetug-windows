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

        # A saved file means an earlier helper stopped with the clock changed. It may be old, so
        # undo only what is still as that helper left it.
        if (Test-Path -LiteralPath $zoneFile) {
            $original, $temporary = "$(Get-Content -LiteralPath $zoneFile -TotalCount 1)" -split '\|'
            $fixed = @()
            [TimeZoneInfo]::ClearCachedData()
            if (!$temporary) {
                $note = 'but an unreadable saved-zone file was discarded; check the time zone by hand'
            } elseif ([TimeZoneInfo]::Local.Id -eq $temporary) {
                Set-TimeZone -Id $original
                $fixed += 'time zone'
            }
            # The host's time is only compared, never written: a late start cannot set a wrong time.
            $ahead = [DateTime]::UtcNow - [DateTimeOffset]::Parse($hostUtc).UtcDateTime - $sinceStart.Elapsed
            if ([Math]::Abs($ahead.TotalMinutes - 5) -lt 0.5) {
                Set-Date -Date (Get-Date).AddMinutes(-5) | Out-Null
                $fixed += 'clock'
            }
            Remove-Item -LiteralPath $zoneFile -Force
            if ($fixed) { $note = "after restoring the $($fixed -join ' and ') left by an earlier run" }
        }

        # Remove old runs' files. Nothing is removed sooner: tests may still use their directory
        # as TEMP after the helper is done. DirectoryInfo.Delete does not follow junctions.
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
        Set-Content -LiteralPath $zoneFile -Value "$zone|$temporary"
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
    }
}

$body = "`$dir = '$RunDir'; `$hostUtc = '$HostUtc'; " + $helper.ToString()
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body))
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-NonInteractive', '-EncodedCommand', $encoded
