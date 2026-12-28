# Rows: P-06, P-41, H1-07, D-11, D-31, U1-18, U2-33, U2-34, U5-25, U5-46, U4-39
Expect 'P-41,R-79,D-03' 'A sees B' (Ask A 'player(B)') 'Player'
Expect 'P-41' 'B sees A' (Ask B 'player(A)') 'Player'
$money = Get-Money A
Check 'P-06' 'A has a profile on the server' ($money.Bank -ge 0) "bank $($money.Bank), cash $($money.Cash)"
Expect 'D-14,P-41' 'A''s own screen shows the server''s bank balance' (Wait-Ask A 'GameManager.localBank.Item3' "^$($money.Bank)$") "^$($money.Bank)$"
$items = Ask Server 'player(A).component(''PlayerInventory'').Weapons.pick(''GameObject'')'
Check 'D-11' 'A spawned without guns, camera or crowbar' ($items -match 'physgun' -and $items -notmatch 'colt|pistol|rifle|shotgun|crowbar|camera|mp5|m4') $items

# Hotbar and inventory survive a reconnect.
$null = Ask A "DrnLoadout.Send('select', 1, 0, '', null)"
Start-Sleep 2
# A default layout would "come back" even if nothing was kept, so the tool gun is moved to the last slot of bar 3
# (moved back below) and the host's saved file is read, not only what the client remembers.
$gun = 'w:weapons/toolgun/toolgun.prefab'
function Get-SavedLayout {
    Get-ChildItem ("$(Split-Path $Mp.Data)\drn_layouts\{0:X16}\*.layout" -f [long]$Mp.A) -ErrorAction SilentlyContinue |
        ForEach-Object { $lines = @(Get-Content -LiteralPath $_.FullName -Encoding UTF8); [pscustomobject]@{ Revision = [long]$lines[3]; Payload = $lines[4] } } |
        Sort-Object Revision | Select-Object -Last 1 -ExpandProperty Payload
}
# Payload: 1|bar|slot0|...|slot29. A kept run may already have it in the last slot.
$slot = if (@("$(Get-SavedLayout)" -split '\|')[31] -eq $gun) { 28 } else { 29 }
$null = Ask A "DrnLoadout.Read(0, '', false, false)"   # an edit is only sent once the page has been read
Start-Sleep 2
$null = Ask A "DrnLoadout.Send('assign', $slot, 0, '$gun', null)"
Start-Sleep 2
$saved = "$(Get-SavedLayout)"
Check 'U2-34' 'the host saves the changed layout' (@($saved -split '\|')[$slot + 2] -eq $gun) "slot $slot; $saved"
$before = Invoke-Probe A @('DrnLoadout.Layout', 'DrnLoadout.Items')
$jobBefore = Get-PlayerJob A
Check 'U5-25' 'A reconnects' (Restart-Client A) ''
Start-Sleep 5
$null = Ask A "DrnLoadout.Read(0, '', false, false)"
Start-Sleep 2
$after = Invoke-Probe A @('DrnLoadout.Layout', 'DrnLoadout.Items')
Check 'U1-18,U2-34,U5-46' 'hotbar layout and selected bar came back' ($before[0] -eq $after[0] -and $after[0] -notmatch '^ERR') "$($before[0]) -> $($after[0])"
$kept = "$(Get-SavedLayout)"
Check 'U2-34' 'the host still has the changed layout after the reconnect' ($kept -eq $saved -and @($kept -split '\|')[$slot + 2] -eq $gun) "$saved -> $kept"
$null = Ask A "DrnLoadout.Send('assign', 1, 0, '$gun', null)"   # later scenarios take the tool gun by key 2
Start-Sleep 2
if ($before[1] -match '^(\[\]|null)$') { See 'U5-25' 'A held no items before the reconnect, so items coming back is not proven by this check.' }
else { Check 'U5-25' 'items came back' ($before[1] -eq $after[1] -and $after[1] -notmatch '^ERR') "$($before[1]) -> $($after[1])" }
$now = Get-Money A
Check 'U5-25' 'money and job came back' ($now.Bank -eq $money.Bank -and $now.Cash -eq $money.Cash -and (Get-PlayerJob A) -eq $jobBefore) "bank $($now.Bank), job $(Get-PlayerJob A)"

# Respawn after death.
$null = Ask Server 'kill(B)'
$alive = Wait-Until { (Ask Server 'player(B).Health') -match '^[1-9]' } 30
Check 'H1-07' 'B respawns with a ready profile' ($alive -and (Get-Money B).Bank -ge 0) (Ask Server 'player(B).Health')
See 'D-31,U4-39' 'Rebind a key in Settings on a real client, rejoin, and see that it is still bound.'
See 'H1-01' 'Walk with real keys and see the other player move; take a job that has map spawn points and respawn at one. A script cannot press movement keys.'
