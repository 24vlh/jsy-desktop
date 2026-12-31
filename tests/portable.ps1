# The folder of a portable application as a person uses it: the first start, another drive, an update, and a folder that nobody may write into.
# Usage: portable.ps1 GALLERY WORK [OTHER] [TOOL]. GALLERY is the folder from the ZIP, WORK an empty place for copies, OTHER a folder on another drive.
# TOOL is the name of a folder into which the tool that runs this test writes meanwhile. The number of faults is the exit code.
param([Parameter(Mandatory)][string]$Gallery, [Parameter(Mandatory)][string]$Work, [string]$Other, [string]$Tool)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$exe = 'JSY Desktop Gallery.exe'
$faults = 0
$own = [Security.Principal.WindowsIdentity]::GetCurrent()

function Expect([bool]$So, [string]$What) { if ($So) { "  Good: $What" } else { "  FAULT: $What"; $script:faults++ } }

function Entries([string]$Folder) { @(Get-ChildItem -LiteralPath $Folder -Force | Sort-Object Name | ForEach-Object Name) -join ', ' }

# Every file with its time and size, to see what a start wrote.
function Seen([string[]]$Folders) {
  $files = @{}
  foreach ($file in Get-ChildItem -LiteralPath $Folders -Recurse -Force -File -ErrorAction SilentlyContinue) { $files[$file.FullName] = "$($file.LastWriteTimeUtc.Ticks) $($file.Length)" }
  $files
}

# The part with this name that can do what is asked, as a screen reader finds it. A line of the settings and its words have the same name as the switch in it.
# A page that has just opened gets ten seconds to show it.
function Find($Window, [string]$Name, $Pattern) {
  $named = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $Name)
  $watch = [Diagnostics.Stopwatch]::StartNew()
  do {
    $there = @()
    foreach ($part in $Window.FindAll('Descendants', $named)) {
      $there += "$($part.Current.ControlType.ProgrammaticName), enabled $($part.Current.IsEnabled)"
      $can = $null
      if ($part.Current.IsEnabled -and $part.TryGetCurrentPattern($Pattern, [ref]$can)) { return $can }
    }
    Start-Sleep -Milliseconds 250
  } while ($watch.Elapsed.TotalSeconds -lt 10)
  throw "Nothing called $Name can be used. With this name there is: $(if ($there) { $there -join '; ' } else { 'nothing' })."
}

function OpenSettings($Window) { (Find $Window 'Settings' ([Windows.Automation.InvokePattern]::Pattern)).Invoke() }

# The switch for close rows. The program brings it switched on. This test switches it off, so settings that got lost show as on again.
function CompactSwitch($Window) { Find $Window 'Compact' ([Windows.Automation.TogglePattern]::Pattern) }

function IsCompact($Window) { (CompactSwitch $Window).Current.ToggleState -eq 'On' }

# The program that Windows starts by itself, and the one in the menu "Open with". Nothing where there is no entry.
function Started {
  "$((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).'JSY Desktop Gallery')"
  $kind = (Get-Item 'HKCU:\Software\Classes\.md\OpenWithProgids' -ErrorAction SilentlyContinue).Property | Where-Object { $_ -like 'JSY*' } | Select-Object -First 1
  "$(if ($kind) { (Get-Item "HKCU:\Software\Classes\$kind\shell\open\command").GetValue('') })"
}

# Both name this program, or with an empty word none is there. The program sees to them beside its window, so they get ten seconds.
function StartsFrom([string]$With) {
  $watch = [Diagnostics.Stopwatch]::StartNew()
  do {
    $now = @(Started)
    if (@($now | Where-Object { if ($With) { $_.StartsWith($With) } else { -not $_ } }).Count -eq 2) { return $true }
    Start-Sleep -Milliseconds 250
  } while ($watch.Elapsed.TotalSeconds -lt 10)
  "  Windows starts: $($now -join ' | ')" | Out-Host
  $false
}

function TurnBoth($Window) { foreach ($name in 'Start with Windows', "In the menu $([char]0x201c)Open with$([char]0x201d)") { (Find $Window $name ([Windows.Automation.TogglePattern]::Pattern)).Toggle() } }

# Start, do something with the window and close it as a person does.
# The program gets a folder for temporary files of its own. The one of the account is written by others too, such as an update of Windows, so nobody could say whose files they are.
function Visit([string]$Folder, [scriptblock]$Do) {
  $watch = [Diagnostics.Stopwatch]::StartNew()
  $usual = $env:TEMP, $env:TMP
  $env:TEMP = $env:TMP = $temporary
  try { $app = Start-Process -FilePath (Join-Path $Folder $exe) -WorkingDirectory $Folder -PassThru }
  finally { $env:TEMP, $env:TMP = $usual }
  $null = $app.Handle
  try {
    # The small sign of a slow start has another name.
    while ($app.MainWindowTitle -ne 'JSY Desktop Gallery') {
      if ($app.HasExited) { throw "The program ended with code $($app.ExitCode)." }
      if ($watch.Elapsed.TotalSeconds -gt 60) { throw 'No window after 60 seconds.' }
      Start-Sleep -Milliseconds 25
      $app.Refresh()
    }
    "  Window after $($watch.ElapsedMilliseconds) ms"
    & $Do ([Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle))
    # A setting is written a moment later, and the closing window writes the rest.
    Start-Sleep -Milliseconds 700
    $null = $app.CloseMainWindow()
    if (-not $app.WaitForExit(10000)) { throw 'The program does not close.' }
    if ($app.ExitCode) { throw "The program closed with code $($app.ExitCode)." }
  }
  catch { Expect $false "$_" }
  finally { if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit() } }
}

