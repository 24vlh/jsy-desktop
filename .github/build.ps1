# Builds this application for one kind of processor and puts the files to keep in artifacts/release.
# The workflow is the same for every application. What goes into the ZIP is decided here and in release.py.
param([Parameter(Mandatory)][ValidateSet('win-x64', 'win-arm64')][string]$Runtime)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location "$PSScriptRoot/.."

dotnet restore JSY.Desktop.slnx --locked-mode
dotnet build JSY.Desktop.slnx -c Release --no-restore -warnaserror
dotnet pack JSY.Desktop.Administrator -c Release --no-restore -o artifacts
dotnet pack JSY.Desktop.Wpf -c Release --no-restore -o artifacts
dotnet pack JSY.Desktop.Testing -c Release --no-restore -o artifacts
dotnet pack JSY.Desktop.Templates -c Release --no-restore -o artifacts
dotnet publish JSY.Desktop.Gallery -c Release --no-restore -r $Runtime -o "artifacts/$Runtime"
python -B release.py $Runtime

New-Item artifacts/release -ItemType Directory -Force | Out-Null
Copy-Item "artifacts/*-$Runtime.zip" artifacts/release
# The packages are the same for both processors, so only one build keeps them.
if ($Runtime -eq 'win-x64') { Copy-Item artifacts/*.nupkg artifacts/release }
