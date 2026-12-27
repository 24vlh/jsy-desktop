# Builds this application for one kind of processor and puts the ZIP in artifacts/release.
param([Parameter(Mandatory)][ValidateSet('win-x64', 'win-arm64')][string]$Runtime)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location "$PSScriptRoot/.."

dotnet restore JsyApp.slnx --locked-mode
dotnet build JsyApp.slnx -c Release --no-restore -warnaserror
dotnet publish JsyApp -c Release --no-restore -r $Runtime -o "artifacts/$Runtime"
Copy-Item LICENSE* "artifacts/$Runtime"

$version = ([xml](Get-Content Directory.Build.props)).SelectSingleNode('//Version').InnerText
New-Item artifacts/release -ItemType Directory -Force | Out-Null
Compress-Archive "artifacts/$Runtime/*" "artifacts/release/JsyApp-$version-$Runtime.zip" -Force
