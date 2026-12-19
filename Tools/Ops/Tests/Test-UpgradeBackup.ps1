<#
.SYNOPSIS
    H1-09 check: the server's startup step backs up older-format data once, before migrating, and the backup restores.

.DESCRIPTION
    Builds Tools/Ops/Upgrade (DataFormatGuard: the prototype in that folder, or -Guard <file> for the production copy)
    into %TEMP%/drn-ops and runs it, as the dedicated host's first startup step, on scratch copies only:
      1. fresh empty folder         -> starts, stamps the current format, no backup
      2. pre-stamp data (format 0)  -> one backup in drn_backups/, then stamped; every original file unchanged;
                                       Restore-DrnData verifies the backup and restores it into a new folder that
                                       matches the original byte for byte
      3. the same folder again      -> starts, no second backup
      4. data stamped newer         -> refuses to start, no backup, stamp unchanged
      5. damaged stamp              -> refuses to start
      6. backup cannot be written   -> refuses to start, stamp not written (nothing migrates without a way back)
      7. Backup-DrnData of the upgraded folder skips drn_backups/
    -Data takes a harness data folder (Tools/Ops/Load/Run-DrnLoad.ps1) as the pre-stamp data; without it a small
    fixture is used. -Record writes Docs/Team/evidence/ops/upgrade-backup-<utc>.md.
#>
param([string]$Data, [string]$Guard, [switch]$Record)
$ErrorActionPreference = 'Stop'
$ops = Split-Path $PSScriptRoot
$repo = Split-Path (Split-Path $ops)
. (Join-Path $ops 'DrnOps.Common.ps1')
foreach ($pair in @{ MSBUILDDISABLENODEREUSE = '1'; UseSharedCompilation = 'false'; DOTNET_CLI_USE_MSBUILD_SERVER = '0' }.GetEnumerator()) {
    [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process')
}
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$env:DOTNET_ROOT = Split-Path $dotnet
$work = Join-Path $env:TEMP "drn-ops\upgrade-test-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))"
$null = New-Item -ItemType Directory -Force $work
$build = Join-Path $env:TEMP 'drn-ops\upgrade-guard'
$props = @()
if ($Guard) { $props += "-p:Guard=$((Resolve-Path $Guard).Path)" }
$log = & $dotnet build (Join-Path $ops 'Upgrade\Upgrade.Guard.csproj') -c Release --artifacts-path $build -v q -nologo @props 2>&1
if ($LASTEXITCODE -ne 0) { $log | Select-Object -Last 20; throw 'guard build failed' }
$dll = (Get-ChildItem $build -Recurse -Filter Upgrade.Guard.dll | Where-Object FullName -match '\\bin\\' | Select-Object -First 1).FullName

$results = New-Object Collections.Generic.List[object]
function Add-Check([string]$Name, [bool]$Ok, [string]$Detail) {
    $results.Add([pscustomobject]@{ Check = $Name; Ok = $Ok; Detail = $Detail })
    Write-Host ("{0} {1}: {2}" -f ($(if ($Ok) { 'PASS' } else { 'FAIL' })), $Name, $Detail)
}
function Invoke-Guard([string]$Folder) {
    $text = & $dotnet $dll --data $Folder 2>&1 | Out-String
    return [pscustomobject]@{ Exit = $LASTEXITCODE; Text = $text.Trim() }
}
function Get-Hashes([string]$Root) {
    $map = @{}
    foreach ($rel in @(Get-DrnTreeFiles $Root 'Data')) { $map[$rel] = Get-DrnSha256 (Join-Path $Root $rel) }
    return $map
}
function Get-Backups([string]$Root) {
    $dir = Join-Path $Root 'drn_backups'
    if (-not (Test-Path $dir)) { return @() }
    return @(Get-ChildItem $dir -Directory)
}

# Pre-stamp source data.
$source = Join-Path $work 'source'
if ($Data) {
    Copy-DrnTree (Resolve-Path $Data).Path $source @(Get-DrnTreeFiles (Resolve-Path $Data).Path 'Data')
} else {
    foreach ($row in @(@('darkrp/settings.json', '{"Version":1}'), @('drn_profiles/76561190000000001/0.json', '{"Version":1}'), @('drn_transfers/0.json', '{"Version":1}'))) {
        $p = Join-Path $source $row[0]; $null = New-Item -ItemType Directory -Force (Split-Path $p); [IO.File]::WriteAllText($p, $row[1])
    }
}
$sourceFiles = @(Get-DrnTreeFiles $source 'Data').Count
$sourceBytes = (Get-ChildItem $source -Recurse -File | Measure-Object Length -Sum).Sum

# 1. Fresh.
$fresh = Join-Path $work 'fresh'; $null = New-Item -ItemType Directory $fresh
$r = Invoke-Guard $fresh
Add-Check 'fresh folder' ($r.Exit -eq 0 -and (Test-Path (Join-Path $fresh 'drn_format.json')) -and (Get-Backups $fresh).Count -eq 0) ($r.Text -split "`n")[-1]

# 2. Upgrade from format 0.
$up = Join-Path $work 'upgrade'
Copy-DrnTree $source $up @(Get-DrnTreeFiles $source 'Data')
$before = Get-Hashes $up
# A server's writer claim (H1-08) beating during the backup must neither be copied nor fail the source re-check.
$beatJob = Start-Job -ArgumentList $up -ScriptBlock { param($d) for ($n = 0; $n -lt 600; $n++) { [IO.File]::WriteAllText((Join-Path $d 'drn_writer.lock'), "0123456789abcdef0123456789abcdef|$n"); Start-Sleep -Milliseconds 100 } }
for ($w = 0; $w -lt 100 -and -not (Test-Path (Join-Path $up 'drn_writer.lock')); $w++) { Start-Sleep -Milliseconds 100 }
$r = Invoke-Guard $up
Stop-Job $beatJob; Remove-Job $beatJob -Force
$backups = @(Get-Backups $up)
if ($backups.Count -eq 1) {
    $inBackup = Test-Path (Join-Path $backups[0].FullName 'files\drn_writer.lock')
    Add-Check 'writer claim beating: skipped, backup not disturbed' (-not $inBackup -and $r.Exit -eq 0) "claim rewritten every 100 ms during the backup; in backup: $inBackup"
}
Add-Check 'pre-stamp data: started, one backup' ($r.Exit -eq 0 -and $backups.Count -eq 1) ($r.Text -split "`n" | Where-Object { $_ -match '^INFO' } | Select-Object -First 1)
$after = Get-Hashes $up
$changed = @($before.Keys | Where-Object { $after[$_] -ne $before[$_] })
$added = @($after.Keys | Where-Object { -not $before.ContainsKey($_) })
Add-Check 'original files unchanged' ($changed.Count -eq 0 -and ($added -join ',') -eq 'drn_format.json') "changed $($changed.Count); added: $($added -join ', ')"
$millis = [regex]::Match($r.Text, '(\d+) ms\)').Groups[1].Value
if ($backups.Count -eq 1) {
    $restored = Join-Path $work 'restored'
    # The three-file fixture is not real save data, so its data check reports errors; harness data must pass it.
    $accept = @()
    if (-not $Data) { $accept += '-AcceptDamaged' }
    $rt = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ops 'Restore-DrnData.ps1') -Backup $backups[0].FullName -Target $restored -Force @accept 2>&1 | Out-String
    $restoreOk = $LASTEXITCODE -eq 0
    $same = $false
    if ($restoreOk) {
        $rh = Get-Hashes $restored
        $same = ($rh.Count -eq $before.Count) -and -not @($before.Keys | Where-Object { $rh[$_] -ne $before[$_] }).Count
    }
    Add-Check 'Restore-DrnData verifies and restores the backup' $restoreOk (($rt.Trim() -split "`n") | Where-Object { $_ -match 'verified|RESTORE|Data check' } | ForEach-Object { $_.Trim() }) -join ' / '
    Add-Check 'restored folder equals the pre-upgrade data' $same "$($before.Count) files compared by SHA-256"
}

