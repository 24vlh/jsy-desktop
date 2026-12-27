# This application's own checks. $Program is the program from the unpacked ZIP.
# Everything a check needs is made during the run. Never use real keys, settings or data here.
param([Parameter(Mandatory)][string]$Program)

$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
# The checks press with the real pointer, so nothing else may stand in front.
./.github/desktop.ps1 | Out-Host
dotnet run --project JsyApp.Tests -c Release --no-build
if ($LASTEXITCODE) { throw 'A check failed.' }
