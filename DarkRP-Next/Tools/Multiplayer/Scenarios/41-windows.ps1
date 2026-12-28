# Rows: R-06, D-67 (state only). A fits windows, both players and a late joiner see the same glass; break and tool repair.
$pane = "find(DowntownGlass,'downtown.window204').first"
$pane2 = "find(DowntownGlass,'downtown.window207').first"
$pane3 = "find(DowntownGlass,'downtown.window212').first"
$panes = Ask Server 'find(DowntownGlass).count'
Check 'D-67' 'the server has the fitted panes' ([int]$panes -gt 200) "$panes panes"
Check 'D-67' 'a client has the same panes' ((Ask A 'find(DowntownGlass).count') -eq $panes) ''
Expect 'R-06' 'A stands at a window' (Ask A "stand($pane)") 'standing'
$null = Ask A "$pane.RequestWindowUpgrade(me.GameObject.Id, 0, false, 1)"
Expect 'R-06' 'A fits wire mesh' (Wait-Ask Server "$pane.Upgrade" 'Mesh' 6) 'Mesh'
Expect 'R-06' 'B sees the mesh' (Wait-Ask B "$pane.Upgrade" 'Mesh' 6) 'Mesh'
Start-Sleep 2
$null = Ask A "$pane.RequestWindowUpgrade(me.GameObject.Id, 1, false, 1)"
Start-Sleep 2
$told = Ask A "$pane.nextRefusalNotice"; $other = Ask B "$pane.nextRefusalNotice"
Check 'R-06' 'only A is told why a second mesh is refused' ($told -match '^[1-9]' -and $other -eq '0') "A $told, B $other"

Expect 'R-06' 'damage breaks the meshed pane' (Invoke-Script Server "$PSScriptRoot\pane.cs" @{ PANE = 'downtown.window204' }) 'broken True'
Expect 'R-06' 'B sees it broken' (Wait-Ask B "$pane.IsBroken" 'True' 6) 'True'
Expect 'R-06' 'the wire mesh stays solid on B' (Ask B "$pane.component('BoxCollider').Enabled") 'True'
# Repair: B holds no tool gun, so is refused; A with the tool gun repairs.
$null = Ask B "stand($pane)"
Start-Sleep 1
$null = Ask B "$pane.RequestToolRepair()"
Start-Sleep 2
Expect 'R-06' 'no repair without the tool gun' (Ask Server "$pane.IsBroken") 'True'
$null = Invoke-Script A "$PSScriptRoot\tool.cs" @{ TOOL = 'Remover' }
$null = Ask A "stand($pane)"
Start-Sleep 1
$null = Ask A "$pane.RequestToolRepair()"
Expect 'R-06' 'the tool gun repairs the pane' (Wait-Ask Server "$pane.IsBroken" 'False' 6) 'False'
Expect 'R-06' 'B sees it repaired' (Wait-Ask B "$pane.IsBroken" 'False' 6) 'False'

$null = Ask A "stand($pane2)"
Start-Sleep 1
$null = Ask A "$pane2.RequestWindowUpgrade(me.GameObject.Id, 0, false, 2)"
Expect 'R-06' 'A fits bulletproof glass' (Wait-Ask Server "$pane2.Upgrade" 'Bulletproof' 6) 'Bulletproof'
Expect 'R-06' 'bulletproof glass takes a hit unbroken' (Invoke-Script Server "$PSScriptRoot\pane.cs" @{ PANE = 'downtown.window207' }) 'broken False'
Expect 'R-06' 'damage breaks a plain pane' (Invoke-Script Server "$PSScriptRoot\pane.cs" @{ PANE = 'downtown.window212' }) 'broken True'
Expect 'R-06' 'B sees the plain pane gone' (Wait-Ask B "$pane3.component('ModelRenderer').Enabled" 'False' 6) 'False'

$back = Restart-Client B
Start-Sleep 8
Check 'R-06' 'B rejoins' $back ''
Expect 'R-06' 'a late joiner sees the bulletproof pane' (Wait-Ask B "$pane2.Upgrade" 'Bulletproof' 10) 'Bulletproof'
Expect 'R-06' 'a late joiner sees the broken pane' (Wait-Ask B "$pane3.IsBroken" 'True' 10) 'True'
See 'D-67,R-06' 'Look at window204, window207 and window212 on both clients: mesh, laminated edge, open frame; hear the break; shards go in under a second.'
See 'R-06' 'A broken pane nobody stands in repairs itself after about ten minutes.'