# 3. Second start.
$r = Invoke-Guard $up
Add-Check 'second start: no new backup' ($r.Exit -eq 0 -and (Get-Backups $up).Count -eq 1) ($r.Text -split "`n")[-1]

# 3b. Data stamped one format behind the code (the usual upgrade once stamps exist; Server bumped to 2 in 590b6623).
$codeFormat = [int]([regex]::Match($r.Text, 'code format (\d+)').Groups[1].Value)
if ($codeFormat -ge 2) {
    $prev = Join-Path $work 'stamped-previous'
    Copy-DrnTree $source $prev @(Get-DrnTreeFiles $source 'Data')
    [IO.File]::WriteAllText((Join-Path $prev 'drn_format.json'), ('{"Format":' + ($codeFormat - 1) + ',"WrittenUtc":"2026-12-19T00:00:00Z"}'))
    $r = Invoke-Guard $prev
    $pb = @(Get-Backups $prev)
    $stampInBackup = if ($pb.Count -eq 1) { Get-Content (Join-Path $pb[0].FullName 'files\drn_format.json') -Raw } else { '' }
    Add-Check "stamped format $($codeFormat - 1): one backup f$($codeFormat - 1)-f$codeFormat, holding the old stamp" ($r.Exit -eq 0 -and $pb.Count -eq 1 -and $pb[0].Name -like "pre-upgrade-f$($codeFormat - 1)-f$codeFormat-*" -and $stampInBackup -match ('"Format":' + ($codeFormat - 1))) ($r.Text -split "`n" | Where-Object { $_ -match '^INFO' } | Select-Object -First 1)
}

