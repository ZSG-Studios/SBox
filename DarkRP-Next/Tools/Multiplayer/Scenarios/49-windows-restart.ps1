# Rows: R-06. A fitted window survives a server restart; a broken meshed pane comes back whole. The restart also
# clears the duty, custody and office state the scenarios before this one left behind.
$pane = "find(DowntownGlass,'downtown.window213').first"
Expect 'R-06' 'A stands at a window' (Ask A "stand($pane)") 'standing'
$null = Ask A "$pane.RequestWindowUpgrade(me.GameObject.Id, 0, false, 1)"
Expect 'R-06' 'A fits wire mesh' (Wait-Ask Server "$pane.Upgrade" 'Mesh' 6) 'Mesh'
Expect 'R-06' 'the pane is broken before the restart' (Invoke-Script Server "$PSScriptRoot\pane.cs" @{ PANE = 'downtown.window213' }) 'broken True'
$file = "$($Mp.Data)\windows\thieves.rpdowntown3t.json"
Check 'R-06' 'the server wrote the window file' ((Test-Path $file) -and (Get-Content $file -Raw) -match 'window213') $file
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
Restart-Server
foreach ($who in 'A', 'B') {
    $before = Get-JoinCount
    $null = Send-Console $who 'connect local'
    Check 'R-06' "$who rejoins after the restart" (Wait-Until { (Get-JoinCount) -gt $before } 120) ''
}
Start-Sleep 8
Expect 'R-06' 'the mesh is still fitted' (Ask Server "$pane.Upgrade") 'Mesh'
Expect 'R-06' 'B sees the mesh' (Wait-Ask B "$pane.Upgrade" 'Mesh' 10) 'Mesh'
Expect 'R-06' 'the broken pane came back whole' (Ask Server "$pane.IsBroken") 'False'
