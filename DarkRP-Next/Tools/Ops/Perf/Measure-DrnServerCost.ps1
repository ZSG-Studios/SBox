<#
.SYNOPSIS
    Server persistence cost against the budgets: runs QA's Gameplay benchmark (ServerTests/Gameplay --benchmark)
    on a clean copy of a commit and checks each operation's median time against budgets.json "Server".

.DESCRIPTION
    Exports -Ref (default HEAD) with git archive into .data_drn/tmp/ops/cost-src, so other roles' unsaved work
    can't affect the build, builds in .data_drn/build/ops/gameplay, and saves the raw table plus a verdict to
    -Out (default Docs/Team/evidence/ops/server-cost-<commit>-<time>.txt). Never touches the working tree.
    The benchmark uses the production journal code on local disk, not s&box FileSystem.Data; see Performance.md.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Measure-DrnServerCost.ps1
#>
param([string]$Ref = 'HEAD', [string]$Out, [string]$Budgets)
$ErrorActionPreference = 'Stop'
if (-not $Budgets) { $Budgets = Join-Path $PSScriptRoot 'budgets.json' }  # $PSScriptRoot is empty in 5.1 parameter defaults
$repo = Split-Path (Split-Path (Split-Path $PSScriptRoot))
if (-not $Out) { $Out = Join-Path $repo 'Docs/Team/evidence/ops' }
$commit = (& git -C $repo rev-parse --short "$Ref^{commit}").Trim()
$work = Join-Path $repo '.data_drn/runs/ops/server-cost'
$build = Join-Path $repo '.data_drn/build/ops/gameplay'
$src = Join-Path $repo '.data_drn/tmp/ops/cost-src'
if (Test-Path $src) { Remove-Item -Recurse -Force $src }
$null = New-Item -ItemType Directory -Force -Path $src, $work
$tar = "$src.tar"
& git -C $repo archive --format=tar -o $tar $commit
# -m stamps the files now, so the reused build folder rebuilds them.
& "$env:SystemRoot\System32\tar.exe" -xmf $tar -C $src
& (Join-Path $PSScriptRoot '../../Sandbox/Copy-Module.ps1') -Target $src -Commit $commit
Remove-Item $tar
foreach ($pair in @{ MSBUILDDISABLENODEREUSE = '1'; UseSharedCompilation = 'false'; DOTNET_CLI_USE_MSBUILD_SERVER = '0' }.GetEnumerator()) {
    [Environment]::SetEnvironmentVariable($pair.Key, $pair.Value, 'Process')
}
$dotnet = Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'
if (Test-Path $dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet } else { $dotnet = 'dotnet' }
$log = Join-Path $work "benchmark-$commit.txt"
Push-Location $src
try {
    $p = Start-Process -FilePath $dotnet -ArgumentList "run --project ServerTests/Gameplay --artifacts-path `"$build`" -c Release -- --benchmark" `
        -NoNewWindow -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    $null = $p.Handle; $p.WaitForExit()
    if ($p.ExitCode -ne 0) { Write-Output "SERVER COST FAILED: benchmark exit $($p.ExitCode)"; Get-Content "$log.err" | Select-Object -Last 20; exit 1 }
} finally { Pop-Location; Remove-Item -Recurse -Force $src -ErrorAction SilentlyContinue }

$rows = @{}
foreach ($line in Get-Content $log) {
    if ($line -match '^(\d+) (\w+) ([\d.]+) ([\d.]+) (\d+) (\d+)$') {
        $rows["$($Matches[1])/$($Matches[2])"] = [pscustomobject]@{ Ms = [double]$Matches[3]; KiB = [double]$Matches[4]; Reads = [int]$Matches[5] }
    }
}
if ($rows.Count -eq 0) { Write-Output 'SERVER COST FAILED: no benchmark table in the output.'; exit 1 }
$budget = [IO.File]::ReadAllText($Budgets) | ConvertFrom-Json
$report = New-Object Collections.Generic.List[string]
$report.Add("Server persistence cost, commit $commit, $([DateTime]::UtcNow.ToString('u')), machine: this dev PC (Release, .NET, local disk)")
$report.Add(('{0,-40} {1,8} {2,9} {3,8}  {4}' -f 'Operation', 'Max ms', 'Median ms', 'Reads', 'Result'))
$over = 0
$missing = 0
foreach ($b in $budget.Server) {
    $r = $rows["$($b.Transfers)/$($b.Operation)"]
    if ($null -eq $r) { $missing++; $report.Add(('{0,-40} {1,8} {2,9} {3,8}  MISSING' -f $b.Name, $b.MaxMs, '-', '-')); continue }
    $verdict = if ($r.Ms -le $b.MaxMs) { 'PASS' } else { $over++; 'OVER' }
    $report.Add(('{0,-40} {1,8} {2,9} {3,8}  {4}' -f $b.Name, $b.MaxMs, $r.Ms, $r.Reads, $verdict))
}
# The missing count leads, so a match on "^0 over budget" cannot pass a table with rows missing.
$report.Add($(if ($missing) { "$missing missing, $over over budget" } else { "$over over budget" }))
$report.Add('')
$report.Add('Raw benchmark table (transfers, operation, median ms, median KiB, reads, decoded):')
foreach ($line in Get-Content $log) { if ($line -match '^(N |\d+ )') { $report.Add($line) } }
$null = New-Item -ItemType Directory -Force -Path $Out
$file = Join-Path $Out "server-cost-$commit-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')).txt"
[IO.File]::WriteAllLines($file, [string[]]$report, (New-Object Text.UTF8Encoding $false))
$report | Select-Object -First ($budget.Server.Count + 3)
Write-Output "Saved $file"
if ($over -or $missing) { exit 1 }
exit 0
