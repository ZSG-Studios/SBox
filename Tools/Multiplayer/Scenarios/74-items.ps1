# Rows: D-12, P-11, and a reconnect in the middle of a purchase. B buys, drops and A picks up; then B disconnects just after confirming.
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
function Get-Apples([string]$who) {
    $null = Ask $who "DrnLoadout.Read(0, '', false, false)"
    Start-Sleep 3
    $n = 0; foreach ($m in [regex]::Matches((Ask $who "DrnLoadout.Items.where('Id', 'apple').pick('Count')"), '\d+')) { $n += [int]$m.Value }
    $n
}
function Get-Total([string]$who) { $m = Get-Money $who; $m.Bank + $m.Cash }
function Get-AppleQuote {
    $null = Ask B "stand($site)"
    $null = Ask B 'watch(GameManager.StoreReviewReply)'
    $null = Ask B "GameManager.Current.RequestStoreSession($site.GameObject.Id)"
    Start-Sleep 2
    $null = Ask B "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
    Start-Sleep 3
    , @((Ask B 'seen(GameManager.StoreReviewReply)') -split ' ~ ')
}

$quote = Get-AppleQuote
if ($quote.Count -ne 4) { Check 'D-12' 'B gets a price for an apple' $false ($quote -join ' '); return }
$null = Ask B "GameManager.Current.RequestStoreConfirm('$($quote[3])')"
Start-Sleep 3
$held = Get-Apples B
$aHeld = Get-Apples A
$null = Ask B "GameManager.RequestItemDrop(new, 'drn.apple', 1)"
Start-Sleep 3
$drop = Ask Server 'find(DrnItemDrop).last.GameObject.Id'
$null = Ask A 'stand(find(DrnItemDrop).last)'
Start-Sleep 2
See 'P-11' 'screenshot verdict, drop: A''s picture shows the dropped apple on the ground.'
$null = Ask A 'stand(find(DrnItemDrop).last)'
$null = Ask A "GameManager.RequestItemPickup('$drop')"
Start-Sleep 3
$null = Ask A "GameManager.RequestItemPickup('$drop')"
Start-Sleep 3
$left = Get-Apples B
$gained = (Get-Apples A) - $aHeld
Check 'D-12' 'one apple leaves B and reaches A exactly once' ($held -ge 1 -and $left -eq $held - 1 -and $gained -eq 1) "B $held -> $left, A gained $gained, drop $drop"
See 'P-11' 'screenshot verdict, pickup: the apple is gone from the ground.'

# Disconnect right after confirming: B is either charged and has the apple, or neither.
$quote = Get-AppleQuote
$money = Get-Total B
$apples = Get-Apples B
$null = Ask B "stand($site)"
$null = Ask B "GameManager.Current.RequestStoreConfirm('$($quote[3])')"
$back = Restart-Client B
Start-Sleep 6
$paid = $money - (Get-Total B)
$got = (Get-Apples B) - $apples
Check 'B-04' 'a reconnect during a purchase loses and duplicates nothing' ($back -and (($paid -eq [int]$quote[2] -and $got -eq 1) -or ($paid -eq 0 -and $got -eq 0))) "paid $paid of $($quote[2]), apples gained $got"
$null = Ask B "GameManager.Current.RequestStoreConfirm('$($quote[3])')"
Start-Sleep 4
Check 'B-04' 'the old code buys nothing more after rejoining' (($money - (Get-Total B)) -eq $paid -and ((Get-Apples B) - $apples) -eq $got) ''
