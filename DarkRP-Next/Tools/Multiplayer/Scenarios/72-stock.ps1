# Rows: D-23, B-17, U4-09 (Businesses M2). A sells B an offered apple; a restock sent by courier stocks the shelf once.
# Setup: store
$id = 'downtown.general_2'
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
$stock = "GameManager.Current.storeSpawns.where('Site.GameObject', 'general_2').first.Stock.Units('drn.apple')"
. "$PSScriptRoot\..\Input\Drive.ps1"
$null = Buy-Store
$null = Ask A "GameManager.RequestBusinessDeposit('$id', 500, new)"
$null = Ask A "stand($site)"
$null = Send-Console A "rp_business_duty $id on"
Start-Sleep 5
$null = Send-Console A 'rp_store_restock drn.apple 3'
Start-Sleep 6
$had = [int](Ask Server $stock)
# Focused, so the offer can open the store screen on B and the HUD is drawn.
Enter-Focus B
$null = Ask B "stand($site)"
$null = Ask A "GameManager.RequestStoreTrade(Bs, 'drn.apple', new)"
Start-Sleep 3
See 'B-17' 'B: the store screen opened by A''s offer, with the apple and its price.'
$money = Get-Money B
$null = Ask B 'watch(GameManager.StoreReviewReply)'
$null = Ask B "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
Start-Sleep 3
$quote = @((Ask B 'seen(GameManager.StoreReviewReply)') -split ' ~ ')
if ($quote.Count -eq 4) {
    $confirm = "GameManager.Current.RequestStoreConfirm('$($quote[3])')"
    $null = Ask B $confirm
    Start-Sleep 3
    $null = Ask B $confirm
    Start-Sleep 3
}
$now = Get-Money B
$paid = $money.Bank + $money.Cash - $now.Bank - $now.Cash
$left = [int](Ask Server $stock)
Check 'D-23,B-17' 'B accepts the offer: charged once, stock down one' ($quote.Count -eq 4 -and $paid -eq [int]$quote[2] -and $left -eq $had - 1) "paid $paid, stock $had -> $left, quote $($quote -join ' / ')"

$null = Drive B 'tap:escape'
Start-Sleep 1
See 'B-17' 'B: the HUD money after buying.'
Enter-Focus A
$null = Drive A 'tap:m', 'click:text=Business'
Start-Sleep 2
See 'D-23' 'A: the Business page shows the store, its owner and its account.'
Exit-Focus A

if ((Ask Server 'find(DrnServicePost).count') -notmatch '^[1-9]') {
    See 'U4-09' 'No courier depot on this map, so restocks arrive at once. Place one (rp_services_place) and rerun.'
} else {
    $had = [int](Ask Server $stock)
    $null = Send-Console A 'rp_store_restock drn.apple 2'
    Start-Sleep 5
    $ordered = [int](Ask Server $stock)
    if ($ordered -eq $had + 2) {
        See 'U4-09' 'The restock arrived at once: courier orders are off on this map.'
    } else {
        $null = Ask A "GameManager.RequestBusinessInvite('$id', B, 'clerk', new)"
        Start-Sleep 3
        $null = Send-Console B "rp_business_accept $id"
        $null = Ask B "stand($site)"
        $null = Send-Console B "rp_business_duty $id on"
        Start-Sleep 5
        $null = Ask B "stand(find(DrnServicePost).where('Kind', 'Dispatcher').first)"
        $null = Ask B 'GameManager.RequestShipmentCollect(new)'
        Start-Sleep 2
        See 'P-11' 'screenshot verdict, shipment carried: B''s picture shows the delivery B is carrying.'
        Start-Sleep 4
        $null = Ask B "stand($site)"
        Start-Sleep 20
        $null = Ask B 'GameManager.RequestCourierHandOver(new)'
        Start-Sleep 4
        $once = [int](Ask Server $stock)
        $null = Ask B 'GameManager.RequestCourierHandOver(new)'
        Start-Sleep 4
        $twice = [int](Ask Server $stock)
        Check 'U4-09' 'B delivers the order and the stock rises once' ($once -eq $had + 2 -and $twice -eq $once) "stock $had, ordered $ordered, delivered $once, again $twice"
        See 'P-11' 'screenshot verdict, shipment delivered: B''s picture no longer shows the delivery.'
        Enter-Focus A
        $null = Drive A 'tap:m', 'click:text=Business', 'click:text=Stock'
        Start-Sleep 2
        See 'U4-09' 'A: the Stock tab shows the delivered apples once.'
        Exit-Focus A
        $null = Send-Console B "rp_business_duty $id off"
        $null = Ask A "GameManager.RequestBusinessFire('$id', B, new)"
    }
}
$null = Send-Console A "rp_business_duty $id off"
$null = Drive B 'blur'
