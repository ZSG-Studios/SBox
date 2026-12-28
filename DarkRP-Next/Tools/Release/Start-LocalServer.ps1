<#
.SYNOPSIS
    Runs DarkRP Next on a local, unpublished dedicated server for multiplayer tests on one PC. Publishes nothing.

.DESCRIPTION
    Stage (default): copies HEAD, or -Commit <sha> (git archive), or with -WorkingTree the files as they are now
    (including uncommitted work), into .data_drn\runs\platform\localmp\<commit or worktree>[-<Instance>], then makes it a
    disposable test copy:
      - the project becomes local.drnlocalmp (own data folder data/local/drnlocalmp, never darkrp_next's);
      - the dedicated lobby is private and hidden (test copy only; the repo's DrnHostLobby is unchanged);
      - Sandbox's files are taken out of Assets and fetched from the engine's addons/sandbox into .sbox/cloud, as a server
        owner does (-ServeSandboxFiles keeps them in Assets, the fallback; so does a commit without DrnSandboxContent);
      - compiled resources (*_c) come from -CompiledAssets (default: this checkout's Assets). They are gitignored and
        sbox-server does not compile them.
    -Start: also starts sbox-server on that copy with -mcp, a random password and three free ports
    (-Port, +1, +2), waits for "game.load success" and prints the ports. Its console window is shown on your desktop
    without taking focus; the output goes to server.out / server.err in the stage, not to the window.
    -Command "<console command>": sends it to the running server and prints the reply.
    -Stop: sends "quit" to the sbox-server this script started, and forces it only if it has not exited after
    -QuitSeconds. The record is localmp\server[-<Instance>].pid.
    -Instance <name> runs a second server at the same time on the same data folder, e.g. to check that a second writer
    is refused. Pass the same -Instance to -Command and -Stop.

    Windows PowerShell 5.1. Start-LocalClient.ps1 is the client side; Docs/Release/LocalMultiplayer.md explains both.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -WorkingTree -Start
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Command "status"
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Start-LocalServer.ps1 -Stop
#>
[CmdletBinding()]
param(
    [switch]$Start,
    [switch]$Stop,
    # Loopback port; the game and query ports are +1 and +2. 0 picks the first free set from 46371.
    [int]$Port = 0,
    # Stage the files as they are on disk (tracked and uncommitted) instead of a commit.
    [switch]$WorkingTree,
    [string]$Command,
    [int]$QuitSeconds = 60,
    # Commit to stage (default HEAD), e.g. an older build for an upgrade test. Compiled resources are matched against
    # that commit's own sources.
    [string]$Commit = 'HEAD',
    # Name for a second server at the same time (own stage folder and pid record; same data folder, other -Port).
    [ValidatePattern('^[a-z0-9]{0,16}$')][string]$Instance = '',
    # Default: the local master build (ReleaseRules.ps1). A Steam engine is refused.
    [string]$SboxDir,
    [string]$CompiledAssets,
    [string]$OutputRoot,
    [int]$WaitSeconds = 240,
    # Fallback: keep Sandbox's files in Assets, so the server sends them.
    [switch]$ServeSandboxFiles,
    # Start even when some committed resources have no matching compiled copy (diagnostics only: the run is partial).
    [switch]$AllowUncompiled
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
if (!$OutputRoot) { $OutputRoot = Get-DrnData runs 'platform\localmp' }
$pidFile = Join-Path $OutputRoot $(if ($Instance) { "server-$Instance.pid" } else { 'server.pid' })

. (Join-Path $PSScriptRoot 'ReleaseRules.ps1')
. (Join-Path $PSScriptRoot 'LocalRun.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir
if (-not $CompiledAssets) { $CompiledAssets = Join-Path $root 'Assets' }

$running = if (Test-Path -LiteralPath $pidFile) { Get-DrnRecorded (Get-Content -LiteralPath $pidFile -Raw) 'sbox-server' }
if ($Command) {
    if (-not $running) { throw 'No sbox-server started by this script is running.' }
    Send-DrnConsole $SboxDir $running.Id $Command
    exit 0
}
if ($Stop) {
    if ($running) { Write-Host "Stopped sbox-server $($running.Id) ($(Stop-DrnProcess $SboxDir $running $QuitSeconds))." } else { Write-Host 'No sbox-server started by this script is running.' }
    Remove-Item -LiteralPath $pidFile -ErrorAction SilentlyContinue
    # The copied project is large and each start copies it again. The logs beside it stay.
    $suffix = if ($Instance) { "-$Instance" } else { '' }
    foreach ($name in "worktree$suffix", "commit$suffix") {
        foreach ($folder in 'Assets', 'Code', 'Localization', 'ProjectSettings', 'presentation', '.sbox') {
            Remove-Item -LiteralPath (Join-Path $OutputRoot "$name\$folder") -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    exit 0
}
if ($running) { throw "A local server from this script is already running (see $pidFile). Run -Stop first." }

$server = Join-Path $SboxDir 'sbox-server.exe'
if (-not (Test-Path -LiteralPath $server)) { throw "sbox-server.exe not found in $SboxDir" }
if ($WorkingTree -and $PSBoundParameters.ContainsKey('Commit')) { throw 'Use -WorkingTree or -Commit, not both.' }

# ---- Stage the working tree or a commit
$suffix = if ($Instance) { "-$Instance" } else { '' }
if ($WorkingTree) {
    $stagedCommit = 'worktree'
    $stage = Join-Path $OutputRoot "worktree$suffix"
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    $null = New-Item -ItemType Directory -Force $stage
    foreach ($d in 'Assets', 'Code', 'Localization', 'ProjectSettings', 'presentation') { # presentation: the art and icon on s&box's loading screen
        & "$env:SystemRoot\System32\robocopy.exe" (Join-Path $root $d) (Join-Path $stage $d) /E /MT:8 /XD obj bin .bin .data_drn /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copy failed: $d" }
    }
    Copy-Item -LiteralPath (Join-Path $root 'darkrp_next.sbproj') -Destination $stage
} else {
    Push-Location $root
    try {
        $stagedCommit = try { & git rev-parse --verify --quiet --short=12 "$Commit^{commit}" } catch { $null }
        if ($LASTEXITCODE -or -not $stagedCommit) { throw "Not a commit: $Commit" }
        $stagedCommit = $stagedCommit.Trim()
        $stage = Join-Path $OutputRoot "commit$suffix"
        if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
        $null = New-Item -ItemType Directory -Force $stage
        $tar = Join-Path $OutputRoot "$(Split-Path $stage -Leaf).tar"
        # Older commits have no presentation folder, and git archive refuses a path that is not there.
        $art = @(& git ls-tree --name-only $stagedCommit presentation)
        & git archive --format=tar -o $tar $stagedCommit -- darkrp_next.sbproj Code Assets Localization ProjectSettings @art
        if ($LASTEXITCODE) { throw 'git archive failed' }
        & "$env:SystemRoot\System32\tar.exe" -xf $tar -C $stage
        if ($LASTEXITCODE) { throw 'tar failed' }
        & (Join-Path $PSScriptRoot '../Sandbox/Copy-Module.ps1') -Target $stage -Commit $stagedCommit
        Remove-Item -LiteralPath $tar
    } finally { Pop-Location }
}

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
$from = 'LobbyConfig { DestroyWhenHostLeaves = true } );'
if (($text.Length - $text.Replace($from, '').Length) -ne $from.Length -or -not $text.Contains('OnHostPreInitialize')) { throw "DrnHostLobby.cs no longer has the dedicated lobby line; update Start-LocalServer.ps1." }
$to = 'LobbyConfig { DestroyWhenHostLeaves = true, Privacy = Sandbox.Network.LobbyPrivacy.Private, Hidden = true, Name = "drn-localmp test" } ); // LOCAL TEST COPY ONLY'
[IO.File]::WriteAllText($lobby, $text.Replace($from, $to), (New-Object Text.UTF8Encoding $false))

# ---- Compiled resources (gitignored; sbox-server does not compile them): only output that matches the staged source
. (Join-Path $PSScriptRoot 'CompiledResources.ps1')
. (Join-Path (Split-Path $PSScriptRoot) 'Sandbox/Common.ps1')
. (Join-Path (Split-Path $PSScriptRoot) 'Sandbox/Compiled.ps1')
$outdated = @(Get-OutdatedCompiled (Split-Path (Resolve-Path -LiteralPath $CompiledAssets).Path))
if ($outdated.Count) { throw "$($outdated.Count) compiled files are older than their source, first: $($outdated[0].Path). Open the project once in the editor. Nothing was started." }
$res = Copy-CompiledResources $CompiledAssets (Join-Path $stage 'Assets')
$gaps = @($res.Stale) + @($res.Missing | Where-Object { $gapName = $_; -not ($res.Stale | Where-Object { $_.StartsWith($gapName + ' ') }) })
if (!$ServeSandboxFiles -and (Test-Path -LiteralPath (Join-Path $stage 'Code/Roleplay/Modules/Hosting/DrnSandboxContent.Server.cs'))) {
    . (Join-Path $PSScriptRoot 'SandboxAssets.ps1')
    $sandbox = Get-SandboxAssets $SboxDir
    $null = Remove-SandboxAssets (Join-Path $stage 'Assets') $sandbox (Join-Path $stage 'SANDBOX-FILES.txt')
    $gaps = @($gaps | Where-Object { !(Test-SandboxPath $sandbox ($_ -replace ' \(.*$')) })
    $fetched = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Tools/Ops/Get-SandboxAssets.ps1') -InstallRoot $stage -SandboxFolder (Join-Path $SboxDir 'addons\sandbox'))
    if ($LASTEXITCODE) { throw "The server's Sandbox files could not be fetched: $($fetched -join ' / ')" }
    Write-Host ($fetched | Select-String -Pattern '^Sandbox files:' | Select-Object -First 1)
}
[IO.File]::WriteAllLines((Join-Path $stage 'UNCOMPILED.txt'), [string[]]$gaps, (New-Object Text.UTF8Encoding $false))
# A working-tree copy brings its own compiled files, so a source saved after its compile can only be flagged by time.
if ($WorkingTree) {
    $newer = @(Get-ChildItem -LiteralPath (Join-Path $stage 'Assets') -Recurse -File -Filter '*_c' | Where-Object {
        $source = Get-Item -LiteralPath $_.FullName.Substring(0, $_.FullName.Length - 2) -ErrorAction SilentlyContinue
        $source -and $source.LastWriteTimeUtc -gt $_.LastWriteTimeUtc.AddSeconds(2) })
    if ($newer.Count) {
        Write-Host "WARNING: $($newer.Count) sources are newer than their compiled copy (recompile any you changed):"
        $newer | Select-Object -First 8 | ForEach-Object { Write-Host "  $($_.FullName.Substring($stage.Length + 1))" }
    }
}
Write-Host "Staged $stagedCommit at $stage ($($res.Copied) compiled resources matching $stagedCommit from $CompiledAssets)."
if ($gaps.Count) {
    Write-Host "$($gaps.Count) committed resources have no compiled copy that matches $stagedCommit ($stage\UNCOMPILED.txt):"
    $gaps | Select-Object -First 12 | ForEach-Object { Write-Host "  $_" }
    if (-not $AllowUncompiled) { Write-Host 'LOCAL SERVER NOT STARTED: compile every resource in one editor run first (Docs/Release/LocalMultiplayer.md), or pass -AllowUncompiled for a partial diagnostic run.'; exit 1 }
    Write-Host 'WARNING: -AllowUncompiled: the server will run without those resources; label this run partial.'
}
Write-Host "Project: $sbproj"
if (-not $Start) { exit 0 }

# ---- Start in a visible, unfocused window, wait for the load
$out = Join-Path $stage 'server.out'; $err = Join-Path $stage 'server.err'
if (-not $Port) { $Port = Find-DrnPort }
elseif (-not (Test-DrnPortFree $Port)) { throw "Port $Port is in use." }
$password = [guid]::NewGuid().ToString('N')
$serverArgs = "-mcp +game `"$sbproj`" +net_allow_local 1 +net_local_port $Port +port $($Port + 1) +net_query_port $($Port + 2) +hostname drn-localmp +sv_password $password +sandbox.ownership.checks 1"
$p = Start-DrnShownServer $server $serverArgs $SboxDir $out $err
[IO.File]::WriteAllText($pidFile, "$($p.Id)|$($p.StartTime.ToString('o'))|$Port|$password|$sbproj")
Write-Host "sbox-server $($p.Id) starting on port $Port"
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
Write-Host "LOCAL SERVER UP: pid $($p.Id); listening $($tcp -join ', '). Clients on this PC: Start-LocalClient.ps1 (port $Port). Stop with -Stop."
exit 0
