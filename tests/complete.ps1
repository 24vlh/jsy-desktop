# The complete test of the finished files on a computer that is only there for tests. kit.py makes the folder that this script stands in.
# Usage: complete.ps1 [PART...]. Without a part all of them run. Every part runs, also after a failure, and the number of failed ones is the exit code.
# It needs the .NET 10 desktop runtime for its processor and a desktop where nobody touches the mouse. It changes the theme and the scale of Windows and puts both back.
# What the parts say and the pictures go into the folder out. Somebody has to look at the pictures too.
# The part rights needs a setting of an administrator, the part question a person and the part terminal the rights of an administrator, so the last two run only when they are named. RELEASING.md explains them.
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
  # Every screen of the Gallery at every width. One program after the other, because a screen that presses a row needs its window in front.
  widths1 = { Check 'pictures\Pictures.dll' "$out\widths" '1/3' 'en' 'widths' }
  widths2 = { Check 'pictures\Pictures.dll' "$out\widths" '2/3' 'en' 'widths' }
  widths3 = { Check 'pictures\Pictures.dll' "$out\widths" '3/3' 'en' 'widths' }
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
  # The script of the template that makes GitHub's computer ready. Nothing may open the terminal of wsl.exe there, because it takes the keyboard from a check. Needs the rights of an administrator.
  terminal = {
    $instead = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\wsl.exe'
    # What the real program says, or nothing when Windows starts another one in its place.
    function Say {
      $start = New-Object Diagnostics.ProcessStartInfo "$env:SystemRoot\System32\wsl.exe", '--help'
      $start.UseShellExecute = $false; $start.CreateNoWindow = $true; $start.RedirectStandardInput = $true; $start.RedirectStandardOutput = $true
      $wsl = [Diagnostics.Process]::Start($start)
      $wsl.StandardInput.Close()
      $said = $wsl.StandardOutput.ReadToEndAsync()
      if (-not $wsl.WaitForExit(20000)) { $wsl.Kill() }
      $said.Result.Trim().Length
    }
    if (Test-Path $instead) { 'Windows starts something else for wsl.exe already.'; $script:failed++; return }
    $before = Say
    "Before, wsl.exe says $before characters."
    # A program that waits a minute, under the name of the terminal. The run itself can stand in one that is open before the script starts, so that one stays.
    Copy-Item "$env:SystemRoot\System32\PING.EXE" "$out\WindowsTerminal.exe"
    function Open { Start-Process "$out\WindowsTerminal.exe" '-n 120 127.0.0.1' -WindowStyle Hidden -PassThru }
    $own = Open
    try {
      $env:GITHUB_ACTIONS = 'true'
      & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$kit\desktop.ps1" 2>&1
      $other = Open
      if (-not $other.WaitForExit(20000)) { 'A terminal that opened later is still there.'; $script:failed++; $other.Kill() }
      if ($own.HasExited) { 'The terminal that was open before is gone, and on GitHub it can carry the run.'; $script:failed++ }
      # It ends such a program twice in a second. Without it the answer is that of Windows alone.
      Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" | Where-Object CommandLine -Match 'Get-Process wsl, WindowsTerminal' | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
      $after = Say
      "Afterwards it says $after characters."
      if ($before -eq 0 -or $after -ne 0) { 'The script does not keep wsl.exe away.'; $script:failed++ }
    }
    finally {
      if (-not $own.HasExited) { $own.Kill(); $own.WaitForExit() }
      Remove-Item "$out\WindowsTerminal.exe"
      Remove-Item Env:GITHUB_ACTIONS
      if (Test-Path $instead) { Remove-Item $instead -Recurse }
    }
    if ((Say) -ne $before) { 'wsl.exe does not work as before.'; $script:failed++ }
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
  shots1 = { Check 'review-gallery\Pictures.exe' "$out\shots" '1/12' }
  shots2 = { Check 'review-gallery\Pictures.exe' "$out\shots" '2/12' }
  shots3 = { Check 'review-gallery\Pictures.exe' "$out\shots" '3/12' }
  shots4 = { Check 'review-gallery\Pictures.exe' "$out\shots" '4/12' }
  shots5 = { Check 'review-gallery\Pictures.exe' "$out\shots" '5/12' }
  shots6 = { Check 'review-gallery\Pictures.exe' "$out\shots" '6/12' }
  shots7 = { Check 'review-gallery\Pictures.exe' "$out\shots" '7/12' }
  shots8 = { Check 'review-gallery\Pictures.exe' "$out\shots" '8/12' }
  shots9 = { Check 'review-gallery\Pictures.exe' "$out\shots" '9/12' }
  shots10 = { Check 'review-gallery\Pictures.exe' "$out\shots" '10/12' }
  shots11 = { Check 'review-gallery\Pictures.exe' "$out\shots" '11/12' }
  shots12 = { Check 'review-gallery\Pictures.exe' "$out\shots" '12/12' }
}

$wanted = if ($args) { $args } else { $parts.Keys | Where-Object { $_ -notin 'question', 'terminal' } }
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
