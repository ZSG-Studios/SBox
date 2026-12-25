# Rows: P-34, U5-20, U5-25, U5-46, U1-31, D-31, D-53, D-56, D-57. A returning player after a server restart and a full game restart:
# items, favourite, hotbars, saved settings, theme, a rebound key and A's saved grant to B; B's spawned prop does not. Leaves the server and both clients up.
function Get-Favourites {
    $null = Ask A 'watch(GameManager.InventoryBrowseReply)'
    $null = Ask A "GameManager.BrowseInventoryRange(new, 0, 32, '', 'favorites', 0)"
    Start-Sleep 3
    @((Ask A 'seen(GameManager.InventoryBrowseReply)') -split ' ~ ')[3]   # how many favourites the server lists
}
function Get-Items {
    $null = Ask A "DrnLoadout.Read(0, '', false, false)"
    Start-Sleep 3
    Invoke-Probe A @('DrnLoadout.Layout', 'DrnLoadout.Items')
}
function Get-Look {
    Invoke-Probe A @("DrnPlayerSettings.Effective('appearance.scale')", "DrnPlayerSettings.Effective('appearance.compact')",
        "DrnControls.Binding('Inventory').Label", 'DrnTheme.ReadMenuPalette().Accent')
}

# A needs something to mark: buy an apple if the inventory is empty.
$items = Get-Items
if ($items[1] -match '^(\[\]|null|ERR)') {
    $site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
    $null = Buy-Store
    $null = Ask A "stand($site)"
    $null = Ask A 'watch(GameManager.StoreReviewReply)'
    $null = Ask A "GameManager.Current.RequestStoreSession($site.GameObject.Id)"
    Start-Sleep 2
    $null = Ask A "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
    Start-Sleep 3
    $quote = @((Ask A 'seen(GameManager.StoreReviewReply)') -split ' ~ ')
    if ($quote.Count -eq 4) { $null = Ask A "GameManager.Current.RequestStoreConfirm('$($quote[3])')"; Start-Sleep 3 }
    $items = Get-Items
}
$product = Ask A 'DrnLoadout.Items.first.Id'
$null = Ask A 'watch(GameManager.ItemFavoriteReply)'
$null = Ask A "GameManager.RequestItemFavorite(new, '$product', true)"
Start-Sleep 3
$favourites = Get-Favourites
$marked = Ask A 'seen(GameManager.ItemFavoriteReply)'
Check 'U5-20' 'A marks an item as a favourite' ($marked -match "~ $([regex]::Escape($product)) ~ True" -and $favourites -match '^[1-9]') "$marked; $favourites listed"
$null = Ask A "DrnLoadout.Send('select', 1, 0, '', null)"
Start-Sleep 2

$applied = Invoke-Script A "$PSScriptRoot\94_settings.cs"
Expect 'U1-31' 'A applies interface scale, compact layout and a key' $applied 'Saved scale=True compact=True key=True'
Expect 'U1-31' 'A applies a colour preset' (Ask A 'DrnTheme.TryApply(DrnTheme.Gray)') 'True'
$look = Get-Look
$items = Get-Items
$money = Get-Money A
$preset = 'PlayerData.For(conn(A)).ClothingPreset'
$null = Ask A 'me.RequestAppearance(2)'
Start-Sleep 3
$tint = Ask Server $preset

# B leaves a prop in the world; it must not come back with the rest.
$null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 5
$spawned = Ask Server "find(Ownable).where('Owner.SteamId', Bs).count"
# Owners are not saved, so a chair that came back would not count as B's: follow this one by id and by place.
$chair = Ask Server "find(Ownable).where('Owner.SteamId', Bs).last.GameObject.Id"

# A grants B physgun, tool, use, doors and vehicles (31); the saved grant must be read back from disk. The last argument
# False leaves party membership out, so only what was saved for B counts.
$given = 'GameManager.partyBook.Given(A, B, false)'
$null = Ask A 'GameManager.RequestPartyGrant(B, 31, new)'
Start-Sleep 3
$granted = Ask Server $given

