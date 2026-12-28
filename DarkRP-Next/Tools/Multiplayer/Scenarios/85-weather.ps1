# Rows: P-06, P-41 (late join). The city clock and weather follow the server.
$sample = 'DowntownClimate.Sample(scene.TimeNow)'
$server = Ask Server $sample
foreach ($who in 'A', 'B') {
    $mine = Ask $who $sample
    Check 'P-41' "$who sees the server's weather" (($mine -replace '[0-9.]+', '#') -eq ($server -replace '[0-9.]+', '#') -and $mine -notmatch '^ERR') "server $server; $who $mine"
}
Check 'P-06' 'B rejoins late' (Restart-Client B) ''
Start-Sleep 5
$mine = Ask B $sample
Check 'P-06' 'a late joiner gets the current weather' (($mine -replace '[0-9.]+', '#') -eq ((Ask Server $sample) -replace '[0-9.]+', '#')) $mine
See 'P-06' 'Compare the sky, fog and rain on both screens.'
