<#
.SYNOPSIS
    Rehearses a DarkRP Next upgrade from one commit to another, with an upgrade backup and a rollback, on copies only.

.DESCRIPTION
    Everything happens in .data_drn\runs\ops\rehearsal\, emptied at the start; its copies are deleted at the end (-Keep keeps them). Never touches .drn-data, a real
    server folder or the Steam install. Steps (each PASS or FAIL, with timings, in rehearsal.md):

      1. Old install and old data: git archive -From into install\; the load harness built at -From writes data\
         (real old-version rows written by old code).
      2. Upgrade backup: New-DrnRollbackPoint on install\ and data\.
      3. Upgrade: install\ is replaced by the -To tree; Test-DrnInstall on it and on data\; lists the changed files.
      3b. New server start (H1-09): the -To release's DataFormatGuard (or the Ops prototype in Tools/Ops/Upgrade until
         it lands) runs as the host's first startup step on data\. It must leave exactly one pre-upgrade backup, identical
         to the upgrade point's data, that Restore-DrnData accepts; a second start adds none.
      4. New code reads old data: the harness built at -To cold-opens every account (a full replay).
      5. New code writes: a short load at -To on the same data, then the data check again.
      6. Can an install-only rollback keep today's data? The -From build cold-opens a copy of the -To data.
         Yes means Invoke-DrnRollback -InstallOnly is safe for this pair; no means the data must roll back too.
      7. Rollback: Invoke-DrnRollback. Install and data must match the upgrade backup byte for byte, the
         previous (-To) contents must be kept aside, and the -From build must open the rolled-back data.

    Coverage: account profiles and the transfer journal (what the economy load harness writes). Property, stores,
    business, revision stores and configuration are checked by Test-DrnData only. Starting a real sbox-server on
    the rehearsed copy stays the Coordinator's local run.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Rehearse-DrnUpgrade.ps1 -From HEAD~20 -To HEAD -Record
#>
param(
    [Parameter(Mandatory)][string]$From,
    [Parameter(Mandatory)][string]$To,
    [int]$Players = 16,
    [double]$Minutes = 5,
    [switch]$Record,
    [switch]$Keep
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')
$repo = Get-DrnFullPath (Join-Path $PSScriptRoot '..\..')
$trees = Get-DrnOutput 'tmp' 'rehearsal-src' -Clean
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

$fromSha = (git -C $repo rev-parse --short $From).Trim()
$toSha = (git -C $repo rev-parse --short $To).Trim()
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$work = Get-DrnOutput 'runs' 'rehearsal' -Clean
$install = Join-Path $work 'install'
$data = Join-Path $work 'data'
$log = Join-Path $work 'rehearsal.log'
$steps = New-Object Collections.Generic.List[object]
$clock = [Diagnostics.Stopwatch]::StartNew()

function Write-Log([string]$Text) { Add-Content -LiteralPath $log -Value $Text -Encoding UTF8; Write-Output $Text }
function Add-Step([string]$Name, [bool]$Ok, [string]$Detail, [double]$Seconds) {
    $steps.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail; Seconds = [Math]::Round($Seconds, 1) })
    Write-Log ("{0} {1}: {2}" -f ($(if ($Ok) { 'PASS' } else { 'FAIL' })), $Name, $Detail)
}
function Export-DrnCommit([string]$Sha, [string]$Dest) {
    $null = New-Item -ItemType Directory -Path $Dest
    $tar = "$Dest.tar"
    git -C $repo archive -o $tar $Sha
    & "$env:SystemRoot\System32\tar.exe" -xmf $tar -C $Dest
    & (Join-Path $PSScriptRoot '../Sandbox/Copy-Module.ps1') -Target $Dest -Commit $Sha
    Remove-Item -LiteralPath $tar
}
function Get-Harness([string]$Sha) {
    # Builds Load.Economy (today's harness project) against that commit's Code/Roleplay; returns the DLL or $null.
    $tree = Join-Path $trees $Sha
    if (-not (Test-Path -LiteralPath $tree)) { Export-DrnCommit $Sha $tree }
    $build = Get-DrnOutput 'build' "rehearsal-$(if ($Sha -eq $fromSha) { 'from' } else { 'to' })"
    $out = & $dotnet build (Join-Path $repo 'Tools\Ops\Load\Economy\Load.Economy.csproj') -c Release -nologo -v q "-p:Rp=$tree\Code\Roleplay" --artifacts-path $build 2>&1
    $out | ForEach-Object { Add-Content -LiteralPath $log -Value "  [build $Sha] $_" -Encoding UTF8 }
    if ($LASTEXITCODE -ne 0) { return $null }
    return (Get-ChildItem (Join-Path $build 'bin') -Recurse -Filter Load.Economy.dll | Select-Object -First 1).FullName
}
function Invoke-Harness([string]$Dll, [string[]]$HarnessArgs, [string]$Tag) {
    $out = & $dotnet $Dll @HarnessArgs 2>&1
    $code = $LASTEXITCODE
    $out | ForEach-Object { Add-Content -LiteralPath $log -Value "  [$Tag] $_" -Encoding UTF8 }
    $last = @($out | Where-Object { "$_" -match '^(verify:|restart )' }) | Select-Object -Last 1
    return [pscustomobject]@{ Code = $code; Summary = ("$last" -replace '^restart NaN ms; ', '') }
}
function Invoke-Ops([string]$Script, [hashtable]$Params, [string]$Tag) {
    $out = & (Join-Path $PSScriptRoot $Script) @Params
    $code = $LASTEXITCODE
    $out | ForEach-Object { Add-Content -LiteralPath $log -Value "  [$Tag] $_" -Encoding UTF8 }
    return [pscustomobject]@{ Code = $code; Out = @($out) }
}
function Copy-DrnData([string]$Src, [string]$Dest) { Copy-DrnTree $Src $Dest (Get-DrnTreeFiles $Src 'Data') }

