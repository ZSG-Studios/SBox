# Rows: U5-44, U6-23. With hotbar Alt chords in place, Alt still walks and still snaps a held prop.
# Run with Run-Input.ps1 -Only walk.
$inv = "me.component('PlayerInventory')"
$gun = "me.component('Physgun')"
function Num([string]$text) { if ($text -match '^ERR') { -1 } else { [double]([regex]::Match($text, '-?\d+(\.\d+)?').Value) } }
Expect 'setup' 'the engine accepts focus on an unfocused client' (@(Drive A 'focus')[0]) 'focused=True'
$held = @(Drive A 'down:w', 'held:w', 'up:w') -join '; '
Check 'setup' 'an injected key is read by the game' ($held -match 'w down=True') $held
if ($held -notmatch 'w down=True') { See 'setup' 'key injection did not reach the game; nothing below means anything'; return }

# Walking: the speed with Alt held is lower than without, and Alt with movement changes neither bar nor weapon.
$weapon = Ask A "$inv.ActiveWeapon.GameObject"
$bar = Ask A 'DrnLoadout.Layout.Active'
function SeenByB { $at = Ask B 'player(A).WorldPosition'; if ($at -match '^ERR') { return , @() }; , @([regex]::Matches($at, '-?\d+(\.\d+)?') | ForEach-Object { [double]$_.Value }) }
# Real answers for the bar and weapon, or "unchanged" below would compare one error with another.
$known = $bar -match '^\d+$' -and $weapon -notmatch '^(ERR|null|$)'
Check 'setup' 'the held weapon and hotbar can be read' $known "$bar, $weapon"
$from = SeenByB
$null = Drive A 'down:w'
Start-Sleep 1
$run = Num (Ask A "me.component('PlayerController').Velocity.Length")
$null = Drive A 'up:w'
Start-Sleep 1
$to = SeenByB
$moved = if ($from.Count -ge 3 -and $to.Count -ge 3) { [math]::Sqrt([math]::Pow($to[0] - $from[0], 2) + [math]::Pow($to[1] - $from[1], 2)) } else { -1 }
Check 'H1-01' 'B sees A walk (injected W key)' ($moved -gt 40) "A moved $([int]$moved) units on B's screen (near 0 can mean a wall was in the way)"
$null = Drive A 'down:alt', 'down:s'
Start-Sleep 1
$walk = Num (Ask A "me.component('PlayerController').Velocity.Length")
$null = Drive A 'up:s', 'up:alt'
Check 'U5-44,U6-23' 'Alt walks: moving, and slower than without it' ($walk -gt 10 -and $walk -lt $run * 0.85) "speed $run without Alt, $walk with Alt (0 means a wall was in the way)"
Check 'U5-44' 'Alt with movement changes no bar and no weapon' ($known -and (Ask A 'DrnLoadout.Layout.Active') -eq $bar -and (Ask A "$inv.ActiveWeapon.GameObject") -eq $weapon) "$bar, $weapon"

# Snapping: hold a prop with the physics gun, rotate it with E and A while Alt is held.
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 3
$prop = "find(Ownable).where('Owner.SteamId', As).first"
Expect 'setup' 'A stands at its prop' (Ask A "stand($prop)") 'standing'
$null = Drive A 'tap:1'
Start-Sleep 1
Expect 'setup' 'the physics gun is out' (Ask A "$inv.ActiveWeapon.GameObject") 'physgun'
$null = Drive A 'hold:MouseLeft'
Start-Sleep 1
$grab = Ask A "$gun._state.Active"
Check 'setup' 'the physics gun holds the prop' ($grab -eq 'True') $grab
if ($grab -ne 'True') { $null = Drive A 'release:MouseLeft'; See 'U5-44' 'the grab missed, so snapping was not tested'; return }
function Angles { @('pitch', 'yaw', 'roll') | ForEach-Object { Ask A "$gun._state.Body.GameObject.WorldRotation.Angles().$_" } }
$start = (Angles) -join ', '
$null = Drive A 'down:e', 'down:alt', 'down:a'
Start-Sleep 1
$null = Drive A 'up:a'
Start-Sleep 2
$values = @(Angles); $snapped = $values -join ', '
# 15 degree steps while Alt is held. Physics follows the target, so allow two degrees.
$off = @($values | Where-Object { $_ -match '^-?\d' } | ForEach-Object { $r = [math]::Abs([double]$_) % 15; [math]::Min($r, 15 - $r) })
Check 'U5-44,U6-23' 'Alt snaps the held prop to 15 degree steps' ($off.Count -eq 3 -and ($off | Measure-Object -Maximum).Maximum -le 2 -and $start -notmatch 'ERR' -and $snapped -ne $start) "$start -> $snapped"
$null = Drive A 'up:alt', 'up:e', 'release:MouseLeft'

# With the tool gun out, Alt belongs to snapping: Alt+2 leaves the bar and the tool gun alone.
$null = Drive A 'tap:2'
Start-Sleep 1
Expect 'setup' 'the tool gun is out' (Ask A "$inv.ActiveWeapon.GameObject") 'toolgun'
$null = Drive A 'down:alt', 'tap:2', 'up:alt'
Check 'U5-44,U6-23' 'with the tool gun out Alt+2 switches no bar' ($known -and (Ask A 'DrnLoadout.Layout.Active') -eq $bar -and (Ask A "$inv.ActiveWeapon.GameObject") -match 'toolgun') (Ask A 'DrnLoadout.Layout.Active')
$null = Send-Console Server 'cleanup'
See 'U5-44' 'How walking and snapping look and feel still needs a person.'
