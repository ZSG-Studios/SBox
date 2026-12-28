# Rows: B-25, R-46, R-72, R-78, P-18, U4-20, D-71, B-26, R-50. B goes on duty as police and takes A into custody.
# Setup: police
$nameA = Ask Server 'conn(A).DisplayName'
$duty = Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))'
Expect 'B-25' 'B is on duty as police' $duty 'True'
if ($duty -eq 'True') {
    $null = Ask B 'stand(player(A))'
    Start-Sleep 2
    $null = Send-Console B "rp_arrest $nameA test"
    Start-Sleep 5
    $custody = Ask Server 'GameManager.Current.ReadCustody(conn(A))'
    Expect 'P-18,U4-20,D-71' 'A is in custody' $custody 'Item1=[1-9]'
    Check 'R-46' 'a detained player holds no weapon' ((Ask Server "player(A).component('PlayerInventory').ActiveWeapon") -eq 'null') (Ask Server "player(A).component('PlayerInventory').ActiveWeapon")
    $cell = Ask Server 'player(A).WorldPosition'
    $null = Ask Server 'kill(A)'
    Start-Sleep 10
    Expect 'R-72' 'A respawns still in custody' (Ask Server 'GameManager.Current.ReadCustody(conn(A))') 'Item1=[1-9]'
    $back = Restart-Client A
    Start-Sleep 6
    Check 'P-18' 'custody survives a reconnect' ($back -and (Ask Server 'GameManager.Current.ReadCustody(conn(A))') -match 'Item1=[1-9]') "at death $cell, now $(Ask Server 'player(A).WorldPosition')"
    $null = Send-Console B "rp_release $nameA"
    Start-Sleep 5
    Check 'R-78' 'police release A' ((Ask Server 'GameManager.Current.ReadCustody(conn(A))') -notmatch 'Item1=[1-9]|^ERR') (Ask Server 'player(A).WorldPosition')
    Check 'R-46' 'A can hold a weapon again after release' ((Ask Server "player(A).component('PlayerInventory').Weapons.count") -match '^[1-9]') ''
    See 'D-71' 'The cell door is locked to A and A was moved to the release point.'
    $money = Get-Money A
    $null = Ask B 'stand(player(A))'
    Start-Sleep 2
    $null = Send-Console B "rp_fine $nameA 10 test"
    Start-Sleep 4
    $after = Get-Money A
    See 'B-26' "Police fine of 10: A had $($money.Bank)+$($money.Cash), now $($after.Bank)+$($after.Cash). A may have to accept it; check the treasury."
}
$null = Send-Console B 'rp_business_duty drn.police off'
See 'R-50' 'Two prisoners to a cell needs a third player.'
