<#
.SYNOPSIS
  Refuses a release until acceptance is complete (U1-09). Changes nothing and publishes nothing.

.DESCRIPTION
  A release is allowed only when Tools/Acceptance.mjs accepts every case of the report for this build and the release ID
  is public. All the case rules (required evidence files, mode, time, observation, stale build) are that script's; none
  are repeated here. It needs Node: DRN_NODE names a node.exe, else the one on PATH. Without it the release is blocked.
  This does not judge the evidence: a person still reviews it. Exit 0 = nothing blocks; 1 = blocked, with every reason.

.PARAMETER Report
  The filled-in acceptance report. Without it every case counts as pending.

.PARAMETER Digest
  The build's input digest, as printed by Tools/Check.ps1 -Full ("Verified offline input digest ...").

.PARAMETER ReleaseId
  org.ident the release would ship as. Default: the Org and Ident of darkrp_next.sbproj.

.PARAMETER Record
  Writes the blockers, and the open rows of Docs/Team/Status.md, to Docs/Team/evidence/platform/release-gate.md.

.PARAMETER SelfTest
  Runs the gate on throwaway reports: a complete one must pass, and each single fault must block.
#>
param([string]$Report, [string]$Digest, [string]$ReleaseId, [switch]$SelfTest, [switch]$Record)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
. (Join-Path (Split-Path $PSScriptRoot) 'DataRoot.ps1')
$temp = Get-DrnData tmp 'platform\gate'
New-Item -ItemType Directory -Force $temp | Out-Null
$node = if ($env:DRN_NODE) { $env:DRN_NODE } else { (Get-Command node -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source }
if ($node -and -not (Test-Path -LiteralPath $node -PathType Leaf)) { $node = $null }

# Runs Acceptance.mjs; returns its gap list, or a string when it rejects the report.
function Get-Gaps([string]$Path, [string]$Build) {
    $out = Join-Path $temp ([guid]::NewGuid().ToString('N') + '.json')
    $arguments = @((Join-Path $repo 'Tools\Acceptance.mjs'), $Build, $out)
    if ($Path) { $arguments += (Resolve-Path -LiteralPath $Path).Path }
    $quoted = ($arguments | ForEach-Object { '"' + $_ + '"' }) -join ' '
    $p = Start-Process -FilePath $node -ArgumentList $quoted -NoNewWindow -PassThru -RedirectStandardOutput "$out.log" -RedirectStandardError "$out.err"
    $null = $p.Handle; $p.WaitForExit()
    if ($p.ExitCode) { return "report rejected: $((Get-Content -LiteralPath "$out.err") -join ' ')" }
    Get-Content -Raw -Encoding UTF8 -LiteralPath $out | ConvertFrom-Json
}

function Get-Blockers([string]$Path, [string]$Build, [string]$Id) {
    if (-not $Id -or $Id -like 'local.*') { "release ID '$Id' is not public" }
    if (-not $node) { 'acceptance not checked: Node is not on PATH and DRN_NODE is not set'; return }
    if ($Build -notmatch '^[a-fA-F0-9]{64}$') { 'no build digest (-Digest), so no evidence can count as current'; $Build = '0' * 64 }
    $gaps = Get-Gaps $Path $Build
    if ($gaps -is [string]) { $gaps; return }
    foreach ($case in $gaps.cases) { if ($case.status -ne 'accepted') { "$($case.id): $($case.reason)" } }
}

function Test-Gate {
    if (-not $node) { 'SELF-TEST NOT RUN: it needs Node (set DRN_NODE)'; return 1 }
    $build = 'a' * 64
    $specs = @((Get-Gaps '' $build).cases)
    function New-Fixture([scriptblock]$Fault) {
        $folder = Join-Path $temp ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory $folder | Out-Null
        $cases = @(foreach ($spec in $specs) {
            $row = [ordered]@{ id = $spec.id; result = 'pass'; mode = $spec.mode; utc = '2026-01-01T00:00:00Z'; actual = 'seen' }
            foreach ($key in $spec.files) { $name = "$($spec.id)-$key.txt"; 'evidence' | Set-Content -LiteralPath (Join-Path $folder $name); $row[$key] = $name }
            [pscustomobject]$row })
        $data = [pscustomobject]@{ build = $build; map = 'm'; operator = 'o'; cases = $cases }
        if ($Fault) { & $Fault $data }
        $path = Join-Path $folder 'report.json'
        $data | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $path -Encoding UTF8
        $path
    }
    $paired = @($specs | Where-Object { @($_.files).Count -gt 1 })[0].id
    function Get-Row($data) { $data.cases | Where-Object { $_.id -eq $paired } }
    $faults = [ordered]@{
        'local release ID'         = $null
        'missing case'             = { param($d) $d.cases = @($d.cases | Select-Object -Skip 1) }
        'pending case'             = { param($d) $d.cases[0].result = 'pending' }
        'failed case'              = { param($d) $d.cases[-1].result = 'fail' }
        'no observation'           = { param($d) $d.cases[0].actual = '' }
        'placeholder observation'  = { param($d) $d.cases[0].actual = 'offline only' }
        'wrong mode'               = { param($d) $d.cases[0].mode = 'offline' }
        'time in the future'       = { param($d) $d.cases[0].utc = '2999-01-01T00:00:00Z' }
        'absent file'              = { param($d) $r = Get-Row $d; $r.($r.PSObject.Properties.Name[-1]) = 'gone.txt' }
        'required file not given'  = { param($d) $r = Get-Row $d; $r.PSObject.Properties.Remove($r.PSObject.Properties.Name[-1]) }
        'one file used twice'      = { param($d) $r = Get-Row $d; $n = @($r.PSObject.Properties.Name); $r.($n[-1]) = $r.($n[-2]) }
        'duplicate case'           = { param($d) $d.cases = @($d.cases[0]) + @($d.cases) }
        'another build'            = { param($d) $d.build = 'b' * 64 }
    }
    $bad = 0
    $clean = @(Get-Blockers (New-Fixture) $build 'org.game')
    if ($clean) { $bad++; "FAIL complete report is blocked: $($clean[0])" } else { "PASS complete report passes ($($specs.Count) cases)" }
    foreach ($name in $faults.Keys) {
        $id = if ($name -eq 'local release ID') { 'local.darkrp_next' } else { 'org.game' }
        $found = @(Get-Blockers (New-Fixture $faults[$name]) $build $id)
        if ($found) { "PASS blocks: $name" } else { $bad++; "FAIL passes: $name" }
    }
    [int]($bad -gt 0)
}

try {
    if ($SelfTest) {
        $result = @(Test-Gate)
        $result | Select-Object -SkipLast 1
        if ($result.Count -eq 1) { $result }
        $code = [int]$result[-1]
    } else {
        if (-not $ReleaseId) {
            $project = Get-Content -Raw -LiteralPath (Join-Path $repo 'darkrp_next.sbproj') | ConvertFrom-Json
            $ReleaseId = "$($project.Org).$($project.Ident)"
        }
        $blockers = @(Get-Blockers $Report $Digest $ReleaseId)
        if ($Record) {
            $list = @('# Release gate', '',
                "Written by ``Tools/Release/Test-ReleaseGate.ps1 -Record`` on $((Get-Date).ToString('yyyy-MM-dd')) at ``$(git -C $repo rev-parse --short HEAD)``. Run it again after acceptance changes; don't edit by hand.", '',
                "Report: $(if ($Report) { Split-Path $Report -Leaf } else { 'none, so every case counts as pending' }). Blockers: $($blockers.Count).", '')
            $list += @($blockers | ForEach-Object { "- $_" })

            # For information: the tracker's unfinished rows. The gate itself blocks only on what is listed above.
            $rows = @(foreach ($line in Get-Content -Encoding UTF8 -LiteralPath (Join-Path $repo 'Docs\Team\Status.md')) {
                if ($line -notmatch '^\| ([A-Z0-9]+-\d+) \|') { continue }
                $id = $Matches[1]
                $state = $line.Split('|') | ForEach-Object { $_.Trim() } | Where-Object { $_ -cmatch '^(NV|WIP|missing|blocked|decide)$' } | Select-Object -First 1
                if ($state) { [pscustomobject]@{ Id = $id; State = $state } }
            })
            $list += @('', "## Open rows in Status.md: $($rows.Count) (information, not blockers)", '')
            $list += @($rows | Group-Object State | Sort-Object Name | ForEach-Object { "- **$($_.Name)** ($($_.Count)): $($_.Group.Id -join ' ')" })
            [IO.File]::WriteAllLines((Join-Path $repo 'Docs\Team\evidence\platform\release-gate.md'), [string[]]$list, (New-Object Text.UTF8Encoding $false))
        }
        if ($blockers) { $blockers; "RELEASE BLOCKED: $($blockers.Count) reason(s)"; $code = 1 }
        else { 'RELEASE GATE PASS: evidence still needs a person to review it'; $code = 0 }
    }
} finally { Remove-Item -Recurse -Force -LiteralPath $temp }
exit $code
