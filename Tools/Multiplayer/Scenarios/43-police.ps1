# Rows: R-47, R-49, B-26. Officer equipment, warrants as both clients see them, the baton and a fine.
# Setup: police
$nameA = Ask Server 'conn(A).DisplayName'
$nameB = Ask Server 'conn(B).DisplayName'
$null = Ask A 'watch(GameManager.GovernmentResultReply)'
$null = Send-Console A "rp_warrant $nameB robbery 5"
Expect-Soon 'R-47' 'a civilian cannot put out a warrant' { Ask A 'seen(GameManager.GovernmentResultReply)' } 'NotAuthorized' 18
Expect 'R-49' 'B is on duty as police' (Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))') 'True'
$kit = Ask Server "player(B).component('PlayerInventory').Weapons.pick('GameObject')"
Expect 'R-49' 'the officer carries handcuffs and a baton' $kit 'cuff.*baton|baton.*cuff'
$reply = 'GameManager.GovernmentResultReply'
foreach ($who in 'A', 'B') { $null = Ask $who "watch($reply)" }

$null = Send-Console B "rp_warrant $nameA robbery 1"
Expect-Soon 'R-47' 'an officer puts out a warrant' { Ask Server 'GameManager.Current.IsWanted(A)' } 'True' 18
Expect 'R-47' 'the wanted player''s client lists it' (Wait-Ask A 'DrnWanted.IsWanted(A)' 'True' 6) 'True'
Expect-Soon 'R-47' 'the officer''s client lists it' { Ask B 'DrnWanted.All.pick(''Account'')' } $Mp.A
$null = Send-Console B "rp_warrant $nameA again 1"
Expect-Soon 'R-47' 'a second warrant is refused' { Ask B "seen($reply)" } 'AlreadyActive' 18
See 'R-47' 'Scoreboard and HUD show A as wanted on both clients, and the police get the warrant alert.'
# With no warrant there is nothing to expire.
if ((Ask Server 'GameManager.Current.IsWanted(A)') -eq 'True') {
    Expect 'R-47' 'the warrant expires' (Wait-Ask Server 'GameManager.Current.IsWanted(A)' 'False' 90) 'False'
    Expect 'R-47' 'the expiry reaches the clients' (Wait-Ask A 'DrnWanted.IsWanted(A)' 'False' 90) 'False'
}

$null = Ask B 'stand(player(A))'
Start-Sleep 2
$health = Ask Server 'player(A).Health'
$null = Ask B "GameManager.PoliceWeaponRequest('Stun', conn(A).Id, '')"
$stun = Wait-Ask A 'DrnStun.SecondsLeft' '^[1-9]|^0\.[1-9]' 3
Check 'R-49' 'the baton stuns A on A''s client only' ($stun -match '^[1-9]|^0\.[1-9]' -and (Ask B 'DrnStun.SecondsLeft') -eq '0') "A $stun"
Check 'R-49' 'the baton does no damage' ($stun -match '^[1-9]|^0\.[1-9]' -and $health -match '^\d' -and (Ask Server 'player(A).Health') -eq $health) $health
See 'R-49' 'Real attack presses: handcuffs arrest the player aimed at, the baton stuns, A cannot move while stunned.'

$money = Get-Money A; $city = [long](Ask Server 'Businesses.Treasury')
$null = Send-Console B "rp_fine $nameA 50 scripted"
Start-Sleep 4
$now = Get-Money A
Check 'B-26' 'a fine leaves the player''s bank and reaches the treasury' ($now.Bank -eq $money.Bank - 50 -and [long](Ask Server 'Businesses.Treasury') -eq $city + 50) "bank $($money.Bank) -> $($now.Bank); treasury was $city; $(Ask B "seen($reply)")"

# A warrant ends with the arrest.
$null = Send-Console B "rp_warrant $nameA robbery 5"
Start-Sleep 3
$null = Ask B 'stand(player(A))'
Start-Sleep 2
Expect-Soon 'R-47' 'A is wanted before the arrest' { Ask Server 'GameManager.Current.IsWanted(A)' } 'True' 10
$null = Send-Console B "rp_arrest $nameA warrant"
Start-Sleep 4
Expect 'R-47' 'the arrest clears the warrant' (Ask Server 'GameManager.Current.IsWanted(A)') 'False'
$null = Send-Console B "rp_release $nameA"
Start-Sleep 4
