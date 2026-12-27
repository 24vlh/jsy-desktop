# This application's own checks. $Program is the program from the unpacked ZIP.
# Everything a check needs is made during the run. Never use real keys, settings or data here.
param([Parameter(Mandatory)][string]$Program)

$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."

$failed = @(
  dotnet run --project tests/Live -c Release --no-build | Out-Host
  if ($LASTEXITCODE) { 'tests/Live' }
  foreach ($what in @(), @($Program)) {
    dotnet run --project tests/Speed -c Release --no-build -- @what | Tee-Object -Variable table | Out-Host
    if ($LASTEXITCODE) { "tests/Speed $what" }
    if ($env:GITHUB_STEP_SUMMARY) { "`n$($table -join "`n")" >> $env:GITHUB_STEP_SUMMARY }
  }
)
if ($failed) { throw "Failed: $($failed -join ', ')" }
