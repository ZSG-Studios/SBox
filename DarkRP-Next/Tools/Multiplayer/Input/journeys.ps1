# Journeys and screens on both clients, as far as state can show them. A PASS is evidence for part of the row named: how a
# screen looks, and whether a whole journey feels right, still needs a person.
$inv = "me.component('PlayerInventory')"
function Count-Panels([string]$who, [string]$selector) {
    $line = @(Drive $who "find:$selector")[0]
    if ($line -match '^(\d+)') { [int]$Matches[1] } else { -1 }
}
foreach ($who in 'A', 'B') { $null = Drive $who 'focus', 'tap:escape' }

# New player: menu, job, inventory, hotbar, use.
$weapons = Ask Server "player(A).component('PlayerInventory').Weapons.pick('GameObject')"
Check 'U1-06,U5-24' 'a player starts with the physics gun and the tool gun' ($weapons -match 'physgun' -and $weapons -match 'toolgun') $weapons
$null = Drive A 'tap:m'
Expect 'U5-24' 'the menu opens' (Ask A 'DrnMenu.IsOpen(scene)') 'True'
$null = Drive A 'tap:escape'
$null = Ask A "GameManager.RoleplayCommand('courier')"
Start-Sleep 5
$job = Ask Server 'player(A).PlayerData.PublicJobTitle'
Check 'U5-24' 'the player takes a job' ($job -match 'courier') $job
$null = Drive A 'tap:m', 'click:text=Inventory'
Start-Sleep 2
$cells = Count-Panels A 'type=DrnDragCell'
Check 'U5-24' 'the Inventory page shows item and hotbar cells' ($cells -ge 1) "$cells cells"
$null = Drive A 'tap:escape'
$null = Drive A 'tap:1'
$one = Ask A "$inv.ActiveWeapon.GameObject"
$null = Drive A 'tap:2'
$two = Ask A "$inv.ActiveWeapon.GameObject"
Check 'U5-24' 'the hotbar keys change what is held' ($one -ne $two -and $one -notmatch '^(ERR|null|$)' -and $two -notmatch '^(ERR|null|$)') "$one, $two"
# The item half of the journey: buy an apple, put it on the last hotbar key of the active bar, eat it with that key.
function Get-Apples {
    $null = Ask A "DrnLoadout.Read(0, '', false, false)"
    Start-Sleep 3
    $answer = Ask A "DrnLoadout.Items.where('Id', 'apple').pick('Count')"
    if ($answer -match '^ERR') { return -1 }   # a failed read is not "no apples"
    $n = 0; foreach ($m in [regex]::Matches($answer, '\d+')) { $n += [int]$m.Value }
    $n
}
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
$had = Get-Apples
$null = Ask A "stand($site)"
$null = Ask A 'watch(GameManager.StoreReviewReply)'
$null = Ask A "GameManager.Current.RequestStoreSession($site.GameObject.Id)"
Start-Sleep 2
$null = Ask A "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
Start-Sleep 3
$quote = @((Ask A 'seen(GameManager.StoreReviewReply)') -split ' ~ ')
if ($quote.Count -eq 4) { $null = Ask A "GameManager.Current.RequestStoreConfirm('$($quote[3])')"; Start-Sleep 3 }
$bought = Get-Apples
Check 'U5-24' 'the new player buys an apple for the hotbar' ($had -ge 0 -and $bought -eq $had + 1) "$had -> $bought; $($quote -join ' ')"
$slot = [int](Ask A 'DrnLoadout.Layout.Active') * 10 + 8
$null = Ask A "DrnLoadout.Send('assign', $slot, 0, 'i:apple', null)"
Start-Sleep 3
$null = Drive A 'tap:9'
$eaten = Get-Apples
Check 'U5-24' 'its hotbar key eats one apple' ($bought -ge 1 -and $eaten -ge 0 -and $eaten -eq $bought - 1) "$bought -> $eaten on slot $slot"
$null = Ask A "GameManager.RoleplayCommand('citizen')"
Start-Sleep 5

# Builder: Q, place, object card, someone else's view of it, undo.
$mine = "find(Ownable).where('Owner.SteamId', As)"
$had = [int](Ask Server "$mine.count")
$null = Drive A 'down:q'
Expect 'U5-26,U1-12' 'holding Q opens the spawn menu' (Ask A 'SpawnMenuHost.IsOpen') '^True$'
$null = Drive A 'up:q', 'tap:escape'
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$first = [int](Ask Server "$mine.count") -eq $had + 1
Check 'U1-06,U5-26' 'a spawned prop appears and belongs to its builder' $first (Ask Server "$mine.count")
$prop = "$mine.last.GameObject"
Expect 'U1-06' 'the prop is a physics object' (Ask Server "$prop.component('Rigidbody').IsValid") '^True$'
$null = Ask B 'stand(player(A))'
$name = Ask Server 'conn(A).DisplayName'
foreach ($who in 'A', 'B') {
    $owner = Ask $who "DrnObjectCard.Owner($prop)"
    Check 'U3-21,U1-12' "the object card on $who names the owner" ($owner.Length -gt 0 -and $owner.Contains($name)) "$owner / $name"
}
Expect 'U3-21,U1-12' 'the card shows the builder it is theirs' (Ask A "DrnObjectCard.Access($prop, 1)") '^Yours$'
Expect 'U3-21' 'the card tells the other player the server decides' (Ask B "DrnObjectCard.Access($prop, 1)") '^Server checks access$'
Expect 'U3-21' 'with no actions the card says view only' (Ask B "DrnObjectCard.Access($prop, 0)") '^View only$'
Expect 'U3-21' 'the card shows the physics state' (Ask A "DrnObjectCard.State($prop)") '^(Frozen|Unfrozen|Static)$'
$null = Send-Console A 'undo'
Start-Sleep 3
Check 'U5-26' 'undo removes the prop' ($first -and [int](Ask Server "$mine.count") -eq $had) (Ask Server "$mine.count")

