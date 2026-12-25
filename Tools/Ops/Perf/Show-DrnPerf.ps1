<#
.SYNOPSIS
    Print a perf-*.json from the DarkRP Next probe, or a load-economy-*.json from Tools/Ops/Load, against the budgets in budgets.json (PASS / OVER / MISSING / UNRUN / n/a).
    Exits 1 when anything is over budget or was not measured.
    -Baseline <older perf-*.json> adds a before/after column, for "no claim without comparative evidence".

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Show-DrnPerf.ps1 -Result Docs/Team/evidence/ops/perf-abc1234-20261219-030000.json
#>
param([Parameter(Mandatory)][string]$Result, [string]$Baseline, [string]$Budgets)
$ErrorActionPreference = 'Stop'
if (-not $Budgets) { $Budgets = Join-Path $PSScriptRoot 'budgets.json' }  # $PSScriptRoot is empty in 5.1 parameter defaults
$r = [IO.File]::ReadAllText((Resolve-Path $Result)) | ConvertFrom-Json
$b = $null; if ($Baseline) { $b = [IO.File]::ReadAllText((Resolve-Path $Baseline)) | ConvertFrom-Json }
$budget = [IO.File]::ReadAllText($Budgets) | ConvertFrom-Json

function Get-At($obj, [string]$path) {
    $v = $obj
    foreach ($part in $path.Split('.')) {
        if ($null -eq $v) { return $null }
        $p = $v.PSObject.Properties[$part]
        if ($null -eq $p) { return $null }
        $v = $p.Value
    }
    return $v
}
Write-Output ("{0,-54} {1,10} {2,10} {3,10}  {4}" -f 'Measure', 'Budget', 'Value', 'Baseline', 'Result')
$over = 0
$missing = 0
# A budgeted probe value that is not there was not measured, which is a failure. A dedicated server has no menu rows.
$load = $r.PSObject.Properties['format'] -and $r.format -like 'drn-ops-load/*'
$building = $load -and $r.lane -eq 'building'
$server = [bool]($r.PSObject.Properties['notes'] -and (@($r.notes) -match '^dedicated server'))
$rows = if ($load) { if ($building) { $budget.LoadBuilding } else { $budget.Load } } else { $budget.Probe }
foreach ($row in $rows) {
    $v = Get-At $r $row.Path
    $base = if ($b) { Get-At $b $row.Path } else { $null }
    $verdict = 'n/a'
    $parts = $row.Path.Split('.')
    $unrun = ($parts[0] -eq 'operations' -and $null -ne (Get-At $r "operations.$($parts[1])") -and -not (Get-At $r "operations.$($parts[1]).ok")) -or
        ($parts[0] -eq 'tickMs' -and $r.PSObject.Properties['ticksWithWork'] -and -not $r.ticksWithWork)
    if ($unrun) { $missing++; $verdict = 'UNRUN' }
    elseif ($null -ne $v -and "$v" -ne 'NaN') {
        $num = [double]$v
        if ($row.PSObject.Properties['Max']) { $verdict = if ($num -le [double]$row.Max) { 'PASS' } else { $over++; 'OVER' } }
        else { $verdict = 'recorded' }
    }
    elseif ($row.PSObject.Properties['Max'] -and -not ($server -and $row.Path -notlike 'hudIdle.*')) { $missing++; $verdict = 'MISSING' }
    $limit = if ($row.PSObject.Properties['Max']) { $row.Max } else { '-' }
    Write-Output ("{0,-54} {1,10} {2,10} {3,10}  {4}" -f $row.Name, $limit, $v, $base, $verdict)
}
# Every operation the workload is made of must have succeeded at least once, budgeted or not.
if ($load) {
    foreach ($name in $(if ($building) { $budget.LoadBuildingOperations } else { $budget.LoadOperations })) {
        if (-not (Get-At $r "operations.$name.ok")) { $missing++; Write-Output "UNRUN: operation '$name' never ran or was always refused" }
    }
}
if ($r.PSObject.Properties['notes'] -and @($r.notes).Count) { Write-Output "Notes: $(@($r.notes) -join '; ')" }
if ($missing) { Write-Output ("{0} missing, {1} over budget" -f $missing, $over); exit 1 }
Write-Output ("{0} over budget" -f $over)
if ($over) { exit 1 }
exit 0
