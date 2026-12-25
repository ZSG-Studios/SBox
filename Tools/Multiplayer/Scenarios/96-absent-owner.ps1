# Rows: H2-04, U6-29. Protection's absent-owner check (needs absent-owners.patch). B is the normal player with no grant.
# P is a prop A spawned, C is A's garage car (owned, not spawned by the prop list). Step 5 loads a world save.
# Steps 7 to 9 (run first, with A online) also need copy-drops-cleanup.patch.
function Get-Held([string]$id) { Invoke-Script Server "$PSScriptRoot\absent.cs" @{ ID = $id; A = "$($Mp.A)"; B = "$($Mp.B)" } }
function Test-Refused([string]$text) { $text -match 'bHas=False bMay=False bRemove=False bCopy=False' }
function Set-Grant([int]$rights) { $null = Ask A "GameManager.RequestPartyGrant(B, $rights, new)"; Start-Sleep 2 }
function Leave-A { $null = Send-Console A 'disconnect'; Start-Sleep 5 }
function Return-A([string]$when) { Check 'H2-04' "absent: A rejoins $when" (Restart-Client A) ''; Start-Sleep 8 }
function Get-CarOut {
    $null = Ask A "GameManager.RequestGarage('retrieve', '$car', new)"
    Start-Sleep 5
    Ask Server "find(DrnOwnedCarGuard).where('Account', A).first.GameObject.Id"
}

# The server compiles DrnBuildkit.server.csx only when it starts (Engineering): its errors show in the server log.
$errors = @(Get-ServerLog 0 'DrnBuildkit\.server\.csx.*(error|CS\d{4})|(error|CS\d{4}).*DrnBuildkit\.server\.csx')
Check 'H2-04' 'absent: the server compiled DrnBuildkit.server.csx without errors' ($errors.Count -eq 0) (($errors | Select-Object -First 5) -join ' / ')
foreach ($who in 'A', 'B') { $null = Ask $who 'GameManager.RequestPartyLeave(new)' }
Start-Sleep 2
Set-Grant 0
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$p = Ask Server "find(Ownable).where('Owner.SteamId', As).last.GameObject.Id"
$null = Send-Console Server "rp_vehicle_grant $($Mp.A) drn.buggy"
Start-Sleep 3
$car = (Ask Server 'GameManager.Current.OwnedBook(A).Cars.Keys.first') -replace '-', ''
$null = Ask A "GameManager.RequestGarage('retrieve', '$car', new)"
Start-Sleep 5
$c = Ask Server "find(DrnOwnedCarGuard).where('Account', A).first.GameObject.Id"
if ($p -notmatch '^[0-9a-f-]{36}$' -or $c -notmatch '^[0-9a-f-]{36}$') { Check 'H2-04' 'absent: A has a prop and a car' $false "prop $p, car $c"; return }
$null = Ask B 'stand(player(A))'