# First a plain reconnect to the same running host, with items and a hotbar that are not empty. 63-equipment does the
# same for worn armour.
Check 'U5-25' 'A reconnects to the running server' (Restart-Client A) ''
Start-Sleep 5
$back = Get-Items
Check 'U5-25' 'hotbars came back on reconnect' ($back[0] -eq $items[0] -and $back[0] -match 'w:') "$($items[0]) -> $($back[0])"
Check 'U5-25' 'items came back on reconnect' ($back[1] -eq $items[1] -and $back[1] -notmatch '^(\[\]|null|ERR)') "$($items[1]) -> $($back[1])"
$now = Get-Money A
Check 'U5-25' 'bank and cash came back on reconnect' ($now.Bank -ge $money.Bank -and $now.Cash -eq $money.Cash) "$($money.Bank)/$($money.Cash) -> $($now.Bank)/$($now.Cash)"
See 'U5-25' "Character on reconnect: clothing preset $tint before, $(Ask Server $preset) after. It is held for the session only; decide whether 'restore character information' covers it."
$money = $now

# Server restart, then A closes the game and starts it again.
$place = Ask Server "find(Ownable).where('GameObject.Id', '$chair').first.GameObject.WorldPosition"
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
$null = Stop-Instance 'A'
$null = Restart-Server
if ($Mp.Low) { Compress-Run }
$null = Start-TestClient A
Check 'U5-25' 'B rejoins' (Restart-Client B) ''
Start-Sleep 8

$left = Ask Server "find(Ownable).where('Owner.SteamId', Bs).count"
$same = Ask Server "find(Ownable).where('GameObject.Id', '$chair').count"
$there = Ask Server "find(Prop).where('WorldPosition', '$place').count"
Check 'P-34' 'a spawned prop is gone after the restart' ($spawned -match '^[1-9]' -and $chair -match '^[0-9a-f-]{36}$' -and $place -notmatch '^ERR' -and $left -eq '0' -and $same -eq '0' -and $there -eq '0') "before $spawned, after $left; by id $same, at $place $there"

$kept = Ask Server $given
Check 'D-53,D-56,D-57' 'A''s grant to B is kept after the server restart' ($kept -eq $granted -and $granted -match 'Physgun.*Doors.*Vehicles') "$granted -> $kept"

$after = Get-Items
Check 'U5-20,U5-46' 'hotbar layout and selected bar came back' ($after[0] -eq $items[0] -and $after[0] -notmatch '^ERR') "$($items[0]) -> $($after[0])"
Check 'U5-20,U5-25,U5-28' 'items came back, none added or lost' ($after[1] -eq $items[1] -and $after[1] -notmatch '^(\[\]|null|ERR)') "$($items[1]) -> $($after[1])"
$again = Get-Favourites
Check 'U5-20' 'the favourite came back' ($again -eq $favourites -and $again -match '^[1-9]') "$favourites -> $again listed"
$now = Get-Money A
Check 'U5-25' 'bank and cash came back' ($now.Bank -eq $money.Bank -and $now.Cash -eq $money.Cash) "$($money.Bank)/$($money.Cash) -> $($now.Bank)/$($now.Cash)"
$lookAfter = Get-Look
Check 'U1-31' 'settings and colour preset are kept after the game is restarted' ($applied -match 'scale=True compact=True' -and ($look -join ' ') -notmatch 'ERR' -and ($lookAfter[0, 1, 3] -join ' ') -eq ($look[0, 1, 3] -join ' ') -and $lookAfter[0] -eq '130') "$($look -join ' ') -> $($lookAfter -join ' ')"
Check 'D-31' 'the rebound key is kept after the game is restarted' ($applied -match 'key=True' -and $lookAfter[2] -eq $look[2] -and $look[2] -match 'K') "$($look[2]) -> $($lookAfter[2])"
See 'U5-25' "Character: clothing preset before the restart $tint, after $(Ask Server $preset). The preset is kept in the session only, so decide whether it should come back."
See 'U5-20' 'Equipment after a server restart is not covered: no armour item ships. 63-equipment covers a reconnect.'

# Put A's saved preferences back.
$null = Ask A 'GameManager.RequestPartyGrant(B, 0, new)'
$null = Ask A 'DrnTheme.TryApply(DrnTheme.Default)'
