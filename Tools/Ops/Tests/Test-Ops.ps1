<#
.SYNOPSIS
    Self-test for Tools/Ops. Builds fixture installs and data folders under %TEMP%\drn-ops\selftest-<id> only,
    runs every script against them, and checks the results, including tampering and refusal cases.
    Never reads or writes a real server data folder. Prints PASS/FAIL per check; exit 1 on any failure.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Tests/Test-Ops.ps1
#>
param([switch]$Keep)
$ErrorActionPreference = 'Stop'
$ops = Split-Path $PSScriptRoot
$repo = Split-Path (Split-Path $ops)
. (Join-Path $ops 'DrnOps.Common.ps1')
$schemas = Join-Path $repo 'Docs/Configuration'
$work = Join-Path ([IO.Path]::GetTempPath()) ("drn-ops\selftest-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$null = New-Item -ItemType Directory -Force -Path $work
$script:failed = 0; $script:passed = 0
$utf8 = New-Object Text.UTF8Encoding $false

function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if ($Ok) { $script:passed++; Write-Output "PASS $Name" } else { $script:failed++; Write-Output "FAIL $Name $Detail" }
}
function Put([string]$Root, [string]$Rel, [string]$Text) {
    $p = Join-Path $Root $Rel; $d = Split-Path $p
    if (-not (Test-Path -LiteralPath $d)) { $null = New-Item -ItemType Directory -Force -Path $d }
    [IO.File]::WriteAllText($p, $Text, $utf8)
}
function RevisionSlot([string]$Magic, [string]$Account, [long]$Rev, [string]$Payload) {
    $body = "$Magic`n$Account`n$Rev`n$Payload"
    $sha = [Security.Cryptography.SHA256]::Create()
    $digest = [Convert]::ToBase64String($sha.ComputeHash($utf8.GetBytes($body))); $sha.Dispose()
    return "$digest`n$body"
}
function Run([string]$Script, [hashtable]$Params) {
    $out = & (Join-Path $ops $Script) @Params
    return [pscustomobject]@{ Code = $LASTEXITCODE; Text = (@($out) -join "`n") }
}
function NewData([string]$Root) {
    # Shapes follow the server writers named in DrnOps.Common.ps1; values are fictional.
    Copy-Item (Join-Path $schemas 'needs.example.json') (New-Item -ItemType Directory -Force (Join-Path $Root 'darkrp')).FullName
    Rename-Item (Join-Path $Root 'darkrp/needs.example.json') 'needs.json'
    Copy-Item (Join-Path $schemas 'physics-safety.example.json') (Join-Path $Root 'darkrp/physics-safety.json')
    Put $Root 'darkrp/maps/drn.old-town.json' '{"MaxProps":20}'
    Put $Root 'darkrp/npcs/drn.old-town.json' '{"Posts":[]}'
    $acct = '0000000000000064'
    Put $Root "drn_layouts/$acct/1.layout" (RevisionSlot 'DRN1' $acct 1 '{"bars":[]}')
    Put $Root "drn_layouts/$acct/0.layout" (RevisionSlot 'DRN1' $acct 2 '{"bars":[1]}')
    Put $Root "drn_equipment/$acct/1.equipment" (RevisionSlot 'DRE1' $acct 1 'armor=1')
    Put $Root "drn_item_favorites/$acct/1.favorites" (RevisionSlot 'DRF1' $acct 1 'drn.coffee')
    Put $Root 'drn_profiles/100/0.json' '{"Sequence":0,"Balance":500}'
    Put $Root 'drn_profiles/100/2.json' '{"Sequence":2,"Balance":480}'
    Put $Root 'drn_profiles/200/0.json' '{"Sequence":0,"Balance":500}'
    Put $Root 'drn_transfers/0.json' '{"Version":2,"Index":0,"Pair":{"Receipt":"a","Debit":{"After":{"Account":100,"Sequence":1,"Balance":490}},"Credit":{"After":{"Account":200,"Sequence":1,"Balance":510}}}}'
    Put $Root 'drn_transfers/1.json' '{"Version":3,"Index":1,"Business":{}}'
    Put $Root 'drn_property/titles/0000000000000000001.json' '{"Data":{"Grants":[]}}'
    Put $Root 'drn_property/titles/0000000000000000002.json' '{"Data":{"Grants":[]}}'
    Put $Root 'drn_property/intents/0000000001.json' '{}'
    Put $Root 'drn_stores/gun1/0000000001.json' '{"Seq":1}'
    Put $Root 'drn_stores/gun1/0000000002.json' '{"Seq":2}'
    Put $Root 'drn_vehicles/100/0000000001.json' '{"Seq":1}'
    Put $Root 'drn_business/drn.gunstore.1/1.json' '{"Revision":1}'
    Put $Root 'drn_city_budget/1.json' '{"Revision":1}'
}
function NewInstall([string]$Root) {
    Put $Root 'darkrp_next.sbproj' '{"Title":"DarkRP Next","Type":"game","Ident":"darkrp_next","Metadata":{"TickRate":50,"MaxPlayers":64,"MenuScene":"scenes/drn_startup.scene","StartupScene":"scenes/minimal.scene","SystemScene":"scenes/drn_system.scene"}}'
    foreach ($s in 'drn_startup', 'minimal', 'drn_system') { Put $Root "Assets/scenes/$s.scene" "{""scene"":""$s""}" }
    Put $Root 'Code/Roleplay/Core/Example.cs' '// v1'
    Put $Root 'Localization/en/sandbox.json' '{}'
    Put $Root 'ProjectSettings/Input.config' '{}'
    Put $Root 'Code/obj/ignored.dll' 'build output, never backed up'
}
function TreeText([string]$Root, [string]$Kind = 'Data') {
    $m = New-DrnManifest $Root $Kind ''
    return (Get-DrnJsonText @($m.Files))
}

