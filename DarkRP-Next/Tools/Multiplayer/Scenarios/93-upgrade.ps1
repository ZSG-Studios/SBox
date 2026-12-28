# Rows: H1-17, U6-45. Backup of a running server, a save-format upgrade on a dedicated server, the data rolled back with
# the Ops tools, and data newer than the build refused. Leaves the server and both clients up.
$ops = "$($Mp.Repo)\Tools\Ops"
$dataRoot = Split-Path $Mp.Data
# Outside the stage: a rollback point may not be written inside the folder it copies.
$work = "$($Mp.Out)\ops"
Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
$null = New-Item -ItemType Directory -Force $work
$stampFile = "$dataRoot\drn_format.json"
$current = [int]([regex]::Match((Get-Content "$($Mp.Repo)\Code\Roleplay\Core\Server\DataFormatGuard.Server.cs" -Raw), 'const int CurrentFormat = (\d+)').Groups[1].Value)

function Set-Format([int]$format) {
    [IO.File]::WriteAllText($stampFile, "{ ""Format"": $format, ""WrittenUtc"": ""2026-01-01T00:00:00Z"" }")
}
function Stop-ForMaintenance {
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
    $null = Stop-Instance 'Server'
}
function Start-AfterMaintenance([string]$when) {
    $null = Start-TestServer
    foreach ($who in 'A', 'B') { Check 'H1-17' "$who joins $when" (Restart-Client $who) '' }
    Start-Sleep 6
}
function Get-Balances { $x = Get-Money A; $y = Get-Money B; "A $($x.Bank)/$($x.Cash) B $($y.Bank)/$($y.Cash)" }

if (!(Test-Path $stampFile)) { Check 'H1-17' 'the running server stamped its save format' $false "no $stampFile"; return }

$out = & "$ops\Backup-DrnData.ps1" -Source $dataRoot -OutDir "$work\live" -Live
Check 'H1-17,U6-45' 'a live backup of the running server completes with a clean data check' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 4) -join ' / ')

$before = Get-Balances
Stop-ForMaintenance
# -Force: the two game clients are s&box processes too. They do not write the server's data.
$out = & "$ops\New-DrnRollbackPoint.ps1" -InstallRoot $Mp.Stage -DataRoot $dataRoot -OutDir "$work\rollback" -Label before-update -Force
Check 'H1-17' 'a rollback point is made before the update' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 3) -join ' / ')
$point = @(Get-ChildItem "$work\rollback" -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch 'incomplete' })[0]

# The update: data one format behind the build, as the previous release left it.
Set-Format ($current - 1)
$mark = 0
Start-AfterMaintenance 'after the update'
$line = @(Get-ServerLog $mark 'Saved data upgraded from format') -join ' / '
Check 'H1-17' 'the server backs up and upgrades older data on start' ($line -match "from format $($current - 1) to $current") $line
$pre = @(Get-ChildItem "$dataRoot\drn_backups" -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like "pre-upgrade-f$($current - 1)-*" })[0]
if ($pre) {
    $out = & "$ops\Restore-DrnData.ps1" -Backup $pre.FullName -Target "$work\pre-upgrade-restored" -Force
    Check 'H1-17' 'the server''s own pre-upgrade backup restores and verifies' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 3) -join ' / ')
} else { Check 'H1-17' 'the server''s own pre-upgrade backup exists' $false "$dataRoot\drn_backups" }
Check 'H1-17' 'balances are unchanged by the update' ((Get-Balances) -eq $before) "$before -> $(Get-Balances)"

# Something happens after the update, then the data is rolled back to the point.
$null = Ask A "GameManager.Current.RequestPaymentQuote(Bs, '10')"
$code = (Wait-Ask Server 'GameManager.paymentQuotes.pending.Values.first.Code' '^[0-9a-f-]{36}$') -replace '-', ''
Start-Sleep 2
$null = Ask A "GameManager.Current.RequestPaymentConfirmation('$code')"
Start-Sleep 3
$changed = Get-Balances
Stop-ForMaintenance
if ($point) {
    $out = & "$ops\Invoke-DrnRollback.ps1" -Point $point.FullName -DataRoot $dataRoot -DataOnly -Force
    Check 'H1-17,U6-45' 'the rollback completes' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 4) -join ' / ')
}
Start-AfterMaintenance 'after the rollback'
Check 'H1-17' 'balances are back to the rollback point' ($changed -ne $before -and (Get-Balances) -eq $before) "point $before, after update $changed, now $(Get-Balances)"

# Data newer than the build: the server must not start on it.
Stop-ForMaintenance
Set-Format ($current + 97)
$journal = { @(Get-ChildItem "$dataRoot\drn_profiles", "$dataRoot\drn_transfers" -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name):$($_.Length)" }) -join ',' }
$untouched = & $journal
$port = $Mp.Port
$arguments = "-mcp +game `"$($Mp.Game)`" +net_allow_local 1 +net_hide_address 1 +net_local_port $port +port $($port + 1) +net_query_port $($port + 2) +hostname $($Mp.Run)-newer +sv_password $($Mp.Key)"
$newer = Start-ServerProcess $arguments newer
Set-Cap Server $newer
try {
    $null = Wait-Until { $newer.HasExited -or (Select-String -LiteralPath "$($Mp.Stage)\newer.out", "$($Mp.Stage)\newer.err" -Pattern 'newer than this build' -Quiet) } 600
    Start-Sleep 10
    $refusal = @(Select-String -LiteralPath "$($Mp.Stage)\newer.out", "$($Mp.Stage)\newer.err" -Pattern 'newer than this build|Writes refused' | ForEach-Object Line)
    Check 'H1-17' 'a server refuses data newer than its build' ($refusal.Count -gt 0) ($refusal -join ' / ')
    Check 'H1-17' 'the refused server writes no records' ((& $journal) -eq $untouched) ''
    if (!$newer.HasExited) { See 'H1-17' 'The refusing server was still running 10 s after it logged the refusal.' }
} finally {
    if (!$newer.HasExited) { Stop-Process -Id $newer.Id -Force }
}
Set-Format $current
Start-AfterMaintenance 'after the format is put right'
See 'H1-17' 'The game files were not swapped for an older release: there is no older release build. Only the data was upgraded and rolled back.'
