<#
.SYNOPSIS
    Runs DarkRP Next on a local, unpublished dedicated server for multiplayer tests on one PC. Publishes nothing.

.DESCRIPTION
    Stage (default): copies HEAD (git archive, so other roles' unsaved edits never enter it) into
    %TEMP%\drn-platform\localmp\<commit>, then makes it a disposable test copy:
      - the project becomes local.drnlocalmp (own data folder data/local/drnlocalmp, never darkrp_next's);
      - the dedicated lobby is private and hidden (test copy only; the repo's DrnHostLobby is unchanged);
      - compiled resources (*_c) are copied in from -CompiledAssets. They are gitignored and sbox-server does
        not compile them: without them the server stops with "Couldn't find 'scenes/minimal.scene'".
    -Start: also starts sbox-server hidden on that copy with +net_allow_local 1 +net_local_port <Port>, waits
    for "game.load success" and prints the ports it listens on. Logs: server.out / server.err in the stage.
    -Stop: stops only the sbox-server this script started (pid and start time recorded in localmp\server.pid).

    Windows PowerShell 5.1. Read Docs/Release/LocalMultiplayer.md for the client side.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Start
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Stop
#>
[CmdletBinding()]
param(
    [switch]$Start,
    [switch]$Stop,
    [int]$Port = 45333,
    [string]$SboxDir = 'C:/Program Files (x86)/Steam/steamapps/common/sbox',
    [string]$CompiledAssets = (Join-Path ([IO.Path]::GetTempPath()) 'drn-editor-snapshot/shared/Assets'),
    [string]$OutputRoot = (Join-Path ([IO.Path]::GetTempPath()) 'drn-platform/localmp'),
    [int]$WaitSeconds = 240,
    # Start even when some committed resources have no matching compiled copy (diagnostics only: the run is partial).
    [switch]$AllowUncompiled
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$pidFile = Join-Path $OutputRoot 'server.pid'

function Get-OurServer {
    if (-not (Test-Path -LiteralPath $pidFile)) { return $null }
    $rec = (Get-Content -LiteralPath $pidFile -Raw).Trim() -split '\|'
    $p = Get-Process -Id ([int]$rec[0]) -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -eq 'sbox-server' -and $p.StartTime.ToString('o') -eq $rec[1]) { return $p }
    return $null
}

if ($Stop) {
    $p = Get-OurServer
    if ($p) { Stop-Process -Id $p.Id -Force; Write-Host "Stopped sbox-server $($p.Id)." } else { Write-Host 'No sbox-server started by this script is running.' }
    Remove-Item -LiteralPath $pidFile -ErrorAction SilentlyContinue
    exit 0
}
if (Get-OurServer) { throw "A local server from this script is already running (see $pidFile). Run -Stop first." }

$server = Join-Path $SboxDir 'sbox-server.exe'
if (-not (Test-Path -LiteralPath $server)) { throw "sbox-server.exe not found in $SboxDir" }

# ---- Stage HEAD
Push-Location $root
try {
    $commit = (& git rev-parse --short=12 HEAD).Trim()
    $stage = Join-Path $OutputRoot $commit
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    $null = New-Item -ItemType Directory -Force $stage
    $tar = Join-Path $OutputRoot "$commit.tar"
    & git archive --format=tar -o $tar HEAD -- darkrp_next.sbproj Code Assets Localization ProjectSettings
    if ($LASTEXITCODE) { throw 'git archive failed' }
    & "$env:SystemRoot\System32\tar.exe" -xf $tar -C $stage
    if ($LASTEXITCODE) { throw 'tar failed' }
    Remove-Item -LiteralPath $tar
} finally { Pop-Location }

# ---- Disposable identity: its own data folder, never darkrp_next's
$proj = Get-Content -LiteralPath (Join-Path $stage 'darkrp_next.sbproj') -Raw | ConvertFrom-Json
$proj.Ident = 'drnlocalmp'
$proj.Title = 'DarkRP Next (local multiplayer test)'
$sbproj = Join-Path $stage 'drnlocalmp.sbproj'
[IO.File]::WriteAllText($sbproj, ($proj | ConvertTo-Json -Depth 20), (New-Object Text.UTF8Encoding $false))
Remove-Item -LiteralPath (Join-Path $stage 'darkrp_next.sbproj')

# ---- Private, hidden lobby in this copy only
$lobby = Join-Path $stage 'Code/Roleplay/Modules/Hosting/DrnHostLobby.cs'
$text = [IO.File]::ReadAllText($lobby)
$from = 'e.Config = new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = true };'
if (-not $text.Contains($from)) { throw "DrnHostLobby.cs no longer has the dedicated lobby line; update Start-LocalServer.ps1." }
$to = 'e.Config = new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = true, Privacy = Sandbox.Network.LobbyPrivacy.Private, Hidden = true, Name = "drn-localmp test" }; // LOCAL TEST COPY ONLY'
[IO.File]::WriteAllText($lobby, $text.Replace($from, $to), (New-Object Text.UTF8Encoding $false))

# ---- Compiled resources (gitignored; sbox-server does not compile them): only output that matches HEAD
. (Join-Path $PSScriptRoot 'CompiledResources.ps1')
$res = Copy-CompiledResources $CompiledAssets (Join-Path $stage 'Assets')
$gaps = @($res.Stale) + @($res.Missing | Where-Object { $gapName = $_; -not ($res.Stale | Where-Object { $_.StartsWith($gapName + ' ') }) })
[IO.File]::WriteAllLines((Join-Path $stage 'UNCOMPILED.txt'), [string[]]$gaps, (New-Object Text.UTF8Encoding $false))
Write-Host "Staged $commit at $stage ($($res.Copied) compiled resources matching HEAD from $CompiledAssets)."
if ($gaps.Count) {
    Write-Host "$($gaps.Count) committed resources have no compiled copy that matches HEAD ($stage\UNCOMPILED.txt):"
    $gaps | Select-Object -First 12 | ForEach-Object { Write-Host "  $_" }
    if (-not $AllowUncompiled) { Write-Host 'LOCAL SERVER NOT STARTED: compile every resource in one editor run first (Docs/Release/LocalMultiplayer.md), or pass -AllowUncompiled for a partial diagnostic run.'; exit 1 }
    Write-Host 'WARNING: -AllowUncompiled: the server will run without those resources; label this run partial.'
}
Write-Host "Project: $sbproj"
if (-not $Start) { exit 0 }

# ---- Start hidden, wait for the load
$out = Join-Path $stage 'server.out'; $err = Join-Path $stage 'server.err'
$serverArgs = "+game `"$sbproj`" +net_allow_local 1 +net_local_port $Port +hostname drn-localmp +sandbox.ownership.checks 1"
$p = Start-Process -FilePath $server -ArgumentList $serverArgs -WindowStyle Hidden -PassThru -WorkingDirectory $SboxDir -RedirectStandardOutput $out -RedirectStandardError $err
[IO.File]::WriteAllText($pidFile, "$($p.Id)|$($p.StartTime.ToString('o'))")
Write-Host "sbox-server $($p.Id) starting: $server $serverArgs"
$deadline = (Get-Date).AddSeconds($WaitSeconds)
$state = 'timeout'
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 3
    if ($p.HasExited) { $state = 'exited'; break }
    $log = if (Test-Path -LiteralPath $out) { Get-Content -LiteralPath $out -Raw } else { '' }
    if ($log -match 'game\.load success') { $state = 'loaded'; break }
    if ($log -match 'game\.load fail|Failed to load startup scene') { $state = 'failed'; break }
}
if ($state -ne 'loaded') {
    Write-Host "LOCAL SERVER $($state.ToUpper()). Last log lines:"
    if (Test-Path -LiteralPath $out) { Get-Content -LiteralPath $out -Tail 15 | ForEach-Object { Write-Host "  $_" } }
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }
    Remove-Item -LiteralPath $pidFile -ErrorAction SilentlyContinue
    exit 1
}
Start-Sleep -Seconds 3
$tcp = @(Get-NetTCPConnection -OwningProcess $p.Id -State Listen -ErrorAction SilentlyContinue | ForEach-Object { "$($_.LocalAddress):$($_.LocalPort)" })
Write-Host "LOCAL SERVER UP: pid $($p.Id); listening $($tcp -join ', '). Clients on this PC: connect local (port $Port). Stop with -Stop."
exit 0
