<#
.SYNOPSIS
    Restore a backup made by Backup-DrnData.ps1 into a data folder (or install), never deleting anything.

.DESCRIPTION
    1. Checks the backup against its manifest (every size and SHA-256) and, for data, runs the offline data check.
    2. Copies it into a staging folder next to the target and checks the staging copy again.
    3. Moves what is currently there aside (Data: the whole folder becomes <target>.pre-restore-<stamp>;
       Install: the covered entries move into <target>/.drn-pre-restore-<stamp>/) and moves the staging copy in.
    4. Checks the target against the manifest.
    Nothing is deleted: the aside folder is your way back (restore it the same way, or rename it back).

    A target that exists and is not empty needs -Replace. The server must be stopped (-Force skips the
    process check only). A backup whose data check reports errors needs -AcceptDamaged.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Restore-DrnData.ps1 -Backup "E:/drn-backups/drn-data-20261218-120000" -Target "D:/sbox-server/data/local/darkrp_next" -Replace
#>
param(
    [string]$Backup,
    [string]$Target,
    [switch]$Replace,
    [switch]$AcceptDamaged,
    [string]$SchemaDir,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')

if (-not $Backup -or -not $Target) { Write-Output 'RESTORE FAILED: -Backup <folder or .zip> and -Target <folder> are required.'; exit 1 }
$tgt = Get-DrnFullPath $Target
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
if (-not $SchemaDir) { $SchemaDir = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'Docs/Configuration' }
if (-not (Test-Path -LiteralPath $SchemaDir)) { $SchemaDir = $null }

$unpacked = $null
try {
    $bk = Get-DrnFullPath $Backup
    if ($bk.EndsWith('.zip', [StringComparison]::OrdinalIgnoreCase)) {
        $unpacked = Join-Path (Get-DrnOutput 'tmp' 'unpack') "$stamp-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
        Expand-Archive -LiteralPath $bk -DestinationPath $unpacked
        $bk = $unpacked
    }
    $manifestPath = Join-Path $bk 'manifest.json'
    $files = Join-Path $bk 'files'
    if (-not (Test-Path -LiteralPath $manifestPath) -or -not (Test-Path -LiteralPath $files)) { throw "not a backup folder (needs manifest.json and files/): $bk" }
    if ((Test-DrnInside $tgt $bk) -or (Test-DrnInside $bk $tgt)) { throw '-Target must be outside the backup.' }
    $manifest = Read-DrnManifest $manifestPath

    $problems = @(Compare-DrnManifest $manifest $files)
    if ($problems.Count -gt 0) { throw "backup does not match its manifest ($($problems.Count)): $($problems[0..4] -join '; ')" }
    Write-Output "Backup verified: $($manifest.FileCount) files, kind $($manifest.Kind), taken $($manifest.CreatedUtc)."

    if ($manifest.Kind -eq 'Data') {
        $report = Test-DrnData $files $SchemaDir
        Write-Output ("Data check of backup: {0} errors, {1} warnings" -f $report.Errors.Count, $report.Warnings.Count)
        if ($report.Errors.Count -gt 0) {
            foreach ($e in @($report.Errors)[0..([Math]::Min(9, $report.Errors.Count - 1))]) { Write-Output "  ERROR $e" }
            if (-not $AcceptDamaged) { throw 'the backup has data errors. Pick an older backup, or pass -AcceptDamaged to restore it as is.' }
        }
    }

    $running = Get-DrnRunningServers
    if ($running.Count -gt 0 -and -not $Force) { throw "stop the server first. Running: $($running -join ', ')." }

    # Decide what is in the way before copying anything, so a refusal leaves no trace.
    $rels = @($manifest.Files | ForEach-Object { $_.Path })
    $tops = @($rels | ForEach-Object { $_.Split('/')[0] } | Sort-Object -Unique)
    $existing = @()
    if ($manifest.Kind -eq 'Data') {
        if ((Test-Path -LiteralPath $tgt) -and @(Get-ChildItem -LiteralPath $tgt -Force).Count -gt 0) { $existing = @('the data folder') }
    } elseif (Test-Path -LiteralPath $tgt) {
        # The install also owns stale .sbproj files and covered folders the backup no longer has.
        $existing = @($tops | Where-Object { Test-Path -LiteralPath (Join-Path $tgt $_) })
        foreach ($folder in $script:DrnInstallFolders) { if ((Test-Path -LiteralPath (Join-Path $tgt $folder)) -and $existing -notcontains $folder) { $existing += $folder } }
        foreach ($p in @(Get-ChildItem -LiteralPath $tgt -Filter '*.sbproj' -File)) { if ($existing -notcontains $p.Name) { $existing += $p.Name } }
    }
    if ($existing.Count -gt 0 -and -not $Replace) { throw "target already has $($existing -join ', '). Pass -Replace to move it aside (nothing is deleted)." }

    $parent = Split-Path $tgt
    if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Force -Path $parent }
    $staging = "$tgt.restore-$stamp-$([guid]::NewGuid().ToString('N').Substring(0, 6))"
    Copy-DrnTree $files $staging $rels
    $staged = @(Compare-DrnManifest $manifest $staging)
    if ($staged.Count -gt 0) { throw "staging copy does not match ($($staged.Count)); left at $staging" }

    $aside = $null
    if ($manifest.Kind -eq 'Data') {
        if (Test-Path -LiteralPath $tgt) {
            $aside = "$tgt.pre-restore-$stamp"
            if (Test-Path -LiteralPath $aside) { $aside += "-$([guid]::NewGuid().ToString('N').Substring(0, 4))" }   # a second restore within the same second
            Move-Item -LiteralPath $tgt -Destination $aside
        }
        Move-Item -LiteralPath $staging -Destination $tgt
    } else {
        if (-not (Test-Path -LiteralPath $tgt)) { $null = New-Item -ItemType Directory -Path $tgt }
        if ($existing.Count -gt 0) {
            $aside = Join-Path $tgt ".drn-pre-restore-$stamp"
            if (Test-Path -LiteralPath $aside) { $aside += "-$([guid]::NewGuid().ToString('N').Substring(0, 4))" }
            $null = New-Item -ItemType Directory -Path $aside
            foreach ($e in $existing) { Move-Item -LiteralPath (Join-Path $tgt $e) -Destination (Join-Path $aside $e) }
        }
        foreach ($t in $tops) { Move-Item -LiteralPath (Join-Path $staging $t) -Destination (Join-Path $tgt $t) }
        [IO.Directory]::Delete($staging, $false)   # empty now; fails rather than delete anything left in it
    }

    $final = @(Compare-DrnManifest $manifest $tgt)
    if ($final.Count -gt 0) { throw "restored target does not match the manifest: $($final[0..4] -join '; ')" }
    Write-Output "RESTORE OK: $($manifest.FileCount) files -> $tgt"
    if ($aside) { Write-Output "Previous contents kept at: $aside" }
    exit 0
} catch {
    Write-Output "RESTORE FAILED: $($_.Exception.Message)"
    exit 1
} finally {
    if ($unpacked -and (Test-Path -LiteralPath $unpacked)) { Remove-Item -LiteralPath $unpacked -Recurse -Force }
}