Write-Log "Rehearsal $fromSha -> $toSha, $Players players x $Minutes min, in $work"
$failed = $false
try {
    # 1. Old install and old data.
    $t = $clock.Elapsed.TotalSeconds
    Export-DrnCommit $fromSha $install
    $fromDll = Get-Harness $fromSha
    $toDll = Get-Harness $toSha
    if (-not $fromDll -or -not $toDll) {
        $which = @(); if (-not $fromDll) { $which += $fromSha }; if (-not $toDll) { $which += $toSha }
        Add-Step 'Old install and data' $false "the load harness does not build against $($which -join ' and ') (its production file list follows today's code); see rehearsal.log" ($clock.Elapsed.TotalSeconds - $t)
        throw 'stop'
    }
    $r = Invoke-Harness $fromDll @('--data', $data, '--out', (Join-Path $work 'load-from.json'), '--players', $Players, '--minutes', $Minutes) 'load from'
    Add-Step 'Old install and data' ($r.Code -eq 0) "install = $fromSha; data written by $fromSha code: $($r.Summary)" ($clock.Elapsed.TotalSeconds - $t)
    if ($r.Code -ne 0) { throw 'stop' }

    # 2. Upgrade backup.
    $t = $clock.Elapsed.TotalSeconds
    $r = Invoke-Ops 'New-DrnRollbackPoint.ps1' @{ InstallRoot = $install; DataRoot = $data; OutDir = (Join-Path $work 'points'); Label = 'upgrade'; Force = $true } 'point'
    $point = (Get-ChildItem -LiteralPath (Join-Path $work 'points') -Directory | Select-Object -First 1).FullName
    Add-Step 'Upgrade backup' ($r.Code -eq 0) "$(Split-Path $point -Leaf); data check clean: $($r.Code -eq 0)" ($clock.Elapsed.TotalSeconds - $t)
    if ($r.Code -ne 0) { throw 'stop' }
    $info = [IO.File]::ReadAllText((Join-Path $point 'point.json')) | ConvertFrom-Json
    $installManifest = Read-DrnManifest (Join-Path (Join-Path $point $info.InstallBackup) 'manifest.json')
    $dataManifest = Read-DrnManifest (Join-Path (Join-Path $point $info.DataBackup) 'manifest.json')

    # 3. Upgrade: the operator replaces the install with the new release.
    $t = $clock.Elapsed.TotalSeconds
    Rename-Item -LiteralPath $install -NewName 'install.from-tree'
    Export-DrnCommit $toSha $install
    $changed = @(Compare-DrnManifest $installManifest $install)
    $r = Invoke-Ops 'Test-DrnInstall.ps1' @{ InstallRoot = $install; DataRoot = $data } 'install check'
    Add-Step 'Upgrade' ($r.Code -eq 0) "install = $toSha; $($changed.Count) install files differ from $fromSha; Test-DrnInstall exit $($r.Code)" ($clock.Elapsed.TotalSeconds - $t)
    [IO.File]::WriteAllLines((Join-Path $work 'changed-files.txt'), [string[]]$changed)
    if ($r.Code -ne 0) { $failed = $true }

    # 3b. The new server's first startup step (H1-09): an older save format is backed up once before anything migrates.
    $t = $clock.Elapsed.TotalSeconds
    $guardFile = @(Get-ChildItem -LiteralPath (Join-Path $install 'Code') -Recurse -Filter 'DataFormatGuard*.cs' -ErrorAction SilentlyContinue | Select-Object -First 1)
    $guardWhich = if ($guardFile.Count) { "$toSha's $($guardFile[0].FullName.Substring($install.Length + 1).Replace('\', '/'))" } else { 'the Ops prototype (Tools/Ops/Upgrade; not in this release yet)' }
    $guardSource = if ($guardFile.Count) { $guardFile[0].FullName } else { Join-Path $repo 'Tools\Ops\Upgrade\DataFormatGuard.Server.cs' }
    $guardBuild = Get-DrnOutput 'build' 'upgrade-guard'
    $out = & $dotnet build (Join-Path $repo 'Tools\Ops\Upgrade\Upgrade.Guard.csproj') -c Release -nologo -v q "-p:Guard=$guardSource" --artifacts-path $guardBuild 2>&1
    $out | ForEach-Object { Add-Content -LiteralPath $log -Value "  [build guard] $_" -Encoding UTF8 }
    $guardDll = (Get-ChildItem (Join-Path $guardBuild 'bin') -Recurse -Filter Upgrade.Guard.dll -ErrorAction SilentlyContinue | Select-Object -First 1).FullName
    $problems = @()
    if (-not $guardDll) { $problems += 'the guard did not build; see rehearsal.log' }
    else {
        $g = & $dotnet $guardDll --data $data 2>&1
        $gCode = $LASTEXITCODE
        $g | ForEach-Object { Add-Content -LiteralPath $log -Value "  [guard] $_" -Encoding UTF8 }
        $preUpgrade = @(Get-ChildItem -LiteralPath (Join-Path $data 'drn_backups') -Directory -ErrorAction SilentlyContinue)
        if ($gCode -ne 0) { $problems += "the server would refuse to start (exit $gCode): $(@($g | Where-Object { "$_" -match '^ERROR' })[0])" }
        if ($preUpgrade.Count -ne 1) { $problems += "expected one pre-upgrade backup, found $($preUpgrade.Count)" }
        else {
            # It must equal the data at the upgrade point byte for byte, and Restore-DrnData must accept it.
            $pm = Read-DrnManifest (Join-Path $preUpgrade[0].FullName 'manifest.json')
            $wanted = @{}; foreach ($row in $dataManifest.Files) { $wanted[$row.Path] = $row.Sha256 }
            $got = @{}; foreach ($row in $pm.Files) { $got[$row.Path] = $row.Sha256 }
            $diff = @($wanted.Keys | Where-Object { $got[$_] -ne $wanted[$_] }) + @($got.Keys | Where-Object { -not $wanted.ContainsKey($_) })
            if ($diff.Count) { $problems += "pre-upgrade backup differs from the upgrade point: $($diff[0..4] -join ', ')" }
            $rt = Invoke-Ops 'Restore-DrnData.ps1' @{ Backup = $preUpgrade[0].FullName; Target = (Join-Path $work 'data.from-pre-upgrade-backup'); Force = $true } 'restore pre-upgrade'
            if ($rt.Code -ne 0) { $problems += "Restore-DrnData refused it: $($rt.Out[-1])" }
        }
        $g2 = & $dotnet $guardDll --data $data 2>&1
        if ($LASTEXITCODE -ne 0 -or @(Get-ChildItem -LiteralPath (Join-Path $data 'drn_backups') -Directory -ErrorAction SilentlyContinue).Count -ne 1) { $problems += 'a second start did not leave exactly one backup' }
    }
    $detail = if ($problems.Count) { ($problems | Select-Object -First 5) -join '; ' } else { "guard: $guardWhich; $(Split-Path $preUpgrade[0].FullName -Leaf) holds $($pm.FileCount) files, identical to the upgrade point, restores with Restore-DrnData; a second start adds none" }
    Add-Step 'New server start: pre-upgrade backup (H1-09)' ($problems.Count -eq 0) $detail ($clock.Elapsed.TotalSeconds - $t)
    if ($problems.Count) { $failed = $true }

    # 4. New code reads old data.
    $t = $clock.Elapsed.TotalSeconds
    $r = Invoke-Harness $toDll @('--verify', '--data', $data, '--out', (Join-Path $work 'verify-to-reads-from.json')) 'verify to'
    Add-Step "New code ($toSha) reads old data" ($r.Code -eq 0) $r.Summary ($clock.Elapsed.TotalSeconds - $t)
    if ($r.Code -ne 0) { throw 'stop' }

    # 5. New code writes.
    $t = $clock.Elapsed.TotalSeconds
    $r = Invoke-Harness $toDll @('--continue', '--no-restart', '--data', $data, '--out', (Join-Path $work 'load-to.json'), '--players', $Players, '--minutes', $Minutes, '--seed', '2') 'load to'
    $c = Invoke-Ops 'Test-DrnInstall.ps1' @{ DataRoot = $data } 'data check'
    Add-Step "New code ($toSha) writes" ($r.Code -eq 0 -and $c.Code -eq 0) "$($r.Summary); data check exit $($c.Code)" ($clock.Elapsed.TotalSeconds - $t)
    if ($r.Code -ne 0) { throw 'stop' }
    if ($c.Code -ne 0) { $failed = $true }

    # 6. Install-only rollback: does old code open new data? (On a copy; the answer, not a pass, is the point.)
    $t = $clock.Elapsed.TotalSeconds
    $copy = Join-Path $work 'data.install-only-check'
    Copy-DrnData $data $copy
    $r = Invoke-Harness $fromDll @('--verify', '--data', $copy, '--out', (Join-Path $work 'verify-from-reads-to.json')) 'verify from'
    # Before the journal: the old build's startup guard refuses a newer save format outright (H1-09).
    $dataFormat = Get-DrnDataFormat $copy
    $oldFormat = Get-DrnCodeFormat (Join-Path $work 'install.from-tree')
    $installOnly = if ($null -ne $dataFormat -and $null -ne $oldFormat -and $dataFormat -gt $oldFormat) {
        "NO: $toSha stamps save format $dataFormat and $fromSha reads up to $oldFormat, so the old server refuses to start; roll back the data too"
    } elseif ($r.Code -eq 0) { "YES: $fromSha opens the data $toSha wrote, so -InstallOnly keeps today's data" } else { "NO: $fromSha refuses the data $toSha wrote, so roll back the data too (players lose what happened since the backup)" }
    Add-Step 'Install-only rollback check' $true "$installOnly ($($r.Summary))" ($clock.Elapsed.TotalSeconds - $t)

    # 7. Full rollback.
    $t = $clock.Elapsed.TotalSeconds
    $r = Invoke-Ops 'Invoke-DrnRollback.ps1' @{ Point = $point; InstallRoot = $install; DataRoot = $data; Force = $true } 'rollback'
    $problems = @()
    if ($r.Code -ne 0) { $problems += "Invoke-DrnRollback exit $($r.Code)" }
    $problems += @(Compare-DrnManifest $installManifest $install | ForEach-Object { "install $_" })
    $problems += @(Compare-DrnManifest $dataManifest $data | ForEach-Object { "data $_" })
    $dataAside = @(Get-ChildItem -LiteralPath $work -Directory -Filter 'data.pre-restore-*')
    $installAside = @(Get-ChildItem -LiteralPath $install -Directory -Force -Filter '.drn-pre-restore-*')
    if ($dataAside.Count -ne 1) { $problems += 'the new data was not kept aside' }
    if ($installAside.Count -ne 1) { $problems += 'the new install was not kept aside' }
    $v = Invoke-Harness $fromDll @('--verify', '--data', $data, '--out', (Join-Path $work 'verify-after-rollback.json')) 'verify rolled back'
    if ($v.Code -ne 0) { $problems += "old code refuses the rolled-back data: $($v.Summary)" }
    $detail = if ($problems.Count) { ($problems | Select-Object -First 8) -join '; ' } else { "install and data match the upgrade backup byte for byte ($($installManifest.FileCount) + $($dataManifest.FileCount) files); new state kept aside; $($v.Summary)" }
    Add-Step 'Rollback' ($problems.Count -eq 0) $detail ($clock.Elapsed.TotalSeconds - $t)
    if ($problems.Count) { $failed = $true }
}
catch {
    if ("$_" -ne 'stop') { Add-Step 'Rehearsal script' $false "$_" 0 }
    $failed = $true
}

