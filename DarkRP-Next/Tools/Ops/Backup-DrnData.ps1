<#
.SYNOPSIS
    Back up a DarkRP Next server data folder (or install) into a new, verified, self-describing folder.

.DESCRIPTION
    -Kind Data (default): copies every file under -Source, the server's FileSystem.Data folder for this game
    (operator configuration in darkrp/ plus every drn_* history), as one consistent set.
    -Kind Install: copies the game's .sbproj, Code, Assets, Localization and ProjectSettings (no obj/bin/.git).

    The source is only read. The backup goes into a new folder under -OutDir:
        drn-<kind>-<yyyyMMdd-HHmmss>[-<label>]/files/...     the copy
        drn-<kind>-.../manifest.json                          size and SHA-256 of every file
        drn-<kind>-.../integrity.txt                          offline data check of the copy (Data kind)
    The source is hashed before and after the copy. If anything changed in between (a server still writing),
    the folder is renamed *.incomplete and the script fails: stop the server and run it again.

    -Live (Data only) backs up while the server runs, with no pause command. The server recovers from a crash at
    any instant (Docs/Team/evidence/ops/crash-cuts-*.md), so the data folder as it was at one instant is a valid
    backup; a plain copy of a running server can mix instants. -Live copies the folder, then repeats
    short passes: list every file (size and write time), copy what is new or changed since the last pass, wait
    until the pass has lasted at least -MinQuietMs, list again. The first pass in which nothing changed is a
    snapshot of one instant. On a busy server that can take several passes; after -LiveAttempts it fails and keeps
    nothing usable (renamed *.incomplete). The copy is checked like any backup (manifest, data check).

    Exit codes: 0 backup complete and data checks clean; 2 backup complete but the data check found errors
    (the copy is still a faithful backup of damaged data); 1 failed, no usable backup.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Backup-DrnData.ps1 -Source "D:/sbox-server/data/local/darkrp_next" -OutDir "E:/drn-backups"
