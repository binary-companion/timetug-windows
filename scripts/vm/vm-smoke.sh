#!/usr/bin/env bash
# Run on the Mac with a signed-in Windows desktop and a Debug build in VM_REPO.
set -euo pipefail
# shellcheck source=lib.sh
. "$(dirname "$0")/lib.sh"

vm_require_prlctl
[ "$(vm_state)" = running ] || die "Start $VM_NAME and sign in first."
"$VM_SCRIPTS_DIR/vm-up.sh" --quiet --user
repo="${VM_REPO//\'/\'\'}"

# Every non-zero exit says why.
reason=''
trap 'status=$?; [ "$status" = 0 ] || printf "[vm] error: exit %s: %s\n" "$status" "${reason:-a command failed; see above}" >&2' EXIT
fail() {
  reason="$1"
  exit "${2:-1}"
}

# Parallels sometimes fails a call at random (exit 255, "Invalid argument"): the command may
# have run, or never started. So the VM records what happened in files beside the run
# directory, and those files, not the exit status of prlctl, decide the result.
attempt=0
while :; do
  attempt=$((attempt + 1))
  run_dir="$VM_WORK\\smoke-$(uuidgen)"

  # Pass the helper directly to Windows without staging privileged code in a shared folder.
  # The host's time lets it repair a clock that an earlier run left changed.
  register=0
  vm_ps "& ([scriptblock]::Create([Console]::In.ReadToEnd())) '$run_dir' '$(date -u +%Y-%m-%dT%H:%M:%SZ)'" \
    < "$VM_SCRIPTS_DIR/smoke-clock.ps1" || register=$?
  [ "$register" = 0 ] || [ "$register" = 255 ] || fail "could not start the clock helper"

  session=0
  vm_ps --user "& ([scriptblock]::Create([Console]::In.ReadToEnd())) '$run_dir' '$repo'" <<'PS' || session=$?
    param($dir, $repo)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!(Test-Path -LiteralPath $dir)) {
        if ((Get-Content "$dir.clock" -ErrorAction SilentlyContinue) -like 'failed:*' -or
            $timer.Elapsed.TotalSeconds -gt 120) { throw 'Clock helper did not start' }
        Start-Sleep -Milliseconds 200
    }
    Set-Content -LiteralPath "$dir.tests" -Value "pid:$PID"
    try {
        Set-Location -LiteralPath $repo
        $env:TEMP = $env:TMP = "$dir"
        $env:TIMETUG_OS_SMOKE = '1'
        $env:TIMETUG_REAL_VAULT = '1'
        $env:TIMETUG_OS_TIMECHANGE = '1'
        dotnet test tests\TimeTug.Platform.Tests -c Debug --no-build --nologo --filter 'FullyQualifiedName~RealApiSmokeTests|FullyQualifiedName~RealVaultTests|FullyQualifiedName~HotkeyRegistrarSmokeTests|FullyQualifiedName~WindowsTaskbarProbeSmokeTests' --logger 'console;verbosity=normal' |
            Tee-Object -FilePath "$dir.log"
        Set-Content -LiteralPath "$dir.tests" -Value $LASTEXITCODE
    } finally {
        New-Item -ItemType File -Path "$dir\done" -ErrorAction SilentlyContinue | Out-Null
    }
PS

  # Short, repeatable reads: a lost reply only means asking again.
  result=''
  deadline=$((SECONDS + 240))
  while [ "$SECONDS" -lt "$deadline" ]; do
    reply="$(vm_ps "
      \$tests = Get-Content '$run_dir.tests' -ErrorAction SilentlyContinue
      \$clock = (Get-Content '$run_dir.clock' -ErrorAction SilentlyContinue) -join ' '
      \$busy = @(\$tests, \$clock | Where-Object { \$_ -like 'pid:*' -and (Get-Process -Id \$_.Substring(4) -ErrorAction SilentlyContinue) })
      '@@RESULT|{0}|{1}|{2}' -f [bool]\$busy.Count, \$tests, \$clock
    " | tr -d '\r')" || true
    case "$reply" in
      *'@@RESULT|False|'*)
        result="${reply##*@@RESULT|False|}"
        break
        ;;
    esac
    sleep 3
  done
  [ -n "$result" ] || fail "no result from the VM after 240 seconds (tests or clock helper still running, or Parallels not answering)"
  IFS='|' read -r tests clock <<<"$result"

  if [ -z "$tests" ] && [ "$attempt" -lt 3 ] && { [ "$register" = 255 ] || [ "$session" = 255 ]; }; then
    say "Parallels dropped a command before the tests started; trying again"
    sleep 5
    continue
  fi
  break
done

# A dropped or failed test session may have shown no output, so show the end of its log.
if [ "$session" != 0 ] || [ "$tests" != 0 ]; then
  vm_ps "Get-Content '$run_dir.log' -Tail 30 -ErrorAction SilentlyContinue" || true
fi
vm_ps "Remove-Item '$run_dir.tests', '$run_dir.clock', '$run_dir.log' -Force -ErrorAction SilentlyContinue" || true

case "$clock" in
  failed:*) fail "the clock helper failed, check the VM clock and time zone (${clock#failed: })" ;;
  restored* | unchanged*) ;;
  *) [ -z "$tests" ] || fail "the clock helper stopped before it confirmed the clock was restored; run again to restore it" ;;
esac
case "$tests" in
  '') fail "the tests did not start; see the errors above" ;;
  pid:*) fail "the test session ended without a result; see the output above" ;;
  0) ;;
  *) fail "dotnet test failed; see the output above" "$tests" ;;
esac
[[ "$clock" == restored* ]] || fail "the tests passed, but the time-change test never started, so the clock was not changed"
say "All tests passed; the VM clock and time zone are restored${clock#restored}"
