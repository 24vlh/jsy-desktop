# The complete test of the finished files on a computer that is only there for tests. kit.py makes the folder that this script stands in.
# Usage: complete.ps1 [PART...]. Without a part all of them run. Every part runs, also after a failure, and the number of failed ones is the exit code.
# It needs the .NET 10 desktop runtime for x64 and a desktop where nobody touches the mouse. It changes the theme and the scale of Windows and puts both back.
# What the parts say and the pictures go into the folder out. Somebody has to look at the pictures too.
# The part rights needs a setting of an administrator and the part question a person, so question runs only when it is named. RELEASING.md explains both.
$kit = $PSScriptRoot
$out = "$kit\out"
$dotnet = if ($env:DOTNET_ROOT) { "$env:DOTNET_ROOT\dotnet.exe" } else { 'dotnet' }
$gallery = "$kit\gallery\JSY Desktop Gallery.exe"
$helper = "$kit\helper\JSY Desktop Helper.exe"
$script:failed = 0
New-Item -ItemType Directory -Force $out | Out-Null

# A .dll runs in the program of .NET, an .exe has its own name and icon.
function Check([string]$Program) {
  if ($Program -like '*.exe') { & "$kit\$Program" @args 2>&1 } else { & $dotnet "$kit\$Program" @args 2>&1 }
  if ($LASTEXITCODE) { $script:failed++ }
}

function Live([string]$Share) { Check 'live\Live.dll' $Share '--explorer' '--change-windows-theme' }

