# Dot-sourced by Scenarios\97-spectate.ps1 while A holds a staff rank, so it needs no restart of its own. Two prop
# safety rules (DrnSafeguardCatalog), one of them set by our own DrnSafeguardRules: on the staff page, changeable by staff, refused to a player.
$prefix = 'REQ-38'
foreach ($who in 'A', 'B') { $null = Ask $who 'watch(DrnStaffAdmin.Replied)' }
function Send-Safety([string]$who, [string]$op, [string]$key = '', [int]$value = 0) {
    $null = Ask $who "DrnStaffAdmin.Send(new, '$op', '$key', '', $value)"
    Start-Sleep 2
    Ask $who 'seen(DrnStaffAdmin.Replied)'
}
# The host's list holds unnamed pairs: Item1 the rule, Item2 its value.
function Read-Rule([string]$key) { Ask Server "DrnSafeguardBridge.Rules(scene).where('Item1', '$key').first.Item2" }
foreach ($rule in @('LockPicking', 1), @('CollisionSpamPerSecond', 100)) {
    $key, $step = $rule
    $before = Read-Rule $key
    if ($before -notmatch '^\d+$') { Check $prefix "the server has the prop safety rule $key" $false $before; continue }
    $value = if ($key -eq 'LockPicking') { 1 - [int]$before } else { [int]$before + $step }
    $said = Send-Safety A 'safeguard.set' $key $value
    Check $prefix "staff change $key" ($said -match '~ True ~' -and (Read-Rule $key) -eq "$value") "$before -> $(Read-Rule $key); $said"
    $said = Send-Safety B 'safeguard.set' $key $before
    Check $prefix "a player is refused $key" ($said -match '~ False ~' -and (Read-Rule $key) -eq "$value") "$(Read-Rule $key); $said"
    $null = Send-Safety A 'safeguard.set' $key $before
    Check $prefix "$key is back to its value" ((Read-Rule $key) -eq $before) "$(Read-Rule $key), was $before"
}
$said = Send-Safety A 'safeguard.set' 'CollisionSpamPerSecond' 100001
Check $prefix 'a value above the range is refused, also for staff' ($said -match '~ False ~') $said
