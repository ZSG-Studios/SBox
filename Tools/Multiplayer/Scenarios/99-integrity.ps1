# Rows: U5-62, U6-45. Runs last: everything the whole run saved must pass the offline data check, and a backup of it must
# restore byte for byte. Leaves the server and both clients up.
$ops = "$($Mp.Repo)\Tools\Ops"
$dataRoot = Split-Path $Mp.Data
$work = "$($Mp.Stage)\integrity"
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
$null = Stop-Instance 'Server'
$report = @(& "$ops\Test-DrnInstall.ps1" -DataRoot $dataRoot)
$clean = $LASTEXITCODE -eq 0
$report | Set-Content -LiteralPath "$($Mp.Stage)\data-check.txt" -Encoding UTF8
Check 'U5-62' 'all data saved by this run passes the offline check' $clean (($report | Select-String 'ERROR|WARNING|errors' | Select-Object -First 8) -join ' / ')
$out = & "$ops\Backup-DrnData.ps1" -Source $dataRoot -OutDir "$work\backup" -Force
$made = $LASTEXITCODE -ne 1
Check 'U6-45' 'a backup of the stopped server completes' $made (($out | Select-Object -Last 3) -join ' / ')
if ($made) {
    $backup = @(Get-ChildItem "$work\backup" -Directory)[0].FullName
    $out = & "$ops\Restore-DrnData.ps1" -Backup $backup -Target "$work\restored" -AcceptDamaged -Force
    Check 'U6-45' 'the backup restores and verifies' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 3) -join ' / ')
}
$null = Start-TestServer
foreach ($who in 'A', 'B') { Check 'U5-62' "$who joins the server again" (Restart-Client $who) '' }

# U5-62 as a whole: no check anywhere in this run failed. It says nothing for a run limited with -Only.
$failed = @($Mp.Results | Where-Object { $_.Status -eq 'FAIL' })
$scenarios = @($Mp.Results | ForEach-Object Scenario | Sort-Object -Unique)
Check 'U5-62' "no private gameplay, multiplayer or persistence check failed ($($scenarios.Count) scenarios ran)" ($failed.Count -eq 0) (($failed | Select-Object -First 8 | ForEach-Object { "$($_.Scenario): $($_.Name)" }) -join ' / ')
See 'U5-58' "Blocking dependencies are judged on Status.md. This run: both players joined and $($failed.Count) checks failed."
