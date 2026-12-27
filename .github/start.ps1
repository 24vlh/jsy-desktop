# Starts a program from its unpacked ZIP three times, waits for its window and closes it like a person.
param([Parameter(Mandatory)][string]$Program, [Parameter(Mandatory)][string]$Title)

$ErrorActionPreference = 'Stop'
foreach ($round in 1..3) {
  $watch = [Diagnostics.Stopwatch]::StartNew()
  $app = Start-Process -FilePath $Program -WorkingDirectory (Split-Path $Program) -PassThru
  $null = $app.Handle
  try {
    while ($app.MainWindowTitle -ne $Title) {
      if ($app.HasExited) { throw "The program ended with code $($app.ExitCode)." }
      if ($watch.Elapsed.TotalSeconds -gt 60) { throw "No window with the name '$Title' after 60 seconds." }
      Start-Sleep -Milliseconds 25
      $app.Refresh()
    }
    $seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 2)
    Start-Sleep -Seconds 2
    $app.Refresh()
    if (-not $app.Responding) { throw 'The window does not respond.' }
    $memory = [Math]::Round($app.WorkingSet64 / 1MB)
    $null = $app.CloseMainWindow()
    if (-not $app.WaitForExit(10000)) { throw 'The program does not close.' }
    if ($app.ExitCode -ne 0) { throw "The program closed with code $($app.ExitCode)." }
  }
  finally { if (-not $app.HasExited) { $app.Kill() } }
  $line = "Start ${round}: $seconds s, $memory MB memory"
  $line
  if ($env:GITHUB_STEP_SUMMARY) { "- $line" >> $env:GITHUB_STEP_SUMMARY }
}