# Windows lists a right that is held back only among the claims.
"Account $(if ($own.Claims.Value -contains 'S-1-5-32-544') { 'of an administrator, without these rights' } else { 'without any rights of an administrator' })"
Expect (-not [Security.Principal.WindowsPrincipal]::new($own).IsInRole('Administrators')) 'This runs without the rights of an administrator.'
$place = Join-Path $Work 'jsy-desktop-gallery'
$temporary = Join-Path $Work 'temporary'
Remove-Item $Work -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $place, "$place\Data", $temporary | Out-Null
Copy-Item -LiteralPath "$Gallery\$exe", "$Gallery\App" -Destination $place -Recurse
Expect ((Entries $Gallery) -eq "App, Data, $exe") "At the top are only the program, App and Data: $(Entries $Gallery)"

'The first start'
# What Windows and this script write by themselves, with the folder for temporary files that the program does not have. Everything else that changes outside Data is a fault.
$ofWindows = '\\Microsoft\\|^[A-Z]:\\ProgramData\\Microsoft OneDrive\\|\\Packages\\|\\Comms\\UnistoreDB\\|\\D3DSCache\\|\\ConnectedDevicesPlatform\\|\\ntuser|\\UsrClass|\\USOShared\\|\\USOPrivate\\|\\AppData\\Local\\Temp\\|\\Windows\\Temp\\'
if ($Tool) { $ofWindows += '|\\' + [regex]::Escape($Tool) + '\\' }
$around = @($Work, $env:USERPROFILE, $env:ProgramData, "$env:SystemRoot\Temp") | Where-Object { Test-Path $_ }
$before = Seen $around
Visit $place { param($window) OpenSettings $window; Expect (IsCompact $window) 'Everything is as it was made.'; (CompactSwitch $window).Toggle(); Expect (-not (IsCompact $window)) 'A setting can be changed.' }
$after = Seen $around
$written = @($after.Keys | Where-Object { $after[$_] -ne $before[$_] } | Sort-Object)
$inData = @($written | Where-Object { $_.StartsWith("$place\Data\") })
$outside = @($written | Where-Object { -not $_.StartsWith("$place\Data\") })
$foreign = @($outside | Where-Object { $_.StartsWith("$Work\") -or $_ -notmatch $ofWindows })
$inData | ForEach-Object { "  Written: $($_.Substring($place.Length + 1))" }
"  Windows wrote $($outside.Count - $foreign.Count) files of its own meanwhile"
Expect ($inData -contains "$place\Data\settings.json") 'The settings are in Data.'
Expect ($foreign.Count -eq 0) "Nothing was written outside Data. $($foreign -join ', ')"

'On another drive'
if ($Other) {
  Visit $place { param($window) OpenSettings $window; TurnBoth $window; Expect (StartsFrom "`"$place\$exe`"") 'Windows starts the program from this folder.' }
  $moved = Join-Path $Other 'jsy-desktop-gallery'
  Move-Item -LiteralPath $place -Destination $moved
  $place = $moved
  Visit $place {
    param($window)
    Expect (StartsFrom "`"$place\$exe`"") 'After the move Windows starts it from the new folder.'
    OpenSettings $window
    Expect (-not (IsCompact $window)) 'The settings came along.'
    TurnBoth $window
    Expect (StartsFrom '') 'Switched off, both entries are gone.'
  }
}
else { '  Not tried: no other drive was named' }

'An update: a new program and a new App, and the same Data'
Remove-Item -LiteralPath "$place\$exe", "$place\App" -Recurse -Force
Copy-Item -LiteralPath "$Gallery\$exe", "$Gallery\App" -Destination $place -Recurse
Visit $place { param($window) OpenSettings $window; Expect (-not (IsCompact $window)) 'The settings are still there.' }

'A folder without write access'
$null = icacls $place /deny "*$($own.User):(OI)(CI)(WD,AD,WEA,WA,DC)"
try {
  $before = Seen $place
  Visit $place {
    param($window)
    Expect ([bool]($window.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -like '*nothing can be saved in the folder of the app*' })) 'The window opens and says that settings are not kept.'
    OpenSettings $window
    $was = IsCompact $window
    (CompactSwitch $window).Toggle()
    Expect ((IsCompact $window) -ne $was) 'A setting counts until the program closes.'
  }
  $after = Seen $place
  Expect (-not @(($after.Keys + $before.Keys) | Where-Object { $after[$_] -ne $before[$_] })) 'Nothing in the folder changed.'
}
finally { $null = icacls $place /remove:d "*$($own.User)" }

'The program alone, as when somebody opens it inside the ZIP'
$alone = Join-Path $env:TEMP 'Temp1_gallery.zip'
New-Item -ItemType Directory -Force $alone | Out-Null
Copy-Item -LiteralPath "$Gallery\$exe" -Destination $alone
# Without App it takes the .NET of the computer and opens, or it says that .NET is missing. Where nobody has used that .NET before, this took 14 seconds.
$watch = [Diagnostics.Stopwatch]::StartNew()
$app = Start-Process -FilePath "$alone\$exe" -PassThru
for ($try = 0; $try -lt 600 -and -not $app.HasExited -and $app.MainWindowHandle -eq 0; $try++) { Start-Sleep -Milliseconds 100; $app.Refresh() }
$end = if ($app.HasExited) { "The program ended with $($app.ExitCode)" } else { "`"$($app.MainWindowTitle)`"" }
Expect (-not $app.HasExited -and $app.MainWindowHandle -ne 0) "A window says something: $end, after $($watch.ElapsedMilliseconds) ms"
if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit() }
Remove-Item $alone, $place, $Work -Recurse -Force -ErrorAction SilentlyContinue
"$faults faults"
exit $faults
