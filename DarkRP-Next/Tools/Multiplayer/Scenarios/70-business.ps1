# Rows: B-01, B-07, B-08, B-09, B-14, B-15, U5-22
# Setup: store
$id = 'downtown.general_2'
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
$members = "GameManager.businessBook.Get('$id').Members.pick('Account')"
$bought = Buy-Store
$null = Ask A "GameManager.RequestBusinessInvite('$id', B, 'clerk', new)"
Start-Sleep 3
$null = Send-Console B "rp_business_accept $id"
Start-Sleep 3
$hired = (Ask Server $members) -match $Mp.B
Check 'B-07,B-01' 'A hires B by invite and accept' $hired "members $(Ask Server $members); door $bought"
if (!$hired) { return }
# The clerk's own Use point: there while the clerk serves, removed the moment the clerk starts to leave.
$clerk = "find(DrnStoreUse,'drn_store_clerk $id')"
function Get-Clerks { Ask Server "$clerk.count" }
Expect-Soon 'B-15' 'an NPC clerk serves the store before anyone is on duty' { Get-Clerks } '^1$' 20
# B goes to the counter first, then A faces the clerk and stays there: A's pictures are the ones to judge.
$null = Ask B "stand($site)"
$null = Ask A "stand($clerk)"
Start-Sleep 2
See 'B-15' 'screenshot verdict, before duty: A sees the NPC clerk behind the counter.'
$null = Send-Console B "rp_business_duty $id on"
Expect-Soon 'B-08,B-14,B-15' 'B goes on duty at the store and the NPC clerk leaves' { Ask Server "$site.Mode" } '^Staffed$' 25
See 'B-15' 'screenshot verdict, just after duty: A sees the clerk walking out the back, or already gone.'
# The walk is at most 10 s.
Start-Sleep 12
Check 'B-15' 'no NPC clerk serves while staff are on duty' ((Get-Clerks) -eq '0') (Get-Clerks)
See 'B-15' 'screenshot verdict, staff on duty: the NPC clerk is no longer at the counter.'
$null = Send-Console B "rp_business_duty $id off"
$away = [Diagnostics.Stopwatch]::StartNew()
Start-Sleep 30
Check 'B-14,B-15' 'halfway through the grace time the clerk is still away' ((Get-Clerks) -eq '0') "$(Ask Server "$site.Mode"), clerks $(Get-Clerks), $([int]$away.Elapsed.TotalSeconds) s after duty off"
See 'B-15' 'screenshot verdict, during grace: the counter is still empty.'
Expect-Soon 'B-14,B-15' 'the NPC clerk is back after the 60 s grace' { Ask Server "$site.Mode" } '^(City|OwnerAway)$' 55
$back = [int]$away.Elapsed.TotalSeconds
Expect-Soon 'B-15' 'a clerk serves again' { Get-Clerks } '^1$' 10
Check 'B-15' 'the clerk did not return before the grace time was over' ($back -ge 55) "$back s after duty off"
Start-Sleep 2
See 'B-15' 'screenshot verdict, after grace: A sees an NPC clerk behind the counter again.'
$null = Ask A "GameManager.RequestBusinessFire('$id', B, new)"
Start-Sleep 3
Check 'B-07' 'A fires B' ((Ask Server $members) -notmatch "$($Mp.B)|^ERR") (Ask Server $members)
See 'B-09' 'B sells an item to A while on duty: B''s cut goes to B''s bank, the rest to the business account.'
