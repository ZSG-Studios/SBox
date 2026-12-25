# Rows: P-27, U4-33. A whole-map cleanup removes loose props and keeps the fitted city (MAIN's run, repeatable).
$parts = 'DowntownDoor', 'DowntownGlass', 'DrnAtm', 'DrnStoreSite', 'DrnBusinessNpc'
function Get-City([string]$who) { ($parts | ForEach-Object { "$_ $(Ask $who "find($_).count")" }) -join ', ' }
$before = Get-City Server
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
Expect 'U4-33' 'a loose prop exists before the cleanup' (Ask Server "find(Ownable).pick('GameObject')") 'bentwood'
$null = Send-Console Server 'cleanup'
Start-Sleep 5
$after = Get-City Server
Check 'P-27' 'the fitted city survives a whole-map cleanup' ($after -eq $before -and $after -notmatch 'ERR') "$before -> $after"
foreach ($who in 'A', 'B') { Check 'P-27,P-41' "$who still sees the fitted city" ((Get-City $who) -eq $after) (Get-City $who) }
Check 'U4-33' 'the loose prop is gone' ((Ask Server "find(Ownable).pick('GameObject')") -notmatch 'bentwood') ''
See 'U4-33,P-30' 'Staff pages, sanctions, reports and Clean up map from the staff menu need a real staff account (test accounts are refused).'