foreach ($thing in @(@('prop', $p), @('car', $c))) {
    $said = Get-Held $thing[1]
    Check 'H2-04' "absent 1: with A online B has no access to A's $($thing[0])" ($said -match 'owner=A' -and $said -match 'bHas=False') $said
}
# 7. The owned car with A online: B without a grant gets nothing, A everything, a party physgun lets B handle it.
$said = Get-Held $c
Check 'H2-04' 'absent 7: A online, B may not handle, use, remove or copy A''s car; A may do all four' `
    ((Test-Refused $said) -and $said -match 'aHas=True aMay=True aRemove=True aCopy=True') $said
$null = Ask A "GameManager.RequestPartyCreate('Car', new)"
Start-Sleep 2
$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Start-Sleep 2
$null = Ask A 'GameManager.RequestPartyPermissions(1, new)'
Start-Sleep 3
$said = Get-Held $c
Check 'H2-04' 'absent 7: B in A''s party with the physgun may handle the car' ($said -match 'bHas=(True|False) bMay=True') $said
See 'H2-04' 'absent 7: driving and pushing the car are unchanged: not covered by a script, try with real input.'
foreach ($who in 'B', 'A') { $null = Ask $who 'GameManager.RequestPartyLeave(new)'; Start-Sleep 2 }

# 8. A bought car is never copied: Sandbox's duplicator is on nobody's tool gun, and Blueprint refuses the car to its owner,
# a party member with the copy grant, and the host. A's prop is the control: the same call must allow it.
function Get-Copy([string]$mode, [string]$who, [string]$target = '') { Invoke-Script Server "$PSScriptRoot\absent-copy.cs" @{ MODE = $mode; WHO = $who; TARGET = $target } }
foreach ($who in 'A', 'B') {
    # The same request with a tool that is offered must arrive, or the duplicator's absence proves nothing.
    $null = Ask $who "me.component('PlayerInventory').SetToolMode('RemoverTool')"
    Start-Sleep 2
    $said = Get-Copy 'tools' "$($Mp[$who])"
    $works = $said -match 'guns=[1-9]' -and $said -match 'on=RemoverTool ' -and $said -match 'duplicator=0$'
    Check 'H2-04' "absent 8: $who's tool gun has the remover and no duplicator" $works $said
    $null = Ask $who "me.component('PlayerInventory').SetToolMode('DuplicatorTool')"
    Start-Sleep 2
    $said = Get-Copy 'tools' "$($Mp[$who])"
    Check 'H2-04' "absent 8: $who asks for the duplicator and still has none" ($works -and $said -match 'guns=[1-9]' -and $said -match 'modes=[1-9]' -and $said -match 'duplicator=0$') $said
}
$null = Ask A "GameManager.RequestPartyCreate('Copy', new)"
Start-Sleep 2
$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Start-Sleep 2
$null = Ask A 'GameManager.RequestPartyPermissions(64, new)'
Start-Sleep 3
foreach ($who in @(@('A', "$($Mp.A)"), @('B with the copy grant', "$($Mp.B)"))) {
    $said = Get-Copy 'guard' $who[1] $p
    Check 'H2-04' "absent 8: control - A's prop is not kept and $($who[0]) may blueprint it" ($said -eq 'kept=False blueprint=True') $said
}
foreach ($who in @(@('A', "$($Mp.A)"), @('B', "$($Mp.B)"), @('the host', 'host'))) {
    $said = Get-Copy 'guard' $who[1] $c
    Check 'H2-04' "absent 8: A's bought car is kept and $($who[0]) cannot blueprint it" ($said -eq 'kept=True blueprint=False') $said
}
foreach ($who in 'B', 'A') { $null = Ask $who 'GameManager.RequestPartyLeave(new)'; Start-Sleep 2 }
See 'H2-04' 'absent 8: Blueprint''s guard is called directly; its "not yours" notice, and a duplicator copy sent by a changed client, are not covered.'

# 9. A fresh drop refuses the physgun for both players and is picked up with Use.
function Get-Grab([string]$id) { Invoke-Script Server "$PSScriptRoot\absent-grab.cs" @{ ID = $id; A = "$($Mp.A)"; B = "$($Mp.B)" } }
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
$null = Ask A "stand($site)"
$null = Ask A 'watch(GameManager.StoreReviewReply)'
$null = Ask A "GameManager.Current.RequestStoreSession($site.GameObject.Id)"
Start-Sleep 2
$null = Ask A "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
Start-Sleep 3
$quote = @((Ask A 'seen(GameManager.StoreReviewReply)') -split ' ~ ')
if ($quote.Count -eq 4) { $null = Ask A "GameManager.Current.RequestStoreConfirm('$($quote[3])')"; Start-Sleep 3 }
$null = Ask A "GameManager.RequestItemDrop(new, 'drn.apple', 1)"
$item = Wait-Ask Server 'find(DrnItemDrop).last.GameObject.Id' '^[0-9a-f-]{36}$' 10
$said = Get-Grab $item
Check 'H2-04' 'absent 9: the dropped item refuses A''s and B''s physgun' ($said -match 'guarded=True aRefused=True bRefused=True') "quote $($quote -join ' '); $said"
$null = Ask A 'stand(find(DrnItemDrop).last)'
Start-Sleep 2
$null = Ask A "GameManager.RequestItemPickup('$item')"
Start-Sleep 3
Check 'H2-04' 'absent 9: Use picks the item up' ((Ask Server 'find(DrnItemDrop).count') -eq '0') $item
$null = Ask A 'stand(find(DrnAtm))'
$null = Ask A 'GameManager.Current.RequestAtmSession(find(DrnAtm).first.GameObject.Id)'
Start-Sleep 2
$null = Ask A 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 50, new, false)'
Start-Sleep 2
$null = Ask Server 'kill(A)'
$cash = Wait-Ask Server 'find(DrnCashDrop).last.GameObject.Id' '^[0-9a-f-]{36}$' 10
$said = Get-Grab $cash
Check 'H2-04' 'absent 9: the dropped cash refuses A''s and B''s physgun' ($said -match 'guarded=True aRefused=True bRefused=True') $said
$null = Ask B 'stand(find(DrnCashDrop).last)'
Start-Sleep 2
$null = Ask B "GameManager.Current.RequestPickup('$cash')"
Start-Sleep 3
Check 'H2-04' 'absent 9: Use picks the cash up' ((Ask Server 'find(DrnCashDrop).count') -eq '0') $cash
Start-Sleep 6   # A is back on its feet before the next step
Leave-A
$said = Get-Held $p
Check 'H2-04,U6-29' "absent 2: A away, the prop is the host's; B refused physgun, remover and copy, the host not" `
    ($said -match 'owner=host' -and $said -match 'hostHas=True' -and (Test-Refused $said)) $said
