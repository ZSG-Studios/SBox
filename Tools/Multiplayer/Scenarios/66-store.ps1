# Rows: P-11, B-48, D-23, B-04, B-03, B-27. Both buy at the same NPC store at the same moment, then staff offers to a player.
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
foreach ($who in 'A', 'B') {
    $null = Ask $who "stand($site)"
    $null = Ask $who 'watch(GameManager.StoreReviewReply)'
    $null = Ask $who 'watch(GameManager.StoreRefused)'
    $null = Ask $who "GameManager.Current.RequestStoreSession($site.GameObject.Id)"
    Start-Sleep 1
    $null = Ask $who "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
}
Start-Sleep 3
$review = @{}
foreach ($who in 'A', 'B') { $review[$who] = @((Ask $who 'seen(GameManager.StoreReviewReply)') -split ' ~ ') }
Check 'P-11' 'both get a price for an apple' ($review.A.Count -eq 4 -and $review.B.Count -eq 4) "A $($review.A -join ' / '); B $($review.B -join ' / '); refused: $(Ask A 'seen(GameManager.StoreRefused)')"
See 'P-11' 'screenshot verdict, store and vendor: both pictures show the general store''s clerk or counter and the apple''s price.'
if ($review.A.Count -eq 4 -and $review.B.Count -eq 4) {
    $a0 = Get-Money A; $b0 = Get-Money B
    $city0 = [long](Ask Server 'Businesses.Treasury')
    $confirmA = "GameManager.Current.RequestStoreConfirm('$($review.A[3])')"
    $confirmB = "GameManager.Current.RequestStoreConfirm('$($review.B[3])')"
    $null = Invoke-Race $confirmA $confirmB
    Start-Sleep 3
    # Taken before the second confirmation, so the race itself must have charged both.
    $ar = Get-Money A; $br = Get-Money B
    $null = Ask A $confirmA
    $null = Ask B $confirmB
    Start-Sleep 3
    $a1 = Get-Money A; $b1 = Get-Money B
    $paidA = $a0.Bank + $a0.Cash - $a1.Bank - $a1.Cash
    $paidB = $b0.Bank + $b0.Cash - $b1.Bank - $b1.Cash
    Check 'P-11,B-48' 'each is charged the quoted price once, also after confirming again' ($paidA -eq [int]$review.A[2] -and $paidB -eq [int]$review.B[2]) "A paid $paidA of $($review.A[2]), B paid $paidB of $($review.B[2])"
    $city1 = [long](Ask Server 'Businesses.Treasury')
    $racedA = $a0.Bank + $a0.Cash - $ar.Bank - $ar.Cash
    $racedB = $b0.Bank + $b0.Cash - $br.Bank - $br.Cash
    Check 'B-04' 'two racing buyers each pay once' ($racedA -gt 0 -and $racedB -gt 0 -and $paidA -eq $racedA -and $paidB -eq $racedB) "race: A $racedA, B $racedB; after confirming again: A $paidA, B $paidB"
    # the city takes the markup only (the same on both apples); the rest is the shop's cost
    $cut = $city1 - $city0
    Check 'B-03,B-27' 'the city treasury receives the markup of both unowned sales once' ($cut -gt 0 -and $cut -lt $paidA + $paidB -and $cut % 2 -eq 0) "treasury $city0 -> $city1 for $($paidA + $paidB) paid"
}

# Staff offer to a player: A runs the store and offers B an apple.
$id = 'downtown.general_2'
$bought = Buy-Store
$owner = Ask Server "GameManager.businessBook.Get('$id').Owner"
Check 'B-05' 'A buys North Market''s building and owns the store' ($owner -eq $Mp.A) "owner $owner; $bought"
# Stock the shelf from a funded account, or a refusal for want of stock is the right answer.
$null = Ask A "GameManager.RequestBusinessDeposit('$id', 200, new)"
Start-Sleep 2
Start-Sleep 3
$null = Ask A "stand($site)"
$null = Send-Console A "rp_business_duty $id on"
Start-Sleep 3
$null = Send-Console A 'rp_store_restock drn.apple 3'
Start-Sleep 8
$null = Ask A 'watch(GameManager.StoreTradeResult)'
$null = Ask A "GameManager.RequestStoreTrade(Bs, 'drn.apple', new)"
Start-Sleep 3
$result = Ask A 'seen(GameManager.StoreTradeResult)'
Check 'D-23' 'staff can send another player an offer' ($result -match '~ None ~') $result
$null = Send-Console A "rp_business_duty $id off"
See 'D-23,B-48' 'B accepts an offer on screen; the price, the sales cut and the trade time and distance settings.'
