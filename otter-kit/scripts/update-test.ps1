# Updates an installed app from inside the app, with the mouse clicks a person would make. Runs in the CI of the apps.
# The old version has to be installed. -First are the buttons of the first start, clicked if they are there. The new version comes from a folder on this computer instead of GitHub.
param([Parameter(Mandatory)] [string] $Exe, [string] $Arguments, [Parameter(Mandatory)] [string] $Msi, [Parameter(Mandatory)] [string] $Version, [Parameter(Mandatory)] [string] $Data, [string[]] $First = @())
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$name = [IO.Path]::GetFileNameWithoutExtension($Exe)

function Check([string] $what, $ok) {
    if (-not $ok) { throw "Failed: $what" }
    Write-Host "ok  $what"
}
function Until([scriptblock] $test, [int] $seconds = 60) {
    $end = (Get-Date).AddSeconds($seconds)
    do { if (& $test) { return $true }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $end)
    $false
}
# A part of the app's windows by the name it has in the code. The panel is a window of its own.
function Part([string] $id) {
    $auto = [Windows.Automation.AutomationElement]
    foreach ($p in Get-Process $name -ErrorAction SilentlyContinue) {
        try {
            $windows = @($auto::RootElement.FindAll('Children', [Windows.Automation.PropertyCondition]::new($auto::ProcessIdProperty, $p.Id)))
            if ($p.MainWindowHandle -ne 0) { $windows += $auto::FromHandle($p.MainWindowHandle) }
            foreach ($window in $windows) {
                $found = $window.FindFirst('Descendants', [Windows.Automation.PropertyCondition]::new($auto::AutomationIdProperty, $id))
                if ($found -and -not $found.Current.IsOffscreen) { return $found }
            }
        }
        catch { } # the window just closed
    }
}
function Click([string] $id, [int] $seconds = 60) {
    Check "the button $id is there" (Until { Part $id } $seconds)
    (Part $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

$served = New-Item (Join-Path ([IO.Path]::GetTempPath()) "releases-$([guid]::NewGuid())/v$Version") -ItemType Directory
$file = "$name-$Version-x64.msi"
Copy-Item $Msi "$served/$file"
"$((Get-FileHash "$served/$file").Hash.ToLower())  $file" | Set-Content "$served/SHA256SUMS.txt"
@{ tag_name = "v$Version"; body = '<!-- news [{"en":"It updates itself.","de":"Es aktualisiert sich selbst."}] -->'; assets = @(@{ name = $file; size = (Get-Item "$served/$file").Length }) } |
    ConvertTo-Json -Depth 5 | Set-Content "$served/../latest"
$port = 8791
$server = Start-Process python -ArgumentList "-m http.server $port --bind 127.0.0.1 --directory `"$($served.Parent.FullName)`"" -PassThru -WindowStyle Hidden
try {
    Check 'the releases are served' (Until { try { (Invoke-WebRequest "http://127.0.0.1:$port/latest" -UseBasicParsing).StatusCode -eq 200 } catch { $false } })
    $env:OTTERKIT_RELEASES = "http://127.0.0.1:$port/"
    # The running one doesn't know this folder.
    Get-Process $name -ErrorAction SilentlyContinue | Stop-Process -Force
    Check 'the running one ended' (Until { -not (Get-Process $name -ErrorAction SilentlyContinue) } 10)
    Remove-Item "$Data/updates.json" -ErrorAction SilentlyContinue # what the running one heard from GitHub
    $before = (Get-Item $Exe).VersionInfo.FileVersion
    $start = @{ FilePath = $Exe }
    if ($Arguments) { $start.ArgumentList = $Arguments }
    Start-Process @start

    foreach ($id in $First) { if (Until { Part $id } 20) { Click $id; Start-Sleep 1 } }
    Click 'UpdatePill'
    Click 'Get'
    Click 'Install' 120
    Check "the exe is the new one (it was $before)" (Until { (Test-Path $Exe) -and (Get-Item $Exe).VersionInfo.FileVersion -like "$Version*" } 120)
    Check 'the window opens again and says what is new' (Until { Part 'Nice' } 90)
    Click 'Nice'
    Check 'and only once' (Until { -not (Part 'Nice') } 10)
}
catch {
    Get-Process $name, msiexec -ErrorAction SilentlyContinue | Format-Table Id, Name, StartTime, MainWindowTitle | Out-String | Write-Host
    if (Test-Path "$Data/updates.json") { Get-Content "$Data/updates.json" | Write-Host }
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $size = [Windows.Forms.SystemInformation]::VirtualScreen
    $picture = [Drawing.Bitmap]::new($size.Width, $size.Height)
    [Drawing.Graphics]::FromImage($picture).CopyFromScreen($size.Location, [Drawing.Point]::Empty, $size.Size)
    $picture.Save("$PWD/msi-update-test.png")
    throw
}
finally {
    Stop-Process $server -ErrorAction SilentlyContinue
    $env:OTTERKIT_RELEASES = $null
    Remove-Item $served.Parent.FullName -Recurse -Force -ErrorAction SilentlyContinue
}
exit 0
