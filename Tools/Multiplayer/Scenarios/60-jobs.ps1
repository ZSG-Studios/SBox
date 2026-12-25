# Rows: P-08, P-07, P-40. Run.ps1 gives the courier job one seat.
foreach ($who in 'A', 'B') { $null = Ask $who "GameManager.RoleplayCommand('citizen')" }
Start-Sleep 8
$race = Invoke-Race "GameManager.RoleplayCommand('courier')"
Start-Sleep 4
$jobs = @((Get-PlayerJob A), (Get-PlayerJob B))
Check 'P-08,P-40' 'two players ask for the one courier seat together and exactly one gets it' (@($jobs | Where-Object { $_ -match '(?i)courier' }).Count -eq 1) "A $($jobs[0]), B $($jobs[1]); $($race -join ' | ')"
foreach ($who in 'A', 'B') { $null = Ask $who "GameManager.RoleplayCommand('citizen')" }
See 'P-07' 'Job cooldown and demotion messages: read them on a real client.'
