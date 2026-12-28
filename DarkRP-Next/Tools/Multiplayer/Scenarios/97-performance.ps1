# Rows: D-79, U4-43, U4-44, D-80, U5-63. The Ops performance probe on client A and on the dedicated server with both
# players connected, compared with Tools/Ops/Perf/budgets.json. Tools/Ops/Perf/Invoke-DrnPerfClient.ps1 does the same on
# its own. The clients' windows are not focused, so their frame times are not those of a focused window.
if ($Mp.Low) { See 'D-79,U4-43' 'This run used the memory savings (small window and textures, tighter heap). Run with Run.ps1 -Full before comparing any figure with a budget.' }
$perfRoot = "$($Mp.Repo)\Tools\Ops\Perf"
$exchange = "$($Mp.Stage)\perf"
$null = New-Item -ItemType Directory -Force $exchange
# The probe writes into the folder put in place of its __PERF_DIR__ token.
$probe = "$exchange\DrnPerfProbe.cs"
[IO.File]::WriteAllText($probe, [IO.File]::ReadAllText("$perfRoot\DrnPerfProbe.cs").Replace('__PERF_DIR__', $exchange))
[IO.File]::WriteAllLines("$exchange\perf-settings.txt", [string[]]@('warm=120', 'idle=600', 'menu=600', 'cycles=10'))
foreach ($who in 'A', 'B') { Check 'D-79' "$who is joined for the measurement" (Restart-Client $who) '' }
Start-Sleep 20

foreach ($who in 'A', 'Server') {
    $label = if ($who -eq 'A') { 'client' } else { 'server' }
    Remove-Item "$exchange\perf-result.json", "$exchange\perf-error.txt" -ErrorAction SilentlyContinue
    $started = Invoke-Cli $who 'run_csharp' @{ path = $probe.Replace('\', '/') }
    $done = Wait-Until { (Test-Path "$exchange\perf-result.json") -or (Test-Path "$exchange\perf-error.txt") } 900
    if (!$done -or !(Test-Path "$exchange\perf-result.json")) {
        Check 'D-79' "the $label probe returns a result" $false "$started $(Get-Content "$exchange\perf-error.txt" -TotalCount 3 -ErrorAction SilentlyContinue)"
        continue
    }
    $file = "$($Mp.Stage)\perf-$label.json"
    Copy-Item "$exchange\perf-result.json" $file -Force
    $r = [IO.File]::ReadAllText($file) | ConvertFrom-Json
    $table = @(& "$perfRoot\Show-DrnPerf.ps1" -Result $file)
    $table | Write-Host
    Check 'D-79' "the $label probe returns a result" ($null -ne $r.hudIdle) $file
    Check 'U4-44' "no exceptions on the $label while measuring" ($r.hudIdle.exceptions -eq 0) "$($r.hudIdle.exceptions)"
    if (!$Mp.Low) { Check 'U4-43,U5-63' "no $label figure is over its budget" (($table -join "`n") -match '(?m)^0 over budget') (($table | Where-Object { $_ -match 'OVER' }) -join ' ; ') }
    See 'U4-43,U5-63' "$label against budgets: $(($table | Where-Object { $_ -match 'PASS|OVER|over budget' }) -join ' ; ')"
    if ($who -eq 'Server') {
        See 'D-80' "Server frame ms with two players: p50 $($r.hudIdle.frameMs.p50), p95 $($r.hudIdle.frameMs.p95), max $($r.hudIdle.frameMs.max); memory $($r.processMemoryMB) MB; network in $file (connectionStats). 64 players are not covered here."
    } elseif ($r.menuCycles) {
        Check 'U4-44' 'ten menu open and close cycles leave no panels behind' ($r.menuCycles.retainedPanelGrowth -le 0) "growth $($r.menuCycles.retainedPanelGrowth), after each close $($r.menuCycles.panelsAfterEachClose -join ',')"
    } else {
        See 'D-79,U4-43' "The menu was not measured: $($r.notes -join '; ')"
    }
}
See 'D-80' 'Frame time of a focused window on a player''s machine needs a person.'
