<#
.SYNOPSIS
    Tests Backup-DrnData.ps1 -Live against a server that is writing: the economy load harness running at -Pace.

.DESCRIPTION
    Everything is under .data_drn\runs\ops\livebackup\; its copies are deleted after a pass. While the harness writes (64 players by
    default), the test takes -Backups live backups, and as a control the same number of plain copies taken with no
    consistency check. Every backup and copy is then cold-opened by the harness's --verify mode (all accounts must
    open, which replays every profile and the transfer journal) and checked by Test-DrnData.
    A live backup must always open; a plain copy may or may not, which is the risk -Live removes.

    Limits: the writer is the offline harness, not sbox-server; its saves are synchronous like the server's.
#>
param(
    [int]$Players = 64,
    [double]$Pace = 1,
    [int]$Backups = 5,
    [int]$MinQuietMs = 1000,
    [double]$Minutes = 0,
    [switch]$Record
)
$ErrorActionPreference = 'Stop'
$ops = Split-Path $PSScriptRoot
. (Join-Path $ops 'DrnOps.Common.ps1')
$repo = Get-DrnFullPath (Join-Path $ops '..\..')
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$work = Get-DrnOutput 'runs' 'livebackup' -Clean
$data = Join-Path $work 'data'
$build = Get-DrnOutput 'build' 'livebackup'
& $dotnet build (Join-Path $repo 'Tools\Ops\Load\Economy\Load.Economy.csproj') -c Release -nologo -v q --artifacts-path $build | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'harness build failed' }
$dll = (Get-ChildItem (Join-Path $build 'bin') -Recurse -Filter Load.Economy.dll | Select-Object -First 1).FullName

