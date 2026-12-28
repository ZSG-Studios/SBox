# Rows: P-19, U4-17, R-47, P-18, B-29, B-31, U4-03. A two-candidate Mayor election, then what the Mayor can do.
# Setup: nooffice
$ballot = Open-Ballot
Require 'P-19' 'two nominations open a ballot' $ballot $Mp.ElectionNote
See 'U4-19' 'Both clients show the open ballot (rp_ballot) with the same two names; the ballot id is kept on the server only.'
$code = $ballot -replace '-', ''
foreach ($who in 'A', 'B') { $null = Ask $who "GameManager.Vote('$code', 1)"; Start-Sleep 1 }
Require 'P-19,B-29' 'A wins the election' ((Wait-Ask Server 'GameManager.officeHolder' "$($Mp.A)" 40) -eq $Mp.A)

$null = Ask B 'listen'
$null = Send-Console A 'rp_announce harbourtest'
Start-Sleep 3
$heard = Ask B 'heard'
See 'P-19,U4-17' "B sees the Mayor's announcement banner (B's chat recorded: $heard)."
Start-Sleep 1
$null = Ask B "GameManager.Vote('$code', 2)"
Start-Sleep 3
Expect 'U4-19' 'a vote on the closed ballot changes nothing' (Ask Server 'GameManager.officeHolder') "^$($Mp.A)$"
Expect 'C-08,U4-03' 'the Mayor''s message is saved in B''s messages' (Ask B 'DrnComms.State.Mail.pick(''Body'')') 'harbourtest'

$count = "find(Ownable).where('Owner.SteamId', Bs).count"
$had = [int](Ask Server $count)
$null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$canSpawn = [int](Ask Server $count) -gt $had
$null = Send-Console A 'rp_emergency lockdown 5 drill'
Expect-Soon 'P-18,U4-17' 'the Mayor declares a lockdown' { Ask Server 'GameManager.emergency' } 'Lockdown' 18
$before = [int](Ask Server "find(Ownable).where('Owner.SteamId', Bs).count")
$null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
Check 'P-18' 'lockdown stops a player spawning a prop' ($canSpawn -and [int](Ask Server $count) -eq $before) "spawned before the lockdown: $canSpawn"
See 'P-18' 'City doors are locked during the lockdown and open again after it.'

$nameB = Ask Server 'conn(B).DisplayName'
$null = Ask A 'watch(GameManager.GovernmentResultReply)'
$null = Send-Console A "rp_warrant $nameB robbery 5"
Start-Sleep 3
Check 'R-47' 'the Mayor puts out a warrant for B' ((Ask Server 'GameManager.Current.IsWanted(B)') -eq 'True') "name [$nameB]; reply $(Ask A 'seen(GameManager.GovernmentResultReply)')"
$null = Send-Console A "rp_warrant_revoke $nameB"
Expect-Soon 'R-47' 'the warrant is revoked' { Ask Server 'GameManager.Current.IsWanted(B)' } 'False' 17
See 'B-29,B-31,U4-03' 'Mayor sets budget lines in the City page; wages arrive on the next pay tick; demotion and departure messages.'
