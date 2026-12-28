# Rows: D-67 (pane state), R-06. Every client dresses the windows the same way, and keeps the dressing through
# fitting, breaking and a late join. How it looks, and the frame fit, stay a See.
function Get-Panes($Who, $Pane) { Invoke-Script $Who "$PSScriptRoot\panes.cs" @{ PANE = $Pane } }
# Both clients must show the same state for a pane, matching $Want.
function Expect-Pane($What, $Pane, $Want) {
  $a = ((Get-Panes A $Pane) -split '\| ')[-1]; $b = ((Get-Panes B $Pane) -split '\| ')[-1]
  Check 'D-67' $What ($a -match $Want -and $a -eq $b) "A [$a] B [$b]"
}
function Fit-Pane($Pane, $Kind) {
  $p = "find(DowntownGlass,'$Pane').first"
  $where = Ask A "stand($p)"
  Start-Sleep 1
  $null = Ask A "$p.RequestWindowUpgrade(me.GameObject.Id, 0, false, $Kind)"
  $name = @{ 1 = 'Mesh'; 2 = 'Bulletproof' }[$Kind]
  # A pane out of reach is refused silently, so say where A stood and what the server holds.
  $got = Wait-Ask Server "$p.Upgrade" $name 6
  Check 'D-67' "A fits $name to $Pane" ($got -match $name) "A $where; server $got"
}

Start-Sleep 3
$a = ((Get-Panes A 'none') -split ' \| ')[0]; $b = ((Get-Panes B 'none') -split ' \| ')[0]
Check 'D-67' 'both clients dress the windows the same' ($a -eq $b) "A [$a] B [$b]"
$count = [regex]::Match($a, 'panes (\d+) beads (\d+) cards (\d+)')
Check 'D-67' 'every pane has its glazing bead' ([int]$count.Groups[1].Value -gt 200 -and $count.Groups[1].Value -eq $count.Groups[2].Value) $a
Check 'D-67' 'some panes have a lit card behind them' ([int]$count.Groups[3].Value -gt 0) $a
Check 'D-67' 'no pane is left without window glass' ($a -notmatch 'none:') $a

Expect-Pane 'a plain pane is see-through glass, drawn and solid' 'downtown.recess216' 'broken False drawn True solid True glass glass(_clear|_smoked)? bead 1 wire 0 laminate 0'
Fit-Pane 'downtown.window214' 1
$null = Wait-Ask B "find(DowntownGlass,'downtown.window214').first.Upgrade" 'Mesh' 6
Start-Sleep 2
Expect-Pane 'fitted mesh shows a wire screen' 'downtown.window214' 'broken False .* wire 1 laminate 0'
Fit-Pane 'downtown.window220' 2
$null = Wait-Ask B "find(DowntownGlass,'downtown.window220').first.Upgrade" 'Bulletproof' 6
Start-Sleep 2
Expect-Pane 'bulletproof shows the laminated edge' 'downtown.window220' 'broken False .* wire 0 laminate 1'

foreach ($pane in 'downtown.window214', 'downtown.recess216') { $null = Invoke-Script Server "$PSScriptRoot\pane.cs" @{ PANE = $pane } }
Start-Sleep 2
Expect-Pane 'broken plain glass is gone and passable, bead stays' 'downtown.recess216' 'broken True drawn False solid False .* bead 1'
Expect-Pane 'broken mesh keeps screen and barrier' 'downtown.window214' 'broken True drawn False solid True .* bead 1 wire 1'

$back = Restart-Client B
Start-Sleep 10
Check 'D-67' 'B rejoins' $back ''
Expect-Pane 'a late joiner sees the broken plain pane' 'downtown.recess216' 'broken True drawn False solid False .* bead 1'
Expect-Pane 'a late joiner sees the broken mesh' 'downtown.window214' 'broken True .* solid True .* wire 1'
Expect-Pane 'a late joiner sees the laminate' 'downtown.window220' 'broken False .* laminate 1'
See 'D-67' 'Look through window214 and recess216 and a shop front with a lit card on both clients: see-through glass, lit interior, bead meets the map frame.'
