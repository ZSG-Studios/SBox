# Rows: R-06. The two real key paths 41-windows and 89-glass skip by calling the RPC or nothing at all:
# Use + right click with the tool gun repairs a broken pane, and Use on a residential garage's inside button
# rolls its shutter. Run with Run-Input.ps1 -Only windows.
$scenarios = "$PSScriptRoot\..\Scenarios"
Expect 'setup' 'the engine accepts focus on an unfocused client' (@(Drive A 'focus')[0]) 'focused=True'
$held = @(Drive A 'down:e', 'held:e', 'up:e') -join '; '
Check 'setup' 'an injected key is read by the game' ($held -match 'e down=True') $held
if ($held -notmatch 'e down=True') { See 'setup' 'key injection did not reach the game; nothing below means anything'; return }

$pane = "find(DowntownGlass,'downtown.window212').first"
Expect 'R-06' 'A stands at a window' (Ask A "stand($pane)") 'standing'
Expect 'R-06' 'A takes out the tool gun' (Invoke-Script A "$scenarios\wield.cs") 'tool gun out'
Expect 'R-06' 'damage breaks the pane' (Invoke-Script Server "$scenarios\pane.cs" @{ PANE = 'downtown.window212' }) 'broken True'
Expect 'R-06' 'A sees it broken' (Wait-Ask A "$pane.IsBroken" 'True' 6) 'True'
$null = Drive A 'mouse:MouseRight'
Start-Sleep 2
$alone = Ask Server "$pane.IsBroken"
$broke = Wait-Ask B "$pane.IsBroken" '^True' 6
Expect 'R-06' 'B sees it broken' $broke '^True'
$null = Drive A 'down:e', 'mouse:MouseRight', 'up:e'
$mended = Wait-Ask Server "$pane.IsBroken" '^False' 6
Expect 'R-06' 'Use + right click with the tool gun repairs the pane' $mended '^False'
# Judged after the repair: only then is it known that the right click reaches the pane at all.
Check 'R-06' 'right click alone did not repair' ($alone -match '^True' -and $mended -match '^False') "alone $alone, with Use $mended"
$seen = Wait-Ask B "$pane.IsBroken" '^False' 6
Check 'R-06' 'B sees it repaired' ($broke -match '^True' -and $seen -match '^False') "$broke then $seen"

$door = "find(DowntownDoor,'downtown.roller010').first"
$button = "find(ButtonEntity).where('GameObject','downtown.roller010 inside').first"
$before = Ask Server "$door.IsOpen"
$locked = Ask Server "$door.IsLocked"
Expect 'R-06' 'A stands at the shutter''s inside button' (Ask A "inside($button)") '^inside'
$null = Drive A 'down:e', 'up:e'
$want = if ($before -eq 'True') { 'False' } else { 'True' }
$after = Wait-Ask Server "$door.IsOpen" $want 8
Check 'R-06' 'Use on the inside button moves the roll-up shutter' ($before -match '^(True|False)$' -and $after -eq $want) "open $before -> $after, locked $locked"
Expect 'R-06' 'B sees the same shutter state' (Wait-Ask B "$door.IsOpen" $after 6) $after
Start-Sleep 6
$null = Drive A 'down:e', 'up:e'
$back = Wait-Ask Server "$door.IsOpen" $before 8
Check 'R-06' 'a second press puts it back' ($before -match '^(True|False)$' -and $after -eq $want -and $back -eq $before) "$after -> $back"
See 'R-06' 'The shutter rolls up to its header and down again on both clients, with its sound; the repaired pane looks whole.'
