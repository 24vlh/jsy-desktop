# This application's own checks. $Program is the program from the unpacked ZIP.
# Everything a check needs is made during the run. Never use real keys, settings or data here.
param([Parameter(Mandatory)][string]$Program)

$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."

# Puts lines beside the result of the run, where everybody can read them. The complete log is only for people who are signed in to GitHub.
function Show([ValidateSet('error', 'notice')][string]$Kind, [string]$Title, [string[]]$Lines) {
  $text = ($Lines -join "`n").Replace('%', '%25').Replace("`r", '').Replace("`n", '%0A')
  if ($env:GITHUB_ACTIONS -and $text) { Write-Host "::$Kind title=$Title::$text" }
}

$failed = @(
  dotnet run --project tests/Live -c Release --no-build 2>&1 | Tee-Object -Variable said | Out-Host
  if ($LASTEXITCODE) {
    'tests/Live'
    # A failed check, with the lines that explain it.
    $about = $false
    $lines = foreach ($line in "$($said -join "`n")" -split "`n") { if ($line -notmatch '^\s') { $about = $line -match '^(FAILED|HANGS|Unhandled)|checks failed' }; if ($about) { $line } }
    Show error 'tests/Live' ($lines ? $lines : ($said | Select-Object -Last 20))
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