# An owned car with nobody in it is stored when its owner leaves (SweepOwnedVehicles).
$left = Wait-Ask Server 'find(DrnOwnedCarGuard).where(''Account'', A).count' '^0$' 10
Check 'H2-04' 'absent 2: A away, the empty car is stored, so nobody can reach it' ($left -eq '0') "cars out: $left"
Check 'H2-04' 'absent 2: A away, B''s Stack and Align are refused on the prop' ($said -match 'bStack=False bAlign=False') $said
# 10. The addon's own guards while A is away (needs absent-addon-rule.patch). B's own chair is the control.
function Get-Guards([string]$id) { Invoke-Script Server "$PSScriptRoot\absent-guards.cs" @{ ID = $id; WHO = "$($Mp.B)" } }
$null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$own = Ask Server "find(Ownable).where('Owner.SteamId', Bs).last.GameObject.Id"
$said = Get-Guards $own
Check 'H2-04' 'absent 10: control - the guards allow B on B''s own prop' ($said -match 'stack=True blueprint=True wire=True ruleEdit=True ruleCopy=True') $said
$said = Get-Guards $p
Check 'H2-04' 'absent 10: A away, B is refused Stack, Blueprint, the wire guard and the addon rule on A''s prop' ($said -match 'stack=False blueprint=False wire=False ruleEdit=False ruleCopy=False') $said
See 'H2-04' 'absent 10: the guards are called directly; the real Stack, Blueprint and wire tools and the "not yours" notice are not covered.'
See 'H2-04' 'absent 2: the admin half is not covered; neither test player is a Sandbox admin.'

Return-A 'the first time'
$c = Get-CarOut   # taken out again: it was stored while A was away
foreach ($thing in @(@('prop', $p), @('car', $c))) {
    $said = Get-Held $thing[1]
    Check 'H2-04' "absent 3: back, A owns the $($thing[0]) again and B is still refused" ($said -match 'owner=A' -and $said -match 'aHas=True aMay=True' -and (Test-Refused $said)) $said
}
$said = Get-Held $p
Check 'H2-04' 'absent 3: A may Stack and Align the prop' ($said -match 'aStack=True aAlign=True') $said

# 4. A party grant keeps working while A is away, and ends when B leaves the party.
$null = Ask A "GameManager.RequestPartyCreate('Away', new)"
Start-Sleep 2
$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Start-Sleep 2
$null = Ask A 'GameManager.RequestPartyPermissions(3, new)'
Start-Sleep 2
Leave-A
$said = Get-Held $p
Check 'H2-04' 'absent 4: A away, B in A''s party keeps physgun and tool on the prop' ($said -match 'bHas=True bMay=True') $said
$null = Ask B 'GameManager.RequestPartyLeave(new)'
Start-Sleep 3
$said = Get-Held $p
Check 'H2-04' 'absent 4: after leaving the party B has nothing' ($said -match 'bHas=False bMay=False') $said
Return-A 'after the party step'

# 6. B sits in A's car (vehicles grant only) and A leaves.
$c = Get-CarOut
Set-Grant 16
$seat = "find(DrnOwnedCarGuard).where('Account', A).first.component('FourWheelVehicle').Seat"
$null = Ask B "stand($seat)"
$null = Ask B "press($seat)"
Start-Sleep 3
$sat = Ask Server "$seat.IsOccupied"
Leave-A
$said = Get-Held $c
$still = Ask Server "$seat.IsOccupied"
Check 'H2-04' 'absent 6: A away with B in the car, the car is the host''s and B is refused tools and remover' `
    ($sat -eq 'True' -and $still -eq 'True' -and $said -match 'owner=host' -and $said -match 'bHas=False' -and $said -match 'bRemove=False') "sat $sat, still $still; $said"
$null = Ask B "$seat.AskToLeave(me.Controller)"
Start-Sleep 3
Return-A 'with the car'
$said = Get-Held $c
Check 'H2-04' 'absent 6: A owns the car again' ($said -match 'owner=A' -and (Ask Server 'find(DrnOwnedCarGuard).where(''Account'', A).count') -eq '1') $said
Set-Grant 0

# 5. Stale owner: a world saved with A's props, loaded on a restarted server, where A's saved connection no longer exists.
$saved = Ask Server "SaveSystem.Save('drn-absent.sav')"
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
$null = Restart-Server
foreach ($who in 'A', 'B') { Check 'H2-04' "absent 5: $who rejoins the restarted server" (Restart-Client $who) '' }
$series = @(foreach ($who in 'A', 'B') { Start-PictureSeries $who 'world-load' })
$loaded = Ask Server "SaveSystem.Load('drn-absent.sav')"
Start-Sleep 25   # the load itself, well over the 3 s the check waits after it
foreach ($one in $series) { Stop-PictureSeries $one }
Check-Hud 'the world load'
$said = Get-Held $p
Check 'H2-04' 'absent 5: after a load B is refused on A''s prop, which is the city''s or the host''s' `
    ($saved -eq 'True' -and $loaded -eq 'True' -and ($said -match 'owner=host' -or $said -match 'city=True') -and $said -match 'bHas=False') "saved $saved, loaded $loaded; $said"