# Long enough for every backup and copy; the harness is stopped when the test is done.
if ($Minutes -le 0) { $Minutes = [Math]::Max(5, $Backups * 2 * $Pace) }
$writer = Start-Process -FilePath $dotnet -ArgumentList @("`"$dll`"", '--data', "`"$data`"", '--players', $Players, '--minutes', $Minutes, '--pace', $Pace, '--no-restart', '--out', "`"$work\writer.json`"") `
    -RedirectStandardOutput (Join-Path $work 'writer.log') -RedirectStandardError (Join-Path $work 'writer.err') -WindowStyle Hidden -PassThru
try {
    $deadline = (Get-Date).AddSeconds(120)
    while (-not (Test-Path (Join-Path $data 'drn_transfers')) -and (Get-Date) -lt $deadline -and -not $writer.HasExited) { Start-Sleep -Milliseconds 500 }
    if (-not (Test-Path (Join-Path $data 'drn_transfers'))) { throw 'the writer produced no transfers' }

    $rows = New-Object Collections.Generic.List[object]
    for ($i = 1; $i -le $Backups; $i++) {
        if ($writer.HasExited) { break }
        # Live backup.
        $t = [Diagnostics.Stopwatch]::StartNew()
        $out = & (Join-Path $ops 'Backup-DrnData.ps1') -Source $data -OutDir (Join-Path $work 'live') -Label "live$i" -Live -MinQuietMs $MinQuietMs
        $code = $LASTEXITCODE
        $line = @($out | Where-Object { "$_" -match '^Live snapshot|^BACKUP FAILED' }) | Select-Object -First 1
        $rows.Add([pscustomobject]@{ Kind = 'live'; N = $i; BackupExit = $code; Seconds = [Math]::Round($t.Elapsed.TotalSeconds, 1); Note = "$line"; Folder = (Get-ChildItem (Join-Path $work 'live') -Directory -Filter "*-live$i*" | Select-Object -First 1).FullName })
        # Plain copy, no consistency check (the control).
        $copy = Join-Path $work "plain\copy$i"
        $files = @(Get-DrnTreeFiles $data 'Data')
        $null = New-Item -ItemType Directory -Force -Path $copy
        $missed = 0
        foreach ($rel in $files) { try { Copy-DrnFileShared (Join-Path $data $rel) (Join-Path $copy $rel) } catch { $missed++ } }
        $rows.Add([pscustomobject]@{ Kind = 'plain'; N = $i; BackupExit = 0; Seconds = 0; Note = "$($files.Count) files listed, $missed vanished"; Folder = $copy })
    }
}
finally {
    if (-not $writer.HasExited) { Stop-Process -Id $writer.Id -Force }   # the harness this test started
}

# Check every backup and copy: cold open of every account (on a scratch copy) plus the data check.
foreach ($r in $rows) {
    $files = if ($r.Kind -eq 'live') { Join-Path $r.Folder 'files' } else { $r.Folder }
    if (-not $r.Folder -or -not (Test-Path $files)) { $r | Add-Member Opens 'no backup'; $r | Add-Member DataErrors '-'; continue }
    $scratch = "$files.verify"
    Copy-DrnTree $files $scratch (Get-DrnTreeFiles $files 'Data')
    $v = & $dotnet $dll --verify --data $scratch 2>&1
    $r | Add-Member Opens ("$(@($v | Where-Object { "$_" -like 'verify:*' }) | Select-Object -First 1)" + $(if ($LASTEXITCODE -ne 0) { ' REFUSED' } else { '' }))
    $r | Add-Member DataErrors (Test-DrnData $files $null).Errors.Count
}

$live = @($rows | Where-Object Kind -eq 'live')
$liveOk = @($live | Where-Object { $_.BackupExit -eq 0 -and $_.Opens -notmatch 'REFUSED|no backup' -and $_.DataErrors -eq 0 }).Count
$liveFailed = @($live | Where-Object { $_.BackupExit -eq 0 -and ($_.Opens -match 'REFUSED' -or $_.DataErrors -ne 0) }).Count
$plainBad = @($rows | Where-Object { $_.Kind -eq 'plain' -and ($_.Opens -match 'REFUSED' -or $_.DataErrors -ne 0) }).Count
$verdict = if ($liveFailed -eq 0 -and $liveOk -gt 0) { 'PASS' } else { 'FAIL' }

$md = New-Object Text.StringBuilder
$null = $md.AppendLine("# Live backup test: $verdict")
$null = $md.AppendLine()
$null = $md.AppendLine("$([DateTime]::UtcNow.ToString('yyyy-MM-dd HH:mm')) UTC, commit $((git -C $repo rev-parse --short HEAD).Trim()), Tools/Ops/Tests/Test-LiveBackup.ps1: $Players players writing at pace $Pace (simulated s per wall s), -MinQuietMs $MinQuietMs.")
$null = $md.AppendLine()
$null = $md.AppendLine("Live backups consistent and opening: $liveOk of $($live.Count) (a live backup that the backup accepted but that fails to open: $liveFailed). Plain copies that fail to open or check: $plainBad of $(@($rows | Where-Object Kind -eq 'plain').Count).")
$null = $md.AppendLine()
$null = $md.AppendLine('| Kind | # | Backup exit | s | Note | Cold open of every account | Data check errors |')
$null = $md.AppendLine('|---|---:|---:|---:|---|---|---:|')
foreach ($r in $rows) { $null = $md.AppendLine("| $($r.Kind) | $($r.N) | $($r.BackupExit) | $($r.Seconds) | $($r.Note) | $($r.Opens) | $($r.DataErrors) |") }
$null = $md.AppendLine()
$null = $md.AppendLine('Limits: the writer is the offline load harness (production Profiles and journal code, synchronous saves), not sbox-server with real clients; local disk, not the engine''s FileSystem.Data. A live backup is the data at one instant; that this always opens is shown separately by the crash-point cut test (evidence/ops/crash-cuts-*.md).')
[IO.File]::WriteAllText((Join-Path $work 'livebackup.md'), $md.ToString(), (New-Object Text.UTF8Encoding $false))
$md.ToString()
if ($Record) { Copy-Item (Join-Path $work 'livebackup.md') (Join-Path $repo "Docs\Team\evidence\ops\livebackup-$stamp.md"); Write-Output "recorded Docs/Team/evidence/ops/livebackup-$stamp.md" }
if ($verdict -eq 'PASS') { Get-ChildItem -LiteralPath $work -Directory -Force | Remove-Item -Recurse -Force }
exit $(if ($verdict -eq 'PASS') { 0 } else { 1 })
