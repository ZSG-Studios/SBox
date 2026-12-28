# Rows: B-05, D-23. Buying a shop's building makes you its owner; selling the building gives the shop back.
$door = "find(DrnPropertyDoorStatus).where('GroupId', 'downtown.trade_singlesite161').first"
$id = 'downtown.armour_1'
$shop = "GameManager.businessBook.Get('$id').Owner"
Expect 'B-05' 'the armour depot starts unowned' (Ask Server $shop) '^(0|null)$'
$mark = Get-LogMark
$quote = Buy-Door B $door
$owner = Ask Server "$door.OwnerSteamId"
Check 'B-05' 'B buys the armour depot building' ($owner -eq $Mp.B) "owner $owner; quote $quote"
if ($owner -ne $Mp.B) { return }
$null = Wait-Until { Get-ServerLog $mark 'premises downtown\.trade_singlesite161 owner is now' } 20
Expect 'B-05' 'B now owns the armour shop' (Ask Server $shop) "^$($Mp.B)$"
$blocked = Buy-Door A $door
Check 'B-05' 'A cannot buy the building from under B' ((Ask Server "$door.OwnerSteamId") -eq $Mp.B -and $blocked -match ' ~ ' -and $blocked -notmatch '~ None$') $blocked

$null = Ask B "stand($door)"
$null = Ask B 'watch(GameManager.PropertyReleaseReply)'
$null = Ask B 'GameManager.RequestPropertyRelease(new)'
Start-Sleep 3
$offer = @((Ask B 'seen(GameManager.PropertyReleaseReply)') -split ' ~ ')
if ($offer.Count -eq 5 -and $offer[4] -eq 'None') {
    $null = Ask B "GameManager.ConfirmPropertyRelease('$($offer[1])')"
    Start-Sleep 6
}
$null = Wait-Until { (Ask Server $shop) -match '^(0|null)$' } 20
Expect 'B-05' 'selling the building takes the shop back' (Ask Server $shop) '^(0|null)$'
See 'B-05,D-23' 'The shop screen shows B as owner while the building is owned, and no manager screen after the sale.'