try {
    # 1. Schema validator: every shipped example passes; broken copies fail.
    $n = 0; $bad = @()
    foreach ($s in Get-ChildItem $schemas -Filter '*.schema.json') {
        $base = $s.Name -replace '\.schema\.json$', ''
        foreach ($j in Get-ChildItem $schemas -Filter "$base.*.json" | Where-Object { $_.Name -notlike '*.schema.json' }) {
            $n++; if ((Test-DrnJsonAgainstSchema $j.FullName $s.FullName).Count) { $bad += $j.Name }
        }
    }
    Check "schema: $n shipped examples validate" ($bad.Count -eq 0 -and $n -gt 50) ($bad -join ', ')
    $tmp = Join-Path $work 'neg.json'
    [IO.File]::WriteAllText($tmp, '{"Enabled":"yes"}', $utf8)
    Check 'schema: wrong type rejected' ((Test-DrnJsonAgainstSchema $tmp (Join-Path $schemas 'physics-safety.schema.json')).Count -gt 0)
    [IO.File]::WriteAllText($tmp, '{"NoSuchSetting":1}', $utf8)
    Check 'schema: unknown property rejected' ((Test-DrnJsonAgainstSchema $tmp (Join-Path $schemas 'settings.schema.json')).Count -gt 0)
    [IO.File]::WriteAllText($tmp, '{"MaxProps": ', $utf8)
    Check 'schema: broken JSON rejected' ((Test-DrnJsonAgainstSchema $tmp (Join-Path $schemas 'settings.schema.json')).Count -gt 0)
    [IO.File]::WriteAllText($tmp, '{"maxprops":20}', $utf8)
    Check 'schema: property names are case-sensitive' ((Test-DrnJsonAgainstSchema $tmp (Join-Path $schemas 'settings.schema.json')).Count -gt 0)

    # 2. Data check: clean fixture, then one mutation at a time.
    $data = Join-Path $work 'server/data'
    NewData $data
    $r = Test-DrnData $data $schemas
    Check 'data: clean fixture has no errors or warnings' ($r.Errors.Count -eq 0 -and $r.Warnings.Count -eq 0) (($r.Errors + $r.Warnings) -join ' | ')
    $mutations = @(
        @{ Name = 'flipped byte in a layout slot'; Rel = 'drn_layouts/0000000000000064/0.layout'; Do = { param($p) $b = [IO.File]::ReadAllBytes($p); $b[$b.Length - 2] = [byte][char]'2'; [IO.File]::WriteAllBytes($p, $b) } },
        @{ Name = 'lone layout slot at revision 2'; Rel = 'drn_layouts/0000000000000064/1.layout'; Do = { param($p) Remove-Item $p } },
        @{ Name = 'transfer gap'; Rel = 'drn_transfers/0.json'; Do = { param($p) Remove-Item $p } },
        @{ Name = 'transfer Index mismatch'; Rel = 'drn_transfers/1.json'; Do = { param($p) [IO.File]::WriteAllText($p, '{"Version":3,"Index":7}') } },
        @{ Name = 'transfer invalid Version'; Rel = 'drn_transfers/1.json'; Do = { param($p) [IO.File]::WriteAllText($p, '{"Version":0,"Index":1}') } },
        @{ Name = 'property title gap'; Rel = 'drn_property/titles/0000000000000000001.json'; Do = { param($p) Remove-Item $p } },
        @{ Name = 'store Seq mismatch'; Rel = 'drn_stores/gun1/0000000002.json'; Do = { param($p) [IO.File]::WriteAllText($p, '{"Seq":3}') } },
        @{ Name = 'config value out of schema'; Rel = 'darkrp/needs.json'; Do = { param($p) [IO.File]::WriteAllText($p, '{"Enabled":42}') } },
        @{ Name = 'map override unknown setting'; Rel = 'darkrp/maps/drn.old-town.json'; Do = { param($p) [IO.File]::WriteAllText($p, '{"MaxPropz":20}') } },
        @{ Name = 'truncated profile row'; Rel = 'drn_profiles/200/0.json'; Do = { param($p) [IO.File]::WriteAllText($p, '{"Sequence":0,') } }
    )
    foreach ($mu in $mutations) {
        $copy = Join-Path $work ('mut-' + [guid]::NewGuid().ToString('N').Substring(0, 6))
        Copy-Item -Recurse $data $copy
        & $mu.Do (Join-Path $copy $mu.Rel)
        $r = Test-DrnData $copy $schemas
        Check "data: detects $($mu.Name)" ($r.Errors.Count -gt 0)
    }
    $copy = Join-Path $work 'mut-version'
    Copy-Item -Recurse $data $copy
    [IO.File]::WriteAllText((Join-Path $copy 'drn_transfers/1.json'), '{"Version":4,"Index":1,"Pair":{}}')
    $r = Test-DrnData $copy $schemas
    Check 'data: transfer Version 4 (fee/time pair) is accepted' ($r.Errors.Count -eq 0 -and $r.Warnings.Count -eq 0) (($r.Errors + $r.Warnings) -join ' | ')
    [IO.File]::WriteAllText((Join-Path $copy 'drn_transfers/1.json'), '{"Version":9,"Index":1}')
    $r = Test-DrnData $copy $schemas
    Check 'data: a newer transfer Version is a warning, not an error' ($r.Errors.Count -eq 0 -and $r.Warnings.Count -eq 1)
    $copy = Join-Path $work 'mut-gap-profile'
    Copy-Item -Recurse $data $copy
    Remove-Item (Join-Path $copy 'drn_transfers/0.json'); Rename-Item (Join-Path $copy 'drn_transfers/1.json') '0.json'
    [IO.File]::WriteAllText((Join-Path $copy 'drn_transfers/0.json'), '{"Version":3,"Index":0}')
    $r = Test-DrnData $copy $schemas
    Check 'data: profile gap with no transfer leg is warned' ($r.Warnings.Count -gt 0)

    # 3. Backup, then restore to an empty target and over an existing one.
    $backups = Join-Path $work 'backups'
    $res = Run 'Backup-DrnData.ps1' @{ Source = $data; OutDir = $backups; Label = 'selftest'; Force = $true; SchemaDir = $schemas }
    Check 'backup: exit 0' ($res.Code -eq 0) $res.Text
    $bk = @(Get-ChildItem $backups -Directory -Filter 'drn-data-*-selftest')[0].FullName
    Check 'backup: manifest matches source' ((@(Compare-DrnManifest (Read-DrnManifest "$bk/manifest.json") $data)).Count -eq 0)
    Check 'backup: integrity.txt written' (Test-Path "$bk/integrity.txt")
    $res = Run 'Backup-DrnData.ps1' @{ Source = $data; OutDir = (Join-Path $data 'inside'); Force = $true }
    Check 'backup: refuses an -OutDir inside the source' ($res.Code -eq 1 -and -not (Test-Path (Join-Path $data 'inside')))

    $fresh = Join-Path $work 'restored/data'
    $res = Run 'Restore-DrnData.ps1' @{ Backup = $bk; Target = $fresh; Force = $true; SchemaDir = $schemas }
    Check 'restore: to a new folder' ($res.Code -eq 0 -and (TreeText $fresh) -ceq (TreeText $data)) $res.Text

    Put $data 'drn_transfers/2.json' '{"Version":2,"Index":2}'   # play continued after the backup
    $res = Run 'Restore-DrnData.ps1' @{ Backup = $bk; Target = $data; Force = $true; SchemaDir = $schemas }
    Check 'restore: refuses a non-empty target without -Replace' ($res.Code -eq 1 -and (Test-Path (Join-Path $data 'drn_transfers/2.json')))
    $res = Run 'Restore-DrnData.ps1' @{ Backup = $bk; Target = $data; Replace = $true; Force = $true; SchemaDir = $schemas }
    $aside = @(Get-ChildItem (Split-Path $data) -Directory -Filter 'data.pre-restore-*')
    Check 'restore: -Replace puts the backup in place' ($res.Code -eq 0 -and -not (Test-Path (Join-Path $data 'drn_transfers/2.json'))) $res.Text
    Check 'restore: previous contents kept aside, nothing deleted' ($aside.Count -eq 1 -and (Test-Path (Join-Path $aside[0].FullName 'drn_transfers/2.json')))

    # Tampered backups are refused before anything is touched.
    $tampered = Join-Path $work 'tampered'
    Copy-Item -Recurse $bk $tampered
    Add-Content -LiteralPath (Join-Path $tampered 'files/drn_profiles/100/0.json') ' '
    $before = TreeText $data
    $res = Run 'Restore-DrnData.ps1' @{ Backup = $tampered; Target = $data; Replace = $true; Force = $true }
    Check 'restore: refuses a backup that does not match its manifest' ($res.Code -eq 1 -and (TreeText $data) -ceq $before) $res.Text
    $damaged = Join-Path $work 'damaged'
    Copy-Item -Recurse $data (Join-Path $work 'damaged-src')
    Remove-Item (Join-Path $work 'damaged-src/drn_transfers/0.json')
    $res = Run 'Backup-DrnData.ps1' @{ Source = (Join-Path $work 'damaged-src'); OutDir = $damaged; Force = $true; SchemaDir = $schemas }
    Check 'backup: damaged data is still backed up, exit 2' ($res.Code -eq 2) $res.Text
    $dbk = @(Get-ChildItem $damaged -Directory)[0].FullName
    $res = Run 'Restore-DrnData.ps1' @{ Backup = $dbk; Target = (Join-Path $work 'damaged-target'); Force = $true; SchemaDir = $schemas }
    Check 'restore: refuses damaged data without -AcceptDamaged' ($res.Code -eq 1 -and -not (Test-Path (Join-Path $work 'damaged-target')))
    $res = Run 'Restore-DrnData.ps1' @{ Backup = $dbk; Target = (Join-Path $work 'damaged-target'); Force = $true; AcceptDamaged = $true; SchemaDir = $schemas }
    Check 'restore: -AcceptDamaged restores it as is' ($res.Code -eq 0)

    # Zip round trip.
    $res = Run 'Backup-DrnData.ps1' @{ Source = $data; OutDir = (Join-Path $work 'zips'); Zip = $true; Force = $true; SchemaDir = $schemas }
    $zip = @(Get-ChildItem (Join-Path $work 'zips') -Filter '*.zip')[0].FullName
    $res = Run 'Restore-DrnData.ps1' @{ Backup = $zip; Target = (Join-Path $work 'from-zip'); Force = $true; SchemaDir = $schemas }
    Check 'restore: from a zip' ($res.Code -eq 0 -and (TreeText (Join-Path $work 'from-zip')) -ceq (TreeText $data)) $res.Text

    # Live backups (D-73): a quiet folder is consistent on the first pass; a folder that never goes quiet fails.
    $res = Run 'Backup-DrnData.ps1' @{ Source = $data; OutDir = (Join-Path $work 'live'); Label = 'quiet'; Live = $true; MinQuietMs = 200; SchemaDir = $schemas }
    $lb = @(Get-ChildItem (Join-Path $work 'live') -Directory -Filter '*-quiet')[0].FullName
    Check 'live backup: quiet data is consistent on pass 1' ($res.Code -eq 0 -and $res.Text -match 'consistent on pass 1') $res.Text
    Check 'live backup: copy matches its manifest and the source' ((@(Compare-DrnManifest (Read-DrnManifest "$lb/manifest.json") "$lb/files")).Count -eq 0 -and (TreeText "$lb/files") -ceq (TreeText $data))
    $busy = Join-Path $work 'busy-src'
    NewData $busy
    $writerJob = Start-Job -ArgumentList $busy -ScriptBlock { param($d) for ($n = 100; $n -lt 400; $n++) { [IO.File]::WriteAllText((Join-Path $d "drn_transfers/x$n.tmp"), "$n"); Start-Sleep -Milliseconds 50 } }
    for ($w = 0; $w -lt 100 -and -not (Test-Path (Join-Path $busy 'drn_transfers/x101.tmp')); $w++) { Start-Sleep -Milliseconds 100 }   # the job is writing
    $res = Run 'Backup-DrnData.ps1' @{ Source = $busy; OutDir = (Join-Path $work 'live'); Label = 'busy'; Live = $true; MinQuietMs = 300; LiveAttempts = 3; SchemaDir = $schemas }
    Stop-Job $writerJob; Remove-Job $writerJob -Force
    Check 'live backup: a folder that never goes quiet fails, kept only as .incomplete' ($res.Code -eq 1 -and @(Get-ChildItem (Join-Path $work 'live') -Directory -Filter '*-busy.incomplete').Count -eq 1) $res.Text
    $res = Run 'Backup-DrnData.ps1' @{ Source = $data; OutDir = (Join-Path $work 'live'); Kind = 'Install'; Live = $true }
    Check 'live backup: refused for -Kind Install' ($res.Code -eq 1)

    # The server's writer claim (H1-08) and its own pre-upgrade backups (H1-09) are not data: skipped, and a heartbeat on
    # the claim never keeps a live backup from finishing.
    $beat = Join-Path $work 'beat-src'
    NewData $beat
    Put $beat 'drn_backups/pre-upgrade-f0-f1-20261219-000000/files/x.json' '{}'
    Put $beat 'drn_format.json' '{"Format":1,"WrittenUtc":"2026-12-19T00:00:00Z"}'
    $beatJob = Start-Job -ArgumentList $beat -ScriptBlock { param($d) for ($n = 0; $n -lt 300; $n++) { [IO.File]::WriteAllText((Join-Path $d 'drn_writer.lock'), "0123456789abcdef0123456789abcdef|$n"); Start-Sleep -Milliseconds 100 } }
    for ($w = 0; $w -lt 100 -and -not (Test-Path (Join-Path $beat 'drn_writer.lock')); $w++) { Start-Sleep -Milliseconds 100 }
    $res = Run 'Backup-DrnData.ps1' @{ Source = $beat; OutDir = (Join-Path $work 'live'); Label = 'beat'; Live = $true; MinQuietMs = 500; LiveAttempts = 3; SchemaDir = $schemas }
    Stop-Job $beatJob; Remove-Job $beatJob -Force
    $bb = @(Get-ChildItem (Join-Path $work 'live') -Directory -Filter '*-beat')
    $beatFiles = if ($bb.Count) { @(Get-ChildItem "$($bb[0].FullName)/files" -Recurse -File | ForEach-Object { Get-DrnRelative "$($bb[0].FullName)/files" $_.FullName }) } else { @() }
    Check 'live backup: finishes while the writer claim beats every 100 ms' ($res.Code -eq 0 -and $bb.Count -eq 1) $res.Text
    Check 'backup skips drn_writer.lock and drn_backups/, keeps drn_format.json' ($beatFiles -notcontains 'drn_writer.lock' -and -not @($beatFiles | Where-Object { $_ -like 'drn_backups/*' }).Count -and $beatFiles -contains 'drn_format.json') ($beatFiles -join ', ')

    # 4. Install check.
    $install = Join-Path $work 'server/install'
    NewInstall $install
    $res = Run 'Test-DrnInstall.ps1' @{ InstallRoot = $install; DataRoot = $data; SchemaDir = $schemas }
    Check 'install check: fixture passes' ($res.Code -eq 0) $res.Text
    $res = Run 'Test-DrnInstall.ps1' @{ InstallRoot = $repo; SchemaDir = $schemas }
    Check 'install check: this repository passes' ($res.Code -eq 0) $res.Text
    $broken = Join-Path $work 'broken-install'
    Copy-Item -Recurse $install $broken
    Remove-Item (Join-Path $broken 'Assets/scenes/drn_system.scene')
    $res = Run 'Test-DrnInstall.ps1' @{ InstallRoot = $broken }
    Check 'install check: missing system scene fails' ($res.Code -eq 1)
    $res = Run 'Test-DrnInstall.ps1' @{ DataRoot = (Join-Path $work 'damaged-src'); SchemaDir = $schemas }
    Check 'install check: damaged data fails' ($res.Code -eq 1)

    # 5. Rollback point before an "update", a bad update, then rollback.
    $points = Join-Path $work 'rollback'
    $res = Run 'New-DrnRollbackPoint.ps1' @{ InstallRoot = $install; DataRoot = $data; OutDir = $points; Label = 'before-update'; Force = $true }
    Check 'rollback point: created' ($res.Code -eq 0) $res.Text
    $point = @(Get-ChildItem $points -Directory)[0].FullName
    $installManifest = Read-DrnManifest (Join-Path $point ((Get-Content (Join-Path $point 'point.json') -Raw | ConvertFrom-Json).InstallBackup + '/manifest.json'))
    Check 'rollback point: install backup skips obj/' (@($installManifest.Files | Where-Object { $_.Path -like 'Code/obj/*' }).Count -eq 0)
    $res = Run 'Test-DrnInstall.ps1' @{ InstallRoot = $install; Manifest = (Join-Path $point ((Get-Content (Join-Path $point 'point.json') -Raw | ConvertFrom-Json).InstallBackup + '/manifest.json')) }
    Check 'install check: matches the release manifest' ($res.Code -eq 0) $res.Text
    $installBefore = TreeText $install 'Install'; $dataBefore = TreeText $data
    Put $install 'Code/Roleplay/Core/Example.cs' '// v2 (bad update)'
    Put $install 'Code/Roleplay/Core/NewInV2.cs' '// v2'
    Put $data 'drn_transfers/2.json' '{"Version":4,"Index":2}'
    $res = Run 'Test-DrnInstall.ps1' @{ InstallRoot = $install; Manifest = (Join-Path $point ((Get-Content (Join-Path $point 'point.json') -Raw | ConvertFrom-Json).InstallBackup + '/manifest.json')) }
    Check 'install check: changed release detected against the manifest' ($res.Code -eq 1)
    $res = Run 'Invoke-DrnRollback.ps1' @{ Point = $point; InstallRoot = $install; DataRoot = $data; Force = $true }
    Check 'rollback: exit 0' ($res.Code -eq 0) $res.Text
    Check 'rollback: install back to the point' ((TreeText $install 'Install') -ceq $installBefore)
    Check 'rollback: data back to the point' ((TreeText $data) -ceq $dataBefore)
    $asideInstall = @(Get-ChildItem $install -Directory -Force -Filter '.drn-pre-restore-*')
    Check 'rollback: obj/ build output moved aside with Code, not deleted' ($asideInstall.Count -eq 1 -and (Test-Path (Join-Path $asideInstall[0].FullName 'Code/obj/ignored.dll')))
    Check 'rollback: bad update kept aside' ($asideInstall.Count -eq 1 -and (Test-Path (Join-Path $asideInstall[0].FullName 'Code/Roleplay/Core/NewInV2.cs')))
    $res = Run 'Invoke-DrnRollback.ps1' @{ Point = $point; DataRoot = $data; DataOnly = $true; Force = $true }
    Check 'rollback: -DataOnly runs alone' ($res.Code -eq 0) $res.Text

    # Install-only past a save-format change (H1-09): the point's install has no guard, so it reads up to format 1.
    $installNow = TreeText $install 'Install'
    Put $data 'drn_format.json' '{"Format":2,"WrittenUtc":"2026-12-19T00:00:00Z"}'
    $res = Run 'Invoke-DrnRollback.ps1' @{ Point = $point; InstallRoot = $install; DataRoot = $data; InstallOnly = $true; Force = $true }
    Check 'rollback: -InstallOnly refused when the data is a newer save format, nothing changed' ($res.Code -eq 1 -and $res.Text -match 'save format 2' -and (TreeText $install 'Install') -ceq $installNow) $res.Text
    Put $data 'drn_format.json' '{"Format":1,"WrittenUtc":"2026-12-19T00:00:00Z"}'
    $res = Run 'Invoke-DrnRollback.ps1' @{ Point = $point; InstallRoot = $install; DataRoot = $data; InstallOnly = $true; Force = $true }
    Check 'rollback: -InstallOnly allowed when the old build reads the data format' ($res.Code -eq 0 -and $res.Text -match 'install-only is safe') $res.Text
} finally {
    Write-Output ("{0} passed, {1} failed. Work folder: {2}" -f $script:passed, $script:failed, $work)
    if (-not $Keep -and $script:failed -eq 0) { Remove-Item -LiteralPath $work -Recurse -Force }
}
if ($script:failed -gt 0) { exit 1 }
exit 0