# 4. Newer data.
$newer = Join-Path $work 'newer'
Copy-DrnTree $source $newer @(Get-DrnTreeFiles $source 'Data')
[IO.File]::WriteAllText((Join-Path $newer 'drn_format.json'), '{"Format":99,"WrittenUtc":"2027-01-01T00:00:00Z"}')
$r = Invoke-Guard $newer
Add-Check 'newer data: refused, no backup' ($r.Exit -eq 3 -and (Get-Backups $newer).Count -eq 0 -and (Get-Content (Join-Path $newer 'drn_format.json') -Raw) -match '"Format":99') (($r.Text -split "`n") | Where-Object { $_ -match '^ERROR' } | Select-Object -First 1)

# 5. Damaged stamp.
$bad = Join-Path $work 'badstamp'
Copy-DrnTree $source $bad @(Get-DrnTreeFiles $source 'Data')
[IO.File]::WriteAllText((Join-Path $bad 'drn_format.json'), '{"Format":')
$r = Invoke-Guard $bad
Add-Check 'damaged stamp: refused' ($r.Exit -eq 3 -and (Get-Backups $bad).Count -eq 0) (($r.Text -split "`n") | Where-Object { $_ -match '^ERROR' } | Select-Object -First 1)

# 6. Backup cannot be written: drn_backups exists as a file, so no folder can be made under it.
$fail = Join-Path $work 'nowrite'
Copy-DrnTree $source $fail @(Get-DrnTreeFiles $source 'Data')
[IO.File]::WriteAllText((Join-Path $fail 'drn_backups'), 'blocks the backup folder')
$r = Invoke-Guard $fail
Add-Check 'backup fails: refused, not stamped' ($r.Exit -eq 3 -and -not (Test-Path (Join-Path $fail 'drn_format.json'))) (($r.Text -split "`n") | Where-Object { $_ -match '^ERROR' } | Select-Object -First 1)

# 7. Ops backups skip drn_backups/.
$outDir = Join-Path $work 'ops-backups'
$bt = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $ops 'Backup-DrnData.ps1') -Source $up -OutDir $outDir -Force 2>&1 | Out-String
$made = @(Get-ChildItem $outDir -Directory -ErrorAction SilentlyContinue | Select-Object -First 1)
$skipped = $made.Count -eq 1 -and -not (Test-Path (Join-Path $made[0].FullName 'files\drn_backups'))
Add-Check 'Backup-DrnData skips drn_backups/' ($LASTEXITCODE -ne 1 -and $skipped) (($bt.Trim() -split "`n") | Select-Object -Last 1)

$passed = @($results | Where-Object Ok).Count
$summary = "$passed of $($results.Count) checks pass ($sourceFiles source files, $([Math]::Round($sourceBytes / 1KB)) KB; backup took $millis ms)"
Write-Host $summary
if ($Record) {
    $sha = (& git -C $repo rev-parse --short HEAD).Trim()
    $stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
    $guardName = if ($Guard) { (Resolve-Path $Guard).Path.Replace($repo, '').TrimStart('\') } else { 'Tools/Ops/Upgrade/DataFormatGuard.Server.cs (prototype)' }
    $md = @(
        '# Pre-upgrade backup (H1-09)', '',
        "$([DateTime]::UtcNow.ToString('yyyy-MM-dd')), repository at $sha, guard: ``$($guardName.Replace('\', '/'))``. Source data: $(if ($Data) { "a harness data folder ($sourceFiles files)" } else { 'a three-file fixture' }). Scratch copies under %TEMP% only. Made by ``Tools/Ops/Tests/Test-UpgradeBackup.ps1``.", '',
        "Result: **$summary.**", '',
        '| Check | Result | Detail |', '|---|---|---|'
    ) + @($results | ForEach-Object { "| $($_.Check) | $(if ($_.Ok) { 'PASS' } else { 'FAIL' }) | $(([string]$_.Detail).Replace('|', '/').Replace($env:TEMP, '%TEMP%')) |" }) + @('',
        'Limits: the guard runs through the harness''s FileSystem.Data stand-in on local disk, not the engine; the hook that calls it at host startup is Server''s and is not exercised here.')
    $out = Join-Path $repo "Docs/Team/evidence/ops/upgrade-backup-$stamp.md"
    [IO.File]::WriteAllLines($out, [string[]]$md, (New-Object Text.UTF8Encoding $false))
    Write-Host "recorded $out"
}
if ($passed -ne $results.Count) { exit 1 }
