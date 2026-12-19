<#
.SYNOPSIS
    Print a perf-*.json from the DarkRP Next probe, or a load-economy-*.json from Tools/Ops/Load, against the budgets in budgets.json (PASS / OVER / n/a).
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
$rows = if ($r.PSObject.Properties['format'] -and $r.format -like 'drn-ops-load/*') { if ($r.lane -eq 'building') { $budget.LoadBuilding } else { $budget.Load } } else { $budget.Probe }
foreach ($row in $rows) {
    $v = Get-At $r $row.Path
    $base = if ($b) { Get-At $b $row.Path } else { $null }
    $verdict = 'n/a'
    if ($null -ne $v -and "$v" -ne 'NaN') {
        $num = [double]$v
        if ($row.PSObject.Properties['Max']) { $verdict = if ($num -le [double]$row.Max) { 'PASS' } else { $over++; 'OVER' } }
        else { $verdict = 'recorded' }
    }
    $limit = if ($row.PSObject.Properties['Max']) { $row.Max } else { '-' }
    Write-Output ("{0,-54} {1,10} {2,10} {3,10}  {4}" -f $row.Name, $limit, $v, $base, $verdict)
}
if ($r.PSObject.Properties['notes'] -and @($r.notes).Count) { Write-Output "Notes: $(@($r.notes) -join '; ')" }
Write-Output ("{0} over budget" -f $over)
