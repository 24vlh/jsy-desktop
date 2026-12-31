# The part portable of the complete test as an account without any rights of an administrator, with a second drive. Both are made here and stay, so this is only for a computer that is there for tests.
# It needs the rights of an administrator itself. The test must not have them, and on a computer of GitHub every program has. kit.py makes the folder that this script stands in.
$ErrorActionPreference = 'Stop'
$kit = $PSScriptRoot
$out = "$kit\out"
New-Item -ItemType Directory -Force $out | Out-Null
$null = icacls $kit /grant '*S-1-5-32-545:(OI)(CI)M'
$word = ConvertTo-SecureString "$([guid]::NewGuid().ToString('N'))aA1!" -AsPlainText -Force
New-LocalUser Ordinary -Password $word | Out-Null
Add-LocalGroupMember -SID 'S-1-5-32-545' -Member Ordinary

$drive = 'O:'
"create vdisk file=$kit\other.vhdx maximum=2048 type=expandable", "select vdisk file=$kit\other.vhdx", 'attach vdisk', 'create partition primary', 'format fs=ntfs quick label=Other', "assign letter=$($drive[0])" | Set-Content "$kit\disk.txt"
$said = diskpart /s "$kit\disk.txt"
if ($LASTEXITCODE) { throw "There is no second drive: $said" }
$other = "$drive\Carried"
New-Item -ItemType Directory $other | Out-Null
$null = icacls $other /grant '*S-1-5-32-545:(OI)(CI)F'

# Start-Process may not look at the program of another account, not even to wait for it. This way keeps the handle that Windows gave.
function AsOrdinary([string]$Words, [int]$Seconds) {
  $start = New-Object Diagnostics.ProcessStartInfo "$env:SystemRoot\System32\cmd.exe", $Words
  $start.UseShellExecute = $false; $start.WorkingDirectory = $kit; $start.LoadUserProfile = $true
  $start.UserName = 'Ordinary'; $start.Domain = $env:COMPUTERNAME; $start.Password = $word
  $one = [Diagnostics.Process]::Start($start)
  if ($one.WaitForExit($Seconds * 1000)) { $one.ExitCode } else { $one.Kill(); 'It did not end in time.' }
}

# The first program of an account makes its profile, and Windows writes thousands of files then.
$null = AsOrdinary '/c exit' 60
Start-Sleep -Seconds 5
$ended = AsOrdinary "/c powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$kit\portable.ps1`" `"$kit\gallery`" `"$kit\carried`" $other > `"$out\portable.txt`" 2>&1" 300
Get-Content "$out\portable.txt"
"== portable $(if ("$ended" -eq '0') { 'passed' } else { "FAILED: $ended" })"
if ("$ended" -ne '0') { exit 1 }
