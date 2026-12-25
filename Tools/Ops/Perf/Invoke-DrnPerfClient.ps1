<#
.SYNOPSIS
    Run the performance probe on a real dedicated server and a real game client, with a second player connected.

.DESCRIPTION
    For MAIN. No editor. Reuses the two-player harness (Tools/Multiplayer/Lib.ps1): a private server and two visible,
    unfocused clients on the local master build, on a throwaway copy of the working tree. It runs DrnPerfProbe.cs on client A
    (frame cost, allocations, menu open, retained panels, network) and then on the server (tick cost, network), saves
    both as perf-client-/perf-server-<commit>-<UTC time>.json in -Out, prints them against budgets.json and closes
    what it started. The clients never have focus, so frame times are not those of a focused window.
    Takes the shared build lock.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Invoke-DrnPerfClient.ps1
#>
param(
    [string]$Out,
    [int]$Idle = 600,
    [int]$Menu = 600,
    [int]$Cycles = 10,
    [int]$TimeoutMinutes = 15
)
$ErrorActionPreference = 'Stop'
$perfRoot = $PSScriptRoot
$repo = Split-Path (Split-Path (Split-Path $perfRoot))
if (-not $Out) { $Out = Join-Path $repo 'Docs/Team/evidence/ops' }
. (Join-Path $repo 'Tools\Multiplayer\Lib.ps1')
$perfDir = [IO.Path]::GetFullPath("$PSScriptRoot\..\..\..\.data_drn\runs\ops\perf")
$null = New-Item -ItemType Directory -Force -Path $perfDir, $Out
[IO.File]::WriteAllLines((Join-Path $perfDir 'perf-settings.txt'), [string[]]@('warm=120', "idle=$Idle", "menu=$Menu", "cycles=$Cycles"))
$commit = (& git -C $repo rev-parse --short HEAD).Trim()
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')

function Measure-Instance([string]$who, [string]$label) {
    $result = Join-Path $perfDir 'perf-result.json'
    $err = Join-Path $perfDir 'perf-error.txt'
    Remove-Item $result, $err -ErrorAction SilentlyContinue
    $probeCopy = Join-Path $perfDir 'DrnPerfProbe.cs'
    [IO.File]::WriteAllText($probeCopy, [IO.File]::ReadAllText((Join-Path $perfRoot 'DrnPerfProbe.cs')).Replace('__PERF_DIR__', $perfDir))
    $started = Invoke-Cli $who 'run_csharp' @{ path = $probeCopy.Replace('\', '/') }
    Write-Host "$label probe: $started"
    if (-not (Wait-Until { (Test-Path $result) -or (Test-Path $err) } ($TimeoutMinutes * 60))) { Write-Host "PERF FAILED: no $label result."; return $false }
    if (Test-Path $err) { Write-Host "PERF FAILED in the $label probe:"; Get-Content $err | Select-Object -First 20 | Write-Host; return $false }
    $name = "perf-$label-$commit-$stamp.json"
    Copy-Item $result (Join-Path $Out $name)
    Write-Host "Saved $name"
    & (Join-Path $perfRoot 'Show-DrnPerf.ps1') -Result (Join-Path $Out $name) | Write-Host
    return ($LASTEXITCODE -eq 0)   # 1 = a budgeted value is missing
}

$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value 'perf-client-run' } catch { throw "Another build or test run holds $lock" }
$ok = $false
try {
    Initialize-Run
    New-TestCopy
    Start-TestServer
    Start-TestClient A
    Start-TestClient B
    Start-Sleep 20   # let both HUDs settle
    $client = Measure-Instance 'A' 'client'
    $server = Measure-Instance 'Server' 'server'
    $ok = $client -and $server
} finally {
    Stop-Run
    Remove-Item -LiteralPath $lock -Force -ErrorAction SilentlyContinue
}
if ($ok) { exit 0 } else { exit 1 }
