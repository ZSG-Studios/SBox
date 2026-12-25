<#
.SYNOPSIS
    Verifies the install, backup and rollback steps against a release candidate and a real server's data, on copies.

.DESCRIPTION
    Everything happens in .data_drn\runs\ops\candidate\, emptied at the start; its copies are deleted at the end (-Keep keeps them). Nothing is started, published or
    changed outside it. Steps (each PASS or FAIL, in candidate.md):

      1. Candidate: git archive -Commit, plus the compiled resources that match it, and a SHA-256 install manifest.
      2. Controlled install: two separate copies of the candidate both match the manifest.
      3. Tamper: one changed and one deleted file are both reported.
      4. Server data: a copy of -DataRoot passes the data check, and a backup restores byte for byte.
      5. Update and rollback: a rollback point on -Previous plus the data, the install replaced by the candidate and
         the data written to, then Invoke-DrnRollback. Both must match the point byte for byte.

    -DataRoot is only read. Without it the newest two-player test server's data (data/local/drnmp*) is used.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Test-DrnCandidate.ps1 -Record
#>
param(
    [string]$Commit = 'HEAD',
    [string]$Previous = 'HEAD~10',
    [string]$DataRoot,
    [switch]$Record,
    [switch]$Keep
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')
$repo = Get-DrnFullPath (Join-Path $PSScriptRoot '..\..')
. (Join-Path $repo 'Tools\Release\CompiledResources.ps1')
if (-not $DataRoot) {
    . (Join-Path $repo 'Tools\Release\ReleaseRules.ps1')
    $local = Join-Path (Resolve-ReleaseEngine $null) 'data\local'
    $newest = Get-ChildItem -LiteralPath $local -Directory -Filter 'drnmp*' -ErrorAction SilentlyContinue |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'drn_business') } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $newest) { throw 'No test server data found; pass -DataRoot.' }
    $DataRoot = $newest.FullName
}
$DataRoot = Get-DrnFullPath $DataRoot

$sha = (git -C $repo rev-parse --short $Commit).Trim()
$previousSha = (git -C $repo rev-parse --short $Previous).Trim()
$work = Get-DrnOutput 'runs' 'candidate' -Clean
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$log = Join-Path $work 'candidate.log'
$steps = New-Object Collections.Generic.List[object]

function Add-Step([string]$Name, [bool]$Ok, [string]$Detail) {
    $steps.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
    Write-Output ("{0} {1}: {2}" -f $(if ($Ok) { 'PASS' } else { 'FAIL' }), $Name, $Detail)
}
function Invoke-Ops([string]$Script, [hashtable]$Params) {
    $out = @(& (Join-Path $PSScriptRoot $Script) @Params)
    $code = $LASTEXITCODE
    Add-Content -LiteralPath $log -Encoding UTF8 -Value (@("== $Script (exit $code)") + $out)
    [pscustomobject]@{ Code = $code; Out = $out }
}
function Export-Candidate([string]$Rev, [string]$Dest) {
    $null = New-Item -ItemType Directory -Path $Dest
    git -C $repo archive --format=tar -o "$Dest.tar" $Rev -- darkrp_next.sbproj Code Assets Localization ProjectSettings Docs/Configuration
    if ($LASTEXITCODE) { throw "git archive $Rev failed" }
    & "$env:SystemRoot\System32\tar.exe" -xf "$Dest.tar" -C $Dest
    if ($LASTEXITCODE) { throw 'tar failed' }
    & (Join-Path $PSScriptRoot '../Sandbox/Copy-Module.ps1') -Target $Dest -Commit $Rev
    Remove-Item -LiteralPath "$Dest.tar"
}

# 1. Candidate and its hashes. Compiled copies are matched against this checkout's sources, so they belong to HEAD.
$release = Join-Path $work 'release'
Export-Candidate $sha $release
$res = Copy-CompiledResources (Join-Path $repo 'Assets') (Join-Path $release 'Assets')
. (Join-Path $repo 'Tools\Sandbox\Common.ps1')
. (Join-Path $repo 'Tools\Sandbox\Compiled.ps1')
$outdated = @(Get-OutdatedCompiled $repo)
$manifest = New-DrnManifest $release 'Install' "candidate-$sha"
$manifestPath = Join-Path $work 'install-manifest.json'
Write-DrnManifest $manifest $manifestPath
$gaps = @($res.Missing).Count
Add-Step 'Candidate' ($gaps -eq 0 -and !$outdated.Count) "$sha, $($manifest.FileCount) files hashed, $($res.Copied) compiled resources, $gaps committed resources without a matching compiled copy, $($outdated.Count) compiled files older than their source$(if ($outdated.Count) { " (first: $($outdated[0].Path); open the project once in the editor)" })"

# 2. Controlled install, twice.
$installs = foreach ($n in 1, 2) {
    $dest = Join-Path $work "install$n"
    Copy-DrnTree $release $dest (Get-DrnTreeFiles $release 'Install')
    Copy-Item -LiteralPath (Join-Path $release 'Docs') -Destination $dest -Recurse
    (Invoke-Ops 'Test-DrnInstall.ps1' @{ InstallRoot = $dest; Manifest = $manifestPath }).Code
}
Add-Step 'Controlled install, repeated' (@($installs | Where-Object { $_ -ne 0 }).Count -eq 0) "two copies checked against the manifest, exit $($installs -join ' and ')"

