# Rows: P-19, B-29, B-31, B-48, B-50 (licence only). A is elected, sets the budget, a funded doctor is paid, permits and
# a demotion vote. Ends with A reconnecting, which leaves office, so 67-election starts clean.
# Setup: nooffice
$gov = "$($Mp.Data)\government.json"
$was = Get-Content -LiteralPath $gov -Raw
Set-ServerData 'government.json' '{"LockdownLocksCityDoors":true,"LockdownBlocksSpawning":true,"DemoteMinPlayers":2,"DemoteSeconds":20,"AutoElection":false}'
Set-ServerData 'business.json' '{"PayIntervalSeconds":30}'
$null = Send-Console Server 'rp_government_reload'
$null = Send-Console Server 'rp_business_reload'
$nameB = Ask Server 'conn(B).DisplayName'
$ballot = Open-Ballot
Require 'P-19' 'two nominations open a ballot' $ballot $Mp.ElectionNote
Send-Votes $ballot
Require 'P-19' 'A wins the election' ((Wait-Ask Server 'GameManager.officeHolder' "$($Mp.A)" 40) -eq $Mp.A)

# Permits, with nobody on duty to issue them.
$null = Ask B 'watch(GameManager.GovernmentResultReply)'
$money = Get-Money B
$null = Send-Console B 'rp_permit_apply gun 500 0'
Start-Sleep 4
$now = Get-Money B
Check 'B-50' 'B buys a gun licence at the desk' ((Ask Server "GameManager.Current.HasPermit(B, 'gun')") -eq 'True' -and ($money.Bank + $money.Cash) - ($now.Bank + $now.Cash) -eq 500) "$(Ask B 'seen(GameManager.GovernmentResultReply)')"
$null = Send-Console B 'rp_permit_apply gun 500 0'
Expect-Soon 'B-50' 'a second licence is refused' { Ask B 'seen(GameManager.GovernmentResultReply)' } 'AlreadyHeld' 18
$null = Send-Console A "rp_permit_revoke $nameB gun"
Expect-Soon 'B-50' 'the Mayor revokes it' { Ask Server "GameManager.Current.HasPermit(B, 'gun')" } 'False' 18

# Budget: B is refused, the Mayor funds the hospital and B is told.
$null = Ask B 'watch(GameManager.BusinessResultReply)'
$null = Invoke-Script B "$PSScriptRoot\budget.cs" @{ TAX = '5'; TARGET = 'drn.hospital'; AMOUNT = '500' }
Expect-Soon 'B-29' 'only the Mayor can change the budget' { Ask B 'seen(GameManager.BusinessResultReply)' } 'NotMayor' 18
$null = Ask A 'watch(GameManager.BusinessResultReply)'
$null = Invoke-Script A "$PSScriptRoot\budget.cs" @{ TAX = '5'; TARGET = 'drn.hospital'; AMOUNT = '500' }
Start-Sleep 3
$set = Ask A 'seen(GameManager.BusinessResultReply)'
Expect 'B-29' 'the Mayor funds the hospital' $set 'Budget ~ None'
Expect 'B-29' 'the budget change is told to the city' (Ask B 'DrnComms.State.Mail.pick(''Body'')') 'city budget'

# A heads the hospital, hires B as a doctor; the next pay tick pays B's wage from the funded account.
$null = Send-Console Server "rp_business_setowner drn.hospital $($Mp.A)"
Start-Sleep 3
$null = Ask A "GameManager.RequestBusinessInvite('drn.hospital', B, 'doctor', new)"
Start-Sleep 3
$null = Send-Console B 'rp_business_accept drn.hospital'
Start-Sleep 3
$null = Ask Server "Businesses.SetSite('drn.hospital', player(B).WorldPosition)"
$null = Send-Console B 'rp_business_duty drn.hospital on'
Expect-Soon 'B-31,B-48' 'B is on duty as a doctor' { Ask Server "Businesses.OnDutyCount('drn.hospital')" } '^[1-9]' 18
$money = Get-Money B; $city = [long](Ask Server 'Businesses.Treasury')
$mark = Get-LogMark
$null = Wait-Until { (Get-Money B).Bank -gt $money.Bank -and [long](Ask Server 'Businesses.Treasury') -lt $city } 45
$now = Get-Money B
Check 'B-31,B-48' 'the funded doctor is paid on the next tick' ($now.Bank -gt $money.Bank -and [long](Ask Server 'Businesses.Treasury') -lt $city) "B bank $($money.Bank) -> $($now.Bank)"
Check 'B-29' 'the funding comes out of the treasury' ([long](Ask Server 'Businesses.Treasury') -lt $city) "treasury was $city; $((Get-ServerLog $mark 'budget|wage|payroll') -join ' / ')"
# Shot: the wage as B sees it.
$null = Ask B "DrnMenu.ShowPage('payments')"
Start-Sleep 2
See 'B-31' 'screenshot verdict, B''s picture: the Payments page with the doctor wage just received and the raised bank balance.'
$null = Ask B 'DrnMenu.Toggle()'
$null = Send-Console B 'rp_business_duty drn.hospital off'
$null = Ask A "GameManager.RequestBusinessFire('drn.hospital', B, new)"
Start-Sleep 2
$null = Send-Console Server 'rp_business_setowner drn.hospital 0'

# Demotion vote. With two players only one may vote, short of the two ballots needed, so it must not pass.
$null = Ask B "GameManager.RoleplayCommand('courier')"
Start-Sleep 4
$job = Get-PlayerJob B
$null = Ask A 'watch(GameManager.GovernmentResultReply)'
$null = Send-Console A "rp_demote $nameB scripted-reason"
Expect-Soon 'P-19' 'the Mayor starts a demotion vote' { Ask A 'seen(GameManager.GovernmentResultReply)' } 'Demote ~ None' 18
$null = Send-Console B 'rp_demote_vote no'
Start-Sleep 3
Check 'P-19' 'the player facing the vote cannot vote' ((Ask B 'seen(GameManager.GovernmentResultReply)') -notmatch 'DemoteVote ~ None|^ERR') (Ask B 'seen(GameManager.GovernmentResultReply)')
Start-Sleep 22
Check 'P-19' 'too few ballots leave the job as it was' ($job -match 'courier' -and (Get-PlayerJob B) -eq $job) "$job -> $(Get-PlayerJob B)"
$null = Ask B "GameManager.RoleplayCommand('citizen')"

Set-ServerData 'government.json' $was
# An empty object restores the defaults; a missing file is refused on reload.
Set-ServerData 'business.json' '{}'
$null = Send-Console Server 'rp_government_reload'
$null = Send-Console Server 'rp_business_reload'
$back = Restart-Client A
Start-Sleep 6
Check 'P-19' 'the office is empty once the Mayor leaves' ($back -and (Ask Server 'GameManager.officeHolder') -eq '0') ''
See 'P-19,B-29' 'City page: budget editor, ballot pending against voted, demotion vote card.'
