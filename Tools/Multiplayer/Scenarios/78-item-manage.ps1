# Rows: U2-11. B buys an apple, protects it, cannot discard it, unprotects it and discards it. The server decides each time.
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
$null = Buy-Store
$null = Ask B "stand($site)"
$null = Ask B 'watch(GameManager.StoreReviewReply)'
$null = Ask B "GameManager.Current.RequestStoreSession($site.GameObject.Id)"
Start-Sleep 2
$null = Ask B "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
Start-Sleep 3
$quote = @((Ask B 'seen(GameManager.StoreReviewReply)') -split ' ~ ')
if ($quote.Count -ne 4) { Check 'U2-11' 'B gets a price for an apple' $false ($quote -join ' '); return }
$null = Ask B "GameManager.Current.RequestStoreConfirm('$($quote[3])')"
Start-Sleep 3
$held = 'GameManager.profiles.Get(conn(B).Id).Inventory'
$key = if ((Ask Server "$held.ContainsKey('drn.apple')") -eq 'True') { 'drn.apple' } else { 'apple' }
$before = Ask Server "$held.at('$key')"
function Remove-OneApple { $null = Ask B "GameManager.RequestInventoryDiscard('$key', 1, '$([guid]::NewGuid().ToString('N'))')"; Start-Sleep 5 }
$null = Ask B "GameManager.SetDiscardProtection('$key', true, false)"
Start-Sleep 3
Remove-OneApple
Expect 'U2-11' 'a protected item is not discarded' (Ask Server "$held.at('$key')") "^$before$"
$null = Ask B "GameManager.SetDiscardProtection('$key', false, false)"
Start-Sleep 3
Remove-OneApple
$after = Ask Server "$held.at('$key')"
Check 'U2-11' 'once unprotected one is discarded' ($before -match '^\d+$' -and ($(if ($after -match '^\d+$') { [int]$after } else { 0 })) -eq [int]$before - 1) "$key $before -> $after"
See 'U2-11' 'Inventory page: protect switch, give preview, discard with its confirm row and refusal reason.'
