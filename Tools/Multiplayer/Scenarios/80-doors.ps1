# Rows: B-05 is not covered. Garages, hatch and glass as both players see them (MAIN's first run, repeatable).
$names = Ask Server "find(DowntownGarageSignals).pick('GameObject')"
function Get-Garage([string]$who) { ($names.Trim('[', ']') -split ', ' | ForEach-Object { Ask $who "find(DowntownDoor,'$(@($_ -split ' ')[-1])').first.IsOpen" }) -join ',' }
$before = Get-Garage Server
$button = "find(ButtonEntity).where('GameObject','inside button').first"
$label = Ask Server "$button.GameObject.Name"
$key = $label -replace ' inside button$', ''
$null = Ask A "inside($button)"
Start-Sleep 1
$null = Invoke-Probe A @("find(DowntownGarageSignals,'$key').first.ConfirmGarageUse($button.GameObject.Id, find(DowntownDoor,'$key').first.Revision)", "press($button)")
Start-Sleep 8
$server = Get-Garage Server
Check 'U4-13,P-06' 'A''s button moves one garage' ($server -ne $before) "$before -> $server"
Check 'P-41,U4-13' 'both players see the same garage state' ((Get-Garage A) -eq $server -and (Get-Garage B) -eq $server) $server
See 'U4-13' 'Hear the garage, hatch and door sounds; try the gun shop hatch from A''s side.'
