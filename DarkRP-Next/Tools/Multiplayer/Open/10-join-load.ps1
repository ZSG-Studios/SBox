# Join and world load with HUD timings (join-times.csv) and pictures of B (series_*). B's first join is timed by the run
# itself; here both rejoin a restarted server and then a saved world is loaded. UI Polish judges the pictures.
$missing = @('screenshots\01.png', 'thumb-square.png', 'thumb-wide.png', 'thumb-tall.png' | Where-Object { !(Test-Path -LiteralPath "$($Mp.Stage)\presentation\$_") })
Check '-' 'the test copy holds the loading screen art' ($missing.Count -eq 0) "missing: $($missing -join ', ')"
$null = Ask A 'GameManager.RequestPartyLeave(new)';$null = Ask B 'GameManager.RequestPartyLeave(new)'
$saved = Ask Server "SaveSystem.Save('drn-open.sav')"
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
$null = Restart-Server
foreach ($who in 'A', 'B') { $null = Restart-Client $who }
$watches = @(foreach ($who in 'A', 'B') { Start-JoinWatch $who 'world load' 'load' })
$series = @(foreach ($who in 'A', 'B') { Start-PictureSeries $who 'world-load' })
Start-Sleep 3
$loaded = Ask Server "SaveSystem.Load('drn-open.sav')"
foreach ($watch in $watches) { Complete-JoinWatch $watch }
Start-Sleep 5
foreach ($one in $series) { Stop-PictureSeries $one }
Check '-' 'the world is saved and loaded' ($saved -eq 'True' -and $loaded -eq 'True') "saved $saved, loaded $loaded"
See '-' 'pictures series_*: B joining and the world load, for UI Polish.'