# 3. Tamper.
$bad = Join-Path $work 'install2'
$victims = @($manifest.Files | Where-Object { $_.Path -like 'Code/*.cs' } | Select-Object -First 2 | ForEach-Object { $_.Path })
Add-Content -LiteralPath (Join-Path $bad $victims[0]) -Value '// changed'
Remove-Item -LiteralPath (Join-Path $bad $victims[1])
$r = Invoke-Ops 'Test-DrnInstall.ps1' @{ InstallRoot = $bad; Manifest = $manifestPath }
$named = @($victims | Where-Object { $v = $_; @($r.Out | Where-Object { "$_".Contains($v) }).Count })
Add-Step 'Tampered install is refused' ($r.Code -ne 0 -and $named.Count -eq 2) "exit $($r.Code); $($named.Count) of 2 changed or deleted files named"

# 4. Real server data: check, back up, restore.
$data = Join-Path $work 'data'
Copy-DrnTree $DataRoot $data @(Get-DrnTreeFiles $DataRoot 'Data')
$r = Invoke-Ops 'Test-DrnInstall.ps1' @{ DataRoot = $data; SchemaDir = (Join-Path $release 'Docs/Configuration') }
$files = @(Get-DrnTreeFiles $data 'Data').Count
Add-Step 'Server data check' ($r.Code -eq 0) "$files files from $(Split-Path $DataRoot -Leaf); exit $($r.Code)$(if ($r.Code) { ': ' + (@($r.Out | Where-Object { "$_" -match 'ERROR' }) | Select-Object -First 3) -join ' | ' })"
$r = Invoke-Ops 'Backup-DrnData.ps1' @{ Source = $data; OutDir = (Join-Path $work 'backup'); Force = $true }
$backup = @(Get-ChildItem -LiteralPath (Join-Path $work 'backup') -Directory)[0].FullName
$restored = Join-Path $work 'data.restored'
$r2 = Invoke-Ops 'Restore-DrnData.ps1' @{ Backup = $backup; Target = $restored; Force = $true }
$diff = if ($r2.Code -eq 0) { @(Compare-DrnManifest (Read-DrnManifest (Join-Path $backup 'manifest.json')) $restored) } else { @('restore failed') }
Add-Step 'Backup and restore' ($r.Code -ne 1 -and $r2.Code -eq 0 -and $diff.Count -eq 0) "backup exit $($r.Code), restore exit $($r2.Code), $($diff.Count) differences"

# 5. Update from -Previous to the candidate, then roll back.
$server = Join-Path $work 'server'
Export-Candidate $previousSha $server
$r = Invoke-Ops 'New-DrnRollbackPoint.ps1' @{ InstallRoot = $server; DataRoot = $data; OutDir = (Join-Path $work 'points'); Label = 'update'; Force = $true }
$point = @(Get-ChildItem -LiteralPath (Join-Path $work 'points') -Directory)[0].FullName
$info = [IO.File]::ReadAllText((Join-Path $point 'point.json')) | ConvertFrom-Json
$oldInstall = Read-DrnManifest (Join-Path $point "$($info.InstallBackup)\manifest.json")
$oldData = Read-DrnManifest (Join-Path $point "$($info.DataBackup)\manifest.json")
Rename-Item -LiteralPath $server -NewName 'server.previous'
Copy-DrnTree $release $server (Get-DrnTreeFiles $release 'Install')
$changed = @(Compare-DrnManifest $oldInstall $server).Count
[IO.File]::WriteAllText((Join-Path $data 'drn_written_after_update.json'), '{}')
$r2 = Invoke-Ops 'Invoke-DrnRollback.ps1' @{ Point = $point; InstallRoot = $server; DataRoot = $data; Force = $true }
$diff = @(Compare-DrnManifest $oldInstall $server) + @(Compare-DrnManifest $oldData $data)
Add-Step 'Update and rollback' ($r.Code -ne 1 -and $changed -gt 0 -and $r2.Code -eq 0 -and $diff.Count -eq 0) "$previousSha to $sha changed $changed files; rollback exit $($r2.Code), $($diff.Count) differences from the point$(if ($diff.Count) { ': ' + (($diff | Select-Object -First 4) -join ', ') })"

$failed = @($steps | Where-Object { -not $_.Ok }).Count
$verdict = if ($failed) { 'FAIL' } else { 'PASS' }
$md = @("# Candidate check $sha (from $previousSha): $verdict", '',
    "$([DateTime]::UtcNow.ToString('yyyy-MM-dd HH:mm')) UTC, Tools/Ops/Test-DrnCandidate.ps1, on copies under .data_drn. Data: $(Split-Path $DataRoot -Leaf).", '',
    '| Step | Result | Detail |', '|---|---|---|')
$md += $steps | ForEach-Object { "| $($_.Name) | $(if ($_.Ok) { 'PASS' } else { 'FAIL' }) | $($_.Detail.Replace('|', '/')) |" }
$md += '', 'Not covered: no server or client was started on the candidate, and compiled resources are matched to this checkout.'
[IO.File]::WriteAllLines((Join-Path $work 'candidate.md'), [string[]]$md)
if ($Record) {
    $dest = Join-Path $repo "Docs\Team\evidence\ops\candidate-$sha-$stamp.md"
    Copy-Item -LiteralPath (Join-Path $work 'candidate.md') -Destination $dest
    Write-Output "recorded $dest"
}
if (-not $Keep) { Get-ChildItem -LiteralPath $work -Directory -Force | Remove-Item -Recurse -Force }
Write-Output "CANDIDATE $verdict ($work)"
exit $(if ($failed) { 1 } else { 0 })
