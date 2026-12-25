# Rows: B-10, B-28, B-29 (Businesses M1). A wage above the shop's balance is not paid, then paid once when A funds it.
# Setup: store
$id = 'downtown.general_2'
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
$null = Buy-Store
if ((Ask Server "GameManager.businessBook.Get('$id').Members.pick('Account')") -notmatch $Mp.B) {
    $null = Ask A "GameManager.RequestBusinessInvite('$id', B, 'clerk', new)"
    Start-Sleep 3
    $null = Send-Console B "rp_business_accept $id"
    Start-Sleep 3
}
Set-ServerData 'business.json' '{"PayIntervalSeconds":30}'
$null = Send-Console Server 'rp_business_reload'
$balance = "Businesses.Balance('$id')"
$before = [long](Ask Server $balance)
$wage = $before + 500
$null = Ask A "GameManager.RequestBusinessEditRole('$id', 'clerk', 10, $wage, 6, new)"
$null = Ask B "stand($site)"
$null = Send-Console B "rp_business_duty $id on"
Start-Sleep 40   # a whole pay tick has to pass with nothing paid
$unpaid = [long](Ask Server $balance)
Check 'B-10,B-28' 'a wage above the balance is not paid' ($unpaid -eq $before) "balance $before -> $unpaid, wage $wage"
Check 'B-28' 'the shop raises its wage warning' ((Ask Server 'GameManager.Current.wageWarnings') -match [regex]::Escape($id)) (Ask Server 'GameManager.Current.wageWarnings')
$null = Ask A "GameManager.RequestBusinessDeposit('$id', 500, new)"
$null = Wait-Until { [long](Ask Server $balance) -ne $before + 500 } 45
Start-Sleep 35   # one more tick, which must pay nothing
$after = [long](Ask Server $balance)
Check 'B-10,B-29' 'once funded, B is paid once and no more' ($after -eq $before + 500 - $wage) "balance $unpaid + 500 deposit -> $after after two pay ticks, wage $wage"
$null = Send-Console B "rp_business_duty $id off"
$null = Ask A "GameManager.RequestBusinessEditRole('$id', 'clerk', 10, 0, 6, new)"
Set-ServerData 'business.json' '{}'
$null = Send-Console Server 'rp_business_reload'
See 'B-28' 'A''s Business page shows the unpaid-wage warning.'
See 'B-29' 'The Mayor sets the police officer wage on the budget screen; a hired officer on duty gets it at the next pay. Not scripted: it needs a sitting Mayor and a third player or a role change.'
