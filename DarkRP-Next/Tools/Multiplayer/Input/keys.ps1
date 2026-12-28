# Real key and mouse paths on client A. Rows are what a PASS is evidence for, not a claim that the whole row is met.
$inv = "me.component('PlayerInventory')"
function Open { param($q) (Ask A $q) }
Expect 'setup' 'the engine accepts focus on an unfocused client' (@(Drive A 'focus')[0]) 'focused=True'
$held = @(Drive A 'down:w', 'held:w', 'up:w')
$held = $held -join '; '
Check 'setup' 'an injected key is read by the game' ($held -match 'w down=True') $held
if ($held -notmatch 'w down=True') { See 'setup' 'key injection did not reach the game; nothing below means anything'; return }

$null = Drive A 'tap:m'
$opened = Open 'DrnMenu.IsOpen(scene)'
Expect 'D-01,U5-08' 'M opens the menu' $opened '^True'
$null = Drive A 'tap:escape'
$closed = Open 'DrnMenu.IsOpen(scene)'
Check 'U5-18' 'Escape closes it' ($opened -match '^True' -and $closed -match '^False') "$opened then $closed"

$null = Drive A 'down:tab'
$held1 = Open 'find(DrnScoreboard).count'
Expect 'U3-39' 'holding Tab shows the scoreboard' $held1 '^1'
$null = Drive A 'up:tab'
$let = Open 'find(DrnScoreboard).count'
Check 'U3-39' 'releasing Tab closes it' ($held1 -match '^1' -and $let -match '^0') "$held1 then $let"
$null = Drive A 'tap:o'
$pinned = Open 'find(DrnScoreboard).count'
Expect 'U3-39' 'O pins it' $pinned '^1'
$null = Drive A 'tap:o'
$unpinned = Open 'find(DrnScoreboard).count'
Check 'U3-39' 'O closes it, one copy only' ($pinned -match '^1' -and $unpinned -match '^0') "$pinned then $unpinned"

$null = Drive A 'tap:1'
$one = Open "$inv.ActiveWeapon.GameObject"
$null = Drive A 'tap:2'
$two = Open "$inv.ActiveWeapon.GameObject"
Check 'U1-34,U2-26' 'keys 1 and 2 select different weapons' ($one -ne $two -and $one -notmatch '^(ERR|null|$)' -and $two -notmatch '^(ERR|null|$)') "$one, $two"
$null = Drive A 'wheel:-1'
$wheel = Open "$inv.ActiveWeapon.GameObject"
Check 'U1-34,U2-26' 'the wheel moves to another slot' ($wheel -ne $two -and $two -notmatch '^(ERR|null|$)' -and $wheel -notmatch '^(ERR|null|$)') "$two, $wheel"
$null = Drive A 'chord:alt+2'
Expect 'U5-29,U6-22' 'Alt+2 selects bar 2' (Open 'DrnLoadout.Layout.Active') '^1'
Check 'U2-26' 'switching bar does not switch weapon' ((Open "$inv.ActiveWeapon.GameObject") -eq $wheel -and $wheel -notmatch '^(ERR|null|$)') $wheel
$null = Drive A 'chord:alt+1'

$null = Drive A 'tap:p'
Expect 'U1-15' 'P opens private replies' (Open 'find(PrivateReplies).first.expanded') 'True'
$null = Drive A 'tap:p'

$null = Drive A 'down:q'
Expect 'U3-27,U5-08' 'holding Q opens the spawn menu' (Open 'SpawnMenuHost.IsOpen') 'True'
$null = Drive A 'up:q'
See 'U3-27' "after releasing Q, SpawnMenuHost.IsOpen is $(Open 'SpawnMenuHost.IsOpen'); compare with the hold or toggle preference"
$null = Drive A 'tap:escape'

$null = Drive A 'tap:m', 'click:text=Inventory'
$before = Open 'DrnLoadout.Layout.Encode()'
$drag = @(Drive A 'drag:in=inv-bar-cells type=DrnDragCell nth=1>in=inv-bar-cells type=DrnDragCell nth=5')
$after = Open 'DrnLoadout.Layout.Encode()'
Check 'U2-16,U6-19' 'a mouse drag between hotbar cells changes the layout' ($before -ne $after -and $before -notmatch '^(ERR|null|$)' -and $after -notmatch '^(ERR|null|$)') "$($drag -join '; ') :: $before -> $after"
$found = @(Drive A 'click:type=DrnSearch', 'text:m', 'find:type=DrnSearch')
$typed = ($found -join '; ')
$still = Open 'DrnMenu.IsOpen(scene)'
Check 'U5-18,U3-40' 'typing m in the search box does not close the menu' ($typed -notmatch 'ERR:' -and $typed -match 'typed 1 characters' -and $still -match '^True') "$typed :: $still"
See 'U5-18' "search box after typing: $($found[-1])"
$null = Drive A 'tap:escape', 'tap:escape'

$null = Drive A 'tap:m', 'blur'
See 'U5-18' "after focus loss the menu is open: $(Open 'DrnMenu.IsOpen(scene)'); overlays gated on focus should have closed"
$null = Drive A 'focus', 'tap:escape'

# The scoreboard across a reconnect: B leaves and comes back while A looks at it.
function Rows { @(Drive A 'find:class=entry')[0] }
$null = Drive A 'tap:o'
Start-Sleep 2
$both = Rows
Check 'U5-19' 'the scoreboard lists both players' ($both -match '^2:') $both
$null = Send-Console B 'disconnect'
$gone = Wait-Until { (Rows) -match '^1:' } 30
Check 'U5-19' 'a player who leaves drops off the open scoreboard' ($both -match '^2:' -and $gone) (Rows)
$before = Get-JoinCount
$null = Send-Console B 'connect local'
$joined = Wait-Until { (Get-JoinCount) -gt $before } 120
Check 'U5-19' 'B joins again' $joined ''
$back = Wait-Until { (Rows) -match '^2:' } 30
Check 'U5-19' 'the returned player is listed once' $back (Rows)
See 'U5-19' 'screenshot verdict, A''s picture: two different rows, no stale or doubled entry.'
$null = Drive A 'tap:o'
