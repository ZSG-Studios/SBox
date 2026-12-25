# Rows: R-06. A broken window is broken for everyone, and can be repaired with the tool gun.
$id = ([regex]::Match((Invoke-Script Server "$PSScriptRoot\glass.cs"), '[0-9a-f]{8}-[0-9a-f-]{27}')).Value
Check 'R-06' 'a window takes damage' ($id -ne '') $id
if (!$id) { return }
$crack = "find(DowntownGlass).where('GameObject.Id', '$id').first.Fracture.x"
Start-Sleep 2
$server = Ask Server $crack
Check 'R-06' 'the pane is broken on the server' ($server -notmatch '^(0|null|ERR)') $server
Check 'R-06' 'both players see the same break' ((Ask A $crack) -eq $server -and (Ask B $crack) -eq $server) "A $(Ask A $crack), B $(Ask B $crack)"
$back = Restart-Client B
Start-Sleep 6
Check 'R-06' 'a player who joins later sees it broken' ($back -and (Ask B $crack) -eq $server) (Ask B $crack)
# Wrench repair: B stands at the pane with the tool gun. Left alone it also mends on a ten-minute sweep (not waited for).
$null = Invoke-Script B "$PSScriptRoot\wield.cs"
$null = Ask B "stand(find(DowntownGlass).where('GameObject.Id', '$id').first)"
$null = Ask B "find(DowntownGlass).where('GameObject.Id', '$id').first.RequestToolRepair()"
$mended = Wait-Ask Server $crack '^0$' 10
Check 'R-06' 'B repairs it with the tool gun' ($mended -eq '0') $mended
Check 'R-06' 'both players see it mended' ((Ask A $crack) -eq '0' -and (Ask B $crack) -eq '0') "A $(Ask A $crack), B $(Ask B $crack)"
See 'R-06' 'Wrench hit and sound with real keys, the roll-up shutters, and a broken window mending by itself after up to ten minutes.'
