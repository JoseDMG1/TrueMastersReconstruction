# Two independent Windows players, using the LAN browser, TCP and game scenes.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Builds\Windows\TrueMastersOffline.exe'
if (!(Test-Path -LiteralPath $exe)) { throw 'Build the Windows development player first.' }
if (Get-Process -Name TrueMastersOffline -ErrorAction SilentlyContinue) { throw 'A player is already running.' }
$folder = Join-Path $root ('Evidence\lan-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $folder | Out-Null
Write-Output $folder
$players = @{}
foreach ($role in @('host', 'guest')) {
    $prefix = Join-Path $folder $role
    $arguments = @('-screen-fullscreen', '0', '-screen-width', '960', '-screen-height', '540',
        '-logFile', ('"' + $prefix + '.log"'), '-lanProbe', $role, ('"' + $prefix + '"'))
    $players[$role] = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if ($role -eq 'host') {
        # Do not race the deliberate cancellation of the first room.
        $deadline = (Get-Date).AddSeconds(55)
        while (!(Test-Path -LiteralPath ($prefix + '-waiting.png')) -and
            !$players[$role].HasExited -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 250
        }
        Start-Sleep -Seconds 1
    }
}
$failed = $false
foreach ($role in @('host', 'guest')) {
    $log = Join-Path $folder ($role + '.log')
    if (!$players[$role].WaitForExit(100000)) { throw "Timeout for $role. Inspect $log" }
    $events = Select-String -LiteralPath $log -Pattern 'LAN_STEP|LAN_PASS|LAN_FAIL|Exception:'
    $events | ForEach-Object { Write-Output "$role $($_.Line)" }
    if ($players[$role].ExitCode -ne 0 -or !($events.Line -match 'LAN_PASS') -or
        ($events.Line -match 'LAN_FAIL|Exception:')) { $failed = $true }
}
if ($failed) { throw "LAN test failed. Inspect $folder" }
