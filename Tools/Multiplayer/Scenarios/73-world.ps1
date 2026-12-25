# Rows: B-33, P-42, P-25. NPCs shrug off damage, a player without staff rights learns nothing, a city event starts.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus A; Enter-Focus B   # the NPC screen, Reports menu and private reply need focus
Expect 'B-33' 'A stands at a business NPC' (Ask A 'stand(find(DrnBusinessNpc).first)') '^standing'
$hit = Invoke-Script Server "$PSScriptRoot\npc.cs" @{}
Check 'B-33' 'a business NPC survives damage and a shove' ($hit -match '^alive moved ([0-9]|[1-4][0-9])$') $hit
See 'B-33' 'A: the NPC still at its post after the hit, Use prompt showing.'
$null = Drive A 'tap:e'
Start-Sleep 2
See 'B-33' 'A: the NPC screen opened by Use.'
$null = Drive A 'tap:escape'
$null = Ask A 'stand(find(SpawnPoint).last)'
See 'B-33' 'A: away from the NPC, no prompt. Line of sight through a wall is not shown.'
$null = Ask B 'GameManager.ReadStaffAudit(false)'
Start-Sleep 3
Check 'P-42' 'B is told audit access is denied' (@(Drive B 'find:text=Access denied to audit totals')[0] -match '^[1-9]') ''
See 'P-42' 'B: the Reports page with the audit access denied card, no records.'
$null = Drive B 'tap:escape'
$mark = Get-LogMark
$null = Send-Console Server 'rp_event_start'
Start-Sleep 4
$null = Ask B "GameManager.RoleplayCommand('event')"
Start-Sleep 2
$null = Drive B 'tap:p'
Start-Sleep 1
See 'P-25' "B: the private City event reply; server: $((Get-ServerLog $mark 'event') -join ' / '). Shows only that an event runs: payout, prize draw and AFK role release are not exercised."
$null = Drive B 'tap:p'
Exit-Focus A; Exit-Focus B