#>
param(
    [string]$Source,
    [string]$OutDir,
    [ValidateSet('Data', 'Install')][string]$Kind = 'Data',
    [string]$Label,
    [string]$SchemaDir,
    [switch]$Zip,
    # Back up while the server runs (Data only); see the description.
    [switch]$Live,
    [ValidateRange(100, 60000)][int]$MinQuietMs = 1000,
    [ValidateRange(1, 10000)][int]$LiveAttempts = 200,
    # Run even while an s&box server or editor process is running. The before/after hash still catches writes.
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')

if (-not $Source -or -not $OutDir) { Write-Output 'BACKUP FAILED: -Source <folder> and -OutDir <folder> are required.'; exit 1 }
if ($Label -and $Label -notmatch '^[A-Za-z0-9._-]{1,40}$') { Write-Output 'BACKUP FAILED: -Label may use letters, digits, dot, dash and underscore (40 max).'; exit 1 }
$src = Get-DrnFullPath $Source
$out = Get-DrnFullPath $OutDir
if (-not (Test-Path -LiteralPath $src -PathType Container)) { Write-Output "BACKUP FAILED: source folder not found: $src"; exit 1 }
if ((Test-DrnInside $out $src) -or (Test-DrnInside $src $out)) { Write-Output 'BACKUP FAILED: -OutDir must be outside -Source (and not contain it).'; exit 1 }
if (-not $SchemaDir) { $SchemaDir = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'Docs/Configuration' }
if (-not (Test-Path -LiteralPath $SchemaDir)) { $SchemaDir = $null }

if ($Live -and $Kind -ne 'Data') { Write-Output 'BACKUP FAILED: -Live is for -Kind Data only; back up the install with the server stopped or from the release files.'; exit 1 }
$running = Get-DrnRunningServers
if ($Live) {
    if ($running.Count -gt 0) { Write-Output "Live backup while running: $($running -join ', ')." }
} elseif ($Kind -eq 'Data' -and $running.Count -gt 0) {
    if (-not $Force) {
        Write-Output "BACKUP FAILED: stop the server first. Running: $($running -join ', ')."
        Write-Output 'A running server can write between files and leave a backup with one side of a payment. Use -Live to back up a running server, or -Force only if those processes do not use this data folder.'
        exit 1
    }
    Write-Output "WARNING running: $($running -join ', ') (-Force). Writes during the copy will be detected."
}

$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$name = "drn-$($Kind.ToLowerInvariant())-$stamp"
if ($Label) { $name += "-$Label" }
$folder = Join-Path $out $name
if (Test-Path -LiteralPath $folder) { Write-Output "BACKUP FAILED: $folder already exists."; exit 1 }
$null = New-Item -ItemType Directory -Force -Path $out

try {
  if ($Live) {
    $null = New-Item -ItemType Directory -Path $folder
    $filesDir = Join-Path $folder 'files'
    $null = New-Item -ItemType Directory -Path $filesDir
    $copied = New-Object 'Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    $consistent = $false; $pass = 0; $quietMs = 0; $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $consistent -and $pass -lt $LiveAttempts) {
        $pass++
        $window = [Diagnostics.Stopwatch]::StartNew()
        $first = Get-DrnFileStates $src
        $failedCopy = $false
        foreach ($kv in $first.GetEnumerator()) {
            $had = $null
            if ($copied.TryGetValue($kv.Key, [ref]$had) -and $had -ceq $kv.Value) { continue }
            try { Copy-DrnFileShared (Join-Path $src $kv.Key) (Join-Path $filesDir $kv.Key); $copied[$kv.Key] = $kv.Value }
            catch { $failedCopy = $true; $null = $copied.Remove($kv.Key) }   # deleted or locked mid-pass: next pass
        }
        foreach ($rel in @($copied.Keys)) {
            # A file the server removed: drop it from our own copy (never from the source).
            if (-not $first.ContainsKey($rel)) { Remove-Item -LiteralPath (Join-Path $filesDir $rel) -Force; $null = $copied.Remove($rel) }
        }
        $wait = $MinQuietMs - [int]$window.ElapsedMilliseconds
        if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
        $second = Get-DrnFileStates $src
        if (-not $failedCopy -and (Test-DrnSameStates $first $second)) { $consistent = $true; $quietMs = [int]$window.ElapsedMilliseconds }
    }
    if (-not $consistent) {
        Rename-Item -LiteralPath $folder -NewName "$name.incomplete"
        Write-Output "BACKUP FAILED: the server kept writing; no quiet window of $MinQuietMs ms in $pass passes ($([Math]::Round($clock.Elapsed.TotalSeconds, 1)) s). Try again at a quieter time. Keep -MinQuietMs at least as long as writing one file."
        exit 1
    }
    $before = New-DrnManifest $filesDir $Kind $Label
    $before.Source = $src
    $before['Live'] = [ordered]@{ Passes = $pass; QuietWindowMs = $quietMs; MinQuietMs = $MinQuietMs; Seconds = [Math]::Round($clock.Elapsed.TotalSeconds, 1) }
    Write-Output "Live snapshot: consistent on pass $pass (quiet window $quietMs ms, $([Math]::Round($clock.Elapsed.TotalSeconds, 1)) s)."
  } else {
    $before = New-DrnManifest $src $Kind $Label
    $null = New-Item -ItemType Directory -Path $folder
    Copy-DrnTree $src (Join-Path $folder 'files') @($before.Files | ForEach-Object { $_.Path })
    $after = New-DrnManifest $src $Kind $Label
    $drift = @(Compare-DrnManifest $before $src)
    if ((Get-DrnJsonText @($before.Files)) -cne (Get-DrnJsonText @($after.Files)) -or $drift.Count -gt 0) {
        Rename-Item -LiteralPath $folder -NewName "$name.incomplete"
        Write-Output "BACKUP FAILED: the source changed during the copy ($($drift.Count) differences). Stop the server and run again, or use -Live. Partial copy kept at $folder.incomplete"
        exit 1
    }
  }
    $copyProblems = @(Compare-DrnManifest $before (Join-Path $folder 'files'))
    if ($copyProblems.Count -gt 0) {
        Rename-Item -LiteralPath $folder -NewName "$name.incomplete"
        Write-Output "BACKUP FAILED: the copy does not match the source: $($copyProblems[0..4] -join '; ')"
        exit 1
    }
    Write-DrnManifest $before (Join-Path $folder 'manifest.json')

    $code = 0
    if ($Kind -eq 'Data') {
        $report = Test-DrnData (Join-Path $folder 'files') $SchemaDir
        $lines = @(Write-DrnReport $report "Data check of backup $name")
        [IO.File]::WriteAllLines((Join-Path $folder 'integrity.txt'), [string[]]$lines, (New-Object Text.UTF8Encoding $false))
        if ($report.Errors.Count -gt 0) { $code = 2 }
        Write-Output ("Data check: {0} errors, {1} warnings (integrity.txt)" -f $report.Errors.Count, $report.Warnings.Count)
        foreach ($e in @($report.Errors)[0..([Math]::Min(9, $report.Errors.Count - 1))]) { if ($e) { Write-Output "  ERROR $e" } }
    }
    if ($Zip) {
        Compress-Archive -Path (Join-Path $folder '*') -DestinationPath "$folder.zip"
        Write-Output "Zipped: $folder.zip"
    }
    Write-Output ("BACKUP OK: {0} files, {1:N0} bytes -> {2}" -f $before.FileCount, $before.Bytes, $folder)
    exit $code
} catch {
    Write-Output "BACKUP FAILED: $($_.Exception.Message)"
    if (Test-Path -LiteralPath $folder) { Rename-Item -LiteralPath $folder -NewName "$name.incomplete" -ErrorAction SilentlyContinue }
    exit 1
}
