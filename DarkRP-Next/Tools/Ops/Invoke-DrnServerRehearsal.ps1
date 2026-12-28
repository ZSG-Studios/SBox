<#
.SYNOPSIS
    Updates and rolls back a real local dedicated server, on the disposable test project. For whoever runs servers (MAIN).

.DESCRIPTION
    Uses Tools/Release/Start-LocalServer.ps1, so the server is private, hidden and keeps its data in
    <engine>\data\local\drnlocalmp, never darkrp_next's. Publishes nothing. Steps (PASS or FAIL, in rehearsal.md):

      1. -From starts, loads and stops.
      2. Its data is backed up (Backup-DrnData).
      3. Update: -To starts on the same data, loads and stops; the data check passes.
      4. Rollback: Restore-DrnData puts the data back byte for byte.
      5. -From starts again on the restored data, loads and stops; the data check passes.

    Both commits need compiled resources in -CompiledAssets (Start-LocalServer refuses otherwise). Log lines that
    mention an exception or a refusal are listed; read them.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Invoke-DrnServerRehearsal.ps1 -From HEAD~5 -To HEAD -Record
#>
param(
    [Parameter(Mandatory)][string]$From,
    [string]$To = 'HEAD',
    [string]$SboxDir,
    [string]$CompiledAssets,
    [switch]$AllowUncompiled,
    # A stopped server's claim on the data folder goes stale after about 17 s (saves are paused until then).
    [int]$SettleSeconds = 25,
    [int]$QuitSeconds = 60,
    [string]$WorkRoot = (Join-Path $PSScriptRoot '..\..\.data_drn\runs\ops'),
    [switch]$Record
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')
$repo = Get-DrnFullPath (Join-Path $PSScriptRoot '..\..')
. (Join-Path $repo 'Tools\Release\ReleaseRules.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir
$data = Join-Path $SboxDir 'data\local\drnlocalmp'
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$work = [IO.Path]::GetFullPath((Join-Path $WorkRoot 'server-rehearsal'))
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$null = New-Item -ItemType Directory -Force -Path $work
$servers = Join-Path $work 'server'
$steps = New-Object Collections.Generic.List[object]
$seen = New-Object Collections.Generic.List[string]

function Add-Step([string]$Name, [bool]$Ok, [string]$Detail) {
    $steps.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
    Write-Output ("{0} {1}: {2}" -f $(if ($Ok) { 'PASS' } else { 'FAIL' }), $Name, $Detail)
    if (-not $Ok) { throw 'stop' }
}
# A child PowerShell, waited for by itself: a pipeline would also wait for the server it leaves running.
function Invoke-Server([string[]]$ServerArgs, [string]$Tag) {
    $all = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repo 'Tools\Release\Start-LocalServer.ps1')) + $ServerArgs +
        @('-SboxDir', $SboxDir, '-OutputRoot', $servers)
    $line = ($all | ForEach-Object { if ($_ -match '[\s&]') { "`"$_`"" } else { $_ } }) -join ' '
    $p = Start-Process powershell.exe -ArgumentList $line -PassThru -NoNewWindow -RedirectStandardOutput "$work\$Tag.log" -RedirectStandardError "$work\$Tag.err"
    $null = $p.Handle
    $p.WaitForExit()
    [pscustomobject]@{ Code = $p.ExitCode; Text = (@(Get-Content -LiteralPath "$work\$Tag.log", "$work\$Tag.err") -join "`n") }
}
function Invoke-Run([string]$Rev, [string]$Tag, [string]$Name) {
    $a = @('-Commit', $Rev, '-Start')
    if ($CompiledAssets) { $a += '-CompiledAssets', $CompiledAssets }
    if ($AllowUncompiled) { $a += '-AllowUncompiled' }
    $r = Invoke-Server $a "$Tag-start"
    if ($r.Code -ne 0) { Add-Step $Name $false "$Rev did not start: $(($r.Text -split "`n" | Select-Object -Last 4) -join ' | ') ($work\$Tag-start.log)" }
    Start-Sleep -Seconds $SettleSeconds
    $stop = Invoke-Server @('-Stop', '-QuitSeconds', "$QuitSeconds") "$Tag-stop"
    $out = Get-ChildItem -LiteralPath $servers -Recurse -Filter server.out | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    Copy-Item -LiteralPath $out.FullName -Destination "$work\$Tag-server.out"
    Get-Content -LiteralPath $out.FullName | Where-Object { $_ -match '(?i)exception|refus' } | ForEach-Object { $seen.Add("${Tag}: $_") }
    $how = if ($stop.Text -match '\((quit|forced)\)') { $Matches[1] } else { 'not stopped' }
    Add-Step $Name ($stop.Code -eq 0 -and $how -ne 'not stopped') "$Rev loaded and stopped ($how)"
}
function Test-Data([string]$Tag) {
    $out = @(& (Join-Path $PSScriptRoot 'Test-DrnInstall.ps1') -DataRoot $data)
    $code = $LASTEXITCODE
    [IO.File]::WriteAllLines("$work\$Tag-data.log", [string[]]$out)
    $code
}

try {
    $fromSha = (git -C $repo rev-parse --short $From).Trim()
    $toSha = (git -C $repo rev-parse --short $To).Trim()
    Invoke-Run $fromSha 'from' 'Old server'

    $files = if (Test-Path -LiteralPath $data) { @(Get-DrnTreeFiles $data 'Data').Count } else { 0 }
    $backupLog = if ($files) { @(& (Join-Path $PSScriptRoot 'Backup-DrnData.ps1') -Source $data -OutDir (Join-Path $work 'backup') -Force) } else { @() }
    $code = if ($files) { $LASTEXITCODE } else { 1 }
    [IO.File]::WriteAllLines("$work\backup.log", [string[]]$backupLog)
    Add-Step 'Backup' ($code -eq 0) "$files data files in $data, backup exit $code"
    $backup = @(Get-ChildItem -LiteralPath (Join-Path $work 'backup') -Directory)[0].FullName
    $manifest = Read-DrnManifest (Join-Path $backup 'manifest.json')

    Invoke-Run $toSha 'to' 'Update'
    $code = Test-Data 'to'
    Add-Step 'Data after the update' ($code -eq 0) "data check exit $code, $(@(Compare-DrnManifest $manifest $data).Count) differences from the backup"

    $restore = @(& (Join-Path $PSScriptRoot 'Restore-DrnData.ps1') -Backup $backup -Target $data -Replace -Force)
    $code = $LASTEXITCODE
    [IO.File]::WriteAllLines("$work\restore.log", [string[]]$restore)
    $diff = @(Compare-DrnManifest $manifest $data)
    Add-Step 'Rollback' ($code -eq 0 -and $diff.Count -eq 0) "restore exit $code, $($diff.Count) differences; the updated data is kept beside the folder"

    Invoke-Run $fromSha 'back' 'Old server on the restored data'
    $code = Test-Data 'back'
    Add-Step 'Data after the rollback' ($code -eq 0) "data check exit $code"
}
catch {
    if ("$_" -ne 'stop') { $steps.Add([pscustomobject]@{ Name = 'Script'; Ok = $false; Detail = "$_" }); Write-Output "FAIL Script: $_" }
    $null = Invoke-Server @('-Stop') 'cleanup-stop'
}

$failed = @($steps | Where-Object { -not $_.Ok }).Count
$verdict = if ($failed -or $steps.Count -lt 6) { 'FAIL' } else { 'PASS' }
$md = @("# Server update and rollback rehearsal $From to ${To}: $verdict", '',
    "$([DateTime]::UtcNow.ToString('yyyy-MM-dd HH:mm')) UTC, Tools/Ops/Invoke-DrnServerRehearsal.ps1, engine $SboxDir.", '', '| Step | Result | Detail |', '|---|---|---|')
$md += $steps | ForEach-Object { "| $($_.Name) | $(if ($_.Ok) { 'PASS' } else { 'FAIL' }) | $($_.Detail.Replace('|', '/')) |" }
$md += '', "Server log lines mentioning an exception or refusal: $($seen.Count)"
$md += $seen | Select-Object -First 20 | ForEach-Object { "- $_" }
[IO.File]::WriteAllLines("$work\rehearsal.md", [string[]]$md)
if ($Record) { Copy-Item "$work\rehearsal.md" (Join-Path $repo "Docs\Team\evidence\ops\server-rehearsal-$stamp.md") }
# The server copy is large. The backup stays after a failure: it is the only copy of the data as it was.
if ($verdict -eq 'PASS') { Remove-Item -LiteralPath $servers, (Join-Path $work 'backup') -Recurse -Force -ErrorAction SilentlyContinue }
Write-Output "SERVER REHEARSAL $verdict ($work)"
exit $(if ($verdict -eq 'PASS') { 0 } else { 1 })