$failed = $failed -or @($steps | Where-Object { -not $_.Ok }).Count -gt 0
$verdict = if ($failed) { 'FAIL' } else { 'PASS' }
$md = New-Object Text.StringBuilder
$null = $md.AppendLine("# Upgrade rehearsal $fromSha to ${toSha}: $verdict")
$null = $md.AppendLine()
$null = $md.AppendLine("$([DateTime]::UtcNow.ToString('yyyy-MM-dd HH:mm')) UTC, Tools/Ops/Rehearse-DrnUpgrade.ps1, $Players players x $Minutes simulated minutes per load, on copies under .data_drn. Total $([Math]::Round($clock.Elapsed.TotalSeconds, 1)) s.")
$null = $md.AppendLine()
$null = $md.AppendLine('| Step | Result | Detail | s |')
$null = $md.AppendLine('|---|---|---|---:|')
foreach ($s in $steps) { $null = $md.AppendLine("| $($s.Name) | $(if ($s.Ok) { 'PASS' } else { 'FAIL' }) | $($s.Detail.Replace('|', '/')) | $($s.Seconds) |") }
$null = $md.AppendLine()
$null = $md.AppendLine('Covers account profiles and the transfer journal under load; other data is covered by the offline data check only. Not covered: a real sbox-server start on the rehearsed copy, real clients, and the engine''s own loading (Coordinator local run); this rehearsal is not a substitute for that run.')
[IO.File]::WriteAllText((Join-Path $work 'rehearsal.md'), $md.ToString(), (New-Object Text.UTF8Encoding $false))
if ($Record) {
    $dest = Join-Path $repo "Docs\Team\evidence\ops\rehearsal-$fromSha-$toSha-$stamp.md"
    Copy-Item -LiteralPath (Join-Path $work 'rehearsal.md') -Destination $dest
    Write-Output "recorded $dest"
}
if (-not $Keep) {
    Get-ChildItem -LiteralPath $work -Directory -Force | Remove-Item -Recurse -Force
    Remove-Item -LiteralPath $trees -Recurse -Force
}
Write-Output "REHEARSAL $verdict ($work)"
exit $(if ($failed) { 1 } else { 0 })
