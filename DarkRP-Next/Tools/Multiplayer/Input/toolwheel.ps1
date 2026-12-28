# Rows: U1-35, U3-24, U3-27, U5-08. The middle-mouse tool picker chosen on release, and the Q and C keys held.
# Run with Run-Input.ps1 -Only toolwheel.
$inv = "me.component('PlayerInventory')"
$mode = "me.component('Toolgun').GetCurrentMode().GetType().Name"
function Slots { @(Drive A 'find:in=wheel class=slot')[-1] }
Expect 'setup' 'the engine accepts focus on an unfocused client' (@(Drive A 'focus')[0]) 'focused=True'
$held = @(Drive A 'down:w', 'held:w', 'up:w') -join '; '
Check 'setup' 'an injected key is read by the game' ($held -match 'w down=True') $held
if ($held -notmatch 'w down=True') { See 'setup' 'key injection did not reach the game; nothing below means anything'; return }

$null = Drive A 'tap:2'
Start-Sleep 1
Expect 'setup' 'the tool gun is out' (Ask A "$inv.ActiveWeapon.GameObject") 'toolgun'
$before = Ask A $mode
$null = Drive A 'hold:MouseMiddle'
Start-Sleep 1
$open = Slots
Check 'U1-35,U3-24' 'holding middle mouse opens the tool wheel' ($open -match '^[1-9]') $open
# Release with the cursor on a slot; a wheel slot off the middle points that way.
$pick = @(Drive A 'hover:in=wheel class=slot nth=3', 'release:MouseMiddle') -join '; '
Start-Sleep 1
$after = Ask A $mode
$changed = $before -notmatch '^(ERR|null|$)' -and $after -notmatch '^(ERR|null|$)' -and $after -ne $before
Check 'U1-35,U3-24' 'releasing over a slot changes the tool' $changed "$pick :: $before -> $after"
$shut = Slots
Check 'U1-35' 'the wheel closes on release' ($open -match '^[1-9]' -and $shut -match '^0:') $shut
$null = Drive A 'hold:MouseMiddle'
Start-Sleep 1
$again = Slots
$null = Drive A 'tap:escape', 'release:MouseMiddle'
Start-Sleep 1
Check 'U1-35' 'Escape closes the wheel and keeps the tool' ($again -match '^[1-9]' -and $after -notmatch '^(ERR|null|$)' -and (Slots) -match '^0:' -and (Ask A $mode) -eq $after) "open $again; $(Ask A $mode)"

$null = Drive A 'down:c'
Start-Sleep 1
Expect 'U3-27,U5-08' 'holding C opens the context menu' (Ask A 'InspectCursor.IsOpen') 'True'
$null = Drive A 'up:c'
Start-Sleep 1
$c = Ask A 'InspectCursor.IsOpen'
See 'U3-27' "after releasing C the context menu is open: $c (compare with the hold or toggle preference)"
$null = Drive A 'tap:escape'
$null = Drive A 'down:q'
Start-Sleep 1
Expect 'U3-27' 'holding Q opens the spawn menu' (Ask A 'SpawnMenuHost.IsOpen') 'True'
Check 'U5-08' 'Q opens only its own menu' ((Ask A 'SpawnMenuHost.IsOpen') -eq 'True' -and (Ask A 'DrnMenu.IsOpen(scene)') -eq 'False' -and (Slots) -match '^0:') ''
$null = Drive A 'up:q', 'tap:escape'
See 'U1-35,U3-24' 'The wheel reads well and the highlighted slot follows the pointer.'