# The rest of the builder journey: Q search, a tool, the C card, saved copies retired, cleanup.
$null = Drive A 'down:q', 'click:type=SpawnMenuSearchEntry', 'text:chair'
Start-Sleep 2
$tiles = Count-Panels A 'type=SpawnMenuIcon'
Check 'U5-26' 'Q search finds props' ($tiles -ge 1) "$tiles tiles for chair"
Check 'U5-26' 'Q offers no Dupes page (saving a copy was retired)' ($tiles -ge 1 -and (Count-Panels A 'text=Dupes') -eq 0) ''
$null = Drive A 'up:q', 'tap:q', 'tap:escape'
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$second = [int](Ask Server "$mine.count") -eq $had + 1
Check 'U5-26' 'a second prop is placed' $second (Ask Server "$mine.count")
$null = Ask A "stand($prop)"
$null = Drive A 'down:c'
Start-Sleep 2
Check 'U5-26' 'holding C shows the object card' ((Count-Panels A 'type=DrnObjectCard') -ge 1) "$(@(Drive A 'find:type=DrnObjectCard')[0])"
$null = Drive A 'up:c'
$id = Ask Server "$prop.Id"
$sent = Invoke-Script A "$PSScriptRoot\..\Scenarios\remove.cs" @{ ID = $id }
Start-Sleep 2
Check 'U5-26' 'the Remover tool removes it' ($second -and $sent -match 'remover sent' -and [int](Ask Server "$mine.count") -eq $had) "$sent; $(Ask Server "$mine.count")"
foreach ($n in 1, 2) { $null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'; Start-Sleep 3 }
$before = [int](Ask Server "$mine.count")
$null = Drive A 'down:q', 'click:text=Settings', 'click:text=Cleanup', 'click:text=Clean Up Mine'
Start-Sleep 3
Check 'U5-26' 'Clean Up Mine removes the builder''s props' ($before -ge 2 -and [int](Ask Server "$mine.count") -eq 0) "$before -> $(Ask Server "$mine.count")"
$null = Drive A 'up:q', 'tap:escape'
# Scoreboard: roster, columns, search, details, report.
$null = Drive A 'tap:o'
Start-Sleep 2
$rows = Count-Panels A 'class=entry'
Check 'U3-37,U5-50' 'the scoreboard lists both players' ($rows -eq 2) "$rows rows"
foreach ($column in 'name', 'job', 'ping') {
    $null = Drive A "click:class=$column in=columns"
    Start-Sleep 1
    $marked = @(Drive A 'find:class=active in=columns')[0]
    $title = @{ name = 'Player'; job = 'Job'; ping = 'Ping' }[$column]
    Check 'U3-37' "sorting by $column marks that column" ($marked -match '^1:' -and $marked -match $title) $marked
}
$null = Drive A 'click:type=DrnSearch', 'text:zzzz'
Start-Sleep 2
Check 'U3-37' 'a search that matches nobody empties the list' ((Count-Panels A 'class=entry') -eq 0 -and (Count-Panels A 'text=Show everyone') -ge 1) ''
$null = Drive A 'click:text=Show everyone'
Start-Sleep 2
Check 'U3-37' 'Show everyone brings both back' ((Count-Panels A 'class=entry') -eq 2) ''
$null = Drive A 'click:class=entry nth=2'
Start-Sleep 2
Check 'U3-37,U5-50' 'a player''s details offer Report and Copy Steam ID' ((Count-Panels A 'text=Report player') -ge 1 -and (Count-Panels A 'text=Copy Steam ID') -ge 1) ''
$null = Drive A 'click:text=Mute'
Start-Sleep 2
$muted = (Count-Panels A 'text=Unmute') -ge 1
Check 'U3-38' 'muting a player from their details offers Unmute' $muted ''
$null = Drive A 'click:text=Unmute'
Start-Sleep 2
Check 'U3-38' 'unmuting offers Mute again' ($muted -and (Count-Panels A 'text=Unmute') -eq 0 -and (Count-Panels A 'text=Mute') -ge 1) ''
Check 'U5-50' 'a player without staff rights gets no sanction buttons' ((Count-Panels A 'text=Report player') -ge 1 -and (Count-Panels A 'text=Staff mute') -eq 0 -and (Count-Panels A 'text=Kick') -eq 0) ''
$null = Drive A 'tap:o', 'tap:escape'

# Stock Sandbox screens that DarkRP Next replaced, after their keys have been used.
foreach ($who in 'A', 'B') {
    $board = Ask $who 'find(Scoreboard).count'
    $plates = Ask $who "find(Nameplate).where('Enabled', 'True').count"
    Check 'U1-09' "$who has no stock scoreboard and no live stock nameplate" ($board -eq '0' -and $plates -eq '0') "scoreboards $board, nameplates $plates"
}
See 'U1-12' 'Hold C and drag to select several objects with a real mouse; the card follows the selection.'
See 'U5-58' 'No script: "all blocking dependencies resolved" is a judgement on Status.md, not a thing the game shows.'
