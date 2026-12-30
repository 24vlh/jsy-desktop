# This application's own checks. $Program is the program from the unpacked ZIP.
# Everything a check needs is made during the run. Never use real keys, settings or data here.
param([Parameter(Mandatory)][string]$Program)

$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."

# Puts lines beside the result of the run, where everybody can read them. The complete log is only for people who are signed in to GitHub.
function Show([ValidateSet('error', 'notice')][string]$Kind, [string]$Title, [string[]]$Lines) {
  $text = ($Lines -join "`n").Replace('%', '%25').Replace("`r", '').Replace("`n", '%0A')
  if ($env:GITHUB_ACTIONS -and $text) { Write-Host "::$Kind title=$($Title.Replace('%', '%25').Replace(',', '%2C').Replace(':', '%3A'))::$text" }
}

# GitHub's ARM64 computer opens a terminal every 90 seconds that asks whether it may update WSL. desktop.ps1 closes it, but only after it had the
# keyboard for a moment, and a check that asks where the keyboard is fails then. So Windows starts a program there that has no window and ends at once.
if ($env:GITHUB_ACTIONS) {
  $instead = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\wsl.exe'
  $null = New-Item $instead -Force
  Set-ItemProperty $instead Debugger "$env:SystemRoot\System32\systray.exe"
}

$desktop = ./.github/desktop.ps1
$desktop | Out-Host
Show notice 'The desktop' $desktop

$failed = @(
  dotnet run --project tests/Live -c Release --no-build 2>&1 | Tee-Object -Variable said | Out-Host
  if ($LASTEXITCODE) {
    'tests/Live'
    # The checks with the same reason stand together, because GitHub cuts a text after 4,096 characters.
    $reasons = [ordered]@{}; $name = $null; $why = @()
    foreach ($line in @("$($said -join "`n")" -split "`n") + 'end') {
      if ($line -match '^\s' -and $name) { $why += $line.Trim(); continue }
      if ($name) { $reasons["$($why -join ' ')"] += @($name) }
      $name = $line -match '^(FAILED|HANGS)\s+(.+)' ? $Matches[2].Trim() : $null; $why = @()
    }
    $reasons.GetEnumerator() | Sort-Object { $_.Value.Count } | Select-Object -First 9 | ForEach-Object {
      Show error "tests/Live, $($_.Value.Count) failed" "$($_.Key)", "$($_.Value -join ', ')"
    }
    Show notice 'tests/Live, the end' ($said | Select-Object -Last 4)
  }
  foreach ($what in @(), @($Program)) {
    dotnet run --project tests/Speed -c Release --no-build -- @what 2>&1 | Tee-Object -Variable table | Out-Host
    $kind = 'notice'
    if ($LASTEXITCODE) { "tests/Speed $what"; $kind = 'error' }
    Show $kind "tests/Speed$($what ? ' of the program' : '')" $table
    if ($env:GITHUB_STEP_SUMMARY) { "`n$($table -join "`n")" >> $env:GITHUB_STEP_SUMMARY }
  }
)
if ($failed) { throw "Failed: $($failed -join ', ')" }
