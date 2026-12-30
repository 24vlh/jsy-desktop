# Builds this application for one kind of processor and puts the ZIP in artifacts/release.
param([Parameter(Mandatory)][ValidateSet('win-x64', 'win-arm64')][string]$Runtime)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location "$PSScriptRoot/.."

dotnet restore JsyApp.slnx --locked-mode
dotnet build JsyApp.slnx -c Release --no-restore -warnaserror
# The ZIP has one folder with the name of the application. In it are the program, App with every other file, and an empty Data.
$folder = 'JSY Desktop Gallery'.ToLowerInvariant() -replace '[^\p{L}\p{N}]+', '-'
$app = "$PWD/artifacts/$Runtime/$folder"
if (Test-Path $app) { Remove-Item $app -Recurse }
dotnet publish JsyApp -c Release --no-restore -r $Runtime -o $app
Copy-Item LICENSE* "$app/App"

$version = ([xml](Get-Content Directory.Build.props)).SelectSingleNode('//Version').InnerText
New-Item artifacts/release -ItemType Directory -Force | Out-Null
$zip = "$PWD/artifacts/release/JsyApp-$version-$Runtime.zip"
if (Test-Path $zip) { Remove-Item $zip }
[IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, 'Optimal', $true)
