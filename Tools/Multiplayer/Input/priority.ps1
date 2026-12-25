# Rows: U1-36 (input priority: chat, then modals, menu, construction, hotbar, gameplay).
# Run with Run-Input.ps1 -Only priority.
$inv = "me.component('PlayerInventory')"
function Weapon { Ask A "$inv.ActiveWeapon.GameObject" }
function Menu { Ask A 'DrnMenu.IsOpen(scene)' }
Expect 'setup' 'the engine accepts focus on an unfocused client' (@(Drive A 'focus')[0]) 'focused=True'
$held = @(Drive A 'down:w', 'held:w', 'up:w') -join '; '
Check 'setup' 'an injected key is read by the game' ($held -match 'w down=True') $held
if ($held -notmatch 'w down=True') { See 'setup' 'key injection did not reach the game; nothing below means anything'; return }
$null = Drive A 'tap:1'
Start-Sleep 1
$one = Weapon
# 2 must be able to switch weapons at all, or every "2 switches no weapon" below would pass by itself.
$null = Drive A 'tap:2'
Start-Sleep 1
$other = Weapon
$can = $one -notmatch '^(ERR|null|$)' -and $other -notmatch '^(ERR|null|$)' -and $one -ne $other
Check 'setup' 'keys 1 and 2 hold different weapons' $can "$one, $other"
$null = Drive A 'tap:1'
Start-Sleep 1

# Chat first: with it open, menu, hotbar and construction keys are only text.
$null = Drive A 'tap:enter'
Start-Sleep 1
$typing = Ask A 'InputFocus.Current'
$chat = $typing -notmatch '^(null|ERR|$)'
Check 'U1-36' 'Enter focuses the chat box' $chat $typing
$null = Drive A 'tap:m', 'tap:2', 'down:q'
Start-Sleep 1
Check 'U1-36' 'while typing, M opens no menu' ($chat -and (Menu) -eq 'False') (Menu)
Check 'U1-36' 'while typing, 2 switches no weapon' ($chat -and $can -and (Weapon) -eq $one) (Weapon)
Check 'U1-36' 'while typing, Q opens no spawn menu' ($chat -and (Ask A 'SpawnMenuHost.IsOpen') -eq 'False') ''
$null = Drive A 'up:q', 'tap:escape'
Start-Sleep 1

# The menu is above the hotbar and construction.
$null = Drive A 'tap:m'
Start-Sleep 1
$menu = (Menu) -eq 'True'
Check 'U1-36' 'M opens the menu' $menu (Menu)
$null = Drive A 'tap:2'
Check 'U1-36' 'with the menu open, 2 switches no weapon' ($menu -and $can -and (Weapon) -eq $one) (Weapon)
$null = Drive A 'down:q'
Start-Sleep 1
Check 'U1-36' 'with the menu open, Q opens no spawn menu' ($menu -and (Ask A 'SpawnMenuHost.IsOpen') -eq 'False') ''
$null = Drive A 'up:q', 'tap:escape'
Start-Sleep 1
Check 'U1-36' 'one Escape closes the menu' ($menu -and (Menu) -eq 'False') (Menu)

# Construction is above the hotbar.
$null = Drive A 'down:q'
Start-Sleep 1
$spawn = (Ask A 'SpawnMenuHost.IsOpen') -eq 'True'
$null = Drive A 'tap:2', 'tap:m'
Check 'U1-36' 'with Q held, 2 switches no weapon and M opens no menu' ($spawn -and $can -and (Weapon) -eq $one -and (Menu) -eq 'False') "spawn menu $spawn; $(Weapon), menu $(Menu)"
$null = Drive A 'up:q', 'tap:escape'
Start-Sleep 1
$null = Drive A 'tap:2'
Start-Sleep 1
Check 'U1-36' 'with nothing open, 2 switches the weapon' ((Weapon) -ne $one -and (Weapon) -notmatch '^ERR') (Weapon)
See 'U1-36' 'Modal dialogs over the menu are not scripted here.'