$parts = [ordered]@{
  # The speed first, before the other parts have warmed anything up. The Gallery and an empty window of WPF in turns, so the difference is the share of the library.
  speed = {
    Check 'speed\Speed.dll' $gallery
    Check 'speed\Speed.dll'
    Check 'speed\Speed.dll' $gallery
    "Processor of the computer: $((Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average) percent"
  }
  # Every screen of the Gallery at every width, in three programs side by side.
  widths = {
    $all = 1..3 | ForEach-Object {
      Start-Process $dotnet -ArgumentList "`"$kit\pictures\Pictures.dll`"", "`"$out\widths-$_`"", "$_/3", 'en', 'widths' -RedirectStandardOutput "$out\widths-$_.txt" -RedirectStandardError "$out\widths-$_-errors.txt" -PassThru -NoNewWindow
    }
    # Without this the exit code is lost.
    $all | ForEach-Object { $null = $_.Handle }
    $all | Wait-Process -Timeout 285 -ErrorAction SilentlyContinue
    foreach ($one in $all) {
      if (-not $one.HasExited) { 'A share did not end in time.'; $one.Kill(); $script:failed++ }
      elseif ($one.ExitCode) { $script:failed++ }
    }
    Get-Content "$out\widths-?.txt", "$out\widths-?-errors.txt"
    "$((Select-String -Path "$out\widths-?.txt" -Pattern '^Rests').Count) screens rest at every width"
  }
  live1 = { Live '1/10' }
  live2 = { Live '2/10' }
  live3 = { Live '3/10' }
  live4 = { Live '4/10' }
  live5 = { Live '5/10' }
  live6 = { Live '6/10' }
  live7 = { Live '7/10' }
  live8 = { Live '8/10' }
  live9 = { Live '9/10' }
  live10 = { Live '10/10' }
  # A helper that Windows starts with the rights of an administrator. The checks before this one start theirs without Windows.
  rights = { Check 'live\Live.dll' 'has the rights of an administrator' "--with-rights=$helper" }
  question = { Check 'live\Live.dll' 'question of Windows' "--with-question=$helper" }
  # An application made with the template: its own checks and its own pictures.
  template = {
    Check 'template\FolderGuard.Tests.dll'
    Check 'template\FolderGuard.Tests.dll' 'pictures' "$out\template"
  }
  # The folder of the Gallery as a person carries it along. OTHER_DRIVE names a folder on another drive.
  portable = {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$kit\portable.ps1" "$kit\gallery" "$kit\carried" $env:OTHER_DRIVE 2>&1
    if ($LASTEXITCODE) { $script:failed++ }
  }
  # Every screen with the Tab key.
  tour = { Check 'pictures\Pictures.dll' "$out\tour" '1/1' 'en' 'tour' }
  # Every screen in every size, and in every look in the usual one. The colours are the same in every language, so Romanian stays light.
  looks1 = { Check 'pictures\Pictures.dll' "$out\looks" '1/4' 'en' }
  looks2 = { Check 'pictures\Pictures.dll' "$out\looks" '2/4' 'en' }
  looks3 = { Check 'pictures\Pictures.dll' "$out\looks" '3/4' 'en' }
  looks4 = { Check 'pictures\Pictures.dll' "$out\looks" '4/4' 'en' }
  romanian1 = { Check 'pictures\Pictures.dll' "$out\ro" '1/3' 'ro' 'Light' }
  romanian2 = { Check 'pictures\Pictures.dll' "$out\ro" '2/3' 'ro' 'Light' }
  romanian3 = { Check 'pictures\Pictures.dll' "$out\ro" '3/3' 'ro' 'Light' }
  # The same scales while a window is open. Windows sends the same message when a window goes to another monitor.
  otherscale = { Check 'live\Live.dll' 'follows another scale' "--change-scale=$out\otherscale" }
  # With 150, 175 and 200 percent in the display settings of Windows.
  scale = {
    Add-Type -Namespace Jsy -Name Display -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(int what, int value, System.IntPtr data, int how);'
    try {
      foreach ($percent in 150, 175, 200) {
        # Windows counts steps from the scale that it recommends for the screen, here 100 percent.
        if (-not [Jsy.Display]::SystemParametersInfo(0x9F, ($percent - 100) / 25, [IntPtr]::Zero, 1)) { "Windows refused $percent percent"; $script:failed++; continue }
        Start-Sleep 3
        Check 'pictures\Pictures.dll' "$out\scale$percent" 'lists,details,plans,facts,forms,choosing,controls,panel,ask,settings,guide,task,login' 'en' 'Light' 'Wide, Full'
      }
    }
    finally { $null = [Jsy.Display]::SystemParametersInfo(0x9F, 0, [IntPtr]::Zero, 1) }
  }
  # The pictures for a review, from review.zip: every screen in every look and language.
  example1 = { Check 'review-app\FolderGuard.Tests.exe' "$out\example" '1/3' }
  example2 = { Check 'review-app\FolderGuard.Tests.exe' "$out\example" '2/3' }
  example3 = { Check 'review-app\FolderGuard.Tests.exe' "$out\example" '3/3' }
  shots1 = { Check 'review-gallery\Pictures.exe' "$out\shots" '1/8' }
  shots2 = { Check 'review-gallery\Pictures.exe' "$out\shots" '2/8' }
  shots3 = { Check 'review-gallery\Pictures.exe' "$out\shots" '3/8' }
  shots4 = { Check 'review-gallery\Pictures.exe' "$out\shots" '4/8' }
  shots5 = { Check 'review-gallery\Pictures.exe' "$out\shots" '5/8' }
  shots6 = { Check 'review-gallery\Pictures.exe' "$out\shots" '6/8' }
  shots7 = { Check 'review-gallery\Pictures.exe' "$out\shots" '7/8' }
  shots8 = { Check 'review-gallery\Pictures.exe' "$out\shots" '8/8' }
}

$wanted = if ($args) { $args } else { $parts.Keys -ne 'question' }
foreach ($name in $wanted) {
  if (-not $parts.Contains($name)) { "There is no part $name. The parts: $($parts.Keys -join ', ')"; $script:failed++; continue }
  $time = [Diagnostics.Stopwatch]::StartNew()
  $before = $script:failed
  # Into the file first, so what was said is there also when the part is stopped.
  & $parts[$name] *> "$out\$name.txt"
  Get-Content "$out\$name.txt"
  "== $name $(if ($script:failed -gt $before) { 'FAILED' } else { 'passed' }) after $([int]$time.Elapsed.TotalSeconds) s"
  # A test computer may stop a script after five minutes. A list of screens that grows gets there without a mistake in any of them.
  if ($time.Elapsed.TotalSeconds -gt 240) { "NEAR THE LIMIT: $name takes more than four minutes. Divide it into more parts." }
}
exit $script:failed
