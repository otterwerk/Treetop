# Installs the app, checks that it starts, updates it while it runs, and uninstalls it. Runs in CI.
param([Parameter(Mandatory)] [ValidateSet('install', 'update', 'uninstall')] [string] $Part, [Parameter(Mandatory)] [string] $Msi)
$ErrorActionPreference = 'Stop'
$exe = "$env:ProgramFiles\Otterwerk\Treetop\Treetop.exe"
$data = "$env:LOCALAPPDATA\Treetop"

function Check([string] $what, $ok) {
    if (-not $ok) { throw "Failed: $what" }
    Write-Host "ok  $what"
}
function Until([scriptblock] $test, [int] $seconds = 30) {
    $end = (Get-Date).AddSeconds($seconds)
    do { if (& $test) { return $true }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $end)
    $false
}
function Msi([string] $what, [string] $name) {
    $file = (Resolve-Path $Msi).Path # msiexec takes no forward slashes
    $p = Start-Process msiexec -ArgumentList "$what `"$file`" /qn /norestart /l*v msi-$name.log" -PassThru
    $null = $p.Handle # keeps the exit code
    Check "$name ends within two minutes" ($p.WaitForExit(120000))
    Check "$name ends without an error or a restart ($($p.ExitCode))" ($p.ExitCode -eq 0)
}
function App { Get-Process Treetop -ErrorAction SilentlyContinue }
function Entry { Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq 'Treetop' } }

if ($Part -eq 'install') {
    Msi '/i' 'install'
    Check 'it starts by itself' (Until { App })
    Check "from Program Files ($((App).Path))" ((App).Path -eq $exe)
    Check 'the window opens' (Until { (App).MainWindowTitle -eq 'Treetop' })
    Check 'with its own data folder' (Test-Path $data)
    Check 'the Start menu has it' (Get-ChildItem "$env:ProgramData\Microsoft\Windows\Start Menu\Programs" -Recurse -Filter 'Treetop*.lnk')
}
if ($Part -eq 'update') {
    $before = (App).Id
    Msi '/i' 'update'
    Check 'the new version runs' (Until { (App) -and (App).Id -ne $before })
    Check "it is listed once ($((Entry).DisplayVersion))" (@(Entry).Count -eq 1)
}
if ($Part -eq 'uninstall') {
    Msi '/x' 'uninstall'
    Check 'it no longer runs' (Until { -not (App) })
    Check 'the program is gone' (-not (Test-Path $exe))
    Check 'it is no longer listed' (-not (Entry))
    Check 'your data is still there' (Test-Path $data)
    if (Test-Path "$data\error.log") { Get-Content "$data\error.log" | Write-Host }
    Check 'no errors were logged' (-not (Test-Path "$data\error.log"))
}
